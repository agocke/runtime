// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Threading;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // The relocate, compact and sweep phases of a blocking GC. Each GC thread runs these for its own heap.
    internal static partial class RuntimeExports
    {
        // What the GCLOHCompact event says about a heap. Corresponds to etw_loh_compact_info.
        [StructLayout(LayoutKind.Sequential)]
        internal struct LohCompactInfo
        {
            internal uint TimePlan;
            internal uint TimeCompact;
            internal uint TimeRelocate;
            internal nuint TotalReferences;
            internal nuint ZeroReferences;
        }

        // Correspond to gc_join_stage.
        private const int JoinBeginRelocatePhase = 15;
        private const int JoinRelocatePhaseDone = 16;

        // Corresponds to time_relocate in etw_gc_time_info.
        private const int TimeRelocate = 6;

        private const uint SweepResetCapacity = 32;

        // Corresponds to RI_GEN_MASK.
        private const int GenerationInRegionInfoMask = 3;

        // Updates all of the references to the survivors, which didn't move yet. Corresponds to relocate_phase.
        private static unsafe void RelocatePhase(PlanDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            int condemnedGeneration = view->CondemnedGeneration;
            bool isFullGC = condemnedGeneration == MaxGeneration;
            bool isServer = thread->IsServer != 0;
            if (JoinGCThreads(thread, JoinBeginRelocatePhase))
            {
                RunPlanStep(view, PlanStep.BeginRelocation);
                if (state->InformationalEventEnabled != 0)
                {
                    state->GCTimeInfo[TimeRelocate] = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
                }

                RunPlanStep(view, PlanStep.VerifyRegionGenerations);
                RestartGCThreads(thread);
            }

            RelocateSurvivorsView relocation = default;
            RunPlanStep(view, PlanStep.InitializeRelocationView, &relocation);

            RunPlanStep(view, PlanStep.RelocateRoots);
            if (Volatile.Read(ref state->GCBackgroundRunning) != 0)
            {
                RunPlanStep(view, PlanStep.RelocateBackgroundRoots);
            }

            if (isServer)
            {
                // The threads share the cards that are left at the end, so doing the rest first makes up for its imbalance.
                RelocateSurvivorsAndFinalizationData(view, &relocation);
            }

            if (!isFullGC)
            {
                RelocateThroughCardsUnlessDone(view, heap);
            }
            else
            {
                if (heap->LohCompacted != 0)
                {
                    Debug.Assert(state->Settings.CondemnedGeneration == MaxGeneration);
                    RelocateInCompactedLoh(view, &relocation);
                }
                else
                {
                    RelocateInUohGeneration(heap, &relocation, UohStartGeneration);
                }

                RelocateInUohGeneration(heap, &relocation, UohStartGeneration + 1);
            }

            if (!isServer)
            {
                RelocateSurvivorsAndFinalizationData(view, &relocation);
            }
            else if (!isFullGC)
            {
                // Help the other heaps that aren't done.
                for (int i = 0; i < thread->HeapCount; i++)
                {
                    RelocateThroughCardsUnlessDone(view, thread->Heaps[(i + thread->HeapNumber) % thread->HeapCount]);
                }
            }
        }

        private static unsafe void RelocateSurvivorsAndFinalizationData(PlanDriverView* view, RelocateSurvivorsView* relocation)
        {
            RelocateSurvivors(view, relocation);
            RunPlanStep(view, PlanStep.RelocateFinalizationData);
            RunPlanStep(view, PlanStep.RelocateHandles);
        }

        private static unsafe void RelocateThroughCardsUnlessDone(PlanDriverView* view, HeapState* heap)
        {
            // Workstation GC has no other threads that could have done this.
            bool isServer = view->Thread.IsServer != 0;
            if (!isServer || Volatile.Read(ref heap->CardMarkDoneSoh) == 0)
            {
                RunPlanStep(view, PlanStep.RelocateCardsSoh, heap);
                if (isServer)
                {
                    Volatile.Write(ref heap->CardMarkDoneSoh, 1);
                }
            }

            if (!isServer || Volatile.Read(ref heap->CardMarkDoneUoh) == 0)
            {
                RunPlanStep(view, PlanStep.RelocateCardsUoh, heap);
                if (isServer)
                {
                    Volatile.Write(ref heap->CardMarkDoneUoh, 1);
                }
            }
        }

        // Updates the references in the survivors of the condemned generations. Corresponds to relocate_survivors.
        private static unsafe void RelocateSurvivors(PlanDriverView* view, RelocateSurvivorsView* relocation)
        {
            HeapState* heap = view->Thread.Heap;
            ResetPinnedPlugQueue(heap);

            RelocateSurvivorsView survivors = *relocation;
            survivors.MarkStackArray = heap->MarkStackArray;
            survivors.MarkStackBottom = &heap->MarkStackBottom;
            survivors.MarkStackTop = heap->MarkStackTop;
            survivors.OldestPinnedPlug = &heap->OldestPinnedPlug;
            survivors.PlugAndGapSize = PlanPlugAndGapSize;
            survivors.GapRelocationPairSize = (nuint)sizeof(GapRelocationPair);
            survivors.MinimumPrePinObjectSize = (nuint)sizeof(GapRelocationPair) + 3 * (nuint)sizeof(nuint);

            for (int generation = view->CondemnedGeneration; generation >= 0; generation--)
            {
                HeapSegment* region = RelocateInSweptRegions(
                    view, relocation, HeapSegmentReadWrite(GenerationOf(heap, generation)->StartSegment));
                while (region is not null)
                {
                    RelocateSurvivorsInRegion(
                        &survivors,
                        WalkBrickOf(relocation->LowestAddress, region->Mem),
                        WalkBrickOf(relocation->LowestAddress, region->Allocated - 1),
                        region->Allocated);
                    region = RelocateInSweptRegions(view, relocation, region->Next);
                }
            }
        }

        // Updates the references in the regions that the plan phase already swept, up to the next one that will be compacted.
        // Returns this region. Corresponds to relocate_advance_to_non_sip.
        private static unsafe HeapSegment* RelocateInSweptRegions(
            PlanDriverView* view,
            RelocateSurvivorsView* relocation,
            HeapSegment* region)
        {
            for (; region is not null && region->SweptInPlan != 0; region = region->Next)
            {
                // The cards have to be set for references to all younger generations if the region gets older than usual.
                int plannedGeneration = region->PlanGeneration;
                bool isOlderThanPlanned =
                    plannedGeneration > GetPlannedGeneration(&view->Thread.State->Settings, region->Generation);
                RelocateSweptInPlanObjects(
                    relocation,
                    region->Mem,
                    region->Allocated,
                    isOlderThanPlanned ? plannedGeneration : -1,
                    PlanGenerationShift);
            }

            return region;
        }

        // Corresponds to get_plan_gen_num.
        private static unsafe int GetPlannedGeneration(GcMechanisms* settings, int generation) =>
            settings->Promotion != 0 && generation < MaxGeneration ? generation + 1 : generation;

        // Corresponds to relocate_in_uoh_objects.
        private static unsafe void RelocateInUohGeneration(HeapState* heap, RelocateSurvivorsView* relocation, int generation)
        {
            RelocateSurvivorsView objects = *relocation;
            objects.ObjectAlignment = sizeof(long);
            HeapSegment* region = HeapSegmentReadWrite(GenerationOf(heap, generation)->StartSegment);
            for (; region is not null; region = HeapSegmentNextReadWrite(region))
            {
                RelocateUohObjects(&objects, region->Mem, region->Allocated);
            }
        }

        // Corresponds to relocate_in_loh_compact.
        private static unsafe void RelocateInCompactedLoh(PlanDriverView* view, RelocateSurvivorsView* relocation)
        {
            HeapState* heap = view->Thread.Heap;
            GlobalState* state = view->Thread.State;
            bool isTimed = state->InformationalEventEnabled != 0;
            ulong startTime = isTimed ? InternalCalls.RhpGCHeapGetHighPrecisionTimestamp() : 0;
            nuint totalReferences = 0;
            nuint zeroReferences = 0;
            RelocateSurvivorsView objects = *relocation;
            objects.ObjectAlignment = sizeof(long);
            HeapSegment* region = HeapSegmentReadWrite(GenerationOf(heap, UohStartGeneration)->StartSegment);
            for (; region is not null; region = region->Next)
            {
                RelocateMarkedLohObjects(
                    &objects, region->Mem, region->Allocated, &totalReferences, &zeroReferences);
            }

            if (isTimed)
            {
                LohCompactInfo* info = (LohCompactInfo*)state->LohCompactInfo + view->Thread.HeapNumber;
                info->TimeRelocate = GetElapsedTime(startTime);
                info->TotalReferences = totalReferences;
                info->ZeroReferences = zeroReferences;
            }
        }

        private static uint GetElapsedTime(ulong startTime)
        {
            ulong elapsed = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp() - startTime;
            return elapsed < uint.MaxValue ? (uint)elapsed : uint.MaxValue;
        }

        // Moves the survivors to where the plan phase decided. Corresponds to compact_phase.
        private static unsafe void CompactPhase(PlanDriverView* view, bool clearCards)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            int condemnedGeneration = view->CondemnedGeneration;
            if (JoinGCThreads(thread, JoinRelocatePhaseDone))
            {
                if (state->InformationalEventEnabled != 0)
                {
                    ulong* times = state->GCTimeInfo;
                    times[TimeCompact] = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
                    times[TimeRelocate] = times[TimeCompact] - times[TimeRelocate];
                }

                RestartGCThreads(thread);
            }

            if (heap->LohCompacted != 0)
            {
                CompactLoh(view);
            }

            ResetPinnedPlugQueue(heap);

            CompactRegionView initialView = default;
            RunPlanStep(view, PlanStep.InitializeCompactionView, &initialView, condemnedGeneration >= 1 || !clearCards ? 1U : 0U);
            for (int generation = condemnedGeneration; generation >= 0; generation--)
            {
                // The state of the last destination brick carries over from one region of a generation to the next one.
                CompactRegionView compaction = initialView;
                HeapSegment* region = SkipSweptRegions(HeapSegmentReadWrite(GenerationOf(heap, generation)->StartSegment));
                for (; region is not null; region = SkipSweptRegions(region->Next))
                {
                    CompactRegion(
                        &compaction,
                        WalkBrickOf(compaction.LowestAddress, region->Mem),
                        WalkBrickOf(compaction.LowestAddress, region->Allocated - 1),
                        region->Allocated);
                }

                if (compaction.BeforeLastPlug is not null)
                {
                    nuint brick = compaction.CurrentCompactedBrick;
                    byte* brickAddress = CompactionBrickAddress(&compaction, brick);
                    SetBrick(compaction.BrickTable, brick, (nint)(compaction.BeforeLastPlug - brickAddress));
                }
            }

            RecoverSavedPinnedInfo(view);

            for (int generation = 0; generation <= condemnedGeneration + 1 && generation <= MaxGeneration; generation++)
            {
                HeapSegment* region = HeapSegmentReadWrite(GenerationOf(heap, generation)->StartSegment);
                for (; region is not null; region = HeapSegmentNextReadWrite(region))
                {
                    if (region->PlanAllocated > region->Used)
                    {
                        region->Used = region->PlanAllocated;
                    }
                }
            }
        }

        // Corresponds to heap_segment_non_sip.
        private static unsafe HeapSegment* SkipSweptRegions(HeapSegment* region)
        {
            while (region is not null && region->SweptInPlan != 0)
            {
                region = region->Next;
            }

            return region;
        }

        // Corresponds to compact_loh.
        private static unsafe void CompactLoh(PlanDriverView* view)
        {
            HeapState* heap = view->Thread.Heap;
            GlobalState* state = view->Thread.State;
            bool isTimed = state->InformationalEventEnabled != 0;
            ulong startTime = isTimed ? InternalCalls.RhpGCHeapGetHighPrecisionTimestamp() : 0;

            Generation* loh = GenerationOf(heap, UohStartGeneration);
            ClearFreeLists(&loh->FreeListAllocator);
            loh->FreeListSpace = 0;
            loh->FreeObjectSpace = 0;
            heap->LohPinnedQueueBottom = 0;

            CompactRegionView compaction = default;
            RunPlanStep(view, PlanStep.InitializeCompactionView, &compaction, 1);
            ThreadGapView gaps = default;
            nuint paddingSize = RunPlanStep(view, PlanStep.InitializeLohGapView, &gaps);

            HeapSegment* firstRegion = HeapSegmentReadWrite(loh->StartSegment);
            HeapSegment* previousRegion = null;
            HeapSegment* region = firstRegion;
            while (region is not null)
            {
                CompactLohRegion(
                    &compaction,
                    &gaps,
                    region->Mem,
                    region->Allocated,
                    heap->LohPinnedQueue,
                    &heap->LohPinnedQueueBottom,
                    paddingSize);

                HeapSegment* nextRegion = region->Next;
                bool isReadOnly = (region->Flags & HeapSegmentFlagsReadOnly) != 0;
                if (region->PlanAllocated == region->Mem && region != firstRegion && !isReadOnly)
                {
                    // Nothing is left in this region.
                    Debug.Assert(previousRegion is not null);
                    previousRegion->Next = nextRegion;
                    region->Next = heap->FreeableUohSegment;
                    heap->FreeableUohSegment = region;
                    if (region == loh->TailRegion)
                    {
                        Debug.Assert(nextRegion is null);
                        loh->TailRegion = previousRegion;
                    }

                    RunPlanStep(view, PlanStep.VerifyRegions);
                }
                else
                {
                    if (!isReadOnly)
                    {
                        // The end can have moved up to make room for the plan.
                        byte* usedEnd = region->PlanAllocated - sizeof(nuint);
                        if (region->PlanAllocated > region->Allocated && usedEnd > region->Used)
                        {
                            region->Used = usedEnd;
                        }

                        region->Allocated = region->PlanAllocated;
                        RunPlanStep(view, PlanStep.DecommitRegionPages, region);
                    }

                    previousRegion = region;
                }

                region = nextRegion;
            }

            if (isTimed)
            {
                LohCompactInfo* info = (LohCompactInfo*)state->LohCompactInfo + view->Thread.HeapNumber;
                info->TimeCompact = GetElapsedTime(startTime);
            }

            Debug.Assert(heap->LohPinnedQueueBottom == heap->LohPinnedQueueTop);
        }

        // Corresponds to allocator::clear.
        private static unsafe void ClearFreeLists(FreeListAllocator* allocator)
        {
            allocator->FirstBucket.Head = null;
            allocator->FirstBucket.Tail = null;
            for (uint i = 1; i < allocator->BucketCount; i++)
            {
                AllocationList* bucket = &allocator->Buckets[i - 1];
                bucket->Head = null;
                bucket->Tail = null;
            }
        }

        // Makes the queue start with the first pinned plug again.
        private static unsafe void ResetPinnedPlugQueue(HeapState* heap)
        {
            heap->MarkStackBottom = 0;
            heap->OldestPinnedPlug = heap->MarkStackTop == 0 ? null : heap->MarkStackArray[0].First;
        }

        // Writes back the ends of the objects next to the pinned plugs, which the plan phase needed for its own data. If the GC
        // sweeps, this returns how much of the free space in the oldest generation it wrote to.
        // Corresponds to recover_saved_pinned_info.
        private static unsafe nuint RecoverSavedPinnedInfo(PlanDriverView* view)
        {
            HeapState* heap = view->Thread.Heap;
            GlobalState* state = view->Thread.State;
            bool isCompacting = state->Settings.Compaction != 0;
            nuint words = (nuint)(sizeof(GapRelocationPair) / sizeof(nuint));
            nuint recoveredSize = 0;
            for (heap->MarkStackBottom = 0; heap->MarkStackBottom != heap->MarkStackTop; heap->MarkStackBottom++)
            {
                PinnedPlug* entry = &heap->MarkStackArray[heap->MarkStackBottom];
                nuint size = 0;
                if (entry->SavedPrePlugInfo != 0)
                {
                    if (isCompacting)
                    {
                        CopyCompactionMemory(
                            (nuint*)entry->SavedPrePlugInfoRelocationStart, (nuint*)&entry->SavedPrePlugRelocation, words);
                    }
                    else
                    {
                        CopyCompactionMemory(
                            (nuint*)(entry->First - (nint)PlanPlugAndGapSize), (nuint*)&entry->SavedPrePlug, words);
                        size += (nuint)sizeof(GapRelocationPair);
                    }
                }

                if (entry->SavedPostPlugInfo != 0)
                {
                    if (isCompacting)
                    {
                        CopyCompactionMemory(
                            (nuint*)entry->SavedPostPlugInfoStart, (nuint*)&entry->SavedPostPlugRelocation, words);
                    }
                    else
                    {
                        CopyCompactionMemory((nuint*)entry->SavedPostPlugInfoStart, (nuint*)&entry->SavedPostPlug, words);
                        size += (nuint)sizeof(GapRelocationPair);
                    }
                }

                if (size > 0)
                {
                    byte regionInfo =
                        state->MapRegionToGenerationSkewed[(nuint)entry->First >> (int)state->MinSegmentSizeShift];
                    if ((regionInfo & GenerationInRegionInfoMask) == MaxGeneration)
                    {
                        recoveredSize += size;
                    }
                }
            }

            return recoveredSize;
        }

        // Turns the space between the survivors into free objects. Corresponds to make_free_lists.
        private static unsafe void MakeFreeLists(PlanDriverView* view)
        {
            HeapState* heap = view->Thread.Heap;
            GcMechanisms* settings = &view->Thread.State->Settings;
            Debug.Assert(settings->Promotion != 0);
            ResetMemoryRequest* resets = stackalloc ResetMemoryRequest[(int)SweepResetCapacity];
            for (int generation = view->CondemnedGeneration; generation >= 0; generation--)
            {
                int freeListGeneration = heap->SpecialSweep != 0 ? generation : GetPlannedGeneration(settings, generation);
                ThreadGapView gaps = view->Plugs->Start->Generations[freeListGeneration];
                if (freeListGeneration == MaxGeneration)
                {
                    gaps.Resets = resets;
                    gaps.ResetCapacity = SweepResetCapacity;
                }

                HeapSegment* region = SkipSweptRegions(HeapSegmentReadWrite(GenerationOf(heap, generation)->StartSegment));
                for (; region is not null; region = SkipSweptRegions(region->Next))
                {
                    nuint brick = WalkBrickOf(gaps.LowestAddress, region->Mem);
                    nuint endBrick = WalkBrickOf(gaps.LowestAddress, region->Allocated - 1);

                    // This returns early, at the brick to resume from, when there's no room for more requests.
                    while (brick <= endBrick)
                    {
                        brick = MakeFreeListsInRegion(&gaps, brick, endBrick);
                        for (uint i = 0; i < gaps.ResetCount; i++)
                        {
                            InternalCalls.RhpGCHeapPlanResetMemory((byte*)heap, resets[i].Address, resets[i].Size);
                        }

                        gaps.ResetCount = 0;
                    }
                }
            }

            RunPlanStep(view, PlanStep.ThreadSweptRegions);
            heap->EphemeralHeapSegment = GenerationOf(heap, 0)->StartSegment;
            heap->AllocAllocated = heap->EphemeralHeapSegment->Allocated;
        }

        // There's nothing in gen0 that gen1 could refer to if everything was promoted. Corresponds to clear_gen1_cards.
        private static unsafe void ClearGen1Cards(PlanDriverView* view)
        {
            HeapState* heap = view->Thread.Heap;
            GcMechanisms* settings = &view->Thread.State->Settings;
            if (settings->Demotion != 0 || settings->Promotion == 0)
            {
                return;
            }

            for (HeapSegment* region = GenerationOf(heap, 1)->StartSegment; region is not null; region = region->Next)
            {
                byte* start = region->Mem - (nint)view->Plugs->RegionStartOffset;
                ClearCards(heap->CardTable, CardOf(start + (nint)(WalkCardSize - 1)), CardOf(region->Reserved));
            }

            Debug.Assert(heap->EphemeralHeapSegment->Allocated == heap->EphemeralHeapSegment->Mem);
        }
    }
}
