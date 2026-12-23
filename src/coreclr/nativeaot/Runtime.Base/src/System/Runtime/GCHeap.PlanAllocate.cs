// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;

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
                *PlanGenerationField(view, toGeneration, view->OffsetGenerationCondemnedAllocated) += size;
                *PlanGenerationField(view, toGeneration, view->OffsetGenerationAllocationSize) += size;
            }

            // Plugs in the ephemeral generations get padding, so that they can be moved separately later on.
            nuint paddingSize = view->AlignedMinObjectSize;
            bool padFront = toGeneration != view->MaxGeneration && size + paddingSize <= view->MaximumPaddedPlugSize;

            byte** allocationPointer = ConsingField(view, view->OffsetGenerationAllocationPointer);
            byte** allocationLimit = ConsingField(view, view->OffsetGenerationAllocationLimit);
            byte** contextStart = ConsingField(view, view->OffsetGenerationContextStartRegion);
            while (true)
            {
                HeapSegmentPrefix* region = GetNextAllocationRegion(view);
                byte** planAllocated = (byte**)((byte*)region + (nint)view->OffsetRegionPlanAllocated);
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

                    HeapSegmentPrefix* nextRegion = region->Next;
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
                *(HeapSegmentPrefix**)ConsingField(view, view->OffsetGenerationAllocationSegment) == state->Region)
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
                *PlanGenerationField(view, toGeneration, view->OffsetGenerationFreeObjectSpace) += padding;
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
        private static unsafe HeapSegmentPrefix* GetNextAllocationRegion(PlanPlugsView* view)
        {
            HeapSegmentPrefix* currentRegion =
                *(HeapSegmentPrefix**)ConsingField(view, view->OffsetGenerationAllocationSegment);
            HeapSegmentPrefix* region = currentRegion;
            int generation = RegionGeneration(view, currentRegion);
            while (true)
            {
                while (region is not null && *((byte*)region + (nint)view->OffsetRegionSweptInPlan) != 0)
                {
                    region = region->Next;
                }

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

        private static unsafe void InitializeAllocationContext(PlanPlugsView* view, HeapSegmentPrefix* region)
        {
            *(HeapSegmentPrefix**)ConsingField(view, view->OffsetGenerationAllocationSegment) = region;
            *ConsingField(view, view->OffsetGenerationAllocationPointer) = region->Mem;
            *ConsingField(view, view->OffsetGenerationAllocationLimit) = region->Mem;
            *ConsingField(view, view->OffsetGenerationContextStartRegion) = region->Mem;
        }

        // Skips the pinned plug that the allocation context ends at.
        private static unsafe void AllocateAfterPinnedPlug(
            PlanPlugsView* view, HeapSegmentPrefix* region, byte* planAllocated, int toGeneration)
        {
            byte* entry = PinnedPlugEntry(view, (*view->MarkStackBottom)++);
            byte* plug = *(byte**)(entry + (nint)view->OffsetMarkFirst);
            nuint* entryLength = (nuint*)(entry + (nint)view->OffsetMarkLength);
            nuint plugLength = *entryLength;

            // From here on the entry has the size of the free space in front of the plug.
            byte* freeStart = *ConsingField(view, view->OffsetGenerationAllocationPointer);
            nuint freeSize = (nuint)(plug - freeStart);
            Debug.Assert(freeSize == 0 || freeSize >= view->AlignedMinObjectSize);
            *entryLength = freeSize;
            *(byte**)(entry + (nint)view->OffsetMarkContextStartRegion) = freeStart;
            if (toGeneration == 0)
            {
                *view->Gen0PinnedFreeSpace += freeSize;
                if (*view->Gen0LargeChunkFound == 0 && freeSize >= view->Gen0LargeChunkSize)
                {
                    *view->Gen0LargeChunkFound = 1;
                }
            }

            byte* plugEnd = plug + (nint)plugLength;
            *ConsingField(view, view->OffsetGenerationAllocationPointer) = plugEnd;
            *ConsingField(view, view->OffsetGenerationContextStartRegion) = plugEnd;
            *ConsingField(view, view->OffsetGenerationAllocationLimit) = planAllocated;
            LimitAllocationToNextPin(view);

            // The pinned plug counts as allocated in the generation it ends up in.
            Debug.Assert(InRangeForSegment(plug, region));
            int fromGeneration = RegionGeneration(view, region);
            if (fromGeneration != view->MaxGeneration && view->Promotion != 0)
            {
                *PlanGenerationField(view, fromGeneration + 1, view->OffsetGenerationPinnedSweepSize) += plugLength;
                if (fromGeneration < toGeneration)
                {
                    *PlanGenerationField(view, toGeneration, view->OffsetGenerationPinnedCompactSize) += plugLength;
                }
            }
        }

        // Ends the allocation context at the oldest pinned plug if that is in it.
        private static unsafe void LimitAllocationToNextPin(PlanPlugsView* view)
        {
            if (*view->MarkStackBottom == *view->MarkStackTop)
            {
                return;
            }

            byte* plug = OldestPinnedPlug(view);
            byte** limit = ConsingField(view, view->OffsetGenerationAllocationLimit);
            byte* pointer = *ConsingField(view, view->OffsetGenerationAllocationPointer);
            if (plug >= pointer && plug < *limit)
            {
                *limit = plug;
            }
            else
            {
                Debug.Assert(plug >= pointer ||
                    plug < (*(HeapSegmentPrefix**)ConsingField(view, view->OffsetGenerationAllocationSegment))->Mem);
            }
        }

        private static unsafe byte* OldestPinnedPlug(PlanPlugsView* view) =>
            *(byte**)(PinnedPlugEntry(view, *view->MarkStackBottom) + (nint)view->OffsetMarkFirst);

        private static unsafe int RegionGeneration(PlanPlugsView* view, HeapSegmentPrefix* region) =>
            *((byte*)region + (nint)view->OffsetRegionGenerationNumber);

        private static unsafe HeapSegmentPrefix* PlanGenerationStart(PlanPlugsView* view, int generation) =>
            *(HeapSegmentPrefix**)PlanGenerationField(view, generation, view->OffsetGenerationStartSegment);

        private static unsafe nuint* PlanGenerationField(PlanPlugsView* view, int generation, nuint offset) =>
            (nuint*)(GenerationAddress(view->GenerationTable, view->GenerationSize, generation) + (nint)offset);
    }
}
