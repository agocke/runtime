// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Decides which generations the regions of the condemned generations end up in.
    internal static partial class RuntimeExports
    {
        // A region with a pinned plug this long is not demoted.
        private const nuint DemotionPlugLengthThreshold = 6 * 1024 * 1024;

        private static unsafe void FinishPlanGeneration(
            PlanPlugsView* view, int planGeneration, int nextPlanGeneration, bool isLastGeneration)
        {
            if (nextPlanGeneration >= 0)
            {
                ProcessLastUnpinnedRegion(view, planGeneration, nextPlanGeneration);
            }

            if (isLastGeneration)
            {
                ProcessRemainingRegions(view, nextPlanGeneration);
            }
        }

        // Generations can't share a region. So if the planned generation changes, this skips the rest of the
        // pinned plugs in the region that is allocated in and continues in another one.
        private static unsafe void ProcessLastUnpinnedRegion(PlanPlugsView* view, int planGeneration, int nextPlanGeneration)
        {
            HeapSegmentPrefix* region = *AllocationRegion(view);
            byte* pointer = *ConsingField(view, view->OffsetGenerationAllocationPointer);
            Debug.Assert(pointer >= region->Mem && pointer <= region->Reserved);

            // An unused region can be used for the next generation.
            if (planGeneration == nextPlanGeneration || pointer == region->Mem)
            {
                return;
            }

            SkipPinsInAllocationRegion(view, planGeneration);
            HeapSegmentPrefix* nextRegion = NextRegionToPlan(view, region);
            if (nextRegion is null)
            {
                Debug.Assert(view->Promotion != 0 && nextPlanGeneration == 0);
                nextRegion = InternalCalls.RhpGCHeapPlanGetNewRegion(view->Heap, 0);
                if (nextRegion is null)
                {
                    // There is no region for gen0, so this GC can't compact.
                    *view->SpecialSweep = 1;
                    return;
                }

                view->RegionsPerGeneration[0]++;
                (*view->NewGen0RegionsInPlugPlanning)++;
            }

            InitializeAllocationContext(view, nextRegion);
        }

        private static unsafe void SkipPinsInAllocationRegion(PlanPlugsView* view, int planGeneration)
        {
            HeapSegmentPrefix* region = *AllocationRegion(view);
            byte** pointer = ConsingField(view, view->OffsetGenerationAllocationPointer);
            nuint skippedLength = 0;
            while (*view->MarkStackBottom != *view->MarkStackTop)
            {
                byte* plug = OldestPinnedPlug(view);
                if (plug < *pointer || plug >= region->Allocated)
                {
                    break;
                }

                skippedLength += SkipPinnedPlug(view, out _);
            }

            AttributePinnedAllocation(view, RegionGeneration(view, region), planGeneration, skippedLength);
            if (!IsSweptInPlan(view, region))
            {
                InternalCalls.RhpGCHeapPlanSetRegionGeneration(view->Heap, region, planGeneration);
            }

            *RegionPlanAllocated(view, region) = *pointer;
        }

        // Handles the regions that nothing was allocated in. They get demoted to gen0 unless too much would be.
        private static unsafe void ProcessRemainingRegions(PlanPlugsView* view, int planGeneration)
        {
            Debug.Assert(planGeneration == 0 || (view->Promotion == 0 && planGeneration == -1));
            Debug.Assert(*view->SpecialSweep == 0 || *view->MarkStackBottom == *view->MarkStackTop);

            byte** pointer = ConsingField(view, view->OffsetGenerationAllocationPointer);
            if (planGeneration == -1)
            {
                planGeneration = 0;
                HeapSegmentPrefix* region = *AllocationRegion(view);
                if (*pointer > region->Mem)
                {
                    SkipPinsInAllocationRegion(view, planGeneration);
                    HeapSegmentPrefix* nextRegion = NextRegionToPlan(view, region);
                    if (nextRegion is not null)
                    {
                        InitializeAllocationContext(view, nextRegion);
                    }
                    else
                    {
                        Debug.Assert(*view->MarkStackBottom == *view->MarkStackTop);
                        *AllocationRegion(view) = null;
                        *pointer = null;
                        *ConsingField(view, view->OffsetGenerationAllocationLimit) = null;
                    }
                }
            }

            // The region to allocate in may have been swept after it was chosen. Nothing is allocated in it then.
            HeapSegmentPrefix* allocationRegion = *AllocationRegion(view);
            if (allocationRegion is not null && IsSweptInPlan(view, allocationRegion))
            {
                Debug.Assert(*pointer == allocationRegion->Mem);
                allocationRegion = NextRegionToPlan(view, allocationRegion);
                if (allocationRegion is not null)
                {
                    InitializeAllocationContext(view, allocationRegion);
                }
                else
                {
                    Debug.Assert(*view->MarkStackBottom == *view->MarkStackTop);
                    *AllocationRegion(view) = null;
                    *pointer = null;
                    *ConsingField(view, view->OffsetGenerationAllocationLimit) = null;
                }
            }

            bool promoteGen1Pins = view->DecidePromoteGen1Pins != 0 && ShouldPromoteGen1Pins(view);
            *view->OldestPinnedCompactBeforeAdvance =
                *PlanGenerationField(view, view->MaxGeneration, view->OffsetGenerationPinnedCompactSize);

            int emptyRegions = 0;
            bool hasLargePin = false;
            while (*view->MarkStackBottom != *view->MarkStackTop)
            {
                byte* plug = OldestPinnedPlug(view);
                HeapSegmentPrefix* region = *AllocationRegion(view);
                while (plug < *pointer || plug >= region->Allocated)
                {
                    Debug.Assert(plug < region->Mem || plug > region->Reserved);
                    Debug.Assert(*pointer >= region->Mem && *pointer <= region->Committed);
                    Debug.Assert(!IsSweptInPlan(view, region));

                    *RegionPlanAllocated(view, region) = *pointer;
                    DecideOnDemotion(view, region, &emptyRegions, promoteGen1Pins, hasLargePin);
                    region = NextRegionToPlan(view, region);
                    Debug.Assert(region is not null);
                    hasLargePin = false;
                    *AllocationRegion(view) = region;
                    *pointer = region->Mem;
                }

                nuint plugLength = SkipPinnedPlug(view, out nuint freeSize);
                hasLargePin |= plugLength >= DemotionPlugLengthThreshold;
                AddPlannedGen0FreeSpace(view, freeSize);
                *ConsingField(view, view->OffsetGenerationAllocationLimit) = *pointer;
            }

            HeapSegmentPrefix* currentRegion = *AllocationRegion(view);
            if (*view->SpecialSweep != 0)
            {
                Debug.Assert(currentRegion is null || HeapSegmentNextReadWrite(currentRegion) is null);
                return;
            }

            if (currentRegion is not null)
            {
                DecideOnDemotion(view, currentRegion, &emptyRegions, promoteGen1Pins, hasLargePin);
                *RegionPlanAllocated(view, currentRegion) = *pointer;

                // None of the regions after this one have pinned plugs, so they will be empty.
                int regionGeneration = RegionGeneration(view, currentRegion);
                HeapSegmentPrefix* region = currentRegion->Next;
                while (true)
                {
                    region = SkipSweptInPlanRegions(view, region);
                    if (region is not null)
                    {
                        InternalCalls.RhpGCHeapPlanSetRegionGeneration(view->Heap, region, planGeneration);
                        emptyRegions++;
                        *RegionPlanAllocated(view, region) = region->Mem;
                        region = region->Next;
                    }

                    if (region is null)
                    {
                        if (regionGeneration == 0)
                        {
                            break;
                        }

                        region = PlanGenerationStart(view, --regionGeneration);
                    }
                }
            }

            GetMissingRegions(view, emptyRegions);
        }

        // Every generation needs a region. The empty ones can be used for that, and otherwise get new ones.
        private static unsafe void GetMissingRegions(PlanPlugsView* view, int emptyRegions)
        {
            Debug.Assert(view->PlannedRegionsPerGeneration[0] >= emptyRegions);
            int neededRegions = 0;
            for (int generation = view->CondemnedGeneration; generation >= 0; generation--)
            {
                int plannedRegions = view->PlannedRegionsPerGeneration[generation];
                if (plannedRegions - (generation == 0 ? emptyRegions : 0) == 0)
                {
                    neededRegions++;
                }
            }

            for (neededRegions -= emptyRegions; neededRegions > 0; neededRegions--)
            {
                if (InternalCalls.RhpGCHeapPlanGetNewRegion(view->Heap, 0) is null)
                {
                    *view->SpecialSweep = 1;
                    return;
                }

                (*view->NewRegionsInRemainingRegions)++;
            }
        }

        // Promotes the pinned plugs of gen1 if they take up a big part of their regions and of what survived.
        private static unsafe bool ShouldPromoteGen1Pins(PlanPlugsView* view)
        {
            nuint pinnedSize = 0;
            nuint totalSize = 0;
            for (HeapSegmentPrefix* region = *AllocationRegion(view); region is not null; region = region->Next)
            {
                int generation = RegionGeneration(view, region);
                if (generation == 0)
                {
                    break;
                }

                Debug.Assert(generation == view->MaxGeneration - 1);
                if (!IsSweptInPlan(view, region))
                {
                    pinnedSize += (nuint)RegionPinnedSurvived(view, region);
                    totalSize += (nuint)(region->Reserved - region->Mem) + view->RegionStartOffset;
                }
            }

            nuint survivedSize = *DynamicDataField(view, view->MaxGeneration - 1, view->OffsetSurvivedSize);
            if (totalSize == 0 || survivedSize == 0)
            {
                return false;
            }

            float fragmentationRatio = (float)pinnedSize / (float)totalSize;
            float survivalRatio = (float)pinnedSize / (float)survivedSize;
            return fragmentationRatio > 0.15 && survivalRatio > 0.30;
        }

        private static unsafe void DecideOnDemotion(
            PlanPlugsView* view, HeapSegmentPrefix* region, int* emptyRegions, bool promoteGen1Pins, bool hasLargePin)
        {
            int generation = RegionGeneration(view, region);
            int pinnedSurvived = RegionPinnedSurvived(view, region);
            int newGeneration = 0;
            if (pinnedSurvived == 0)
            {
                (*emptyRegions)++;
            }
            else
            {
                if (hasLargePin || (promoteGen1Pins && generation == view->MaxGeneration - 1))
                {
                    newGeneration = view->Promotion != 0 && generation < view->MaxGeneration ? generation + 1 : generation;
                }

                AttributePinnedAllocation(view, generation, newGeneration, (nuint)pinnedSurvived);
            }

            InternalCalls.RhpGCHeapPlanSetRegionGeneration(view->Heap, region, newGeneration);
        }

        // Pinned plugs count as allocated in the generation they end up in.
        private static unsafe void AttributePinnedAllocation(
            PlanPlugsView* view, int fromGeneration, int toGeneration, nuint length)
        {
            if (fromGeneration == view->MaxGeneration || view->Promotion == 0)
            {
                return;
            }

            *PlanGenerationField(view, fromGeneration + 1, view->OffsetGenerationPinnedSweepSize) += length;
            if (fromGeneration < toGeneration)
            {
                *PlanGenerationField(view, toGeneration, view->OffsetGenerationPinnedCompactSize) += length;
            }
        }

        // Dequeues the oldest pinned plug and moves the allocation pointer behind it. From then on the entry has
        // the size of the free space in front of the plug.
        private static unsafe nuint SkipPinnedPlug(PlanPlugsView* view, out nuint freeSize)
        {
            byte** pointer = ConsingField(view, view->OffsetGenerationAllocationPointer);
            byte* entry = PinnedPlugEntry(view, (*view->MarkStackBottom)++);
            byte* plug = *(byte**)(entry + (nint)view->OffsetMarkFirst);
            nuint* entryLength = (nuint*)(entry + (nint)view->OffsetMarkLength);
            nuint plugLength = *entryLength;

            freeSize = (nuint)(plug - *pointer);
            Debug.Assert(freeSize == 0 || freeSize >= view->AlignedMinObjectSize);
            *entryLength = freeSize;
            *(byte**)(entry + (nint)view->OffsetMarkContextStartRegion) = *pointer;
            *pointer = plug + (nint)plugLength;
            return plugLength;
        }

        private static unsafe void AddPlannedGen0FreeSpace(PlanPlugsView* view, nuint freeSize)
        {
            *view->Gen0PinnedFreeSpace += freeSize;
            if (freeSize >= view->Gen0LargeChunkSize)
            {
                *view->Gen0LargeChunkFound = 1;
            }
        }

        private static unsafe HeapSegmentPrefix* NextRegionToPlan(PlanPlugsView* view, HeapSegmentPrefix* region) =>
            FirstRegionToPlan(view, region->Next, RegionGeneration(view, region));

        // Finds the first region from this one on that isn't swept. Continues with the next younger generation at
        // the end of a generation.
        private static unsafe HeapSegmentPrefix* FirstRegionToPlan(
            PlanPlugsView* view, HeapSegmentPrefix* region, int generation)
        {
            region = SkipSweptInPlanRegions(view, region);
            while (region is null && generation > 0)
            {
                region = SkipSweptInPlanRegions(view, PlanGenerationStart(view, --generation));
            }

            return region;
        }

        private static unsafe HeapSegmentPrefix* SkipSweptInPlanRegions(PlanPlugsView* view, HeapSegmentPrefix* region)
        {
            while (region is not null && IsSweptInPlan(view, region))
            {
                region = region->Next;
            }

            return region;
        }

        private static unsafe bool IsSweptInPlan(PlanPlugsView* view, HeapSegmentPrefix* region) =>
            *((byte*)region + (nint)view->OffsetRegionSweptInPlan) != 0;

        private static unsafe int RegionPinnedSurvived(PlanPlugsView* view, HeapSegmentPrefix* region) =>
            *(int*)((byte*)region + (nint)view->OffsetRegionPinnedSurvived);

        private static unsafe byte** RegionPlanAllocated(PlanPlugsView* view, HeapSegmentPrefix* region) =>
            (byte**)((byte*)region + (nint)view->OffsetRegionPlanAllocated);

        private static unsafe HeapSegmentPrefix** AllocationRegion(PlanPlugsView* view) =>
            (HeapSegmentPrefix**)ConsingField(view, view->OffsetGenerationAllocationSegment);
    }
}
