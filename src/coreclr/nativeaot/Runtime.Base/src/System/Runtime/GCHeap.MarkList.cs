// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Work done on the results of marking before the plan phase: balancing and splitting the mark lists of
    // the Server GC heaps, and recording how much survived in each region.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct MarkListPiecesView
        {
            // The sorted mark list of this heap.
            internal byte** MarkList;
            internal byte** MarkListEnd;

            // Per region, the part of the mark list that belongs to it.
            internal byte*** PieceStart;
            internal byte*** PieceEnd;
            internal nuint RegionCount;
            internal byte* LowestAddress;
            internal byte* SegmentMappingTable;
            internal nuint SegmentMappingEntrySize;
            internal int SegmentShift;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct SurvivedBytesView
        {
            // Per heap, the bytes its GC thread promoted in each region.
            internal nuint** SurvivedPerRegion;
            internal nuint** OldCardSurvivedPerRegion;
            internal byte* LowestAddress;
            internal nuint OffsetSurvived;
            internal nuint OffsetOldCardSurvived;
            internal int HeapCount;
            internal int SegmentShift;
        }

        // Every heap gets the average, and the last one also gets the remainder.
        private static nuint TargetMarkCountForHeap(nuint totalMarkCount, int heapCount, int heapNumber)
        {
            nuint averageMarkCount = totalMarkCount / (nuint)heapCount;
            nuint remainingMarkCount = totalMarkCount - averageMarkCount * (nuint)heapCount;
            return heapNumber == heapCount - 1 ? averageMarkCount + remainingMarkCount : averageMarkCount;
        }

        // Fills up the mark list of this heap from heaps that have more entries than their target. All heaps
        // run this at the same time and simulate the same transfers, so they agree on who takes which entries.
        // Returns the end of the mark list of this heap; markCounts is modified.
        [RuntimeExport("RhpGCHeapEqualizeMarkLists")]
        internal static unsafe byte** RhpGCHeapEqualizeMarkLists(
            byte** firstMarkList,
            nuint markListSize,
            nuint* markCounts,
            nuint totalMarkCount,
            int heapCount,
            int heapNumber)
        {
            byte** markList = firstMarkList + (nint)((nuint)heapNumber * markListSize);
            nuint thisTargetMarkCount = TargetMarkCountForHeap(totalMarkCount, heapCount, heapNumber);
            if (markCounts[heapNumber] >= thisTargetMarkCount)
            {
                return markList + (nint)thisTargetMarkCount;
            }

            // Fill the deficit of one heap with the surplus of another, and move on to the next heap once
            // there is no deficit or surplus anymore.
            int surplusHeap = 0;
            for (int deficitHeap = 0; deficitHeap <= heapNumber; deficitHeap++)
            {
                nuint deficitTarget = TargetMarkCountForHeap(totalMarkCount, heapCount, deficitHeap);
                while (surplusHeap < heapCount && markCounts[deficitHeap] < deficitTarget)
                {
                    nuint surplusTarget = TargetMarkCountForHeap(totalMarkCount, heapCount, surplusHeap);
                    if (markCounts[surplusHeap] <= surplusTarget)
                    {
                        surplusHeap++;
                        continue;
                    }

                    nuint deficit = deficitTarget - markCounts[deficitHeap];
                    nuint surplus = markCounts[surplusHeap] - surplusTarget;
                    nuint transferCount = deficit < surplus ? deficit : surplus;
                    markCounts[surplusHeap] -= transferCount;
                    if (deficitHeap == heapNumber)
                    {
                        byte** source = firstMarkList + (nint)((nuint)surplusHeap * markListSize + markCounts[surplusHeap]);
                        byte** destination = markList + (nint)markCounts[deficitHeap];
                        for (nuint i = 0; i < transferCount; i++)
                        {
                            destination[i] = source[i];
                        }
                    }

                    markCounts[deficitHeap] += transferCount;
                }
            }

            return markList + (nint)markCounts[heapNumber];
        }

        // Finds the part of the sorted mark list that belongs to each region. Returns 0 when an entry points
        // into a region that has been freed, which means that the heap is corrupted.
        [RuntimeExport("RhpGCHeapSplitMarkList")]
        internal static unsafe uint RhpGCHeapSplitMarkList(MarkListPiecesView* view)
        {
            for (nuint region = 0; region < view->RegionCount; region++)
            {
                view->PieceStart[region] = null;
                view->PieceEnd[region] = null;
            }

            nuint lowestRegion = (nuint)view->LowestAddress >> view->SegmentShift;
            byte** current = view->MarkList;
            byte** end = view->MarkListEnd;
            while (current < end)
            {
                HeapSegmentPrefix* region = GetRegionInfoForAddress(
                    view->SegmentMappingTable, view->SegmentMappingEntrySize, view->SegmentShift, *current);
                byte* regionLimit = region->Allocated;
                if (regionLimit is null)
                {
                    return 0;
                }

                Debug.Assert(region->Mem <= *current && *current < regionLimit);
                nuint regionIndex = ((nuint)region->Mem >> view->SegmentShift) - lowestRegion;
                Debug.Assert(regionIndex < view->RegionCount);
                view->PieceStart[regionIndex] = current;
                current = FindMarkListPieceEnd(current, end, regionLimit);
                Debug.Assert(current[-1] < regionLimit && (current == end || *current >= regionLimit));
                view->PieceEnd[regionIndex] = current;
            }

            return 1;
        }

        // Finds the first entry of a sorted mark list that is not below limit. The first entry is known to be.
        private static unsafe byte** FindMarkListPieceEnd(byte** first, byte** end, byte* limit)
        {
            // The whole rest often belongs to the same region.
            if (end[-1] < limit)
            {
                return end;
            }

            // Advance by increasing steps until an entry is at or above the limit, then go back to the last
            // one below it and search the remaining entries by decreasing steps.
            nuint remaining = (nuint)(end - first);
            nuint low = 0;
            nuint increment = 1;
            while (increment < remaining - low && first[low + increment] < limit)
            {
                low += increment;
                increment *= 2;
            }

            while (increment > 0)
            {
                if (increment < remaining - low && first[low + increment] < limit)
                {
                    low += increment;
                }

                increment /= 2;
            }

            return first + (nint)low + 1;
        }

        // Large regions span several basic regions. The entries of all but the first one hold the negative
        // distance to it.
        private static unsafe HeapSegmentPrefix* GetRegionInfoForAddress(
            byte* segmentMappingTable,
            nuint entrySize,
            int segmentShift,
            byte* address)
        {
            nint regionIndex = (nint)((nuint)address >> segmentShift);
            HeapSegmentPrefix* entry = (HeapSegmentPrefix*)(segmentMappingTable + regionIndex * (nint)entrySize);
            nint firstField = (nint)entry->Allocated;
            return firstField >= 0
                ? entry
                : (HeapSegmentPrefix*)(segmentMappingTable + (regionIndex + firstField) * (nint)entrySize);
        }

        // Adds up what all the GC threads promoted in each region of the list.
        [RuntimeExport("RhpGCHeapSyncPromotedBytes")]
        internal static unsafe void RhpGCHeapSyncPromotedBytes(SurvivedBytesView* view, HeapSegmentPrefix* firstRegion)
        {
            nuint lowestRegion = (nuint)view->LowestAddress >> view->SegmentShift;
            for (HeapSegmentPrefix* region = firstRegion; region is not null; region = region->Next)
            {
                nuint regionIndex = ((nuint)region->Mem >> view->SegmentShift) - lowestRegion;
                nuint survived = 0;
                nuint oldCardSurvived = 0;
                for (int heap = 0; heap < view->HeapCount; heap++)
                {
                    survived += view->SurvivedPerRegion[heap][regionIndex];
                    oldCardSurvived += view->OldCardSurvivedPerRegion[heap][regionIndex];
                }

                *(nuint*)((byte*)region + (nint)view->OffsetSurvived) = survived;
                *(int*)((byte*)region + (nint)view->OffsetOldCardSurvived) = unchecked((int)oldCardSurvived);
            }
        }

        // Turns the bytes that had survived before the cards were marked through into those marking through
        // the cards promoted.
        [RuntimeExport("RhpGCHeapUpdateOldCardSurvived")]
        internal static unsafe void RhpGCHeapUpdateOldCardSurvived(
            nuint* survivedPerRegion,
            nuint* oldCardSurvivedPerRegion,
            nuint regionCount)
        {
            for (nuint region = 0; region < regionCount; region++)
            {
                oldCardSurvivedPerRegion[region] = survivedPerRegion[region] - oldCardSurvivedPerRegion[region];
            }
        }
    }
}
