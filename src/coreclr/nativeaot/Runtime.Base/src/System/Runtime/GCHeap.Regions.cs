// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private const int EqualizeSizeClassCount = 16;

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct EqualizeRegionsView
        {
            // Per heap: the gc_heap and its generation that is being balanced.
            internal byte** Heaps;
            internal byte** Generations;

            // Per heap: the committed bytes per object heap. Null unless they are tracked.
            internal nuint** CommittedByObjectHeap;

            // Scratch space with an element per heap.
            internal nuint* SurvivedPerHeap;
            internal int* NextHeapInSizeClass;
            internal byte* SegmentMappingTable;
            internal nuint SegmentMappingEntrySize;
            internal nuint OffsetStartSegment;
            internal nuint OffsetTailRegion;
            internal nuint OffsetTailReadOnlyRegion;
            internal nuint OffsetHeap;
            internal nuint OffsetSurvived;

            // The distance from the start of a region to its first object.
            internal nuint RegionHeaderSize;
            internal int HeapCount;
            internal int SegmentShift;
        }

        // Roughly balances the promoted bytes of a generation by moving regions between heaps, while keeping
        // the computational complexity low.
        [RuntimeExport("RhpGCHeapEqualizePromotedBytes")]
        internal static unsafe void RhpGCHeapEqualizePromotedBytes(EqualizeRegionsView* view)
        {
            int heapCount = view->HeapCount;
            nuint* survivedPerHeap = view->SurvivedPerHeap;

            // Step 1: compute the average survival per heap, rounded up.
            nuint totalSurvived = 0;
            for (int heap = 0; heap < heapCount; heap++)
            {
                nuint heapSurvived = 0;
                for (HeapSegmentPrefix* region = HeapSegmentReadWrite(*GenerationStartSegment(view, heap));
                     region is not null;
                     region = region->Next)
                {
                    heapSurvived += RegionSurvived(view, region);
                }

                survivedPerHeap[heap] = heapSurvived;
                totalSurvived += heapSurvived;
            }

            nuint averageSurvived = (totalSurvived + (nuint)heapCount - 1) / (nuint)heapCount;

            // Step 2: remove regions from surplus heaps until all heaps are at or below the average.
            HeapSegmentPrefix* surplusRegions = null;
            nuint maxDeficit = 0;
            nuint maxSurvived = 0;
            for (int heap = 0; heap < heapCount; heap++)
            {
                while (survivedPerHeap[heap] > averageSurvived)
                {
                    HeapSegmentPrefix* region = UnlinkFirstReadWriteRegion(view, heap);
                    if (region is null)
                    {
                        break;
                    }

                    nuint survived = RegionSurvived(view, region);
                    Debug.Assert(survivedPerHeap[heap] >= survived);
                    survivedPerHeap[heap] -= survived;
                    region->Next = surplusRegions;
                    surplusRegions = region;
                    maxSurvived = Max(maxSurvived, survived);
                }

                if (survivedPerHeap[heap] < averageSurvived)
                {
                    maxDeficit = Max(maxDeficit, averageSurvived - survivedPerHeap[heap]);
                }
            }

            // Give heaps without regions one of the surplus regions. If there are none, steal a region from
            // another heap.
            for (int heap = 0; heap < heapCount; heap++)
            {
                if (HeapSegmentReadWrite(*GenerationStartSegment(view, heap)) is not null)
                {
                    continue;
                }

                HeapSegmentPrefix* startRegion = surplusRegions;
                if (startRegion is not null)
                {
                    surplusRegions = startRegion->Next;
                }
                else
                {
                    for (int otherHeap = 0; otherHeap < heapCount; otherHeap++)
                    {
                        startRegion = UnlinkFirstReadWriteRegion(view, otherHeap);
                        if (startRegion is not null)
                        {
                            survivedPerHeap[otherHeap] -= RegionSurvived(view, startRegion);
                            maxDeficit = Max(maxDeficit, unchecked(averageSurvived - survivedPerHeap[otherHeap]));
                            break;
                        }
                    }
                }

                Debug.Assert(startRegion is not null);
                maxSurvived = Max(maxSurvived, RegionSurvived(view, startRegion));
                ThreadFirstReadWriteRegion(view, heap, startRegion);
                survivedPerHeap[heap] += RegionSurvived(view, startRegion);
            }

            // Step 3: arrange the surplus regions by survival and the deficit heaps by deficit.
            HeapSegmentPrefix** regionsBySizeClass = stackalloc HeapSegmentPrefix*[EqualizeSizeClassCount];
            int* heapsBySizeClass = stackalloc int[EqualizeSizeClassCount];
            for (int i = 0; i < EqualizeSizeClassCount; i++)
            {
                regionsBySizeClass[i] = null;
                heapsBySizeClass[i] = -1;
            }

            double survivedScale = (double)EqualizeSizeClassCount / (maxSurvived + 1);
            while (surplusRegions is not null)
            {
                HeapSegmentPrefix* region = surplusRegions;
                surplusRegions = region->Next;
                int sizeClass = (int)(RegionSurvived(view, region) * survivedScale);
                Debug.Assert((uint)sizeClass < EqualizeSizeClassCount);
                region->Next = regionsBySizeClass[sizeClass];
                regionsBySizeClass[sizeClass] = region;
            }

            double deficitScale = (double)EqualizeSizeClassCount / (maxDeficit + 1);
            int* nextHeapInSizeClass = view->NextHeapInSizeClass;
            for (int heap = 0; heap < heapCount; heap++)
            {
                if (averageSurvived > survivedPerHeap[heap])
                {
                    int sizeClass = (int)((averageSurvived - survivedPerHeap[heap]) * deficitScale);
                    Debug.Assert((uint)sizeClass < EqualizeSizeClassCount);
                    nextHeapInSizeClass[heap] = heapsBySizeClass[sizeClass];
                    heapsBySizeClass[sizeClass] = heap;
                }
            }

            // Step 4: move the regions that survived most to the heaps with the biggest deficits.
            int regionSizeClass = EqualizeSizeClassCount - 1;
            int heapSizeClass = EqualizeSizeClassCount - 1;
            while (regionSizeClass >= 0)
            {
                HeapSegmentPrefix* region = regionsBySizeClass[regionSizeClass];
                if (region is null)
                {
                    regionSizeClass--;
                    continue;
                }

                while (heapSizeClass >= 0 && heapsBySizeClass[heapSizeClass] < 0)
                {
                    heapSizeClass--;
                }

                // Any remaining regions go to heap 0. This is rare, but some regions may have no survivors.
                int heap = heapSizeClass >= 0 ? heapsBySizeClass[heapSizeClass] : 0;
                regionsBySizeClass[regionSizeClass] = region->Next;
                ThreadReadWriteRegionFront(view, heap, region);
                survivedPerHeap[heap] += RegionSurvived(view, region);
                if (heapSizeClass < 0)
                {
                    continue;
                }

                if (survivedPerHeap[heap] >= averageSurvived)
                {
                    heapsBySizeClass[heapSizeClass] = nextHeapInSizeClass[heap];
                    continue;
                }

                // Check whether the smaller deficit moves the heap to a different size class.
                int newSizeClass = (int)((averageSurvived - survivedPerHeap[heap]) * deficitScale);
                if (newSizeClass != heapSizeClass)
                {
                    Debug.Assert((uint)newSizeClass < (uint)heapSizeClass);
                    heapsBySizeClass[heapSizeClass] = nextHeapInSizeClass[heap];
                    nextHeapInSizeClass[heap] = heapsBySizeClass[newSizeClass];
                    heapsBySizeClass[newSizeClass] = heap;
                }
            }

            // Some heaps are generally left with a deficit here, but that is fine.
        }

        // Removes the first region that is not read-only, unless it is the last region of the generation.
        private static unsafe HeapSegmentPrefix* UnlinkFirstReadWriteRegion(EqualizeRegionsView* view, int heap)
        {
            HeapSegmentPrefix* tailReadOnlyRegion = *GenerationTailReadOnlyRegion(view, heap);
            HeapSegmentPrefix** link = tailReadOnlyRegion is not null
                ? &tailReadOnlyRegion->Next
                : GenerationStartSegment(view, heap);
            HeapSegmentPrefix* region = *link;
            Debug.Assert(region is not null);
            if (region->Next is null)
            {
                Debug.Assert(region == *GenerationTailRegion(view, heap));
                return null;
            }

            *link = region->Next;
            Debug.Assert((region->Flags & HeapSegmentFlagsReadOnly) == 0);
            if (view->CommittedByObjectHeap is not null)
            {
                nuint committed = (nuint)(region->Committed - RegionStart(view, region));
                nuint* committedByObjectHeap = &view->CommittedByObjectHeap[heap][RegionObjectHeap(region)];
                Debug.Assert(*committedByObjectHeap >= committed);
                *committedByObjectHeap -= committed;
            }

            SetHeapForContainedBasicRegions(view, region, null);
            return region;
        }

        // Makes region the only region of a generation that is not read-only.
        private static unsafe void ThreadFirstReadWriteRegion(EqualizeRegionsView* view, int heap, HeapSegmentPrefix* region)
        {
            region->Next = null;
            HeapSegmentPrefix* tailReadOnlyRegion = *GenerationTailReadOnlyRegion(view, heap);
            if (tailReadOnlyRegion is not null)
            {
                tailReadOnlyRegion->Next = region;
            }
            else
            {
                *GenerationStartSegment(view, heap) = region;
            }

            *GenerationTailRegion(view, heap) = region;
            AssignRegionToHeap(view, heap, region);
        }

        private static unsafe void ThreadReadWriteRegionFront(EqualizeRegionsView* view, int heap, HeapSegmentPrefix* region)
        {
            Debug.Assert((region->Flags & HeapSegmentFlagsReadOnly) == 0);
            HeapSegmentPrefix* tailReadOnlyRegion = *GenerationTailReadOnlyRegion(view, heap);
            HeapSegmentPrefix** link = tailReadOnlyRegion is not null
                ? &tailReadOnlyRegion->Next
                : GenerationStartSegment(view, heap);
            region->Next = *link;
            *link = region;
            if (region->Next is null)
            {
                *GenerationTailRegion(view, heap) = region;
            }

            AssignRegionToHeap(view, heap, region);
        }

        private static unsafe void AssignRegionToHeap(EqualizeRegionsView* view, int heap, HeapSegmentPrefix* region)
        {
            Debug.Assert(SegmentField(region, view->OffsetHeap) is null);
            if (view->CommittedByObjectHeap is not null)
            {
                view->CommittedByObjectHeap[heap][RegionObjectHeap(region)] +=
                    (nuint)(region->Committed - RegionStart(view, region));
            }

            SetHeapForContainedBasicRegions(view, region, view->Heaps[heap]);
        }

        private static unsafe void SetHeapForContainedBasicRegions(
            EqualizeRegionsView* view,
            HeapSegmentPrefix* region,
            byte* heap)
        {
            byte* start = RegionStart(view, region);
            nuint basicRegionCount = (nuint)(region->Reserved - start) >> view->SegmentShift;
            byte* entry = view->SegmentMappingTable +
                (nint)(((nuint)start >> view->SegmentShift) * view->SegmentMappingEntrySize);
            for (nuint i = 0; i < basicRegionCount; i++)
            {
                *(byte**)(entry + (nint)view->OffsetHeap) = heap;
                entry += (nint)view->SegmentMappingEntrySize;
            }
        }

        private static unsafe byte* RegionStart(EqualizeRegionsView* view, HeapSegmentPrefix* region) =>
            region->Mem - (nint)view->RegionHeaderSize;

        private static unsafe nuint RegionSurvived(EqualizeRegionsView* view, HeapSegmentPrefix* region) =>
            *(nuint*)((byte*)region + (nint)view->OffsetSurvived);

        // The index of the object heap: SOH, LOH or POH.
        private static unsafe int RegionObjectHeap(HeapSegmentPrefix* region) =>
            (region->Flags & HeapSegmentFlagsLoh) != 0 ? 1 : (region->Flags & HeapSegmentFlagsPoh) != 0 ? 2 : 0;

        private static unsafe HeapSegmentPrefix** GenerationStartSegment(EqualizeRegionsView* view, int heap) =>
            (HeapSegmentPrefix**)(view->Generations[heap] + (nint)view->OffsetStartSegment);

        private static unsafe HeapSegmentPrefix** GenerationTailRegion(EqualizeRegionsView* view, int heap) =>
            (HeapSegmentPrefix**)(view->Generations[heap] + (nint)view->OffsetTailRegion);

        private static unsafe HeapSegmentPrefix** GenerationTailReadOnlyRegion(EqualizeRegionsView* view, int heap) =>
            (HeapSegmentPrefix**)(view->Generations[heap] + (nint)view->OffsetTailReadOnlyRegion);
    }
}
