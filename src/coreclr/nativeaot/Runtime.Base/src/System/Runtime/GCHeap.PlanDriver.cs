// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct PlanDriverView
        {
            internal GCThreadView Thread;
            // PlanStep.InitializeViews fills these.
            internal PlanPlugsView* Plugs;
            // Counts the full GCs that compacted.
            internal nuint* FullCompactingGCCount;
            internal int CondemnedGeneration;
        }

        // The parts of the plan phase that are still native. Corresponds to plan_step in gcpriv.h.
        private enum PlanStep
        {
            SortMarkList = 0,
            IsOnlyCondemnedForCards = 1,
            InitializeViews = 2,
            RecordMarkListUsed = 3,
            RecordCompactionReason = 4,
            DecideOnCompacting = 5,
            WalkUohSurvivors = 6,
            SweepUohObjects = 7,
            FreeLohPinnedQueue = 8,
            PlanLoh = 9,
            FireBucketInfo = 10,
            WalkSurvivors = 11,
            Relocate = 12,
            Compact = 13,
            FixGenerationBounds = 14,
            VerifyCommittedBytes = 15,
            UpdateFinalizerGenerations = 16,
            GrantPromotions = 17,
            Demote = 18,
            ClearGen1Cards = 19,
            MakeFreeLists = 20,
            RecoverSavedPinnedInfo = 21,
            VerifyRegionGenerations = 22,
            LogGenerations = 23,
        }

        // Correspond to gc_join_stage.
        private const int JoinDecideOnCompaction = 11;
        private const int JoinAdjustHandleAgeCompact = 13;
        private const int JoinAdjustHandleAgeSweep = 14;

        // Correspond to etw_gc_time_info.
        private const int TimeSweep = 6;
        private const int TimeCompact = 7;

        // Correspond to gc_heap_compact_reason.
        private const int CompactLohForced = 3;
        private const int CompactFragmentedGen0 = 6;
        private const int CompactHighMemoryLoad = 7;

        // policy_expand
        private const int ExpandPolicy = 2;

        // Decides where the survivors go, and then compacts or sweeps the condemned generations. Each GC thread calls this.
        // Corresponds to plan_phase.
        [RuntimeExport("RhpGCHeapRunPlanPhase")]
        internal static unsafe void RhpGCHeapRunPlanPhase(PlanDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            GcMechanisms* settings = &state->Settings;
            int condemnedGeneration = view->CondemnedGeneration;
            bool isFullGC = condemnedGeneration == MaxGeneration;
            Debug.Assert(settings->Concurrent == 0);

            bool useMarkList = !isFullGC && heap->MarkListIndex <= heap->MarkListEnd;
            if (useMarkList)
            {
                if (thread->IsServer == 0)
                {
                    // Server GC did this in the mark phase.
                    RunPlanStep(view, PlanStep.SortMarkList);
                }

                RunPlanStep(view, PlanStep.RecordMarkListUsed);
            }

            byte* firstCondemnedAddress =
                HeapSegmentReadWrite(GenerationOf(heap, condemnedGeneration)->StartSegment)->Mem;

            // Normally the pins that are left after planning are always demoted. But a gen1 GC that is only done because of the
            // cards has to decide whether to promote these pins from gen1.
            heap->DecidePromoteGen1Pins = settings->Promotion != 0 &&
                settings->CondemnedGeneration == MaxGeneration - 1 &&
                RunPlanStep(view, PlanStep.IsOnlyCondemnedForCards) != 0 ? 1 : 0;

            heap->Gen2RemovedNoUndo = 0;
            heap->SavedPinnedPlugIndex = ~(nuint)0;
            RunPlanStep(view, PlanStep.InitializeViews, view->Plugs, useMarkList ? 1U : 0U);
            PlanPlugs(view->Plugs);
            RunPlanStep(view, PlanStep.LogGenerations);

            nuint fragmentation = GetPlannedFragmentation(heap, condemnedGeneration);
            bool shouldCompact;
            bool shouldExpand = false;
            if (settings->Concurrent == 0 &&
                heap->SpecialSweep == 0 &&
                state->ProvisionalModeTriggered == 0 &&
                !isFullGC &&
                (settings->Gen0ReductionCount > 0 || settings->EntryMemoryLoad >= 95))
            {
                shouldCompact = true;
                RunPlanStep(
                    view,
                    PlanStep.RecordCompactionReason,
                    null,
                    settings->Gen0ReductionCount > 0 ? (nuint)CompactFragmentedGen0 : (nuint)CompactHighMemoryLoad);
            }
            else
            {
                nuint decision = RunPlanStep(view, PlanStep.DecideOnCompacting, null, fragmentation);
                shouldCompact = (decision & 1) != 0;
                shouldExpand = (decision & 2) != 0;
            }

            if (isFullGC)
            {
                if (settings->LohCompaction != 0)
                {
                    shouldCompact = true;
                    RunPlanStep(view, PlanStep.RecordCompactionReason, null, CompactLohForced);
                }
                else
                {
                    SweepUohGeneration(view, UohStartGeneration);
                }

                SweepUohGeneration(view, UohStartGeneration + 1);
            }
            else
            {
                settings->LohCompaction = 0;
            }

            AgreeOnPolicy(view, ref shouldCompact, ref shouldExpand);
            PlanOrSweepLoh(view, shouldCompact);

            if (state->ProvisionalModeTriggerFullGC == 0 &&
                state->ProvisionalModeStressOn != 0 &&
                state->ProvisionalModeTriggered != 0 &&
                settings->CondemnedGeneration == MaxGeneration - 1 &&
                settings->GcIndex % 5 == 0 &&
                !IsBackgroundGCInProgress(thread))
            {
                state->ProvisionalModeTriggerFullGC = 1;
            }

            if (settings->CondemnedGeneration == MaxGeneration - 1 && state->ProvisionalModeTriggerFullGC != 0)
            {
                // The full GC that comes next makes compacting pointless.
                shouldCompact = false;
            }

            if (shouldCompact)
            {
                CompactPlan(view, firstCondemnedAddress);
            }
            else
            {
                SweepPlan(view);
            }
        }

        private static unsafe nuint RunPlanStep(
            PlanDriverView* view,
            PlanStep step,
            void* pointer = null,
            nuint value = 0)
        {
            return InternalCalls.RhpGCHeapPlanStep(view->Thread.Heap, (int)step, view->CondemnedGeneration, pointer, value);
        }

        private static unsafe void SweepUohGeneration(PlanDriverView* view, int generation)
        {
            RunPlanStep(view, PlanStep.WalkUohSurvivors, null, (nuint)generation);
            RunPlanStep(view, PlanStep.SweepUohObjects, null, (nuint)generation);
        }

        // The space between the plugs if they go where they were planned to. Corresponds to generation_fragmentation.
        private static unsafe nuint GetPlannedFragmentation(HeapState* heap, int condemnedGeneration)
        {
            nuint fragmentation = 0;
            for (int generation = 0; generation <= condemnedGeneration; generation++)
            {
                HeapSegment* region = HeapSegmentReadWrite(GenerationOf(heap, generation)->StartSegment);
                for (; region is not null; region = HeapSegmentNextReadWrite(region))
                {
                    unchecked
                    {
                        fragmentation += (nuint)(region->SavedAllocated - region->PlanAllocated);
                    }
                }
            }

            for (nuint i = 0; i < heap->MarkStackBottom; i++)
            {
                fragmentation += heap->MarkStackArray[i].Length;
            }

            return fragmentation;
        }

        // All heaps have to either compact or sweep.
        private static unsafe void AgreeOnPolicy(PlanDriverView* view, ref bool shouldCompact, ref bool shouldExpand)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            bool isFullGC = view->CondemnedGeneration == MaxGeneration;
            bool isServer = thread->IsServer != 0;
            if (isServer)
            {
                heap->GCPolicy = !shouldCompact ? SweepPolicy : shouldExpand ? ExpandPolicy : CompactPolicy;
            }

            if (JoinGCThreads(thread, JoinDecideOnCompaction))
            {
                if (state->MaxgenSizeIncreased != 0 &&
                    state->ProvisionalModeTriggered != 0 &&
                    !IsBackgroundGCInProgress(thread))
                {
                    state->ProvisionalModeTriggerFullGC = 1;
                }
                else
                {
                    if (isServer)
                    {
                        MergeCompactionPolicies(thread);
                    }

                    if (isFullGC && (isServer ? heap->GCPolicy >= CompactPolicy : shouldCompact))
                    {
                        (*view->FullCompactingGCCount)++;
                        for (int i = 0; i < thread->HeapCount; i++)
                        {
                            thread->Heaps[i]->LohAllocatedSinceCompactingGC = 0;
                        }
                    }
                }

                if (state->InformationalEventEnabled != 0)
                {
                    ulong* times = state->GCTimeInfo;
                    times[TimeSweep] = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
                    times[TimePlan] = times[TimeSweep] - times[TimePlan];
                }

                RestartGCThreads(thread);
            }

            if (isServer)
            {
                shouldCompact = heap->GCPolicy >= CompactPolicy;
                shouldExpand = heap->GCPolicy >= ExpandPolicy;
            }
            else if (heap->SpecialSweep != 0)
            {
                shouldCompact = false;
            }
        }

        private static unsafe void PlanOrSweepLoh(PlanDriverView* view, bool shouldCompact)
        {
            HeapState* heap = view->Thread.Heap;
            heap->LohCompacted = 0;
            if (view->CondemnedGeneration != MaxGeneration)
            {
                return;
            }

            if (view->Thread.State->Settings.LohCompaction != 0)
            {
                if (shouldCompact && RunPlanStep(view, PlanStep.PlanLoh) != 0)
                {
                    heap->LohCompacted = 1;
                }
                else
                {
                    SweepUohGeneration(view, UohStartGeneration);
                }
            }
            else if (heap->LohPinnedQueue is not null)
            {
                heap->LohPinnedQueueDecay--;
                if (heap->LohPinnedQueueDecay == 0)
                {
                    RunPlanStep(view, PlanStep.FreeLohPinnedQueue);
                }
            }
        }

        private static unsafe void CompactPlan(PlanDriverView* view, byte* firstCondemnedAddress)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            GcMechanisms* settings = &state->Settings;

            CommitPlan(view->Plugs);
            if (view->CondemnedGeneration < MaxGeneration)
            {
                RunPlanStep(view, PlanStep.FireBucketInfo, view->Plugs);
            }

            RunPlanStep(view, PlanStep.WalkSurvivors, null, 1);
            RunPlanStep(view, PlanStep.Relocate, firstCondemnedAddress);
            RunPlanStep(
                view,
                PlanStep.Compact,
                firstCondemnedAddress,
                settings->Demotion == 0 && settings->Promotion != 0 ? 1U : 0U);
            RunPlanStep(view, PlanStep.FixGenerationBounds);
            Debug.Assert(GenerationOf(heap, 0)->AllocationContext.Limit == GenerationOf(heap, 0)->AllocationContext.Pointer);

            heap->EndGen0RegionCommittedSpace = GetCommittedGen0EndSpace(heap);
            if (JoinGCThreads(thread, JoinAdjustHandleAgeCompact))
            {
                RecordPhaseTime(state, TimeCompact);
                RunPlanStep(view, PlanStep.VerifyCommittedBytes);
                RestartGCThreads(thread);
            }

            bool promoted = settings->Demotion == 0 && settings->Promotion != 0;
            RunPlanStep(view, PlanStep.UpdateFinalizerGenerations, null, promoted ? 1U : 0U);
            if (promoted)
            {
                RunPlanStep(view, PlanStep.GrantPromotions);
            }
            else if (settings->Demotion != 0)
            {
                RunPlanStep(view, PlanStep.Demote);
            }

            ThreadGapsBeforePins(view->Plugs);
            RunPlanStep(view, PlanStep.ClearGen1Cards);
        }

        private static unsafe void SweepPlan(PlanDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;

            // Sweeping always promotes.
            state->Settings.Promotion = 1;
            state->Settings.Compaction = 0;
            state->Settings.Demotion = 0;

            UndoPlan(view->Plugs);
            RunPlanStep(view, PlanStep.WalkSurvivors, null, 0);
            RunPlanStep(view, PlanStep.MakeFreeLists);

            nuint recoveredSize = RunPlanStep(view, PlanStep.RecoverSavedPinnedInfo);
            if (recoveredSize > 0)
            {
                GenerationOf(heap, MaxGeneration)->FreeObjectSpace -= recoveredSize;
            }

            heap->EndGen0RegionCommittedSpace = GetCommittedGen0EndSpace(heap);
            if (JoinGCThreads(thread, JoinAdjustHandleAgeSweep))
            {
                RecordPhaseTime(state, TimeSweep);
                if (heap->SpecialSweep == 0)
                {
                    RunPlanStep(view, PlanStep.GrantPromotions);
                }

                RunPlanStep(view, PlanStep.VerifyRegionGenerations);
                RestartGCThreads(thread);
            }

            if (heap->SpecialSweep == 0)
            {
                RunPlanStep(view, PlanStep.UpdateFinalizerGenerations, null, 1);
                RunPlanStep(view, PlanStep.ClearGen1Cards);
            }
        }

        // The start time is in the element that receives the duration.
        private static unsafe void RecordPhaseTime(GlobalState* state, int timeKind)
        {
            if (state->InformationalEventEnabled != 0)
            {
                ulong* time = &state->GCTimeInfo[timeKind];
                *time = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp() - *time;
            }
        }

        // Corresponds to get_gen0_end_space with memory_type_committed.
        private static unsafe nuint GetCommittedGen0EndSpace(HeapState* heap)
        {
            nuint space = 0;
            for (HeapSegment* region = GenerationOf(heap, 0)->StartSegment; region is not null; region = region->Next)
            {
                space += (nuint)(region->Committed - region->Allocated);
            }

            return space;
        }
    }
}
