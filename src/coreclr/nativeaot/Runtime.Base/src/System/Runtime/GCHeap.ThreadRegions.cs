// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Puts the regions of the condemned generations on the lists of the generations they end up in.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct ThreadRegionsView
        {
            internal byte* Heap;
            internal Generation* Generations;

            // One entry for each ephemeral generation. These weren't needed if they are still here.
            internal HeapSegment** ReservedFreeRegions;

            // Null unless regions that are added to the oldest generation count for the running background GC.
            internal nuint* BackgroundSizeAtEndOfMark;
            internal int* NewRegionsInThreading;
            internal int CondemnedGeneration;
            internal int MaxGeneration;
            internal int Promotion;
            internal int IsCompacting;
            internal int SpecialSweep;
        }

        [RuntimeExport("RhpGCHeapThreadFinalRegions")]
        internal static unsafe void RhpGCHeapThreadFinalRegions(ThreadRegionsView* view)
        {
            if (view->IsCompacting != 0 && view->Promotion != 0 && view->CondemnedGeneration < view->MaxGeneration)
            {
                SetAllocatedOfOlderRegions(view);
            }

            for (int generation = 0; generation < view->MaxGeneration; generation++)
            {
                if (view->ReservedFreeRegions[generation] is not null)
                {
                    InternalCalls.RhpGCHeapReturnFreeRegion(view->Heap, view->ReservedFreeRegions[generation]);
                }
            }

            HeapSegment** heads = stackalloc HeapSegment*[view->MaxGeneration + 1];
            HeapSegment** tails = stackalloc HeapSegment*[view->MaxGeneration + 1];
            for (int generation = 0; generation <= view->MaxGeneration; generation++)
            {
                // The generations that aren't condemned keep their regions.
                bool isCondemned = generation <= view->CondemnedGeneration;
                heads[generation] = isCondemned ? null : HeapSegmentReadWrite(*GenerationStartSegment(view, generation));
                tails[generation] = isCondemned ? null : *GenerationTailRegion(view, generation);
            }

            HeapSegment* previousMaxGenerationTail = tails[view->MaxGeneration];
            int returnedRegions = 0;
            for (int generation = view->CondemnedGeneration; generation >= 0; generation--)
            {
                HeapSegment* region = HeapSegmentReadWrite(*GenerationStartSegment(view, generation));
                while ((region = FinishFirstUsedRegion(view, region, &returnedRegions)) is not null)
                {
                    int newGeneration = region->PlanGeneration;
                    Debug.Assert(view->IsCompacting == 0 || newGeneration == RegionGeneration(view, region));
                    HeapSegment* nextRegion = region->Next;
                    if (heads[newGeneration] is not null)
                    {
                        Debug.Assert(tails[newGeneration] is not null);
                        tails[newGeneration]->Next = region;
                    }
                    else
                    {
                        heads[newGeneration] = region;
                    }

                    tails[newGeneration] = region;
                    region = nextRegion;
                }
            }

            for (int generation = 0; generation <= view->MaxGeneration; generation++)
            {
                if (tails[generation] is not null)
                {
                    tails[generation]->Next = null;
                }
            }

            if (view->BackgroundSizeAtEndOfMark is not null && previousMaxGenerationTail is not null)
            {
                for (HeapSegment* region = previousMaxGenerationTail->Next; region is not null; region = region->Next)
                {
                    *view->BackgroundSizeAtEndOfMark += (nuint)(region->Allocated - region->Mem);
                }
            }

            int newRegions = SetGenerationRegions(view, heads, tails);
            if ((view->IsCompacting != 0 || view->SpecialSweep != 0) && newRegions > returnedRegions)
            {
                // The plan phase should have made sure that every generation has a region.
                *view->NewRegionsInThreading += newRegions - returnedRegions;
                Debug.Assert(false);
            }
        }

        // The older generation was allocated in up to its allocation region.
        private static unsafe void SetAllocatedOfOlderRegions(ThreadRegionsView* view)
        {
            int generation = view->CondemnedGeneration + 1;
            HeapSegment* lastRegion = view->Generations[generation].AllocationSegment;
            HeapSegment* region = HeapSegmentReadWrite(*GenerationStartSegment(view, generation));
            for (; region is not null; region = region->Next)
            {
                region->Allocated = region->PlanAllocated;
                if (region == lastRegion)
                {
                    break;
                }
            }
        }

        // Returns the regions that end up empty to the free regions, until there is one that doesn't. That one gets
        // its new generation. Returns null if there is none.
        private static unsafe HeapSegment* FinishFirstUsedRegion(
            ThreadRegionsView* view, HeapSegment* region, int* returnedRegions)
        {
            while (region is not null)
            {
                byte* planAllocated = region->PlanAllocated;
                if (region->Mem != (view->IsCompacting != 0 ? planAllocated : region->Allocated))
                {
                    break;
                }

                HeapSegment* emptyRegion = region;
                region = region->Next;
                InternalCalls.RhpGCHeapReturnFreeRegion(view->Heap, emptyRegion);
                (*returnedRegions)++;
            }

            if (region is null)
            {
                return null;
            }

            int generation = RegionGeneration(view, region);
            int newGeneration;
            if (view->IsCompacting != 0)
            {
                byte* planAllocated = region->PlanAllocated;
                newGeneration = region->PlanGeneration;
                Debug.Assert(region->SweptInPlan == 0 || region->Allocated == planAllocated);
                region->Allocated = planAllocated;
            }
            else
            {
                // A special sweep doesn't change generations. Otherwise sweeping promotes all of the regions, which
                // sweeping the handles relies on.
                newGeneration = generation;
                if (view->SpecialSweep == 0 && view->Promotion != 0 && generation < view->MaxGeneration)
                {
                    newGeneration++;
                }

                InternalCalls.RhpGCHeapPlanSetRegionGeneration(view->Heap, region, newGeneration);
            }

            if (generation >= view->MaxGeneration)
            {
                InternalCalls.RhpGCHeapDecommitRegionEnd(view->Heap, region);
            }

            InternalCalls.RhpGCHeapFinishRegion(view->Heap, region, newGeneration);
            return region;
        }

        // Returns the number of regions that generations without any had to get.
        private static unsafe int SetGenerationRegions(
            ThreadRegionsView* view, HeapSegment** heads, HeapSegment** tails)
        {
            int newRegions = 0;
            for (int generation = 0; generation <= view->MaxGeneration; generation++)
            {
                bool isCondemned = generation <= view->CondemnedGeneration;
                if (heads[generation] is null)
                {
                    Debug.Assert(isCondemned);
                    heads[generation] = tails[generation] = InternalCalls.RhpGCHeapGetFreeRegion(view->Heap, generation);
                    if (heads[generation] is null)
                    {
                        InternalCalls.RhpGCHeapPlanFatalError();
                    }

                    newRegions++;
                }

                if (isCondemned)
                {
                    // The read-only regions always come first.
                    HeapSegment* readOnlyTail =
                        view->Generations[generation].TailReadOnlyRegion;
                    if (readOnlyTail is not null)
                    {
                        readOnlyTail->Next = heads[generation];
                    }
                    else
                    {
                        *GenerationStartSegment(view, generation) = heads[generation];
                    }

                    view->Generations[generation].AllocationContext.Pointer = null;
                    view->Generations[generation].AllocationContext.Limit = null;
                    view->Generations[generation].AllocationSegment = heads[generation];
                }

                *GenerationTailRegion(view, generation) = tails[generation];
            }

            return newRegions;
        }

        private static unsafe int RegionGeneration(ThreadRegionsView* view, HeapSegment* region) =>
            region->Generation;

        private static unsafe HeapSegment** GenerationStartSegment(ThreadRegionsView* view, int generation) =>
            &view->Generations[generation].StartSegment;

        private static unsafe HeapSegment** GenerationTailRegion(ThreadRegionsView* view, int generation) =>
            &view->Generations[generation].TailRegion;
    }
}
