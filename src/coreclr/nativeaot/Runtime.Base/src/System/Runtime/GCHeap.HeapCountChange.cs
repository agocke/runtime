// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Redistributes the regions, free list items and budgets when the number of heaps changes, see change_heap_count.
    internal static partial class RuntimeExports
    {
        // Corresponds to min_fl_list_info: the items of one bucket that have to move to one heap.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct FreeItemList
        {
            internal byte* Head;
            internal byte* Tail;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct MoveFreeItemsView
        {
            internal ThreadGapView FreeLists;
            internal byte** Heaps;
            internal byte* Heap;

            // Null if the free list space doesn't have to be covered by the fragmentation.
            internal nuint* Fragmentation;
            internal byte* SegmentMappingTable;
            internal nuint SegmentMappingEntrySize;
            internal nuint OffsetRegionHeap;
            internal nuint OffsetHeapNumber;

            // The offsets in a heap of the pointers to the items and to the sizes of the items it gives to other heaps.
            // There's an item list for each heap of the first bucket, then for each heap of the next bucket and so on.
            internal nuint OffsetItemsForHeaps;
            internal nuint OffsetSpaceForHeaps;
            internal int HeapNumber;
            internal int SegmentShift;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct HeapCountBudgetView
        {
            internal byte** Heaps;
            internal nuint OffsetDynamicData;
            internal nuint OffsetGenerations;
            internal nuint GenerationSize;
            internal nuint OffsetStartSegment;
            internal nuint OffsetFreeListSpace;
            internal nuint AlignmentConstant;
            internal nuint AlignmentConstantLarge;
            internal int OldHeapCount;
            internal int NewHeapCount;
            internal int MaxGeneration;
            internal int TotalGenerationCount;
        }

        // Prepares the regions of a generation for balancing by pretending that all their allocated space survives.
        [RuntimeExport("RhpGCHeapSetAllocatedAsSurvived")]
        internal static unsafe void RhpGCHeapSetAllocatedAsSurvived(EqualizeRegionsView* view)
        {
            for (int heap = 0; heap < view->HeapCount; heap++)
            {
                for (HeapSegmentPrefix* region = HeapSegmentReadWrite(*GenerationStartSegment(view, heap));
                     region is not null;
                     region = region->Next)
                {
                    *(nuint*)((byte*)region + (nint)view->OffsetSurvived) = (nuint)(region->Allocated - region->Mem);
                }
            }
        }

        // Moves all regions of a generation from the heaps that are about to be retired to the remaining ones.
        [RuntimeExport("RhpGCHeapMoveRegionsFromRetiredHeaps")]
        internal static unsafe void RhpGCHeapMoveRegionsFromRetiredHeaps(EqualizeRegionsView* view, int newHeapCount)
        {
            Debug.Assert(newHeapCount > 0);
            for (int heap = newHeapCount; heap < view->HeapCount; heap++)
            {
                int targetHeap = heap % newHeapCount;
                HeapSegmentPrefix* startRegion = *GenerationStartSegment(view, heap);
                HeapSegmentPrefix* tailReadOnlyRegion = *GenerationTailReadOnlyRegion(view, heap);
                HeapSegmentPrefix* tailRegion = *GenerationTailRegion(view, heap);
                for (HeapSegmentPrefix* region = startRegion; region is not null; region = region->Next)
                {
                    nuint committed = (nuint)(region->Committed - RegionStart(view, region));
                    if (view->CommittedByObjectHeap is not null && committed > 0)
                    {
                        int objectHeap = RegionObjectHeap(region);
                        Debug.Assert(view->CommittedByObjectHeap[heap][objectHeap] >= committed);
                        view->CommittedByObjectHeap[heap][objectHeap] -= committed;
                        view->CommittedByObjectHeap[targetHeap][objectHeap] += committed;
                    }

                    SetHeapForContainedBasicRegions(view, region, view->Heaps[targetHeap]);
                }

                if (tailReadOnlyRegion is not null)
                {
                    // The read-only regions go between the read-only and the other regions that are already there.
                    HeapSegmentPrefix* startReadWriteRegion = tailReadOnlyRegion->Next;
                    HeapSegmentPrefix* targetTailReadOnlyRegion = *GenerationTailReadOnlyRegion(view, targetHeap);
                    HeapSegmentPrefix** link = targetTailReadOnlyRegion is not null
                        ? &targetTailReadOnlyRegion->Next
                        : GenerationStartSegment(view, targetHeap);
                    tailReadOnlyRegion->Next = *link;
                    *link = startRegion;
                    *GenerationTailReadOnlyRegion(view, targetHeap) = tailReadOnlyRegion;
                    startRegion = startReadWriteRegion;
                }

                // The other regions go to the end.
                HeapSegmentPrefix** targetTailRegion = GenerationTailRegion(view, targetHeap);
                (*targetTailRegion)->Next = startRegion;
                *targetTailRegion = tailRegion;

                *GenerationStartSegment(view, heap) = null;
                *GenerationTailReadOnlyRegion(view, heap) = null;
                *GenerationTailRegion(view, heap) = null;
            }
        }

        // allocator::rethread_items: takes the items that are in the regions of other heaps off the free lists of a heap.
        [RuntimeExport("RhpGCHeapCollectFreeItemsForHeaps")]
        internal static unsafe nuint RhpGCHeapCollectFreeItemsForHeaps(MoveFreeItemsView* view, int heapCount)
        {
            ThreadGapView* freeLists = &view->FreeLists;
            FreeItemList* itemsForHeaps = ItemsForHeaps(view, view->Heap);
            nuint* spaceForHeaps = SpaceForHeaps(view, view->Heap);
            nuint movedCount = 0;
            for (uint i = 0; i < freeLists->BucketCount; i++)
            {
                byte* bucket = FreeListBucketAddress(freeLists, i);
                byte* previous = null;
                byte* item = *(byte**)(bucket + (nint)freeLists->OffsetBucketHead);
                while (item is not null)
                {
                    Debug.Assert((nuint)GetMethodTable(item) == freeLists->FreeObjectMethodTable);
                    byte* next = ((byte**)item)[2];

                    // An item can be in any basic region of a large region, and all of those have the heap.
                    byte* region = view->SegmentMappingTable +
                        (nint)(((nuint)item >> view->SegmentShift) * view->SegmentMappingEntrySize);
                    byte* heap = *(byte**)(region + (nint)view->OffsetRegionHeap);
                    if (heap == view->Heap)
                    {
                        previous = item;
                        item = next;
                        continue;
                    }

                    movedCount++;
                    nuint size = AlignObjectSize(GetObjectSize(item), freeLists->AlignmentConstant);
                    Debug.Assert(freeLists->LinkPrevious == 0 || FirstSuitableBucket(freeLists, size) == i);
                    Debug.Assert(freeLists->LinkPrevious == 0 || ((byte**)item)[3] == previous);
                    UnlinkMovedItem(freeLists, bucket, item, previous);

                    int heapNumber = *(int*)(heap + (nint)view->OffsetHeapNumber);
                    Debug.Assert((uint)heapNumber < (uint)heapCount);
                    AppendFreeItem(&itemsForHeaps[i * (nuint)heapCount + (nuint)heapNumber], item, freeLists->LinkPrevious != 0);
                    spaceForHeaps[heapNumber] += size;
                    item = next;
                }
            }

            return movedCount;
        }

        // merge_fl_from_other_heaps: adds the items that the old heaps have for a heap to its free lists.
        [RuntimeExport("RhpGCHeapMergeFreeItemsFromHeaps")]
        internal static unsafe void RhpGCHeapMergeFreeItemsFromHeaps(MoveFreeItemsView* view, int newHeapCount, int oldHeapCount)
        {
            ThreadGapView* freeLists = &view->FreeLists;
            int heapNumber = view->HeapNumber;
            for (uint i = 0; i < freeLists->BucketCount; i++)
            {
                byte* bucket = FreeListBucketAddress(freeLists, i);
                byte** head = (byte**)(bucket + (nint)freeLists->OffsetBucketHead);
                byte** tail = (byte**)(bucket + (nint)freeLists->OffsetBucketTail);
                for (int oldHeap = 0; oldHeap < oldHeapCount; oldHeap++)
                {
                    FreeItemList* items = ItemsForHeaps(view, view->Heaps[oldHeap]) +
                        (nint)(i * (nuint)newHeapCount + (nuint)heapNumber);
                    if (items->Head is null)
                    {
                        continue;
                    }

                    if (freeLists->LinkPrevious != 0)
                    {
                        ((byte**)items->Head)[3] = *tail;
                    }

                    if (*head is not null)
                    {
                        ((byte**)*tail)[2] = items->Head;
                    }
                    else
                    {
                        *head = items->Head;
                    }

                    *tail = items->Tail;
                }
            }

            nuint givenSpace = 0;
            if (heapNumber < oldHeapCount)
            {
                // The items that stay on the same heap aren't tracked.
                nuint* spaceForHeaps = SpaceForHeaps(view, view->Heap);
                Debug.Assert(spaceForHeaps[heapNumber] == 0);
                for (int newHeap = 0; newHeap < newHeapCount; newHeap++)
                {
                    givenSpace += spaceForHeaps[newHeap];
                }
            }

            Debug.Assert(givenSpace <= *freeLists->FreeListSpace);
            Debug.Assert(view->Fragmentation is null || givenSpace <= *view->Fragmentation);

            nuint receivedSpace = 0;
            for (int oldHeap = 0; oldHeap < oldHeapCount; oldHeap++)
            {
                receivedSpace += SpaceForHeaps(view, view->Heaps[oldHeap])[heapNumber];
            }

            *freeLists->FreeListSpace = *freeLists->FreeListSpace - givenSpace + receivedSpace;
        }

        // Computes the budgets of the new heaps from the budgets of the old ones, and the sizes of their generations.
        [RuntimeExport("RhpGCHeapRedistributeBudgets")]
        internal static unsafe void RhpGCHeapRedistributeBudgets(HeapCountBudgetView* view)
        {
            for (int generation = 0; generation < view->TotalGenerationCount; generation++)
            {
                nint totalNewAllocation = 0;
                nuint totalDesiredAllocation = 0;
                for (int heap = 0; heap < view->OldHeapCount; heap++)
                {
                    DynamicData* dynamicData = HeapDynamicData(view, heap, generation);
                    totalNewAllocation += dynamicData->NewAllocation;
                    totalDesiredAllocation += dynamicData->DesiredAllocation;
                }

                // Distribute the total budget over all new heaps if there are more of them, but keep the budget per heap
                // if there are fewer.
                int heapCount = view->OldHeapCount > view->NewHeapCount ? view->OldHeapCount : view->NewHeapCount;
                nuint alignment = generation <= view->MaxGeneration ? view->AlignmentConstant : view->AlignmentConstantLarge;
                nint newAllocation = (nint)Align((nuint)(totalNewAllocation / heapCount), alignment);
                nuint desiredAllocation = Align(totalDesiredAllocation / (nuint)heapCount, alignment);
                for (int heap = 0; heap < view->NewHeapCount; heap++)
                {
                    DynamicData* dynamicData = HeapDynamicData(view, heap, generation);
                    dynamicData->NewAllocation = newAllocation;
                    dynamicData->DesiredAllocation = Max(desiredAllocation, dynamicData->MinSize);

                    byte* generationAddress = view->Heaps[heap] +
                        (nint)(view->OffsetGenerations + (nuint)generation * view->GenerationSize);
                    nuint freeListSpace = *(nuint*)(generationAddress + (nint)view->OffsetFreeListSpace);
                    dynamicData->Fragmentation = freeListSpace;
                    if (generation == view->MaxGeneration)
                    {
                        // The free list items of gen2 aren't moved, so this isn't known. The next GC is a gen2 GC, which
                        // sets it.
                        dynamicData->CurrentSize = 0;
                        continue;
                    }

                    nuint generationSize = 0;
                    for (HeapSegmentPrefix* region = HeapSegmentReadWrite(
                             *(HeapSegmentPrefix**)(generationAddress + (nint)view->OffsetStartSegment));
                         region is not null;
                         region = region->Next)
                    {
                        generationSize += (nuint)(region->Allocated - region->Mem);
                    }

                    Debug.Assert(generationSize >= freeListSpace);
                    dynamicData->CurrentSize = generationSize - freeListSpace;
                }
            }
        }

        private static unsafe void UnlinkMovedItem(ThreadGapView* freeLists, byte* bucket, byte* item, byte* previous)
        {
            byte** head = (byte**)(bucket + (nint)freeLists->OffsetBucketHead);
            byte** tail = (byte**)(bucket + (nint)freeLists->OffsetBucketTail);
            byte* next = ((byte**)item)[2];
            if (previous is not null)
            {
                ((byte**)previous)[2] = next;
            }
            else
            {
                *head = next;
            }

            if (freeLists->LinkPrevious != 0 && next is not null)
            {
                ((byte**)next)[3] = previous;
            }

            if (*tail == item)
            {
                *tail = previous;
            }

            // The item must not look like it's still on a free list. With one bucket nothing checks that, and the item
            // may be too small to have the slot.
            if (freeLists->DoublyLinkedFreeList != 0 && freeLists->BucketCount != 1)
            {
                ((byte**)item)[3] = (byte*)FreeListEmpty;
            }

            Debug.Assert(*head is not null || *tail is null);
        }

        // min_fl_list_info::thread_item and thread_item_no_prev
        private static unsafe void AppendFreeItem(FreeItemList* list, byte* item, bool linkPrevious)
        {
            byte** links = (byte**)item;
            links[2] = null;
            links[-1] = (byte*)FreeListEmpty;
            Debug.Assert(item != list->Head);
            if (linkPrevious)
            {
                links[3] = list->Tail;
            }

            if (list->Head is null)
            {
                list->Head = item;
            }
            else
            {
                Debug.Assert(item != list->Tail);
                Debug.Assert(((byte**)list->Tail)[2] is null);
                ((byte**)list->Tail)[2] = item;
            }

            list->Tail = item;
        }

        private static unsafe FreeItemList* ItemsForHeaps(MoveFreeItemsView* view, byte* heap) =>
            *(FreeItemList**)(heap + (nint)view->OffsetItemsForHeaps);

        private static unsafe nuint* SpaceForHeaps(MoveFreeItemsView* view, byte* heap) =>
            *(nuint**)(heap + (nint)view->OffsetSpaceForHeaps);

        private static unsafe DynamicData* HeapDynamicData(HeapCountBudgetView* view, int heap, int generation) =>
            (DynamicData*)(view->Heaps[heap] + (nint)view->OffsetDynamicData) + generation;
    }
}
