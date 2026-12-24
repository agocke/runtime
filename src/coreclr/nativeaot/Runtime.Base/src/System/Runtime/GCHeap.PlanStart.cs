// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // What the plan phase does before it plans the first region.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct PlanStartView
        {
            // One for each generation up to the oldest one.
            internal ThreadGapView* Generations;

            // The range of the marked objects. Null if nothing is marked. Only used with a single heap.
            internal byte* LowestMarked;
            internal byte* HighestMarked;
            internal nuint OffsetGenerationFreeListAllocated;
            internal nuint OffsetGenerationEndSegmentAllocated;
            internal nuint OffsetGenerationSweepAllocated;
        }

        private static unsafe void StartPlan(PlanPlugsView* view)
        {
            if (view->MultipleHeaps == 0)
            {
                TrimUnmarkedEnds(view);
            }

            for (int generation = 0; generation <= view->MaxGeneration; generation++)
            {
                view->RegionsPerGeneration[generation] = 0;
                view->PlannedRegionsPerGeneration[generation] = 0;
                view->Enter->RegionsSweptIntoOldestGeneration[generation] = 0;
                if (generation < view->MaxGeneration)
                {
                    view->Enter->ReservedFreeRegions[generation] = null;
                }
            }

            if (view->CondemnedGeneration < view->MaxGeneration)
            {
                SaveOlderGeneration(view);
                HeapSegmentPrefix* region = FirstPlanRegion(view, view->CondemnedGeneration + 1);
                Debug.Assert(region is not null);
                for (; region is not null; region = HeapSegmentNextReadWrite(region))
                {
                    Debug.Assert(region->Allocated >= region->Mem && region->Allocated <= region->Reserved);
                    *RegionPlanAllocated(view, region) = region->Allocated;
                }
            }

            for (int generation = 0; generation <= view->CondemnedGeneration; generation++)
            {
                HeapSegmentPrefix* region = FirstPlanRegion(view, generation);
                Debug.Assert(region is not null);
                for (; region is not null; region = HeapSegmentNextReadWrite(region))
                {
                    view->RegionsPerGeneration[generation]++;
                    *RegionPlanAllocated(view, region) = region->Mem;
                }

                ResetCondemnedGeneration(view, generation);
            }
        }

        // Nothing is marked outside of the range of the marked objects, so the regions don't need to be walked there.
        private static unsafe void TrimUnmarkedEnds(PlanPlugsView* view)
        {
            byte* lowest = view->Start->LowestMarked;
            byte* highest = view->Start->HighestMarked;
            for (int generation = 0; generation <= view->CondemnedGeneration; generation++)
            {
                HeapSegmentPrefix* region = FirstPlanRegion(view, generation);
                Debug.Assert(region is not null);
                for (; region is not null; region = HeapSegmentNextReadWrite(region))
                {
                    *(byte**)((byte*)region + (nint)view->OffsetRegionSavedAllocated) = null;
                    if (highest is null)
                    {
                        TrimRegion(view, region, region->Mem);
                        continue;
                    }

                    if (lowest >= region->Mem && lowest < region->Reserved)
                    {
                        nuint unmarkedSize = (nuint)(lowest - region->Mem);
                        if (unmarkedSize > 0)
                        {
                            if (view->MarkArray is not null)
                            {
                                ClearMarkArrayBits(view, region->Mem, lowest);
                            }

                            MakeUnusedArray(&view->Enter->FreeObjects, region->Mem, unmarkedSize);
                        }
                    }

                    if (highest >= region->Mem && highest < region->Reserved)
                    {
                        TrimRegion(view, region, highest + (nint)AlignCompactedObjectSize(GetObjectSize(highest)));
                    }

                    if (region->Reserved < lowest || region->Mem > highest)
                    {
                        TrimRegion(view, region, region->Mem);
                    }
                }
            }
        }

        private static unsafe void TrimRegion(PlanPlugsView* view, HeapSegmentPrefix* region, byte* allocated)
        {
            if (view->MarkArray is not null)
            {
                ClearMarkArrayBits(view, allocated, region->Allocated);
            }

            SaveRegionAllocated(view, region);
            region->Allocated = allocated;
        }

        private static unsafe void ResetCondemnedGeneration(PlanPlugsView* view, int generation)
        {
            PlanStartView* start = view->Start;
            ThreadGapView* freeLists = &start->Generations[generation];
            for (uint bucketIndex = 0; bucketIndex < freeLists->BucketCount; bucketIndex++)
            {
                byte* bucket = FreeListBucketAddress(freeLists, bucketIndex);
                *(byte**)(bucket + (nint)freeLists->OffsetBucketHead) = null;
                *(byte**)(bucket + (nint)freeLists->OffsetBucketTail) = null;
            }

            *freeLists->FreeListSpace = 0;
            *freeLists->FreeObjectSpace = 0;
            *PlanGenerationField(view, generation, view->OffsetGenerationAllocationSize) = 0;
            *PlanGenerationField(view, generation, view->OffsetGenerationCondemnedAllocated) = 0;
            *PlanGenerationField(view, generation, start->OffsetGenerationSweepAllocated) = 0;
            *PlanGenerationField(view, generation, start->OffsetGenerationFreeListAllocated) = 0;
            *PlanGenerationField(view, generation, start->OffsetGenerationEndSegmentAllocated) = 0;
            *PlanGenerationField(view, generation, view->OffsetGenerationPinnedSweepSize) = 0;
            *PlanGenerationField(view, generation, view->OffsetGenerationPinnedCompactSize) = 0;

            HeapSegmentPrefix* region = FirstPlanRegion(view, generation);
            *PlanGenerationField(view, generation, view->OffsetGenerationAllocationSegment) = (nuint)region;
            *PlanGenerationField(view, generation, view->OffsetGenerationAllocationPointer) = (nuint)region->Mem;
            *PlanGenerationField(view, generation, view->OffsetGenerationAllocationLimit) = (nuint)region->Mem;
            *PlanGenerationField(view, generation, view->OffsetGenerationContextStartRegion) = (nuint)region->Mem;
        }
    }
}
