// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Internal.Runtime;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // The sweep of the background GC, corresponding to background_ephemeral_sweep and background_sweep in
    // background.cpp. See GCHeap.BackgroundMark.cs for what has to be observed because of foreground GCs. The
    // ephemeral generations are swept while no foreground GC can happen. While sweeping the others foreground GCs
    // use the free lists and look at the mark bits, and they use the current position to tell what has been swept.
    internal static partial class RuntimeExports
    {
        private const int BackgroundRegionUnchanged = 0;
        private const int BackgroundRegionTrimmed = 1;
        private const int BackgroundRegionEmpty = 2;

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct BackgroundSweepView
        {
            internal BackgroundMarkView* Mark;
            internal ThreadGapView* FreeLists;
            // Growing the card table replaces the brick table, which can happen during a foreground GC.
            internal short** BrickTable;
            internal byte** LowestAddress;
            internal HeapSegmentPrefix** CurrentSweepRegion;
            internal byte** CurrentSweepPosition;
            internal byte** NextSweepObject;
            internal nuint* SurvivedSize;
            internal nuint OffsetRegionBackgroundAllocated;
            internal int Generation;
            internal int MaxGeneration;
            internal int LargeObjectGeneration;
            internal int AlignmentConstant;
            internal int RebuildFreeList;
            // How many objects to go through before a foreground GC gets the chance to run, and how many it were
            // since the last time.
            internal int MaxObjectCount;
            internal int ObjectCount;
        }

        // The part of background_ephemeral_sweep that handles one generation. The free list of gen0 is not the one of
        // the generation, because the mutators are allocating from that.
        [RuntimeExport("RhpGCHeapBackgroundSweepEphemeral")]
        internal static unsafe void RhpGCHeapBackgroundSweepEphemeral(
            BackgroundSweepView* view,
            HeapSegmentPrefix* firstRegion)
        {
            for (HeapSegmentPrefix* region = HeapSegmentReadWrite(firstRegion); region is not null; region = region->Next)
            {
                // There is nothing to sweep if the allocator got the region after marking.
                byte** backgroundAllocated = RegionBackgroundAllocated(view, region);
                byte* end = *backgroundAllocated;
                if (end is not null)
                {
                    SweepEphemeralRegion(view, region->Mem, end);

                    // So that sweeping the older generation can stop at regions that were added after marking.
                    *backgroundAllocated = null;
                }

                region->Flags |= HeapSegmentFlagsSwept;
            }
        }

        private static unsafe void SweepEphemeralRegion(BackgroundSweepView* view, byte* objectAddress, byte* end)
        {
            BackgroundMarkView* mark = view->Mark;
            byte* plugEnd = objectAddress;
            while (objectAddress < end)
            {
                if (!BackgroundObjectMarkedClear(mark, objectAddress))
                {
                    objectAddress = NextSweptObject(view, objectAddress);
                    continue;
                }

                byte* plugStart = objectAddress;
                ThreadGap(view->FreeLists, plugEnd, (nuint)(plugStart - plugEnd));
                FixBricksToHighest(view, plugEnd, plugStart);
                FixBricksToHighest(view, plugStart, plugStart);
                do
                {
                    objectAddress = NextSweptObject(view, objectAddress);
                }
                while (objectAddress < end && BackgroundObjectMarkedClear(mark, objectAddress));

                plugEnd = objectAddress;
            }

            if (plugEnd != end)
            {
                nuint size = (nuint)(end - plugEnd);
                if (view->Generation >= 1)
                {
                    ThreadGap(view->FreeLists, plugEnd, size);
                }
                else
                {
                    MakeUnusedArray(view->FreeLists, plugEnd, size);
                }

                FixBricksToHighest(view, plugEnd, end);
            }
        }

        // The part of background_sweep that handles gen2 or a UOH generation.
        [RuntimeExport("RhpGCHeapBackgroundSweepGeneration")]
        internal static unsafe void RhpGCHeapBackgroundSweepGeneration(
            BackgroundSweepView* view,
            HeapSegmentPrefix* startRegion)
        {
            BackgroundMarkView* mark = view->Mark;
            bool isUoh = view->Generation > view->MaxGeneration;
            HeapSegmentPrefix* previousRegion = null;
            HeapSegmentPrefix* region = startRegion;
            Debug.Assert(region is not null);

            // Regions without a limit for the background GC were added after marking.
            while (region is not null &&
                (*RegionBackgroundAllocated(view, region) is not null || view->Generation == view->LargeObjectGeneration))
            {
                *view->CurrentSweepPosition = region->Mem;
                *view->NextSweepObject = region->Mem;
                *view->CurrentSweepRegion = region;

                AllowForegroundGC(mark);
                byte* end = isUoh ? region->Allocated : *RegionBackgroundAllocated(view, region);

                nuint lastGapFreeSize = 0;
                byte* plugEnd = SweepRegion(view, region->Mem, end, &lastGapFreeSize);

                HeapSegmentPrefix* nextRegion = region->Next;
                int action = (region->Flags & HeapSegmentFlagsReadOnly) != 0
                    ? -1
                    : FinishSweptRegion(view, region, plugEnd, isStartRegion: region == startRegion, lastGapFreeSize);
                if (action >= 0)
                {
                    InternalCalls.RhpGCHeapBackgroundEndRegion(
                        mark->Heap, view->Generation, region, previousRegion, nextRegion, action);
                }

                if (action != BackgroundRegionEmpty)
                {
                    previousRegion = region;
                    region->Flags |= HeapSegmentFlagsSwept;
                    *view->CurrentSweepPosition = end;
                }

                while (nextRegion is not null && *RegionBackgroundAllocated(view, nextRegion) is null)
                {
                    nextRegion = nextRegion->Next;
                }

                region = nextRegion;
            }
        }

        // Returns the end of the last plug.
        private static unsafe byte* SweepRegion(
            BackgroundSweepView* view, byte* objectAddress, byte* end, nuint* lastGapFreeSize)
        {
            BackgroundMarkView* mark = view->Mark;
            bool isMaxGeneration = view->Generation == view->MaxGeneration;
            byte* plugEnd = objectAddress;

            // The total size of the free objects in the current gap, on the free list or not. They are part of the
            // free object space, until it is known what the gap becomes.
            nuint gapFreeSize = 0;
            while (objectAddress < end)
            {
                if (BackgroundObjectMarkedClear(mark, objectAddress))
                {
                    byte* plugStart = objectAddress;
                    ThreadBackgroundGap(view, plugEnd, (nuint)(plugStart - plugEnd));
                    if (isMaxGeneration)
                    {
                        *view->FreeLists->FreeObjectSpace -= gapFreeSize;
                        gapFreeSize = 0;

                        // A foreground GC can happen before the next plug is found, and it must not see stale bricks.
                        FixBricksToHighest(view, plugEnd, plugStart);
                        FixBricksToHighest(view, plugStart, plugStart);
                    }

                    do
                    {
                        byte* nextObject = NextSweptObject(view, objectAddress);
                        *view->NextSweepObject = nextObject;
                        if (++view->ObjectCount >= view->MaxObjectCount)
                        {
                            *view->CurrentSweepPosition = nextObject;
                            AllowForegroundGC(mark);
                            view->ObjectCount = 0;
                        }

                        objectAddress = nextObject;
                    }
                    while (objectAddress < end && BackgroundObjectMarkedClear(mark, objectAddress));

                    plugEnd = objectAddress;
                    if (isMaxGeneration)
                    {
                        *view->SurvivedSize += (nuint)(plugEnd - plugStart);
                    }
                }

                while (objectAddress < end && !BackgroundObjectMarked(mark, objectAddress))
                {
                    byte* nextObject = NextSweptObject(view, objectAddress);
                    *view->NextSweepObject = nextObject;
                    if (isMaxGeneration && view->RebuildFreeList == 0 && IsFreeObject(mark, objectAddress))
                    {
                        nuint size = (nuint)(nextObject - objectAddress);
                        gapFreeSize += size;
                        if (size >= view->FreeLists->MinFreeListSize &&
                            (nuint)((byte**)objectAddress)[3] != view->FreeLists->FreeListPrevEmpty)
                        {
                            UnlinkSweptFreeItem(view->FreeLists, objectAddress, size);
                        }
                    }

                    if (++view->ObjectCount >= view->MaxObjectCount)
                    {
                        *view->CurrentSweepPosition = plugEnd;
                        AllowForegroundGC(mark);
                        view->ObjectCount = 0;
                    }

                    objectAddress = nextObject;
                }
            }

            *lastGapFreeSize = gapFreeSize;
            return plugEnd;
        }

        // process_background_segment_end. Returns what became of the region.
        private static unsafe int FinishSweptRegion(
            BackgroundSweepView* view,
            HeapSegmentPrefix* region,
            byte* lastPlugEnd,
            bool isStartRegion,
            nuint lastGapFreeSize)
        {
            int action = BackgroundRegionUnchanged;
            byte* backgroundAllocated = *RegionBackgroundAllocated(view, region);
            if (view->Generation == view->MaxGeneration && region->Allocated != backgroundAllocated)
            {
                // A foreground GC promoted objects into the end of the region.
                if (backgroundAllocated != lastPlugEnd)
                {
                    ThreadBackgroundGap(view, lastPlugEnd, (nuint)(backgroundAllocated - lastPlugEnd));
                    FixBricksToHighest(view, lastPlugEnd, backgroundAllocated);

                    // That can have overwritten the brick with the first of the promoted objects.
                    FixBricksToHighest(view, backgroundAllocated, backgroundAllocated);
                }
            }
            else if (lastPlugEnd == region->Mem && !isStartRegion)
            {
                action = BackgroundRegionEmpty;
            }
            else
            {
                region->Allocated = lastPlugEnd;
                action = BackgroundRegionTrimmed;
            }

            *view->FreeLists->FreeObjectSpace -= lastGapFreeSize;
            return action;
        }

        private static unsafe void ThreadBackgroundGap(BackgroundSweepView* view, byte* gap, nuint size)
        {
            if (size > ResetMemoryThreshold && view->Generation == view->MaxGeneration)
            {
                InternalCalls.RhpGCHeapPlanResetMemory(view->Mark->Heap, gap, size);
            }

            ThreadGap(view->FreeLists, gap, size);
        }

        // allocator::unlink_item_no_undo. The item stays part of the free object space until the gap is threaded.
        private static unsafe void UnlinkSweptFreeItem(ThreadGapView* freeLists, byte* item, nuint size)
        {
            byte* bucket = FreeListBucketAddress(freeLists, FirstSuitableBucket(freeLists, size));
            byte** links = (byte**)item;
            byte* next = links[2];
            byte* previous = links[3];
            if (previous is not null)
            {
                ((byte**)previous)[2] = next;
            }
            else
            {
                Debug.Assert(*(byte**)(bucket + (nint)freeLists->OffsetBucketHead) == item);
                *(byte**)(bucket + (nint)freeLists->OffsetBucketHead) = next;
            }

            if (next is not null)
            {
                ((byte**)next)[3] = previous;
            }

            byte** tail = (byte**)(bucket + (nint)freeLists->OffsetBucketTail);
            if (*tail == item)
            {
                *tail = previous;
            }

            links[3] = (byte*)freeLists->FreeListPrevEmpty;

            Debug.Assert(*freeLists->FreeListSpace >= size);
            *freeLists->FreeListSpace -= size;
            *freeLists->FreeObjectSpace += size;
        }

        // background_object_marked, clearing the mark.
        private static unsafe bool BackgroundObjectMarkedClear(BackgroundMarkView* view, byte* objectAddress)
        {
            if (!BackgroundObjectMarked(view, objectAddress))
            {
                return false;
            }

            if (objectAddress >= view->SavedLowestAddress && objectAddress < view->SavedHighestAddress)
            {
                nuint bit = PlanMarkBitOf(objectAddress);
                (*view->MarkArray)[bit / 32] &= ~(1u << (int)(bit % 32));
            }

            return true;
        }

        private static unsafe byte* NextSweptObject(BackgroundSweepView* view, byte* objectAddress) =>
            objectAddress + (nint)AlignObjectSize(GetObjectSize(objectAddress), (nuint)view->AlignmentConstant);

        private static unsafe byte** RegionBackgroundAllocated(BackgroundSweepView* view, HeapSegmentPrefix* region) =>
            (byte**)((byte*)region + (nint)view->OffsetRegionBackgroundAllocated);

        // fix_brick_to_highest. Points the brick of the object at it, and the ones up to the next object back at that.
        private static unsafe void FixBricksToHighest(BackgroundSweepView* view, byte* objectAddress, byte* nextObject)
        {
            short* brickTable = *view->BrickTable;
            byte* lowestAddress = *view->LowestAddress;
            nuint objectBrick = WalkBrickOf(lowestAddress, objectAddress);
            SetBrick(brickTable, objectBrick, (nint)(objectAddress - (lowestAddress + (nint)(objectBrick * WalkBrickSize))));
            nuint endBrick = WalkBrickOf(lowestAddress, nextObject);
            for (nuint brick = objectBrick + 1; brick < endBrick; brick++)
            {
                SetBrick(brickTable, brick, (nint)objectBrick - (nint)brick);
            }
        }
    }
}
