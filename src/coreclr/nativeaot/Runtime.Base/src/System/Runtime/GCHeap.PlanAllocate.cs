// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // Finds the new addresses of plugs that stay in the condemned generations.
    internal static partial class RuntimeExports
    {
        // The ephemeral plugs that move together get this long before there is padding again.
        private const nint DesiredPlugLength = 1000;

        private static unsafe byte* AllocateInCondemnedGenerations(
            PlanPlugsView* view,
            PlanPlugsState* state,
            byte* oldAddress,
            nuint size,
            byte* nextPinnedPlug,
            out bool convertToPinned)
        {
            convertToPinned = false;
            int fromGeneration = state->OldGeneration;
            int toGeneration = fromGeneration;
            if (fromGeneration != view->MaxGeneration && view->Promotion != 0)
            {
                toGeneration++;
                view->GenerationTable[toGeneration].CondemnedAllocated += size;
                view->GenerationTable[toGeneration].AllocationSize += size;
            }

            // Plugs in the ephemeral generations get padding, so that they can be moved separately later on.
            nuint paddingSize = view->AlignedMinObjectSize;
            bool padFront = toGeneration != view->MaxGeneration && size + paddingSize <= view->MaximumPaddedPlugSize;

            byte** allocationPointer = &view->ConsingGeneration->AllocationContext.Pointer;
            byte** allocationLimit = &view->ConsingGeneration->AllocationContext.Limit;
            byte** contextStart = &view->ConsingGeneration->AllocationContextStartRegion;
            while (true)
            {
                HeapSegment* region = GetNextAllocationRegion(view);
                byte** planAllocated = RegionPlanAllocated(view, region);
                if (PlugFits(view, size, *allocationPointer, *allocationLimit, padFront, *allocationLimit != *planAllocated))
                {
                    break;
                }

                bool hasPins = *view->MarkStackBottom != *view->MarkStackTop;
                if (hasPins && *allocationLimit == OldestPinnedPlug(view))
                {
                    AllocateAfterPinnedPlug(view, region, *planAllocated, toGeneration);
                    continue;
                }

                if (*allocationLimit != *planAllocated)
                {
                    *allocationLimit = *planAllocated;
                }
                else if (*planAllocated != region->Committed)
                {
                    *planAllocated = region->Committed;
                    *allocationLimit = *planAllocated;
                }
                else if (PlugFits(view, size, *allocationPointer, region->Reserved, padFront, padTail: true) &&
                    InternalCalls.RhpGCHeapPlanGrowSegment(
                        view->Heap,
                        region,
                        *allocationPointer + (nint)(size + (padFront ? paddingSize : 0))) != 0)
                {
                    *planAllocated = region->Committed;
                    *allocationLimit = *planAllocated;
                }
                else
                {
                    // All the pinned plugs of this region must have been consumed.
                    if (hasPins &&
                        OldestPinnedPlug(view) < region->Allocated &&
                        OldestPinnedPlug(view) >= *allocationPointer)
                    {
                        InternalCalls.RhpGCHeapPlanFatalError();
                    }

                    Debug.Assert(*allocationPointer >= region->Mem && *allocationPointer <= region->Committed);
                    *planAllocated = *allocationPointer;
                    InternalCalls.RhpGCHeapPlanSetRegionGeneration(view->Heap, region, toGeneration);

                    HeapSegment* nextRegion = region->Next;
                    int regionGeneration = RegionGeneration(view, region);
                    if (nextRegion is null && regionGeneration > 0)
                    {
                        nextRegion = PlanGenerationStart(view, regionGeneration - 1);
                    }

                    Debug.Assert(nextRegion is not null);
                    InitializeAllocationContext(view, nextRegion);
                }

                LimitAllocationToNextPin(view);
            }

            byte* result = *allocationPointer;
            nuint padding = 0;
            nint contextLength = (nint)(result - *contextStart);
            if (padFront && (contextLength == 0 || contextLength >= DesiredPlugLength))
            {
                nint distance = (nint)(oldAddress - result);
                if (distance != 0)
                {
                    if (distance > 0 && distance < (nint)paddingSize)
                    {
                        InternalCalls.RhpGCHeapPlanFatalError();
                    }

                    padding = paddingSize;
                    *(nuint*)oldAddress |= PlanMarkedBit;
                }
            }

            if (nextPinnedPlug is not null &&
                padding != 0 &&
                *AllocationRegion(view) == state->Region)
            {
                // If the free space before the pinned plug would be too small for an object, don't move the plug.
                nint distanceToNextPin = (nint)(nextPinnedPlug - (result + (nint)(size + padding)));
                Debug.Assert(distanceToNextPin >= 0);
                if (distanceToNextPin >= 0 && distanceToNextPin < (nint)paddingSize)
                {
                    *(nuint*)oldAddress &= ~PlanMarkedBit;
                    convertToPinned = true;
                    return null;
                }
            }

            if (padding != 0)
            {
                *contextStart = result;
                view->GenerationTable[toGeneration].FreeObjectSpace += padding;
            }

            *allocationPointer = result + (nint)(size + padding);
            Debug.Assert(*allocationPointer <= *allocationLimit);
            return result + (nint)padding;
        }

        private static unsafe bool PlugFits(
            PlanPlugsView* view, nuint size, byte* pointer, byte* limit, bool padFront, bool padTail)
        {
            if (padFront)
            {
                pointer += (nint)view->AlignedMinObjectSize;
            }

            if (limit < pointer)
            {
                return false;
            }

            // Without padding in front the plug can also fill the space exactly.
            nuint available = (nuint)(limit - pointer);
            return available >= size + (padTail ? view->AlignedMinObjectSize : 0) || (!padFront && available == size);
        }

        // Skips regions that were swept in plan.
        private static unsafe HeapSegment* GetNextAllocationRegion(PlanPlugsView* view)
        {
            HeapSegment* currentRegion = *AllocationRegion(view);
            HeapSegment* region = currentRegion;
            int generation = RegionGeneration(view, currentRegion);
            while (true)
            {
                region = SkipSweptInPlanRegions(view, region);
                if (region is not null)
                {
                    break;
                }

                Debug.Assert(generation > 0);
                region = PlanGenerationStart(view, --generation);
            }

            if (region != currentRegion)
            {
                InitializeAllocationContext(view, region);
            }

            return region;
        }

        private static unsafe void InitializeAllocationContext(PlanPlugsView* view, HeapSegment* region)
        {
            *AllocationRegion(view) = region;
            view->ConsingGeneration->AllocationContext.Pointer = region->Mem;
            view->ConsingGeneration->AllocationContext.Limit = region->Mem;
            view->ConsingGeneration->AllocationContextStartRegion = region->Mem;
        }

        // Skips the pinned plug that the allocation context ends at.
        private static unsafe void AllocateAfterPinnedPlug(
            PlanPlugsView* view, HeapSegment* region, byte* planAllocated, int toGeneration)
        {
            Debug.Assert(InRangeForSegment(OldestPinnedPlug(view), region));
            nuint plugLength = SkipPinnedPlug(view, out nuint freeSize);
            if (toGeneration == 0)
            {
                AddPlannedGen0FreeSpace(view, freeSize);
            }

            byte* plugEnd = view->ConsingGeneration->AllocationContext.Pointer;
            view->ConsingGeneration->AllocationContextStartRegion = plugEnd;
            view->ConsingGeneration->AllocationContext.Limit = planAllocated;
            LimitAllocationToNextPin(view);
            AttributePinnedAllocation(view, RegionGeneration(view, region), toGeneration, plugLength);
        }

        // Ends the allocation context at the oldest pinned plug if that is in it.
        private static unsafe void LimitAllocationToNextPin(PlanPlugsView* view)
        {
            if (*view->MarkStackBottom == *view->MarkStackTop)
            {
                return;
            }

            byte* plug = OldestPinnedPlug(view);
            byte** limit = &view->ConsingGeneration->AllocationContext.Limit;
            byte* pointer = view->ConsingGeneration->AllocationContext.Pointer;
            if (plug >= pointer && plug < *limit)
            {
                *limit = plug;
            }
            else
            {
                Debug.Assert(plug >= pointer ||
                    plug < (*AllocationRegion(view))->Mem);
            }
        }

        private static unsafe byte* OldestPinnedPlug(PlanPlugsView* view) =>
            PinnedPlugEntry(view, *view->MarkStackBottom)->First;

        private static unsafe int RegionGeneration(PlanPlugsView* view, HeapSegment* region) =>
            region->Generation;

        private static unsafe HeapSegment* PlanGenerationStart(PlanPlugsView* view, int generation) =>
            view->GenerationTable[generation].StartSegment;
    }
}
