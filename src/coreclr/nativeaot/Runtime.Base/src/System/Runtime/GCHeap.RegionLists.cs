// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // The lists of free regions, see region_free_list. The caller makes sure that nothing else changes the lists.
    internal static partial class RuntimeExports
    {
        private const int BasicFreeRegion = 0;
        private const int LargeFreeRegion = 1;
        private const int HugeFreeRegion = 2;
        private const int MaxAgeInFree = 99;

        // Has to match region_free_list.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct RegionFreeList
        {
            internal nuint Count;
            internal nuint Size;
            internal nuint Committed;
            internal nuint CountAdded;
            internal nuint CountRemoved;
            internal HeapSegmentPrefix* Head;
            internal HeapSegmentPrefix* Tail;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct RegionLayout
        {
            internal nuint OffsetAgeInFree;
            internal nuint OffsetPreviousFree;
            internal nuint OffsetContainingList;
            // The distance from the start of a region to its first object.
            internal nuint RegionHeaderSize;
            internal nuint BasicRegionSize;
            internal nuint LargeRegionSize;
            internal byte* SegmentMappingTable;
            internal nuint SegmentMappingEntrySize;
            internal int SegmentShift;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe ref int AgeInFree(RegionLayout* layout, HeapSegmentPrefix* region)
        {
            return ref *(int*)((byte*)region + layout->OffsetAgeInFree);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe HeapSegmentPrefix** PreviousFree(RegionLayout* layout, HeapSegmentPrefix* region)
        {
            return (HeapSegmentPrefix**)((byte*)region + layout->OffsetPreviousFree);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe RegionFreeList** ContainingList(RegionLayout* layout, HeapSegmentPrefix* region)
        {
            return (RegionFreeList**)((byte*)region + layout->OffsetContainingList);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint RegionSize(RegionLayout* layout, HeapSegmentPrefix* region)
        {
            return (nuint)(region->Reserved - (region->Mem - layout->RegionHeaderSize));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint RegionCommittedSize(RegionLayout* layout, HeapSegmentPrefix* region)
        {
            return (nuint)(region->Committed - (region->Mem - layout->RegionHeaderSize));
        }

        [RuntimeExport("RhpGCHeapRegionKind")]
        internal static unsafe int RhpGCHeapRegionKind(RegionLayout* layout, HeapSegmentPrefix* region)
        {
            nuint size = RegionSize(layout, region);
            if (size == layout->BasicRegionSize)
            {
                return BasicFreeRegion;
            }

            if (size == layout->LargeRegionSize)
            {
                return LargeFreeRegion;
            }

            Debug.Assert(size > layout->LargeRegionSize);
            return HugeFreeRegion;
        }

        private static unsafe void CountAddedRegion(RegionLayout* layout, RegionFreeList* list, HeapSegmentPrefix* region)
        {
            list->Count++;
            list->CountAdded++;
            list->Size += RegionSize(layout, region);
            list->Committed += RegionCommittedSize(layout, region);
        }

        [RuntimeExport("RhpGCHeapAddRegionFront")]
        internal static unsafe void RhpGCHeapAddRegionFront(RegionLayout* layout, RegionFreeList* list, HeapSegmentPrefix* region)
        {
            Debug.Assert(*ContainingList(layout, region) is null);
            *ContainingList(layout, region) = list;
            if (list->Head is not null)
            {
                *PreviousFree(layout, list->Head) = region;
                Debug.Assert(list->Tail is not null);
            }
            else
            {
                list->Tail = region;
            }

            region->Next = list->Head;
            list->Head = region;
            *PreviousFree(layout, region) = null;

            CountAddedRegion(layout, list, region);
        }

        // Inserts a fully committed region at the head. For others, goes backward in the list until it finds a region that
        // has at least as much committed, or reaches the head.
        [RuntimeExport("RhpGCHeapAddRegionDescending")]
        internal static unsafe void RhpGCHeapAddRegionDescending(
            RegionLayout* layout, RegionFreeList* list, HeapSegmentPrefix* regionToAdd)
        {
            Debug.Assert(*ContainingList(layout, regionToAdd) is null);
            *ContainingList(layout, regionToAdd) = list;
            AgeInFree(layout, regionToAdd) = 0;
            HeapSegmentPrefix* previous = null;
            HeapSegmentPrefix* region = null;

            if (regionToAdd->Committed == regionToAdd->Reserved)
            {
                region = list->Head;
            }
            else
            {
                // Most regions at the front are fully committed, so search from the back.
                nuint committed = RegionCommittedSize(layout, regionToAdd);
                for (previous = list->Tail; previous is not null; previous = *PreviousFree(layout, previous))
                {
                    if (RegionCommittedSize(layout, previous) >= committed)
                    {
                        break;
                    }

                    region = previous;
                }
            }

            if (previous is not null)
            {
                previous->Next = regionToAdd;
            }
            else
            {
                Debug.Assert(region == list->Head);
                list->Head = regionToAdd;
            }

            *PreviousFree(layout, regionToAdd) = previous;
            regionToAdd->Next = region;

            if (region is not null)
            {
                *PreviousFree(layout, region) = regionToAdd;
            }
            else
            {
                Debug.Assert(previous == list->Tail);
                list->Tail = regionToAdd;
            }

            CountAddedRegion(layout, list, regionToAdd);
        }

        // Removes a region from the list that it is on.
        [RuntimeExport("RhpGCHeapUnlinkFreeRegion")]
        internal static unsafe void RhpGCHeapUnlinkFreeRegion(RegionLayout* layout, HeapSegmentPrefix* region)
        {
            RegionFreeList* list = *ContainingList(layout, region);
            HeapSegmentPrefix* previous = *PreviousFree(layout, region);
            HeapSegmentPrefix* next = region->Next;

            if (previous is not null)
            {
                Debug.Assert(region != list->Head);
                Debug.Assert(previous->Next == region);
                previous->Next = next;
            }
            else
            {
                Debug.Assert(region == list->Head);
                list->Head = next;
            }

            if (next is not null)
            {
                Debug.Assert(region != list->Tail);
                Debug.Assert(*PreviousFree(layout, next) == region);
                *PreviousFree(layout, next) = previous;
            }
            else
            {
                Debug.Assert(region == list->Tail);
                list->Tail = previous;
            }

            *ContainingList(layout, region) = null;

            list->Count--;
            list->CountRemoved++;

            nuint size = RegionSize(layout, region);
            Debug.Assert(list->Size >= size);
            list->Size -= size;

            nuint committed = RegionCommittedSize(layout, region);
            Debug.Assert(list->Committed >= committed);
            list->Committed -= committed;
        }

        // Removes and returns the smallest region of a list of huge regions that has the minimum size. Returns null if there
        // is none.
        [RuntimeExport("RhpGCHeapUnlinkSmallestRegion")]
        internal static unsafe HeapSegmentPrefix* RhpGCHeapUnlinkSmallestRegion(
            RegionLayout* layout, RegionFreeList* list, nuint minimumSize)
        {
            HeapSegmentPrefix* smallest = null;
            nuint smallestSize = ~(nuint)0;
            for (HeapSegmentPrefix* region = list->Head; region is not null; region = region->Next)
            {
                nuint size = RegionSize(layout, region);
                Debug.Assert(size >= layout->LargeRegionSize * 2);
                if (size >= minimumSize)
                {
                    if (smallestSize > size)
                    {
                        smallestSize = size;
                        smallest = region;
                    }

                    if (size == layout->LargeRegionSize * 2)
                    {
                        // There is no smaller one on this list.
                        Debug.Assert(region == smallest);
                        break;
                    }
                }
            }

            if (smallest is not null)
            {
                RhpGCHeapUnlinkFreeRegion(layout, smallest);
            }

            return smallest;
        }

        // Moves all regions of a list to the end of another one.
        [RuntimeExport("RhpGCHeapTransferRegions")]
        internal static unsafe void RhpGCHeapTransferRegions(RegionLayout* layout, RegionFreeList* list, RegionFreeList* from)
        {
            if (from->Count == 0)
            {
                return;
            }

            if (list->Count == 0)
            {
                list->Head = from->Head;
                list->Tail = from->Tail;
            }
            else
            {
                list->Tail->Next = from->Head;
                *PreviousFree(layout, from->Head) = list->Tail;
                list->Tail = from->Tail;
            }

            for (HeapSegmentPrefix* region = from->Head; region is not null; region = region->Next)
            {
                *ContainingList(layout, region) = list;
            }

            list->Count += from->Count;
            list->CountAdded += from->Count;
            list->Size += from->Size;
            list->Committed += from->Committed;

            from->CountRemoved += from->Count;
            from->Count = 0;
            from->Size = 0;
            from->Committed = 0;
            from->Head = null;
            from->Tail = null;
        }

        [RuntimeExport("RhpGCHeapAgeFreeRegions")]
        internal static unsafe void RhpGCHeapAgeFreeRegions(RegionLayout* layout, RegionFreeList* list)
        {
            for (HeapSegmentPrefix* region = list->Head; region is not null; region = region->Next)
            {
                // The maximum is enough to decommit the region.
                if (AgeInFree(layout, region) < MaxAgeInFree)
                {
                    AgeInFree(layout, region)++;
                }
            }
        }

        // Orders regions by descending committed size, and then by ascending age.
        private static unsafe int CompareByCommittedAndAge(RegionLayout* layout, HeapSegmentPrefix* left, HeapSegmentPrefix* right)
        {
            nuint leftCommitted = RegionCommittedSize(layout, left);
            nuint rightCommitted = RegionCommittedSize(layout, right);
            if (leftCommitted > rightCommitted)
            {
                return -1;
            }

            if (leftCommitted < rightCommitted)
            {
                return 1;
            }

            return AgeInFree(layout, left) - AgeInFree(layout, right);
        }

        // Only sets the links to the next regions.
        private static unsafe HeapSegmentPrefix* MergeSortByCommittedAndAge(
            RegionLayout* layout, HeapSegmentPrefix* head, nuint count)
        {
            if (count <= 1)
            {
                return head;
            }

            nuint half = count / 2;
            HeapSegmentPrefix* middle = null;
            nuint i = 0;
            for (HeapSegmentPrefix* region = head; region is not null; region = region->Next)
            {
                i++;
                if (i == half)
                {
                    middle = region->Next;
                    region->Next = null;
                    break;
                }
            }

            head = MergeSortByCommittedAndAge(layout, head, half);
            middle = MergeSortByCommittedAndAge(layout, middle, count - half);

            HeapSegmentPrefix* newHead = null;
            HeapSegmentPrefix** link = &newHead;
            while (head is not null && middle is not null)
            {
                HeapSegmentPrefix* region;
                if (CompareByCommittedAndAge(layout, head, middle) <= 0)
                {
                    region = head;
                    head = head->Next;
                }
                else
                {
                    region = middle;
                    middle = middle->Next;
                }

                *link = region;
                link = &region->Next;
            }

            *link = head is not null ? head : middle;
            return newHead;
        }

        [RuntimeExport("RhpGCHeapSortFreeRegions")]
        internal static unsafe void RhpGCHeapSortFreeRegions(RegionLayout* layout, RegionFreeList* list)
        {
            if (list->Count <= 1)
            {
                return;
            }

            list->Head = MergeSortByCommittedAndAge(layout, list->Head, list->Count);

            HeapSegmentPrefix* previous = null;
            for (HeapSegmentPrefix* region = list->Head; region is not null; region = region->Next)
            {
                *PreviousFree(layout, region) = previous;
                Debug.Assert(previous is null || CompareByCommittedAndAge(layout, previous, region) <= 0);
                previous = region;
            }

            list->Tail = previous;
        }
    }
}
