// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Distributes the free regions across the heaps at the end of a GC, see distribute_free_regions. This is on a single
    // thread. Huge regions are only on a global list.
    internal static partial class RuntimeExports
    {
        private const int FreeRegionKindCount = 3;
        private const int DistributedFreeRegionKindCount = 2;
        private const int LargeRegionFactor = 8;
        private const int DecommitAgeBasic = 20;
        private const int DecommitAgeLarge = 5;
        private const int DecommitAgeHuge = 2;

        // Has to match distribute_regions_view. The budgets are zero initially, and they are in units of the kind of region.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct DistributeRegionsView
        {
            internal RegionLayout* Layout;
            internal RegionAllocator* Allocator;
            // An array with a list for each kind.
            internal RegionFreeList* RegionsToDecommit;
            internal RegionFreeList* FreeHugeRegions;
            // An array with a list for each kind, for each heap.
            internal RegionFreeList** FreeRegions;
            // The estimated growth in bytes by SOH generation and heap.
            internal nint* EstimatedGrowth;
            // By distributed kind and heap.
            internal nuint* Budgets;
            internal nuint* MinimumBudgets;
            internal nuint PageSize;
            internal int HeapCount;
            internal int MaxGeneration;
            internal uint IsServer;
            internal uint IsLastGCBeforeOom;
            internal uint AggressivelyDecommitLarge;
            internal uint IsForegroundGCDuringBackgroundGC;
        }

        [RuntimeExport("RhpGCHeapDistributeFreeRegions")]
        internal static unsafe void RhpGCHeapDistributeFreeRegions(DistributeRegionsView* view)
        {
            RegionLayout* layout = view->Layout;
            RegionFreeList* aged = stackalloc RegionFreeList[FreeRegionKindCount];
            RegionFreeList* surplus = stackalloc RegionFreeList[DistributedFreeRegionKindCount];
            for (int kind = 0; kind < FreeRegionKindCount; kind++)
            {
                aged[kind] = default;
            }

            for (int kind = 0; kind < DistributedFreeRegionKindCount; kind++)
            {
                surplus[kind] = default;
            }

            // There can still be regions that weren't decommitted since the last GC. Use these too.
            RhpGCHeapTransferRegions(layout, &surplus[BasicFreeRegion], &view->RegionsToDecommit[BasicFreeRegion]);
            for (int heap = 0; heap < view->HeapCount; heap++)
            {
                RhpGCHeapTransferRegions(layout, view->FreeHugeRegions, &view->FreeRegions[heap][HugeFreeRegion]);
            }

            MoveAgedRegions(view, aged, view->FreeHugeRegions, HugeFreeRegion);
            nuint* freeCounts = stackalloc nuint[DistributedFreeRegionKindCount];
            for (int kind = 0; kind < DistributedFreeRegionKindCount; kind++)
            {
                freeCounts[kind] = surplus[kind].Count;
                for (int heap = 0; heap < view->HeapCount; heap++)
                {
                    RegionFreeList* list = &view->FreeRegions[heap][kind];
                    MoveAgedRegions(view, aged, list, kind);
                    freeCounts[kind] += list->Count;
                }
            }

            for (int kind = 0; kind < FreeRegionKindCount; kind++)
            {
                MoveRegions(layout, view->RegionsToDecommit, &aged[kind]);
            }

            // The budget for large regions is zero, because whether to keep these only depends on their age.
            nuint basicBudget = ComputeBasicRegionBudgets(view, freeCounts[BasicFreeRegion]);
            for (int kind = 0; kind < DistributedFreeRegionKindCount; kind++)
            {
                nint balance = (nint)(freeCounts[kind] - (kind == BasicFreeRegion ? basicBudget : 0));
                if (ShouldDistributeRegions(view, balance, kind))
                {
                    if (view->IsServer != 0 && balance != 0)
                    {
                        AdjustRegionBudgets(view, balance, kind);
                    }
                }
                else
                {
                    DecommitSurplusRegions(view, balance, kind);
                }
            }

            for (int kind = 0; kind < DistributedFreeRegionKindCount; kind++)
            {
                nuint* budgets = &view->Budgets[kind * view->HeapCount];
                if (view->IsServer != 0)
                {
                    for (int heap = 0; heap < view->HeapCount; heap++)
                    {
                        RegionFreeList* list = &view->FreeRegions[heap][kind];
                        while (list->Count > budgets[heap])
                        {
                            MoveFirstRegion(layout, &surplus[kind], list);
                        }
                    }
                }

                for (int heap = 0; heap < view->HeapCount; heap++)
                {
                    RegionFreeList* list = &view->FreeRegions[heap][kind];
                    while (list->Count < budgets[heap] && surplus[kind].Count != 0)
                    {
                        MoveFirstRegion(layout, list, &surplus[kind]);
                    }

                    RhpGCHeapSortFreeRegions(layout, list);
                }

                Debug.Assert(surplus[kind].Count == 0);
                RhpGCHeapTransferRegions(layout, &view->RegionsToDecommit[kind], &surplus[kind]);
            }
        }

        private static unsafe void MoveFirstRegion(RegionLayout* layout, RegionFreeList* list, RegionFreeList* from)
        {
            HeapSegmentPrefix* region = from->Head;
            Debug.Assert(*ContainingList(layout, region) == from);
            RhpGCHeapUnlinkFreeRegion(layout, region);
            RhpGCHeapAddRegionFront(layout, list, region);
        }

        // Moves all of the regions to the lists for their kinds. This reverses their order.
        private static unsafe void MoveRegions(RegionLayout* layout, RegionFreeList* lists, RegionFreeList* from)
        {
            while (from->Head is not null)
            {
                MoveFirstRegion(layout, &lists[RhpGCHeapRegionKind(layout, from->Head)], from);
            }
        }

        // Moves the regions that weren't used for long enough. If memory is about to run out, that includes the ones that only
        // have the initial page committed, because they aren't useful.
        private static unsafe void MoveAgedRegions(DistributeRegionsView* view, RegionFreeList* lists, RegionFreeList* from, int kind)
        {
            RegionLayout* layout = view->Layout;
            int decommitAge = DecommitAgeHuge;
            if (kind == BasicFreeRegion)
            {
                decommitAge = view->HeapCount > DecommitAgeBasic ? view->HeapCount : DecommitAgeBasic;
            }
            else if (kind == LargeFreeRegion)
            {
                decommitAge = DecommitAgeLarge;
            }

            if (decommitAge > MaxAgeInFree)
            {
                decommitAge = MaxAgeInFree;
            }

            HeapSegmentPrefix* next;
            for (HeapSegmentPrefix* region = from->Head; region is not null; region = next)
            {
                next = region->Next;
                if (AgeInFree(layout, region) >= decommitAge ||
                    (RegionCommittedSize(layout, region) == view->PageSize && view->IsLastGCBeforeOom != 0))
                {
                    RhpGCHeapUnlinkFreeRegion(layout, region);
                    RhpGCHeapAddRegionFront(layout, &lists[RhpGCHeapRegionKind(layout, region)], region);
                }
            }
        }

        // The minimum budget of a heap is without the last generation that was added. Returns the total budget.
        private static unsafe nuint ComputeBasicRegionBudgets(DistributeRegionsView* view, nuint freeCount)
        {
            nuint regionSize = view->Layout->BasicRegionSize;
            nuint total = 0;

            // If there aren't enough regions for the lower generations, there are none for the higher ones.
            for (int generation = 0; generation <= view->MaxGeneration && total < freeCount; generation++)
            {
                for (int heap = 0; heap < view->HeapCount; heap++)
                {
                    nint growth = view->EstimatedGrowth[generation * view->HeapCount + heap];
                    nuint regions = growth <= 0 ? 0 : ((nuint)growth + (regionSize - 1)) / regionSize;
                    view->MinimumBudgets[heap] = view->Budgets[heap];
                    view->Budgets[heap] += regions;
                    total += regions;
                }
            }

            return total;
        }

        // A deficit is always distributed. A surplus of basic regions is decommitted, unless the background GC still needs them.
        private static unsafe bool ShouldDistributeRegions(DistributeRegionsView* view, nint balance, int kind)
        {
            if (balance < 0)
            {
                return true;
            }

            return kind == BasicFreeRegion
                ? view->IsForegroundGCDuringBackgroundGC != 0
                : view->AggressivelyDecommitLarge == 0;
        }

        // Adds the balance to the budgets of the heaps.
        private static unsafe void AdjustRegionBudgets(DistributeRegionsView* view, nint balance, int kind)
        {
            int heapCount = view->HeapCount;
            nuint* budgets = &view->Budgets[kind * heapCount];
            nuint* minimumBudgets = &view->MinimumBudgets[kind * heapCount];
            nint current = 0;
            nint remaining = 0;
            for (int heap = 0; heap < heapCount; heap++)
            {
                current += balance;
                nint adjustment = current / heapCount;
                current -= adjustment * heapCount;
                nint budget = (nint)budgets[heap] + adjustment;
                nint minimum = (nint)minimumBudgets[heap];
                budgets[heap] = (nuint)(budget > minimum ? budget : minimum);
                remaining += budget - (nint)budgets[heap];
            }

            // The other heaps that have more than the minimum cover what is left of a deficit.
            Debug.Assert(remaining <= 0);
            while (remaining < 0)
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    if (budgets[heap] > minimumBudgets[heap])
                    {
                        budgets[heap]--;
                        remaining++;
                        if (remaining == 0)
                        {
                            break;
                        }
                    }
                }
            }
        }

        // Puts the regions with the highest addresses on the lists of regions to decommit.
        private static unsafe void DecommitSurplusRegions(DistributeRegionsView* view, nint balance, int kind)
        {
            Debug.Assert(balance >= 0);
            if (kind == LargeFreeRegion)
            {
                // The balance doesn't have the huge regions, because these can't be distributed.
                balance += (nint)(view->FreeHugeRegions->Size / view->Layout->LargeRegionSize);
            }

            if (balance <= 0)
            {
                return;
            }

            nuint oldCount = view->RegionsToDecommit[kind].Count;
            RhpGCHeapMoveHighestFreeRegions(
                view->Allocator,
                view->Layout,
                kind == BasicFreeRegion ? balance : (long)balance * LargeRegionFactor,
                kind == BasicFreeRegion ? 1u : 0u,
                view->RegionsToDecommit);

            // For large regions, there can be a huge one that is larger than the balance.
            Debug.Assert(kind != BasicFreeRegion || view->RegionsToDecommit[kind].Count == oldCount + (nuint)balance);
        }
    }
}
