// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Finds the new addresses of plugs that get promoted into the generation older than the condemned ones.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct PlanOlderView
        {
            internal ThreadGapView FreeLists;

            // The size of the free items that aren't restored if this GC ends up sweeping.
            internal nuint* RemovedWithoutUndo;

            // The progress of the background sweep. The region is null if there is none.
            internal HeapSegment* CurrentSweepRegion;
            internal byte* CurrentSweepPosition;
            internal byte* BackgroundSavedLowestAddress;
            internal byte* BackgroundSavedHighestAddress;
            internal byte* SegmentMappingTable;
            internal nuint SegmentMappingEntrySize;
            internal nuint SweptRegionFlag;
            internal int SegmentShift;
            internal int IsBackgroundSweeping;
        }

        private const nuint PlanBackgroundMarkedBit = 2;
        private const nuint PlanFreeObjectInCompactBit = 4;

        // Returns null if the plug doesn't fit anywhere.
        private static unsafe byte* AllocateInOlderGeneration(
            PlanPlugsView* view, nuint size, int fromGeneration, byte* oldAddress)
        {
            PlanOlderView* older = view->Older;
            Debug.Assert(size >= view->AlignedMinObjectSize);
            Debug.Assert(fromGeneration >= 0 && fromGeneration < view->MaxGeneration);

            // Plugs in the ephemeral generations get padding, so that they can be moved separately later on.
            nuint paddingSize = view->AlignedMinObjectSize;
            bool padFront = fromGeneration + 1 != view->MaxGeneration;
            byte** pointer = &view->OlderGeneration->AllocationContext.Pointer;
            byte** limit = &view->OlderGeneration->AllocationContext.Limit;
            if (!PlugFits(view, size, *pointer, *limit, padFront, padTail: true) &&
                !UseOlderFreeItem(view, older, size, padFront) &&
                !UseEndOfOlderRegion(view, older, size, padFront))
            {
                return null;
            }

            byte* result = *pointer;
            byte** contextStart = &view->OlderGeneration->AllocationContextStartRegion;
            nint contextLength = (nint)(result - *contextStart);
            nuint padding = 0;
            if (padFront && (contextLength == 0 || contextLength >= DesiredPlugLength))
            {
                padding = paddingSize;
                *(nuint*)oldAddress |= PlanMarkedBit;
                *contextStart = result;
            }

            *pointer = result + (nint)(size + padding);
            Debug.Assert(*pointer <= *limit);
            view->OlderGeneration->FreeObjectSpace += padding;

            if (view->OlderGeneration->AllocateEndSegment != 0)
            {
                view->OlderGeneration->EndSegmentAllocated += size;
            }
            else
            {
                if (view->OlderGeneration->SetBackgroundMarkBit != 0)
                {
                    *(nuint*)oldAddress |= PlanBackgroundMarkedBit;
                }

                view->OlderGeneration->LastFreeListAllocated = oldAddress;
                view->OlderGeneration->FreeListAllocated += size;
            }

            view->OlderGeneration->AllocationSize += size;
            return result + (nint)padding;
        }

        // Finds a free item for the plug and makes it the allocation context.
        private static unsafe bool UseOlderFreeItem(PlanPlugsView* view, PlanOlderView* older, nuint size, bool padFront)
        {
            ThreadGapView* freeLists = &older->FreeLists;
            nuint sizeWithPadding = size + view->AlignedMinObjectSize * (padFront ? 2u : 1u);
            for (uint bucket = FirstSuitableBucket(freeLists, sizeWithPadding * 2); bucket < freeLists->BucketCount; bucket++)
            {
                // The items that were added in this GC or in a background GC are on their own list.
                if ((freeLists->LinkPrevious != 0 &&
                    UseOlderFreeItemInBucket(view, older, bucket, size, padFront, isAddedList: true)) ||
                    UseOlderFreeItemInBucket(view, older, bucket, size, padFront, isAddedList: false))
                {
                    return true;
                }
            }

            return false;
        }

        private static unsafe bool UseOlderFreeItemInBucket(
            PlanPlugsView* view, PlanOlderView* older, uint bucketIndex, nuint size, bool padFront, bool isAddedList)
        {
            ThreadGapView* freeLists = &older->FreeLists;
            AllocationList* bucket = FreeListBucketAddress(freeLists, bucketIndex);
            bool discardIfNoFit = view->OlderDiscardsIfNoFit != 0;

            // The first bucket is not guaranteed to have an item that fits, so items that don't fit are dropped from it.
            bool isFirstBucket = bucketIndex == 0;
            bool dropIfNoFit = isFirstBucket || (discardIfNoFit && !isAddedList);
            byte* item = isAddedList ? bucket->AddedHead : bucket->Head;
            byte* previous = null;
            for (; item is not null; item = ((byte**)item)[2])
            {
                Debug.Assert((*(nuint*)item & ~PlanSpecialHeaderBits) == freeLists->FreeObjectMethodTable);
                nuint itemSize = freeLists->FreeObjectSize + *(nuint*)(item + (nint)freeLists->NumComponentsOffset);
                bool fits = PlugFits(view, size, item, item + (nint)itemSize, padFront, padTail: true);
                if (!fits && !dropIfNoFit)
                {
                    previous = item;
                    continue;
                }

                if (isAddedList)
                {
                    UnlinkAddedFreeItem(older, bucket, item, previous);
                }
                else
                {
                    bool useUndo = fits && !discardIfNoFit && !isFirstBucket;
                    UnlinkFreeItem(older, bucket, item, previous, useUndo, repairLinks: !discardIfNoFit && !useUndo);
                    if (!discardIfNoFit && !useUndo)
                    {
                        *older->RemovedWithoutUndo += itemSize;
                    }
                }

                Debug.Assert(*freeLists->FreeListSpace >= itemSize);
                *freeLists->FreeListSpace -= itemSize;
                if (!fits)
                {
                    *freeLists->FreeObjectSpace += itemSize;
                    continue;
                }

                if (older->IsBackgroundSweeping != 0 && freeLists->LinkPrevious != 0)
                {
                    view->OlderGeneration->SetBackgroundMarkBit =
                        NeedsBackgroundMarkBit(older, item) ? 1 : 0;
                }

                AdjustOlderLimit(view, older, item, itemSize);
                view->OlderGeneration->AllocateEndSegment = 0;
                return true;
            }

            return false;
        }

        private static unsafe bool UseEndOfOlderRegion(PlanPlugsView* view, PlanOlderView* older, nuint size, bool padFront)
        {
            HeapSegment** allocationRegion =
                &view->OlderGeneration->AllocationSegment;
            while (true)
            {
                HeapSegment* region = *allocationRegion;
                byte** planAllocated = RegionPlanAllocated(view, region);
                if (PlugFits(view, size, *planAllocated, region->Committed, padFront, padTail: true) ||
                    (PlugFits(view, size, *planAllocated, region->Reserved, padFront, padTail: true) &&
                    InternalCalls.RhpGCHeapPlanGrowSegment(
                        view->Heap,
                        region,
                        *planAllocated + (nint)(size + (padFront ? view->AlignedMinObjectSize : 0))) != 0))
                {
                    AdjustOlderLimit(view, older, *planAllocated, (nuint)(region->Committed - *planAllocated));
                    view->OlderGeneration->AllocateEndSegment = 1;
                    *planAllocated = region->Committed;
                    return true;
                }

                // Leave the region.
                AdjustOlderLimit(view, older, null, 0);
                HeapSegment* nextRegion = HeapSegmentNextReadWrite(region);
                if (nextRegion is null)
                {
                    return false;
                }

                *allocationRegion = nextRegion;
                view->OlderGeneration->AllocationContext.Pointer = nextRegion->Mem;
                view->OlderGeneration->AllocationContext.Limit = nextRegion->Mem;
            }
        }

        // Moves the allocation context of the older generation, and gives back what wasn't used of the previous one.
        private static unsafe void AdjustOlderLimit(PlanPlugsView* view, PlanOlderView* older, byte* start, nuint limitSize)
        {
            byte** pointer = &view->OlderGeneration->AllocationContext.Pointer;
            byte** limit = &view->OlderGeneration->AllocationContext.Limit;
            HeapSegment* region = view->OlderGeneration->AllocationSegment;
            byte** planAllocated = RegionPlanAllocated(view, region);
            if (*limit != start || start != *planAllocated)
            {
                if (*limit == *planAllocated)
                {
                    Debug.Assert(*pointer >= region->Mem);
                    Debug.Assert(*pointer <= region->Committed);
                    *planAllocated = *pointer;
                }
                else if (*limit != *pointer)
                {
                    FreeRestOfOlderContext(view, older, *pointer, (nuint)(*limit - *pointer));
                }

                *pointer = start;
                view->OlderGeneration->AllocationContextStartRegion = start;
            }

            *limit = start + (nint)limitSize;
        }

        private static unsafe void FreeRestOfOlderContext(PlanPlugsView* view, PlanOlderView* older, byte* hole, nuint size)
        {
            ThreadGapView* freeLists = &older->FreeLists;
            byte* contextStart = view->OlderGeneration->AllocationContextStartRegion;
            nuint allocatedSize = (nuint)(hole - contextStart);
            nuint minObjectSize = view->AlignedMinObjectSize;

            // If this GC ends up sweeping, the free item that the context came from is needed again. That is the object
            // header, method table, length and two links, so nothing can be written behind a plug shorter than that.
            nuint minFreeItemWithoutPrevious = minObjectSize + (nuint)sizeof(nuint);
            bool isDoublyLinked = freeLists->LinkPrevious != 0;
            bool needsFiller = isDoublyLinked
                ? allocatedSize <= minFreeItemWithoutPrevious
                : size >= freeLists->MinFreeListSize && allocatedSize < minFreeItemWithoutPrevious;
            if (!needsFiller)
            {
                if (size >= freeLists->MinFreeListSize)
                {
                    ThreadOlderFreeItem(older, hole, size);
                }
                else
                {
                    MakeOlderFreeObject(older, hole, size);
                }

                return;
            }

            nuint fillerSize = size;
            if (size >= freeLists->MinFreeListSize + minObjectSize)
            {
                fillerSize = minObjectSize;
            }

            if (!isDoublyLinked)
            {
                MakeOlderFreeObject(older, hole, fillerSize);
                if (fillerSize != size)
                {
                    ThreadOlderFreeItem(older, hole + (nint)fillerSize, size - fillerSize);
                }

                return;
            }

            if (fillerSize != size)
            {
                ThreadOlderFreeItem(older, hole + (nint)fillerSize, size - fillerSize);
            }

            // Record the size of the filler. Compaction makes it a free object after it moved the plug.
            *freeLists->FreeObjectSpace += fillerSize;
            *(nuint*)(contextStart + (nint)minFreeItemWithoutPrevious) = fillerSize;
            MarkFreeObjectInCompact(view, view->OlderGeneration->LastFreeListAllocated);
        }

        private static unsafe void MarkFreeObjectInCompact(PlanPlugsView* view, byte* oldAddress)
        {
            // The header of the plug can be in the part that was saved for the pinned plug after it.
            byte* header = oldAddress;
            nuint pinIndex = *view->SavedPinnedPlugIndex;
            if (pinIndex != ~(nuint)0)
            {
                PinnedPlug* entry = PinnedPlugEntry(view, pinIndex);
                byte* savedPlugAndGap = entry->First - (nint)PlanPlugAndGapSize;
                nuint offset = unchecked((nuint)(oldAddress - savedPlugAndGap));
                if (offset < PlanGapRelocationPairSize)
                {
                    Debug.Assert(offset <= PlanPlugAndGapSize - view->AlignedMinObjectSize);
                    header = (byte*)&entry->SavedPrePlugRelocation + (nint)offset;
                }
            }

            *(nuint*)header |= PlanFreeObjectInCompactBit;
        }

        private static unsafe void MakeOlderFreeObject(PlanOlderView* older, byte* address, nuint size)
        {
            MakeUnusedArray(&older->FreeLists, address, size);
            *older->FreeLists.FreeObjectSpace += size;
        }

        // Puts the item at the front of its list.
        private static unsafe void ThreadOlderFreeItem(PlanOlderView* older, byte* item, nuint size)
        {
            ThreadGapView* freeLists = &older->FreeLists;
            MakeUnusedArray(freeLists, item, size);
            *freeLists->FreeListSpace += size;

            bool isDoublyLinked = freeLists->LinkPrevious != 0;
            AllocationList* bucket = FreeListBucketAddress(freeLists, FirstSuitableBucket(freeLists, size));
            byte** head = isDoublyLinked ? &bucket->AddedHead : &bucket->Head;
            byte** tail = isDoublyLinked ? &bucket->AddedTail : &bucket->Tail;
            byte** links = (byte**)item;
            links[2] = *head;
            links[-1] = (byte*)FreeListEmpty;
            if (isDoublyLinked)
            {
                links[3] = null;
                if (*head is not null)
                {
                    ((byte**)*head)[3] = item;
                }
            }

            *head = item;
            if (*tail is null)
            {
                *tail = item;
            }
        }

        // With undo, the previous item records what it was linked to. The list is repaired from that if this GC sweeps.
        private static unsafe void UnlinkFreeItem(
            PlanOlderView* older, AllocationList* bucket, byte* item, byte* previous, bool useUndo, bool repairLinks)
        {
            byte** head = &bucket->Head;
            byte** tail = &bucket->Tail;
            byte* next = ((byte**)item)[2];
            if (previous is not null)
            {
                byte** previousLinks = (byte**)previous;
                if (useUndo && previousLinks[-1] == (byte*)FreeListEmpty)
                {
                    Debug.Assert(previousLinks[2] == item);
                    previousLinks[-1] = item;
                    bucket->DamageCount++;
                }

                previousLinks[2] = next;
            }
            else
            {
                *head = next;
            }

            if (*tail == item)
            {
                *tail = previous;
            }

            if (repairLinks && older->FreeLists.DoublyLinkedFreeList != 0)
            {
                ((byte**)item)[3] = (byte*)FreeListEmpty;
            }

            Debug.Assert(*head is not null || *tail is null);
        }

        private static unsafe void UnlinkAddedFreeItem(PlanOlderView* older, AllocationList* bucket, byte* item, byte* previous)
        {
            byte** links = (byte**)item;
            byte** tail = &bucket->AddedTail;
            byte* next = links[2];
            Debug.Assert(links[3] == previous);
            if (previous is not null)
            {
                ((byte**)previous)[2] = next;
            }
            else
            {
                bucket->AddedHead = next;
            }

            if (next is not null)
            {
                ((byte**)next)[3] = previous;
            }

            if (*tail == item)
            {
                *tail = previous;
            }

            links[3] = (byte*)FreeListEmpty;
        }

        // The background sweep frees objects without a mark bit, so plugs that move to where it hasn't been need one.
        private static unsafe bool NeedsBackgroundMarkBit(PlanOlderView* older, byte* address)
        {
            HeapSegment* sweepRegion = older->CurrentSweepRegion;
            if (sweepRegion is null)
            {
                return false;
            }

            if (InRangeForSegment(address, sweepRegion))
            {
                // The region can have free space beyond its background allocated.
                return address >= older->CurrentSweepPosition &&
                    address < sweepRegion->BackgroundAllocated;
            }

            // The mark array isn't committed for the regions that were allocated during the background mark.
            if (address < older->BackgroundSavedLowestAddress || address >= older->BackgroundSavedHighestAddress)
            {
                return false;
            }

            // This is null for regions that were allocated during the background sweep.
            HeapSegment* region = GetRegionInfoForAddress(
                older->SegmentMappingTable, older->SegmentMappingEntrySize, older->SegmentShift, address);
            byte* backgroundAllocated = region->BackgroundAllocated;
            return backgroundAllocated is not null &&
                address < backgroundAllocated &&
                (region->Flags & older->SweptRegionFlag) == 0;
        }
    }
}
