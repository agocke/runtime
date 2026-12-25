// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // The accounting that gc1 and the functions it calls do before and after a GC, see collect.cpp.
    internal static partial class RuntimeExports
    {
        // Corresponds to dynamic_data.
        [StructLayout(LayoutKind.Sequential)]
        internal struct DynamicData
        {
            internal nint NewAllocation;
            internal nint GcNewAllocation;
            internal float Survival;
            internal nuint DesiredAllocation;
            internal nuint BeginDataSize;
            internal nuint SurvivedSize;
            internal nuint PinnedSurvivedSize;
            internal nuint ArtificialPinnedSurvivedSize;
            internal nuint AddedPinnedSize;
            internal nuint PaddingSize;
            internal nuint CurrentSize;
            internal nuint CollectionCount;
            internal nuint PromotedSize;
            internal nuint FReachablePreviousPromotion;
            internal nuint Fragmentation;
            internal nuint GcClock;
            internal ulong TimeClock;
            internal ulong PreviousTimeClock;
            internal nuint GcElapsedTime;
            internal nuint MinSize;
            internal nint StaticData;
        }

        // Corresponds to gc_generation_data.
        [StructLayout(LayoutKind.Sequential)]
        internal struct GenerationRecord
        {
            internal nuint SizeBefore;
            internal nuint FreeListSpaceBefore;
            internal nuint FreeObjectSpaceBefore;
            internal nuint SizeAfter;
            internal nuint FreeListSpaceAfter;
            internal nuint FreeObjectSpaceAfter;
            internal nuint In;
            internal nuint PinnedSurvived;
            internal nuint NonPinnedSurvived;
            internal nuint NewAllocation;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct GenerationAccountingView
        {
            internal DynamicData* DynamicData;
            internal GenerationRecord* Records;
            internal byte* Generations;
            internal nuint GenerationSize;
            internal nuint OffsetStartRegion;
            internal nuint OffsetFreeListSpace;
            internal nuint OffsetFreeObjectSpace;
            internal nuint OffsetAllocationSize;
            internal nuint OffsetPinnedAllocationCompactSize;
            internal nuint OffsetPinnedAllocationSweepSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct NewDynamicDataView
        {
            internal GenerationAccountingView* Accounting;
            internal byte* Heap;
            internal nuint* EndUohSize;
            internal nuint OffsetFreeListAllocated;
            internal nuint OffsetEndRegionAllocated;
            internal nuint OffsetCondemnedAllocated;
            internal nuint FinalizationPromotedBytes;
            internal nuint LowLatencyAllocation;
            internal nuint AlignmentConstantLarge;
            internal int CondemnedGeneration;
            internal int MaxGeneration;
            internal int TotalGenerationCount;
            internal int Concurrent;
            internal int LowLatency;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct DesiredAllocationView
        {
            internal byte** Heaps;
            // The offset in the heap of the dynamic data of the generation.
            internal nuint OffsetDynamicData;
            // The offset of fgn_last_alloc, or 0 if that isn't to be updated.
            internal nuint OffsetLastAllocation;
            // Null if the desired allocation isn't to be smoothed.
            internal nuint* SmoothedDesiredTotal;
            internal nuint CollectionCount;
            internal nuint AlignmentConstant;
            // 0 if the desired allocation isn't to be trimmed to the minimum size.
            internal nuint CacheSize;
            internal nuint AlreadyConsumedPerHeap;
            internal int HeapCount;
            internal int AdjustForConsumed;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct EphemeralRangeView
        {
            internal byte** Heaps;
            // Null if the generations are in the heaps.
            internal byte* Generations;
            internal nuint OffsetGenerations;
            internal nuint GenerationSize;
            internal nuint OffsetStartRegion;
            // How far the start of the region is before its first object.
            internal nuint RegionHeaderSize;
            internal byte* LowestAddress;
            internal byte* HighestAddress;
            internal byte* EphemeralLow;
            internal byte* EphemeralHigh;
            internal byte* GcLow;
            internal byte* GcHigh;
            internal int HeapCount;
            internal int MaxGeneration;
        }

        // update_collection_counts
        [RuntimeExport("RhpGCHeapUpdateCollectionCounts")]
        internal static unsafe void RhpGCHeapUpdateCollectionCounts(
            DynamicData* dynamicData, int condemnedGeneration, int maxGeneration, int totalGenerationCount, ulong now)
        {
            dynamicData[0].GcClock++;
            for (int i = 0; i <= condemnedGeneration; i++)
            {
                DynamicData* dd = dynamicData + i;
                dd->CollectionCount++;
                if (i == maxGeneration)
                {
                    // This is needed by the linear allocation model.
                    for (int uoh = maxGeneration + 1; uoh < totalGenerationCount; uoh++)
                    {
                        dynamicData[uoh].CollectionCount++;
                    }
                }

                dd->GcClock = dynamicData[0].GcClock;
                dd->PreviousTimeClock = dd->TimeClock;
                dd->TimeClock = now;
            }
        }

        // update_end_gc_time_per_heap
        [RuntimeExport("RhpGCHeapUpdateElapsedTimes")]
        internal static unsafe void RhpGCHeapUpdateElapsedTimes(
            DynamicData* dynamicData, int condemnedGeneration, ulong endTime)
        {
            for (int i = 0; i <= condemnedGeneration; i++)
            {
                dynamicData[i].GcElapsedTime = (nuint)(endTime - dynamicData[i].TimeClock);
            }
        }

        // Adjusts the allocation sizes from the pinned quantities.
        [RuntimeExport("RhpGCHeapAddPinnedAllocationSizes")]
        internal static unsafe void RhpGCHeapAddPinnedAllocationSizes(
            GenerationAccountingView* view, int lastGeneration, int compaction)
        {
            for (int i = 0; i <= lastGeneration; i++)
            {
                nuint* compactSize = GenerationField(view, i, view->OffsetPinnedAllocationCompactSize);
                nuint* sweepSize = GenerationField(view, i, view->OffsetPinnedAllocationSweepSize);
                *GenerationField(view, i, view->OffsetAllocationSize) += compaction != 0 ? *compactSize : *sweepSize;
                *sweepSize = 0;
                *compactSize = 0;
            }
        }

        // Records the sizes of generations that weren't condemned.
        [RuntimeExport("RhpGCHeapRecordGenerationSizes")]
        internal static unsafe void RhpGCHeapRecordGenerationSizes(
            GenerationAccountingView* view, int firstGeneration, int endGeneration)
        {
            for (int i = firstGeneration; i < endGeneration; i++)
            {
                GenerationRecord* record = view->Records + i;
                record->SizeAfter = RegionsSize(view, i);
                record->FreeListSpaceAfter = *GenerationField(view, i, view->OffsetFreeListSpace);
                record->FreeObjectSpaceAfter = *GenerationField(view, i, view->OffsetFreeObjectSpace);
            }
        }

        // Accounts for what an ephemeral GC allocated in the generations that are older than the condemned ones.
        [RuntimeExport("RhpGCHeapUpdateOlderGenerations")]
        internal static unsafe void RhpGCHeapUpdateOlderGenerations(
            GenerationAccountingView* view, int condemnedGeneration, int maxGeneration, int promotion, int backgroundSweeping)
        {
            for (int i = condemnedGeneration + 1; i <= maxGeneration; i++)
            {
                DynamicData* dd = view->DynamicData + i;
                ComputeIn(view, i);

                // The background GC is changing the free list space while it sweeps.
                if (promotion != 0 && (i != maxGeneration || backgroundSweeping == 0))
                {
                    dd->Fragmentation = *GenerationField(view, i, view->OffsetFreeListSpace) +
                        *GenerationField(view, i, view->OffsetFreeObjectSpace);
                }
            }
        }

        // compute_new_dynamic_data
        [RuntimeExport("RhpGCHeapComputeNewDynamicData")]
        internal static unsafe void RhpGCHeapComputeNewDynamicData(NewDynamicDataView* view, int generation)
        {
            GenerationAccountingView* accounting = view->Accounting;
            Debug.Assert(generation >= 0 && generation <= view->MaxGeneration);

            DynamicData* dd = accounting->DynamicData + generation;
            nuint allocatedIn = generation == 0 ? 0 : ComputeIn(accounting, generation);
            nuint size = RecordFragmentationAndSize(accounting, generation);

            // The allocations into this generation during the GC that condemned it don't take part in calculating the
            // free list efficiency, because the free list hasn't been built at that point.
            *GenerationField(accounting, generation, view->OffsetCondemnedAllocated) = 0;
            if (view->Concurrent != 0)
            {
                // These can be non-zero for a background GC because of foreground GCs, start anew.
                *GenerationField(accounting, generation, view->OffsetFreeListAllocated) = 0;
                *GenerationField(accounting, generation, view->OffsetEndRegionAllocated) = 0;
            }
            else
            {
                Debug.Assert(*GenerationField(accounting, generation, view->OffsetFreeListAllocated) == 0);
                Debug.Assert(*GenerationField(accounting, generation, view->OffsetEndRegionAllocated) == 0);
            }

            dd->CurrentSize = dd->Fragmentation <= size ? size - dd->Fragmentation : 0;
            nuint survived = dd->SurvivedSize;
            if (view->LowLatency != 0 && generation <= 1)
            {
                // Induced GCs can still condemn more than gen1 in the low latency mode.
                dd->DesiredAllocation = view->LowLatencyAllocation;
                dd->GcNewAllocation = (nint)dd->DesiredAllocation;
                dd->NewAllocation = dd->GcNewAllocation;
            }
            else
            {
                if (generation == 0)
                {
                    ComputeYoungestDesiredAllocation(view, dd, survived);
                }
                else
                {
                    dd->DesiredAllocation = InternalCalls.RhpGCHeapGetDesiredNewAllocation(view->Heap, generation, survived, 0);
                }

                dd->GcNewAllocation = (nint)dd->DesiredAllocation;

                // There may have been some incoming objects during this GC, adjust the consumed budget for these.
                dd->NewAllocation = dd->GcNewAllocation - (nint)allocatedIn;
            }

            GenerationRecord* record = accounting->Records + generation;
            record->PinnedSurvived = dd->PinnedSurvivedSize;
            record->NonPinnedSurvived = unchecked(dd->SurvivedSize - dd->PinnedSurvivedSize);
            dd->PromotedSize = survived;
            if (generation == view->MaxGeneration)
            {
                for (int i = generation + 1; i < view->TotalGenerationCount; i++)
                {
                    ComputeNewUohDynamicData(view, i);
                }
            }
        }

        private static unsafe void ComputeYoungestDesiredAllocation(NewDynamicDataView* view, DynamicData* dd, nuint survived)
        {
            // Compensate for the promotion of dead finalizable objects, they shouldn't be counted for growth.
            nuint finalPromoted = view->FinalizationPromotedBytes < survived ? view->FinalizationPromotedBytes : survived;
            dd->FReachablePreviousPromotion = finalPromoted;
            nuint lowerBound = InternalCalls.RhpGCHeapGetDesiredNewAllocation(view->Heap, 0, survived - finalPromoted, 0);
            if (view->CondemnedGeneration == 0)
            {
                // There is no noise.
                dd->DesiredAllocation = lowerBound;
                return;
            }

            // Discount the noise, by changing the desired allocation only if the previous value is outside of the range.
            nuint higherBound = InternalCalls.RhpGCHeapGetDesiredNewAllocation(view->Heap, 0, survived, 1);
            if (dd->DesiredAllocation < lowerBound)
            {
                dd->DesiredAllocation = lowerBound;
            }
            else if (dd->DesiredAllocation > higherBound)
            {
                dd->DesiredAllocation = higherBound;
            }

            InternalCalls.RhpGCHeapTrimYoungestDesired(view->Heap);
        }

        private static unsafe void ComputeNewUohDynamicData(NewDynamicDataView* view, int generation)
        {
            DynamicData* dd = view->Accounting->DynamicData + generation;
            nuint size = RecordFragmentationAndSize(view->Accounting, generation);
            nuint survived = unchecked(size - dd->Fragmentation);
            dd->CurrentSize = survived;
            dd->SurvivedSize = survived;
            dd->DesiredAllocation = InternalCalls.RhpGCHeapGetDesiredNewAllocation(view->Heap, generation, survived, 0);
            dd->GcNewAllocation = (nint)AlignObjectSize(dd->DesiredAllocation, view->AlignmentConstantLarge);
            dd->NewAllocation = dd->GcNewAllocation;
            view->Accounting->Records[generation].NonPinnedSurvived = survived;
            if (view->EndUohSize is not null)
            {
                view->EndUohSize[generation - (view->MaxGeneration + 1)] = size;
            }

            dd->PromotedSize = survived;
        }

        // Returns the size of the generation.
        private static unsafe nuint RecordFragmentationAndSize(GenerationAccountingView* view, int generation)
        {
            nuint freeListSpace = *GenerationField(view, generation, view->OffsetFreeListSpace);
            nuint freeObjectSpace = *GenerationField(view, generation, view->OffsetFreeObjectSpace);
            nuint size = RegionsSize(view, generation);
            view->DynamicData[generation].Fragmentation = freeListSpace + freeObjectSpace;

            GenerationRecord* record = view->Records + generation;
            record->SizeAfter = size;
            record->FreeListSpaceAfter = freeListSpace;
            record->FreeObjectSpaceAfter = freeObjectSpace;
            return size;
        }

        // compute_in. Returns how much was allocated into the generation, and takes it from its budget.
        private static unsafe nuint ComputeIn(GenerationAccountingView* view, int generation)
        {
            DynamicData* dd = view->DynamicData + generation;
            nuint* allocationSize = GenerationField(view, generation, view->OffsetAllocationSize);
            nuint allocatedIn = *allocationSize;
            dd->GcNewAllocation -= (nint)allocatedIn;
            dd->NewAllocation = dd->GcNewAllocation;
            view->Records[generation].In = allocatedIn;
            *allocationSize = 0;
            return allocatedIn;
        }

        private static unsafe nuint RegionsSize(GenerationAccountingView* view, int generation) =>
            GenerationSize(
                generation,
                view->Generations,
                view->GenerationSize,
                ephemeralHeapSegmentLocation: null,
                alignedMinObjectSize: 0,
                useRegions: 1,
                view->OffsetStartRegion,
                generationAllocationStartOffset: 0);

        // Determines the desired allocation of a generation, which is the same for all heaps.
        [RuntimeExport("RhpGCHeapComputeDesiredPerHeap")]
        internal static unsafe nuint RhpGCHeapComputeDesiredPerHeap(DesiredAllocationView* view)
        {
            nuint heapCount = (nuint)view->HeapCount;
            nuint totalDesired = 0;
            nuint totalAlreadyConsumed = 0;
            for (int i = 0; i < view->HeapCount; i++)
            {
                DynamicData* dd = HeapDynamicData(view, i);
                nuint newTotalDesired = unchecked(totalDesired + dd->DesiredAllocation);
                if (newTotalDesired < totalDesired)
                {
                    totalDesired = ~(nuint)0;
                    break;
                }

                totalDesired = newTotalDesired;
                if (view->AdjustForConsumed != 0)
                {
                    // For gen1 and gen2 there may have been some incoming size already accounted for.
                    Debug.Assert((nint)dd->DesiredAllocation >= dd->NewAllocation);
                    totalAlreadyConsumed += unchecked(dd->DesiredAllocation - (nuint)dd->NewAllocation);
                }
            }

            view->AlreadyConsumedPerHeap = totalAlreadyConsumed / heapCount;
            nuint desiredPerHeap = AlignObjectSize(totalDesired / heapCount, view->AlignmentConstant);
            nuint minSize = HeapDynamicData(view, 0)->MinSize;
            if (view->SmoothedDesiredTotal is not null)
            {
                desiredPerHeap = SmoothDesiredAllocation(view, desiredPerHeap, minSize);
            }

            // If the desired allocation is close to the minimum size, trim it down to that to stay in the cache. Don't
            // bother if the minimum size is larger than the cache.
            if (view->CacheSize != 0 && minSize <= view->CacheSize && desiredPerHeap <= 2 * minSize)
            {
                desiredPerHeap = minSize;
            }

            return desiredPerHeap;
        }

        [RuntimeExport("RhpGCHeapDistributeDesiredAllocation")]
        internal static unsafe void RhpGCHeapDistributeDesiredAllocation(DesiredAllocationView* view, nuint desiredPerHeap)
        {
            for (int i = 0; i < view->HeapCount; i++)
            {
                DynamicData* dd = HeapDynamicData(view, i);
                dd->DesiredAllocation = desiredPerHeap;
                dd->GcNewAllocation = (nint)desiredPerHeap;

                // There may have been some incoming objects during this GC, adjust the consumed budget for these.
                dd->NewAllocation = (nint)unchecked(desiredPerHeap - view->AlreadyConsumedPerHeap);
                if (view->OffsetLastAllocation != 0)
                {
                    *(nuint*)(view->Heaps[i] + (nint)view->OffsetLastAllocation) = desiredPerHeap;
                }
            }
        }

        // exponential_smoothing, to avoid spikes in memory usage due to short term fluctuations in survivorship.
        private static unsafe nuint SmoothDesiredAllocation(DesiredAllocationView* view, nuint desiredPerHeap, nuint minSize)
        {
            nuint heapCount = (nuint)view->HeapCount;
            nuint smoothing = view->CollectionCount < 3 ? view->CollectionCount : 3;
            Debug.Assert(smoothing != 0);
            nuint desiredTotal = unchecked(desiredPerHeap * heapCount);
            nuint smoothedTotal = unchecked(desiredTotal / smoothing +
                *view->SmoothedDesiredTotal / smoothing * (smoothing - 1));
            *view->SmoothedDesiredTotal = smoothedTotal;
            nuint smoothedPerHeap = smoothedTotal / heapCount;
            return AlignObjectSize(smoothedPerHeap > minSize ? smoothedPerHeap : minSize, view->AlignmentConstant);
        }

        // compute_gc_and_ephemeral_range
        [RuntimeExport("RhpGCHeapComputeEphemeralRange")]
        internal static unsafe void RhpGCHeapComputeEphemeralRange(
            EphemeralRangeView* view, int condemnedGeneration, int endOfGC)
        {
            byte* maxAddress = (byte*)~(nuint)0;
            view->EphemeralLow = maxAddress;
            view->EphemeralHigh = null;
            view->GcLow = maxAddress;
            view->GcHigh = null;
            if (condemnedGeneration >= view->MaxGeneration || endOfGC != 0)
            {
                view->GcLow = view->LowestAddress;
                view->GcHigh = view->HighestAddress;
            }

            if (endOfGC != 0)
            {
                // A simple and safe value.
                view->EphemeralLow = view->LowestAddress;
                view->EphemeralHigh = view->HighestAddress;
                return;
            }

            for (int generation = 0; generation < view->MaxGeneration; generation++)
            {
                for (int i = 0; i < view->HeapCount; i++)
                {
                    byte* generations = view->Generations is not null
                        ? view->Generations
                        : view->Heaps[i] + (nint)view->OffsetGenerations;
                    byte* address = GenerationAddress(generations, view->GenerationSize, generation);
                    for (HeapSegmentPrefix* region = *(HeapSegmentPrefix**)(address + (nint)view->OffsetStartRegion);
                        region is not null;
                        region = region->Next)
                    {
                        byte* start = region->Mem - (nint)view->RegionHeaderSize;
                        view->EphemeralLow = Min(view->EphemeralLow, start);
                        view->EphemeralHigh = Max(view->EphemeralHigh, region->Reserved);
                        if (generation <= condemnedGeneration)
                        {
                            view->GcLow = Min(view->GcLow, start);
                            view->GcHigh = Max(view->GcHigh, region->Reserved);
                        }
                    }
                }
            }
        }

        private static unsafe byte* Max(byte* left, byte* right) => left > right ? left : right;

        private static unsafe DynamicData* HeapDynamicData(DesiredAllocationView* view, int heap) =>
            (DynamicData*)(view->Heaps[heap] + (nint)view->OffsetDynamicData);

        private static unsafe nuint* GenerationField(GenerationAccountingView* view, int generation, nuint offset) =>
            (nuint*)(GenerationAddress(view->Generations, view->GenerationSize, generation) + (nint)offset);
    }
}
