// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Threading;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // The control flow of a whole GC. The runtime is suspended while this runs. A background GC only gets started here.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct GCDriverView
        {
            internal GCThreadView Thread;
            // The generation that the GC was triggered for.
            internal int InitialGeneration;
            // This GC only has to be counted because the budget of a no GC region already fits.
            internal int IsMinimalNoGCRegion;
        }

        // The parts of a GC that are still native. Corresponds to gc_step in gcpriv.h.
        private enum GCStep
        {
            FixAllocationContexts = 0,
            CountGCForNoGCRegion = 1,
            ResetStartEvent = 2,
            InitializeRecords = 3,
            GetTriggerReason = 4,
            GetGenerationToCondemn = 5,
            DeleteOldSegmentTables = 6,
            FreeDelayedRegions = 7,
            GetJoinedGenerationToCondemn = 8,
            RecordGCInNoGCRegion = 9,
            ReportStart = 10,
            SaveGlobalRecordForBackgroundGC = 11,
            StartWork = 12,
            PrepareGC = 13,
            VerifyBeforeGC = 14,
            PrepareBackgroundThread = 15,
            RecordBackgroundThreadCreation = 16,
            SetBackgroundThreadsEvent = 17,
            WaitForBackgroundThreadsEvent = 18,
            CommitMarkArray = 19,
            WakeIdleBackgroundThreads = 20,
            EnableWriteWatch = 21,
            GetGenerationForEphemeralGC = 22,
            InitializeSettings = 23,
            StartBackgroundGC = 24,
            SaveHeapRecordForBackgroundGC = 25,
            SetReasonBeforeBackgroundGC = 26,
            FinishGC = 27,
            InitializeProvisionalFullGC = 28,
            PublishCondemnedGeneration = 29,
            Mark = 30,
            Plan = 31,
            SetStructuresValid = 32,
            InitializeAccountingView = 33,
            ComputeNewDynamicData = 34,
            RecordFreeListEfficiency = 35,
            CheckForFullGC = 36,
            SignalFullGCEnd = 37,
            CheckBackgroundMarkStackLength = 38,
            VerifyAfterGC = 39,
            EqualizeDesiredAllocation = 40,
            DeleteFreeableUohRegions = 41,
            VerifyRegions = 42,
            UpdateWriteBarrier = 43,
            TuneHeapCount = 44,
            DecommitEphemeralRegions = 45,
            FireEvents = 46,
            DistributeFreeRegions = 47,
            AddToHistory = 48,
            MarkHeapAsSelected = 49,
            RecordFinalDesiredAllocation = 50,
            LogGenerations = 51,
            VerifyRegionLists = 52,

            // The ones below are only for the threads of Server GC.
            InitializeThreadLoopView = 53,
            CheckBeforeWaiting = 54,
            WaitForGCRequest = 55,
            WaitForStartEvent = 56,
            SetStartEvent = 57,
            SuspendRuntime = 58,
            RestartRuntime = 59,
            ShouldProceedWithGC = 60,
            ReleaseMoreSpaceLocks = 61,
            RestartRuntimeAfterGC = 62,
            SetGCDone = 63,
            Decommit = 64,
            IsSafeToRestartThreads = 65,
            AllocateForNoGCRegion = 66,
            RecordHeapCountHistory = 67,
            WaitWhileIdle = 68,
            WakeIdleThreads = 69,
            PrepareToChangeHeapCount = 70,
            SetJoinThreadCount = 71,
            ChangeHeapCount = 72,
        }

        // Correspond to gc_join_stage.
        private const int JoinDone = 1;
        private const int JoinGenerationDetermined = 2;
        private const int JoinStartBackgroundGC = 18;
        private const int JoinBackgroundGCAfterEphemeral = 22;
        private const int JoinMinimalGC = 34;

        // Correspond to c_gc_state.
        private const int ConcurrentGCStatePlanning = 1;

        // Correspond to gc_pause_mode.
        private const int DriverPauseInteractive = 1;
        private const int DriverPauseSustainedLowLatency = 3;

        // Correspond to gc_loh_compaction_mode.
        private const int LohCompactionModeDefault = 1;
        private const int LohCompactionModeOnce = 2;

        // dynamic_adaptation_to_application_sizes
        private const int DynamicAdaptationToApplicationSizes = 1;

        // CLR_SIZE
        private const nuint MaxAllocationQuantum = 8 * 1024 + 32;

        private static unsafe nuint RunGCStep(GCThreadView* thread, GCStep step, int number = 0, void* pointer = null, nuint value = 0)
        {
            return InternalCalls.RhpGCHeapGCStep(thread->Heap, (int)step, number, pointer, value);
        }

        // Does a GC, or the ephemeral GC before a background GC. Returns true if the caller has to start the background GC. That's
        // never the case for Server GC, which does that here. Workstation GC runs on the thread that triggered the GC, and once a
        // background GC resumes the runtime this thread can be suspended, which must not happen below managed code of the GC.
        // Corresponds to garbage_collect.
        [RuntimeExport("RhpGCHeapRunGarbageCollect")]
        internal static unsafe uint RhpGCHeapRunGarbageCollect(GCDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            GcMechanisms* settings = &state->Settings;

            heap->AllocationContextsUsed = 0;
            RunGCStep(thread, GCStep.FixAllocationContexts);
            if (thread->IsServer != 0)
            {
                CheckGen0Bricks(heap);
                ClearGen0Bricks(heap);
            }

            if (view->IsMinimalNoGCRegion != 0)
            {
                if (JoinGCThreads(thread, JoinMinimalGC))
                {
                    RunGCStep(thread, GCStep.CountGCForNoGCRegion);
                    RunGCStep(thread, GCStep.ResetStartEvent);
                    RestartGCThreads(thread);
                }

                return 0;
            }

            RunGCStep(thread, GCStep.InitializeRecords);
            settings->Reason = (int)RunGCStep(thread, GCStep.GetTriggerReason);
            heap->PinnedObjectCount = 0;

            if (thread->IsServer != 0)
            {
                heap->CondemnedGeneration =
                    (int)RunGCStep(thread, GCStep.GetGenerationToCondemn, view->InitialGeneration);
            }

            if (JoinGCThreads(thread, JoinGenerationDetermined))
            {
                DetermineGCKind(view);
                RunGCStep(thread, GCStep.ResetStartEvent);
                RestartGCThreads(thread);
            }

            RunGCStep(thread, GCStep.LogGenerations, 0);
            RunGCStep(thread, GCStep.VerifyBeforeGC);
            if (settings->Concurrent == 0)
            {
                RunBlockingGC(thread);
                return 0;
            }

            return PrepareBackgroundGC(thread) ? 1U : 0U;
        }

        // Decides which generation to collect, and whether to do a background GC.
        private static unsafe void DetermineGCKind(GCDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            GlobalState* state = thread->State;
            GcMechanisms* settings = &state->Settings;

            RunGCStep(thread, GCStep.DeleteOldSegmentTables);
            for (int i = 0; i < thread->HeapCount; i++)
            {
                RunGCStep(thread, GCStep.FreeDelayedRegions, 0, thread->Heaps[i]);
            }

            int evaluateElevation;
            int doBlockingCollection;
            if (thread->IsServer != 0)
            {
                CondemnDecisionsView decisions = default;
                decisions.Heaps = thread->Heaps;
                decisions.HeapCount = thread->HeapCount;
                RhpGCHeapMergeCondemnDecisions(&decisions);
                settings->CondemnedGeneration = decisions.CondemnedGeneration;
                evaluateElevation = decisions.EvaluateElevation;
                doBlockingCollection = decisions.BlockingCollection;
            }
            else
            {
                settings->CondemnedGeneration =
                    (int)RunGCStep(thread, GCStep.GetGenerationToCondemn, view->InitialGeneration);
                evaluateElevation = thread->Heap->ElevationRequested;
                doBlockingCollection = thread->Heap->BlockingCollection;
            }

            settings->CondemnedGeneration = (int)RunGCStep(
                thread,
                GCStep.GetJoinedGenerationToCondemn,
                view->InitialGeneration,
                &doBlockingCollection,
                evaluateElevation != 0 ? 1U : 0U);

            RunGCStep(thread, GCStep.RecordGCInNoGCRegion);
            if (settings->CondemnedGeneration > 1)
            {
                settings->Promotion = 1;
            }

            RunGCStep(thread, GCStep.ReportStart);
            if (settings->CondemnedGeneration == MaxGeneration &&
                doBlockingCollection == 0 &&
                state->GCCanUseConcurrent != 0 &&
                state->TempDisableConcurrent == 0 &&
                (settings->PauseMode == DriverPauseInteractive || settings->PauseMode == DriverPauseSustainedLowLatency))
            {
                state->KeepBackgroundGCThreads = 1;
                Volatile.Write(ref settings->Concurrent, 1U);
                RunGCStep(thread, GCStep.SaveGlobalRecordForBackgroundGC);
            }

            settings->GcIndex = (uint)DynamicDataOf(thread->Heap, 0)->CollectionCount + 1;
            RunGCStep(thread, GCStep.StartWork);
            RunGCStep(thread, GCStep.PrepareGC);
        }

        // Gets everything ready for a background GC, including an ephemeral GC if it needs one first. This does a blocking GC if
        // there can't be a background GC. Returns true if the caller has to start the background GC.
        private static unsafe bool PrepareBackgroundGC(GCThreadView* thread)
        {
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            GcMechanisms* settings = &state->Settings;
            bool isServer = thread->IsServer != 0;

            // Each foreground GC changes the settings, so they have to be restored afterwards.
            Debug.Assert(settings->CondemnedGeneration == MaxGeneration);
            settings->Compaction = 0;
            state->SavedBackgroundGCSettings = *settings;

            if (!isServer)
            {
                RunGCStep(thread, GCStep.PrepareBackgroundThread, 0, heap);
            }
            else if (thread->HeapNumber == 0)
            {
                PrepareBackgroundThreads(thread);
                RunGCStep(thread, GCStep.SetBackgroundThreadsEvent);
            }
            else
            {
                RunGCStep(thread, GCStep.WaitForBackgroundThreadsEvent);
            }

            bool mustStartBackgroundGC = false;
            if (JoinGCThreads(thread, JoinStartBackgroundGC))
            {
                state->DoEphemeralGC = 0;
                state->DoConcurrent = AreHeapsReadyForBackgroundGC(thread) ? 1 : 0;
                if (state->DoConcurrent != 0)
                {
                    SetUpBackgroundGC(thread);
                    if (state->DoEphemeralGC == 0)
                    {
                        if (isServer)
                        {
                            RunGCStep(thread, GCStep.StartBackgroundGC);
                        }
                        else
                        {
                            mustStartBackgroundGC = true;
                        }
                    }
                }
                else
                {
                    settings->Compaction = 1;
                    Volatile.Write(ref settings->Concurrent, 0U);

                    // PrepareGC already switched to a new entry for the background GC, which becomes a blocking GC. Switch back, so
                    // that an entry which nothing fills in isn't reported as the last background GC.
                    state->LastBackgroundGCInfoIndex = state->LastBackgroundGCInfoIndex == 0 ? 1 : 0;
                }

                RestartGCThreads(thread);
            }

            if (state->DoConcurrent == 0)
            {
                RunBlockingGC(thread);
                return false;
            }

            // It's certain now that there will be a background GC, so keep what was recorded for it. The global record is only
            // completed at the end of the GC, so the foreground GCs don't overwrite it.
            RunGCStep(thread, GCStep.SaveHeapRecordForBackgroundGC);
            if (state->DoEphemeralGC != 0)
            {
                RunGCStep(thread, GCStep.SetReasonBeforeBackgroundGC);
                RunBlockingGC(thread);
                if (JoinGCThreads(thread, JoinBackgroundGCAfterEphemeral))
                {
                    if (isServer)
                    {
                        RunGCStep(thread, GCStep.FinishGC);
                    }

                    *settings = state->SavedBackgroundGCSettings;
                    Debug.Assert(settings->Concurrent != 0);
                    if (isServer)
                    {
                        RunGCStep(thread, GCStep.StartBackgroundGC);
                    }
                    else
                    {
                        mustStartBackgroundGC = true;
                    }

                    RestartGCThreads(thread);
                }
            }

            return mustStartBackgroundGC;
        }

        // Creates the background GC threads that don't exist yet.
        private static unsafe void PrepareBackgroundThreads(GCThreadView* thread)
        {
            GlobalState* state = thread->State;
            nuint gcIndex = state->Settings.GcIndex;
            if (state->BackgroundGCInitialGCIndex == 0)
            {
                Debug.Assert(state->BackgroundGCInitialHeapCount == 0);
                state->BackgroundGCInitialGCIndex = gcIndex;
                state->BackgroundGCInitialHeapCount = (short)thread->HeapCount;
            }

            nuint* counts = stackalloc nuint[3];
            counts[0] = state->BackgroundGCThreadCountCreated;
            counts[1] = state->BackgroundGCThreadCountCreatedThreadExisted;
            counts[2] = state->BackgroundGCThreadCountCreationFailed;

            int runningCount = 0;
            while (runningCount < thread->HeapCount &&
                RunGCStep(thread, GCStep.PrepareBackgroundThread, 0, thread->Heaps[runningCount]) != 0)
            {
                Debug.Assert(thread->Heaps[runningCount]->BackgroundGCThreadRunning != 0);
                runningCount++;
            }

            // The threads that could be created will be running even if there won't be a background GC.
            if (runningCount > state->TotalBackgroundGCThreads)
            {
                state->TotalBackgroundGCThreads = runningCount;
            }

            counts[0] = state->BackgroundGCThreadCountCreated - counts[0];
            counts[1] = state->BackgroundGCThreadCountCreatedThreadExisted - counts[1];
            counts[2] = state->BackgroundGCThreadCountCreationFailed - counts[2];
            RunGCStep(thread, GCStep.RecordBackgroundThreadCreation, 0, counts, gcIndex);
        }

        private static unsafe bool AreHeapsReadyForBackgroundGC(GCThreadView* thread)
        {
            for (int i = 0; i < thread->HeapCount; i++)
            {
                // The background GC thread itself sets BackgroundGCThread, and it might not have come to that yet if it was only
                // just created. That's fine because the start of the background GC waits for it.
                HeapState* heap = thread->Heaps[i];
                if (heap->BackgroundGCThreadRunning == 0 || RunGCStep(thread, GCStep.CommitMarkArray, 0, heap) == 0)
                {
                    return false;
                }

                heap->BackgroundSavedLowestAddress = heap->LowestAddress;
                heap->BackgroundSavedHighestAddress = heap->HighestAddress;
            }

            return true;
        }

        private static unsafe void SetUpBackgroundGC(GCThreadView* thread)
        {
            GlobalState* state = thread->State;
            GcMechanisms* settings = &state->Settings;
            if (thread->IsServer != 0)
            {
                if (thread->HeapCount > state->LastBackgroundGCHeapCount)
                {
                    RunGCStep(thread, GCStep.WakeIdleBackgroundThreads);
                }

                state->LastBackgroundGCHeapCount = thread->HeapCount;
                state->LastTotalBackgroundGCThreads = state->TotalBackgroundGCThreads;
            }

            RunGCStep(thread, GCStep.EnableWriteWatch);
            for (int i = 0; i < thread->HeapCount; i++)
            {
                Volatile.Write(ref thread->Heaps[i]->CurrentBackgroundGCState, BackgroundGCInitialized);
            }

            int generation = (int)RunGCStep(thread, GCStep.GetGenerationForEphemeralGC);
            state->DontRestartEE = 1;
            if (generation == -1)
            {
                // There's no GC before the background GC, so the allocation contexts of gen0 have to be restored.
                for (int i = 0; i < thread->HeapCount; i++)
                {
                    Generation* gen0 = GenerationOf(thread->Heaps[i], 0);
                    gen0->AllocationContext.Pointer = null;
                    gen0->AllocationContext.Limit = null;
                }

                return;
            }

            state->DoEphemeralGC = 1;
            RunGCStep(thread, GCStep.InitializeSettings);
            settings->CondemnedGeneration = generation;
            if (thread->IsServer != 0 && state->TriggerBackgroundGCForRethreading != 0)
            {
                settings->CondemnedGeneration = 0;
            }

            settings->GcIndex = DynamicDataOf(thread->Heap, 0)->CollectionCount + 2;
            RunGCStep(thread, GCStep.PrepareGC);
        }

        [RuntimeExport("RhpGCHeapRunBlockingGC")]
        internal static unsafe void RhpGCHeapRunBlockingGC(GCThreadView* thread) => RunBlockingGC(thread);

        // Collects the condemned generations, and gets the heaps ready for allocating again.
        // Corresponds to gc1 without the parts that are for a background GC.
        private static unsafe void RunBlockingGC(GCThreadView* thread)
        {
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            GcMechanisms* settings = &state->Settings;
            DynamicData* dynamicData = DynamicDataOf(heap, 0);
            Debug.Assert(settings->Concurrent == 0);

            RunGCStep(thread, GCStep.VerifyRegionLists);
            int condemnedGeneration = settings->CondemnedGeneration;
            if (settings->Reason == GcReasonProvisionalFullGC)
            {
                Debug.Assert(condemnedGeneration == MaxGeneration);
                RunGCStep(thread, GCStep.InitializeRecords);
                RunGCStep(thread, GCStep.InitializeProvisionalFullGC, condemnedGeneration);
            }

            RhpGCHeapUpdateCollectionCounts(
                dynamicData,
                condemnedGeneration,
                MaxGeneration,
                TotalGenerationCount,
                InternalCalls.RhpGCHeapGetHighPrecisionTimestamp());
            RunGCStep(thread, GCStep.PublishCondemnedGeneration);

            RunGCStep(thread, GCStep.Mark, condemnedGeneration);
            CheckGen0Bricks(heap);
            RunGCStep(thread, GCStep.SetStructuresValid, 0, null, 0);
            RunGCStep(thread, GCStep.Plan, condemnedGeneration);
            RunGCStep(thread, GCStep.SetStructuresValid, 0, null, 1);
            CheckGen0Bricks(heap);

            GenerationAccountingView accounting = default;
            RunGCStep(thread, GCStep.InitializeAccountingView, 0, &accounting);
            RhpGCHeapAddPinnedAllocationSizes(
                &accounting,
                condemnedGeneration < MaxGeneration ? condemnedGeneration + 1 : MaxGeneration,
                settings->Compaction);

            for (int generation = 0; generation <= condemnedGeneration; generation++)
            {
                RunGCStep(thread, GCStep.ComputeNewDynamicData, generation);
            }

            if (condemnedGeneration != MaxGeneration)
            {
                RhpGCHeapRecordGenerationSizes(&accounting, condemnedGeneration + 1, TotalGenerationCount);
            }

            RunGCStep(thread, GCStep.RecordFreeListEfficiency);
            if (condemnedGeneration < MaxGeneration)
            {
                bool isBackgroundGCSweeping = Volatile.Read(ref state->CurrentConcurrentGCState) == ConcurrentGCStatePlanning;
                RhpGCHeapUpdateOlderGenerations(
                    &accounting, condemnedGeneration, MaxGeneration, settings->Promotion, isBackgroundGCSweeping ? 1 : 0);
            }

            NotifyAboutFullGC(thread);

            if (heap->AllocationContextsUsed >= 1)
            {
                SetAllocationQuantum(heap);
            }

            if (heap->EndGen0RegionSpace == ~(nuint)0)
            {
                heap->EndGen0RegionSpace = GetReservedGen0EndSpace(heap);
            }

            RunGCStep(thread, GCStep.LogGenerations, 1);
            RunGCStep(thread, GCStep.VerifyRegionLists);
            if (state->GCCanUseConcurrent != 0)
            {
                RunGCStep(thread, GCStep.CheckBackgroundMarkStackLength);
            }

            RunGCStep(thread, GCStep.VerifyAfterGC);

            if (thread->IsServer != 0)
            {
                FinishServerGC(thread);
            }
            else
            {
                FinishWorkstationGC(thread);
            }

            if (settings->CondemnedGeneration == MaxGeneration)
            {
                heap->LastGCBeforeOutOfMemory = 0;
            }
        }

        // For the applications that registered for full GC notifications.
        private static unsafe void NotifyAboutFullGC(GCThreadView* thread)
        {
            if (thread->Heap->FullGCNotificationMaxgenPercent == 0)
            {
                return;
            }

            int condemnedGeneration = thread->State->Settings.CondemnedGeneration;
            if (condemnedGeneration == MaxGeneration - 1)
            {
                RunGCStep(thread, GCStep.CheckForFullGC, MaxGeneration - 1);
            }
            else if (condemnedGeneration == MaxGeneration &&
                thread->State->FullGCApproachEventSet != 0 &&
                thread->HeapNumber == 0)
            {
                RunGCStep(thread, GCStep.SignalFullGCEnd);
            }
        }

        private static unsafe void SetAllocationQuantum(HeapState* heap)
        {
            const nuint LargeAlignment = 8;
            nuint quantum = unchecked((nuint)DynamicDataOf(heap, 0)->NewAllocation) / (2 * heap->AllocationContextsUsed);
            if (quantum < 1024)
            {
                quantum = 1024;
            }

            if (quantum > MaxAllocationQuantum)
            {
                quantum = MaxAllocationQuantum;
            }

            heap->AllocationQuantum = (quantum + LargeAlignment - 1) & ~(LargeAlignment - 1);
        }

        // Corresponds to get_gen0_end_space with memory_type_reserved.
        private static unsafe nuint GetReservedGen0EndSpace(HeapState* heap)
        {
            nuint space = 0;
            for (HeapSegment* region = GenerationOf(heap, 0)->StartSegment; region is not null; region = region->Next)
            {
                space += (nuint)(region->Reserved - region->Allocated);
            }

            return space;
        }

        private static unsafe void FinishServerGC(GCThreadView* thread)
        {
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            GcMechanisms* settings = &state->Settings;
            if (JoinGCThreads(thread, JoinDone))
            {
                Volatile.Write(ref state->InternalGCDone, 0);

                int lastGeneration =
                    settings->CondemnedGeneration == MaxGeneration ? TotalGenerationCount - 1 : settings->CondemnedGeneration;
                for (int generation = 0; generation <= lastGeneration; generation++)
                {
                    RunGCStep(thread, GCStep.EqualizeDesiredAllocation, generation);
                }

                bool haveAllHeapsCompacted = true;
                int gen0MustClearBricks = 0;
                for (int i = 0; i < thread->HeapCount; i++)
                {
                    HeapState* otherHeap = thread->Heaps[i];
                    RunGCStep(thread, GCStep.DeleteFreeableUohRegions, 0, otherHeap);
                    haveAllHeapsCompacted &= otherHeap->LohCompacted != 0;
                    if (otherHeap->Gen0MustClearBricks > gen0MustClearBricks)
                    {
                        gen0MustClearBricks = otherHeap->Gen0MustClearBricks;
                    }
                }

                RunGCStep(thread, GCStep.VerifyRegions);
                RunGCStep(thread, GCStep.UpdateWriteBarrier);
                ResetLohCompactionMode(state, haveAllHeapsCompacted);

                // If one heap encountered an interior pointer during this GC, the next GC might see one on another heap.
                if (gen0MustClearBricks > 0)
                {
                    for (int i = 0; i < thread->HeapCount; i++)
                    {
                        thread->Heaps[i]->Gen0MustClearBricks = gen0MustClearBricks;
                    }
                }

                if (state->DynamicAdaptationMode == DynamicAdaptationToApplicationSizes)
                {
                    RunGCStep(thread, GCStep.TuneHeapCount);
                }

                for (int i = 0; i < thread->HeapCount; i++)
                {
                    RunGCStep(thread, GCStep.DecommitEphemeralRegions, 0, thread->Heaps[i]);
                }

                RunGCStep(thread, GCStep.FireEvents);
                RunGCStep(thread, GCStep.DistributeFreeRegions);
                RecordEndOfGCTime(state);
                UpdateProvisionalFullGC(thread);
                RestartGCThreads(thread);
            }

            RecordGCInHistory(thread);
            heap->AllocationContextCount = 0;
            RunGCStep(thread, GCStep.MarkHeapAsSelected);
        }

        private static unsafe void FinishWorkstationGC(GCThreadView* thread)
        {
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            RunGCStep(thread, GCStep.RecordFinalDesiredAllocation);
            ResetLohCompactionMode(state, heap->LohCompacted != 0);
            RunGCStep(thread, GCStep.FireEvents);
            RunGCStep(thread, GCStep.DeleteFreeableUohRegions, 0, heap);
            RunGCStep(thread, GCStep.VerifyRegions);
            RunGCStep(thread, GCStep.UpdateWriteBarrier);
            RunGCStep(thread, GCStep.DistributeFreeRegions);
            RecordEndOfGCTime(state);
            RecordGCInHistory(thread);
            RunGCStep(thread, GCStep.FinishGC);
            UpdateProvisionalFullGC(thread);

            RecoverBackgroundGCSettings(thread);
        }

        // After an ephemeral GC while there's a background GC. Corresponds to recover_bgc_settings.
        private static unsafe void RecoverBackgroundGCSettings(GCThreadView* thread)
        {
            GlobalState* state = thread->State;
            if (state->Settings.CondemnedGeneration < MaxGeneration && Volatile.Read(ref state->GCBackgroundRunning) != 0)
            {
                state->Settings = state->SavedBackgroundGCSettings;
                RunGCStep(thread, GCStep.PublishCondemnedGeneration);
            }
        }

        // Corresponds to check_loh_compact_mode.
        private static unsafe void ResetLohCompactionMode(GlobalState* state, bool haveAllHeapsCompacted)
        {
            if (state->Settings.LohCompaction != 0 &&
                state->LohCompactionMode == LohCompactionModeOnce &&
                haveAllHeapsCompacted)
            {
                state->LohCompactionMode = LohCompactionModeDefault;
            }
        }

        // Corresponds to update_end_ngc_time.
        private static unsafe void RecordEndOfGCTime(GlobalState* state)
        {
            state->EndGCTime = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
            state->LastAllocationResetSuspendedEndTime = state->EndGCTime;
        }

        private static unsafe void RecordGCInHistory(GCThreadView* thread)
        {
            GlobalState* state = thread->State;
            RhpGCHeapUpdateElapsedTimes(DynamicDataOf(thread->Heap, 0), state->Settings.CondemnedGeneration, state->EndGCTime);
            RunGCStep(thread, GCStep.AddToHistory);
        }

        // Gets ready for the blocking full GC that provisional mode wants right after this GC, or ends it.
        // Corresponds to pm_full_gc_init_or_clear.
        private static unsafe void UpdateProvisionalFullGC(GCThreadView* thread)
        {
            GlobalState* state = thread->State;
            GcMechanisms* settings = &state->Settings;
            if (settings->CondemnedGeneration == MaxGeneration - 1)
            {
                if (state->ProvisionalModeTriggerFullGC == 0)
                {
                    return;
                }

                if (thread->IsServer != 0)
                {
                    RunGCStep(thread, GCStep.FinishGC);
                }

                uint entryMemoryLoad = settings->EntryMemoryLoad;
                RunGCStep(thread, GCStep.InitializeSettings);
                settings->Reason = GcReasonProvisionalFullGC;
                settings->CondemnedGeneration = MaxGeneration;
                settings->EntryMemoryLoad = entryMemoryLoad;
                Debug.Assert(entryMemoryLoad > 0);
                settings->GcIndex++;
                RunGCStep(thread, GCStep.PrepareGC);
            }
            else if (settings->Reason == GcReasonProvisionalFullGC)
            {
                Debug.Assert(settings->CondemnedGeneration == MaxGeneration);
                Debug.Assert(state->ProvisionalModeTriggerFullGC != 0);
                state->ProvisionalModeTriggerFullGC = 0;
            }
        }

        // Corresponds to clear_gen0_bricks.
        private static unsafe void ClearGen0Bricks(HeapState* heap)
        {
            if (heap->Gen0BricksCleared != 0)
            {
                return;
            }

            heap->Gen0BricksCleared = 1;
            for (HeapSegment* region = GenerationOf(heap, 0)->StartSegment; region is not null; region = region->Next)
            {
                nuint endBrick = WalkBrickOf(heap->LowestAddress, region->Allocated + (nint)(WalkBrickSize - 1));
                for (nuint brick = WalkBrickOf(heap->LowestAddress, region->Mem); brick < endBrick; brick++)
                {
                    SetBrick(heap->BrickTable, brick, -1);
                }
            }
        }

        // Corresponds to check_gen0_bricks.
        private static unsafe void CheckGen0Bricks(HeapState* heap)
        {
            if (heap->Gen0BricksCleared == 0)
            {
                return;
            }

            for (HeapSegment* region = GenerationOf(heap, 0)->StartSegment; region is not null; region = region->Next)
            {
                nuint endBrick = WalkBrickOf(heap->LowestAddress, region->Allocated);
                for (nuint brick = WalkBrickOf(heap->LowestAddress, region->Mem); brick < endBrick; brick++)
                {
                    if (heap->BrickTable[brick] == 0)
                    {
                        InternalCalls.RhpGCHeapPlanFatalError();
                    }
                }
            }
        }
    }
}
