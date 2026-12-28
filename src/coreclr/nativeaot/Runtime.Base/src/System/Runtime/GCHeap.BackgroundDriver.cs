// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Threading;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // The control flow of a background GC.
    //
    // The threads that run this alternate between cooperative mode, in which a foreground GC has to wait for them, and
    // preemptive mode. They are marked as special threads of the GC, so the GC neither walks their stacks nor hijacks them, and
    // this code can keep running in both modes and while there is a foreground GC.
    //
    // The joins here are done in preemptive mode while the runtime isn't suspended, because a foreground GC would wait forever
    // for a thread that waits in cooperative mode for another one that already lets the foreground GC run.
    internal static partial class RuntimeExports
    {
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct BackgroundDriverView
        {
            // The join in this is the one of the background GC threads.
            internal GCThreadView Thread;
            internal void* ScanContext;
        }

        // What sweeping a generation needs.
        [StructLayout(LayoutKind.Sequential)]
        internal struct BackgroundSweepViews
        {
            internal ThreadGapView FreeLists;
            internal BackgroundSweepView Sweep;
        }

        // The parts of a background GC that are still native. Corresponds to bgc_step in gcpriv.h.
        private enum BackgroundStep
        {
            EnablePreemptiveMode = 0,
            DisablePreemptiveMode = 1,
            WaitForStart = 2,
            TryToExit = 3,
            InitializeThreadView = 4,
            WaitWhileIdle = 5,
            WaitForIdleThreads = 6,
            ResetStartEvent = 7,
            SetDoneEvent = 8,
            EnterGCLock = 9,
            LeaveGCLock = 10,
            ResetThreadsEvent = 11,
            FireEvent = 12,
            RecordGen2Sample = 13,
            GetVerificationKind = 14,
            SuspendRuntimeForVerify = 15,
            RestartRuntimeAfterVerify = 16,
            FixAllocationContexts = 17,
            RepairAllocationContexts = 18,
            WalkSurvivors = 19,
            VerifyMarkArrayCleared = 20,
            InitializeMark = 21,
            InitializeMarkView = 22,
            ScanRoots = 23,
            ScanFinalizeQueueRoots = 24,
            ScanHandles = 25,
            DistributeFreeRegions = 26,
            ResetSoftwareWriteWatch = 27,
            ResetHardwareWriteWatch = 28,
            DisableSoftwareWriteWatch = 29,
            LetRuntimeProceed = 30,
            DrainMarkList = 31,
            RevisitWrittenPages = 32,
            ProcessMarkOverflow = 33,
            SuspendRuntime = 34,
            CheckAllocationLock = 35,
            BeginFinalMark = 36,
            ScanDependentHandlesInitially = 37,
            DrainMarkQueue = 38,
            ScanForFinalization = 39,
            RestartRuntime = 40,
            DecideOnHeapWalk = 41,
            InitializeSweepViews = 42,
            EnterUohLock = 43,
            LeaveUohLock = 44,
            UpdateStableSize = 45,
        }

        // The events that BackgroundStep.FireEvent fires. Corresponds to bgc_event in gcpriv.h.
        private enum BackgroundEvent
        {
            Begin = 0,
            FirstNonConcurrentEnd = 1,
            FirstConcurrentEnd = 2,
            SecondNonConcurrentBegin = 3,
            SecondNonConcurrentEnd = 4,
            SecondConcurrentBegin = 5,
            FirstSweepEnd = 6,
            SecondConcurrentEnd = 7,
            TerminateThread = 8,
        }

        // Correspond to bgc_state.
        private const int BackgroundGCNotInProcess = 0;
        private const int BackgroundGCResetWriteWatch = 2;
        private const int BackgroundGCMarkHandles = 3;
        private const int BackgroundGCMarkStack = 4;
        private const int BackgroundGCFinalMarking = 9;
        private const int BackgroundGCSweepSoh = 10;
        private const int BackgroundGCSweepUoh = 11;

        // Correspond to c_gc_state.
        private const int ConcurrentGCStateMarking = 0;
        private const int ConcurrentGCStateFree = 2;

        // Correspond to gc_join_stage.
        private const int JoinRestartRuntime = 19;
        private const int JoinConcurrentOverflow = 20;
        private const int JoinSuspendRuntime = 21;
        private const int JoinSuspendRuntimeForVerify = 25;
        private const int JoinRestartRuntimeAfterVerify = 26;
        private const int JoinSetStateFree = 27;
        private const int JoinAfterAbsorb = 29;
        private const int JoinAfterReset = 31;
        private const int JoinAfterEphemeralSweep = 32;
        private const int JoinAfterProfilerHeapWalk = 33;

        // Flags that BackgroundStep.GetVerificationKind returns.
        private const nuint VerifyHeapAfterBackgroundGC = 1;
        private const nuint WalkHeapAfterBackgroundGC = 2;

        // How many objects a background GC sweeps before it lets a foreground GC run.
        private const int MaxObjectsSweptAtOnce = 256;

        // What the threads of a background GC share. A foreground GC has its own because it can run in between.
        private static class BackgroundGCShared
        {
            // Only changed while the other threads wait in a join.
            internal static ulong s_lastMarkTime;

            // These two are latches: threads set them without synchronization, and only one thread reads or resets them, in
            // a join.
            internal static bool s_unscannedPromotions;
            internal static bool s_unpromotedHandles;

            // Set in a join from the two above.
            internal static bool s_scanRequired;
        }

        // What a background GC thread does until it exits. Corresponds to bgc_thread_function.
        [RuntimeExport("RhpGCHeapRunBackgroundGCThread")]
        internal static unsafe void RhpGCHeapRunBackgroundGCThread(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            while (true)
            {
                RunBackgroundStep(view, BackgroundStep.EnablePreemptiveMode);
                bool isTimeout = RunBackgroundStep(view, BackgroundStep.WaitForStart) != 0;

                // This can't go back to cooperative mode here because that waits for the end of the current GC, and only this
                // thread restarts the runtime, after the initial work.
                if (isTimeout)
                {
                    if (RunBackgroundStep(view, BackgroundStep.TryToExit) != 0)
                    {
                        break;
                    }

                    continue;
                }

                // The number of heaps can have changed since the last background GC.
                RunBackgroundStep(view, BackgroundStep.InitializeThreadView, 0, thread);
                GlobalState* state = thread->State;

                // The thread has to exit if there's no concurrent work.
                if (Volatile.Read(ref state->Settings.Concurrent) == 0)
                {
                    break;
                }

                if (thread->HeapCount <= thread->HeapNumber)
                {
                    // There are more threads than heaps. This one waits until it is needed again.
                    RunBackgroundStep(view, BackgroundStep.WaitWhileIdle);
                    continue;
                }

                RunBackgroundStep(view, BackgroundStep.WaitForIdleThreads);
                if (thread->HeapNumber == 0)
                {
                    Volatile.Write(ref state->GCBackgroundRunning, 1);
                }

                RunBackgroundGC(view);

                RunBackgroundStep(view, BackgroundStep.EnablePreemptiveMode);
                if (JoinGCThreads(thread, JoinDone))
                {
                    EndBackgroundGC(view);
                    RestartGCThreads(thread);
                }

                // This can't go back to cooperative mode here because there might be a GC already that decided to do a background
                // GC and now waits for this thread to restart the runtime.
            }

            FireBackgroundEvent(view, BackgroundEvent.TerminateThread);
        }

        // The part of the end of a background GC that one thread does. The runtime isn't suspended.
        private static unsafe void EndBackgroundGC(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            GlobalState* state = thread->State;
            RunBackgroundStep(view, BackgroundStep.EnterGCLock);
            RunBackgroundStep(view, BackgroundStep.ResetStartEvent);
            RunGCStep(thread, GCStep.FinishGC);
            if (thread->IsServer != 0)
            {
                for (int generation = MaxGeneration; generation < TotalGenerationCount; generation++)
                {
                    RunGCStep(thread, GCStep.EqualizeDesiredAllocation, generation, null, 1);
                }

                RunGCStep(thread, GCStep.FireEvents);
                state->TriggerBackgroundGCForRethreading = 0;
            }

            Volatile.Write(ref state->Settings.Concurrent, 0U);
            Volatile.Write(ref state->GCBackgroundRunning, 0);
            state->KeepBackgroundGCThreads = 0;
            RunBackgroundStep(view, BackgroundStep.SetDoneEvent);
            RunBackgroundStep(view, BackgroundStep.LeaveGCLock);
        }

        // One background GC. This starts in preemptive mode with the runtime suspended, and ends in cooperative mode.
        // Corresponds to gc1 for a background GC.
        private static unsafe void RunBackgroundGC(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            GcMechanisms* settings = &state->Settings;
            Debug.Assert(settings->Concurrent != 0);
            Debug.Assert(settings->CondemnedGeneration == MaxGeneration);

            RunGCStep(thread, GCStep.VerifyRegionLists);
            RhpGCHeapUpdateCollectionCounts(
                DynamicDataOf(heap, 0),
                MaxGeneration,
                MaxGeneration,
                TotalGenerationCount,
                InternalCalls.RhpGCHeapGetHighPrecisionTimestamp());
            RunGCStep(thread, GCStep.PublishCondemnedGeneration);
            FireBackgroundEvent(view, BackgroundEvent.Begin);

            BackgroundMarkPhase(view);
            BackgroundSweep(view);

            GenerationAccountingView accounting = default;
            RunGCStep(thread, GCStep.InitializeAccountingView, 0, &accounting);
            RhpGCHeapAddPinnedAllocationSizes(&accounting, MaxGeneration, settings->Compaction);

            DynamicData* dynamicData = DynamicDataOf(heap, MaxGeneration);
            ulong endTime = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
            state->EndGCTime = endTime;
            nuint timeSinceLastGen2 = unchecked(
                (nuint)(endTime - (dynamicData->PreviousTimeClock + dynamicData->GcElapsedTime)));
            dynamicData->GcElapsedTime = unchecked((nuint)(endTime - dynamicData->TimeClock));
            if (thread->IsServer != 0 &&
                thread->HeapNumber == 0 &&
                state->DynamicAdaptationMode == DynamicAdaptationToApplicationSizes)
            {
                RunBackgroundStep(view, BackgroundStep.RecordGen2Sample, 0, null, timeSinceLastGen2);
            }

            RhpGCHeapRecordGenerationSizes(&accounting, 0, MaxGeneration);
            NotifyAboutFullGC(thread);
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

            VerifyAfterBackgroundGC(view);
            if (thread->IsServer == 0)
            {
                RunGCStep(thread, GCStep.RecordFinalDesiredAllocation);
                ResetLohCompactionMode(state, heap->LohCompacted != 0);
                RunGCStep(thread, GCStep.FireEvents);
            }
        }

        // Suspends the runtime to verify the heap, or to report the survivors to a profiler.
        private static unsafe void VerifyAfterBackgroundGC(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;

            // This has to be the same for all threads because of the joins.
            nuint kind = RunBackgroundStep(view, BackgroundStep.GetVerificationKind);
            if (kind == 0)
            {
                return;
            }

            bool wasCooperative = RunBackgroundStep(view, BackgroundStep.EnablePreemptiveMode) != 0;
            if (JoinGCThreads(thread, JoinSuspendRuntimeForVerify))
            {
                RunBackgroundStep(view, BackgroundStep.ResetThreadsEvent);
                RestartGCThreads(thread);
            }

            if (thread->HeapNumber == 0)
            {
                // The lock has to be taken before suspending the runtime, which would deadlock otherwise.
                RunBackgroundStep(view, BackgroundStep.SuspendRuntimeForVerify);
                RunGCStep(thread, GCStep.SetBackgroundThreadsEvent);
            }
            else
            {
                RunGCStep(thread, GCStep.WaitForBackgroundThreadsEvent);
            }

            // The heap can only be verified once the allocation contexts are fixed.
            RunBackgroundStep(view, BackgroundStep.FixAllocationContexts);
            if ((kind & WalkHeapAfterBackgroundGC) != 0)
            {
                RunBackgroundStep(view, BackgroundStep.WalkSurvivors);
                if (JoinGCThreads(thread, JoinAfterProfilerHeapWalk))
                {
                    RestartGCThreads(thread);
                }
            }

            if ((kind & VerifyHeapAfterBackgroundGC) != 0)
            {
                RunGCStep(thread, GCStep.VerifyAfterGC);
            }

            RunBackgroundStep(view, BackgroundStep.RepairAllocationContexts, 0, null, 1);
            if (JoinGCThreads(thread, JoinRestartRuntimeAfterVerify))
            {
                RunBackgroundStep(view, BackgroundStep.ResetThreadsEvent);
                RestartGCThreads(thread);
            }

            if (thread->HeapNumber == 0)
            {
                RunBackgroundStep(view, BackgroundStep.RestartRuntimeAfterVerify);
                RunGCStep(thread, GCStep.SetBackgroundThreadsEvent);
            }
            else
            {
                RunGCStep(thread, GCStep.WaitForBackgroundThreadsEvent);
            }

            if (wasCooperative)
            {
                RunBackgroundStep(view, BackgroundStep.DisablePreemptiveMode);
            }
        }

        // Marks the roots while the runtime is suspended, then most of the objects while it runs, and then what changed in the
        // meantime while it is suspended again. It's still suspended when this returns.
        // Corresponds to background_mark_phase.
        private static unsafe void BackgroundMarkPhase(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            Debug.Assert(state->Settings.Concurrent != 0);

            RunBackgroundStep(view, BackgroundStep.VerifyMarkArrayCleared);
            RunBackgroundStep(view, BackgroundStep.InitializeMark);

            if (heap->Gen0MustClearBricks > 0)
            {
                heap->Gen0MustClearBricks--;
            }

            heap->BackgroundSohAllocationCount = 0;
            heap->BackgroundGCOverflowCount = 0;
            heap->BackgroundOverflow = 0;
            heap->ProcessedEphemeralOverflow = 0;

            // The mark list isn't used for full GCs because it is likely to overflow.
            Debug.Assert(state->MarkList is not null);
            heap->MarkList = state->MarkList;
            heap->MarkListEnd = state->MarkList;
            heap->MarkListIndex = state->MarkList;
            heap->ConcurrentMarkListIndex = 0;
            if (thread->IsServer == 0)
            {
                heap->HighestMarked = null;
                heap->LowestMarked = (byte*)~(nuint)0;
            }

            RunBackgroundStep(view, BackgroundStep.ScanRoots, 0, null, 1);
            RunBackgroundStep(view, BackgroundStep.ScanFinalizeQueueRoots, 0, null, 1);
            RecordUohSizes(heap);
            FireBackgroundEvent(view, BackgroundEvent.FirstNonConcurrentEnd);

            RestartRuntimeAfterRoots(view);
            MarkConcurrently(view);
            SuspendRuntimeForFinalMark(view);
            FinishMarking(view);
            PrepareForBackgroundSweep(view);
        }

        private static unsafe void RecordUohSizes(HeapState* heap)
        {
            heap->BackgroundSohSizeEndMark = 0;
            nuint* beginSizes = (nuint*)&heap->BackgroundGCBeginUohSize;
            nuint* currentSizes = (nuint*)&heap->BackgroundGCUohCurrentSize;
            for (int generation = MaxGeneration + 1; generation < TotalGenerationCount; generation++)
            {
                nuint size = SizeOfRegions(HeapSegmentReadWrite(GenerationOf(heap, generation)->StartSegment));
                beginSizes[generation - (MaxGeneration + 1)] = size;
                currentSizes[generation - (MaxGeneration + 1)] = size;
            }
        }

        // The runtime has to stay suspended until all threads are done with the stacks.
        private static unsafe void RestartRuntimeAfterRoots(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            GlobalState* state = thread->State;
            Volatile.Write(ref thread->Heap->CurrentBackgroundGCState, BackgroundGCResetWriteWatch);
            if (JoinGCThreads(thread, JoinRestartRuntime))
            {
                // An ephemeral GC just before this already distributed the free regions, and they shouldn't age twice.
                if (state->DoEphemeralGC == 0)
                {
                    RunBackgroundStep(view, BackgroundStep.DistributeFreeRegions);
                }

                // Resetting software write watch is fast, and requires that the runtime is suspended.
                RunBackgroundStep(view, BackgroundStep.ResetSoftwareWriteWatch);
                Volatile.Write(ref state->ConcurrentMarkInProgress, 1U);
                Debug.Assert(state->DontRestartEE != 0);
                state->DontRestartEE = 0;
                state->LastAllocationResetSuspendedEndTime = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
                RunBackgroundStep(view, BackgroundStep.LetRuntimeProceed);
                RestartGCThreads(thread);
            }

            if (JoinGCThreads(thread, JoinAfterReset))
            {
                RunBackgroundStep(view, BackgroundStep.DisablePreemptiveMode);
                RunBackgroundStep(view, BackgroundStep.ResetHardwareWriteWatch);
                for (int i = 0; i < thread->HeapCount; i++)
                {
                    Volatile.Write(ref thread->Heaps[i]->CurrentBackgroundGCState, BackgroundGCMarkHandles);
                }

                Volatile.Write(ref state->CurrentConcurrentGCState, ConcurrentGCStateMarking);
                RunBackgroundStep(view, BackgroundStep.EnablePreemptiveMode);
                RestartGCThreads(thread);
            }

            RunBackgroundStep(view, BackgroundStep.DisablePreemptiveMode);
        }

        private static unsafe void MarkConcurrently(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            RunBackgroundStep(view, BackgroundStep.ScanHandles, 0, null, 1);
            Volatile.Write(ref heap->CurrentBackgroundGCState, BackgroundGCMarkStack);
            RunBackgroundStep(view, BackgroundStep.DrainMarkList);

            // Tuning has shown that there are advantages in doing this 2 times.
            RunBackgroundStep(view, BackgroundStep.RevisitWrittenPages, 0, null, 1);
            RunBackgroundStep(view, BackgroundStep.RevisitWrittenPages, 0, null, 1);

            RunBackgroundStep(view, BackgroundStep.EnablePreemptiveMode);
            if (thread->IsServer != 0 && JoinGCThreads(thread, JoinConcurrentOverflow))
            {
                ShareBackgroundOverflow(thread);
                RestartGCThreads(thread);
            }

            RunBackgroundStep(view, BackgroundStep.DisablePreemptiveMode);
            heap->BackgroundGCOverflowCount = 0;
            RunBackgroundStep(view, BackgroundStep.ProcessMarkOverflow, 0, null, 1);
            heap->BackgroundGCOverflowCount = 0;
            FireBackgroundEvent(view, BackgroundEvent.FirstConcurrentEnd);
        }

        // Makes all heaps process the overflow if there is one on any heap.
        private static unsafe void ShareBackgroundOverflow(GCThreadView* thread)
        {
            int overflow = 0;
            for (int i = 0; i < thread->HeapCount; i++)
            {
                if (thread->Heaps[i]->BackgroundOverflow != 0)
                {
                    overflow = 1;
                }
            }

            for (int i = 0; i < thread->HeapCount; i++)
            {
                thread->Heaps[i]->BackgroundOverflow = overflow;
            }
        }

        private static unsafe void SuspendRuntimeForFinalMark(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            GlobalState* state = thread->State;
            RunBackgroundStep(view, BackgroundStep.EnablePreemptiveMode);
            if (JoinGCThreads(thread, JoinSuspendRuntime))
            {
                RunBackgroundStep(view, BackgroundStep.ResetThreadsEvent);
                RestartGCThreads(thread);
            }

            if (thread->HeapNumber == 0)
            {
                RunBackgroundStep(view, BackgroundStep.EnterGCLock);
                state->SuspendedStartTime = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
                RunBackgroundStep(view, BackgroundStep.SuspendRuntime);
                RunGCStep(thread, GCStep.SetBackgroundThreadsEvent);
            }
            else
            {
                RunGCStep(thread, GCStep.WaitForBackgroundThreadsEvent);
            }

            Debug.Assert(state->Settings.Concurrent != 0);
            Debug.Assert(state->Settings.CondemnedGeneration == MaxGeneration);
            Volatile.Write(ref state->ConcurrentMarkInProgress, 0U);
        }

        // The runtime is suspended.
        private static unsafe void FinishMarking(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;
            RunBackgroundStep(view, BackgroundStep.CheckAllocationLock);
            Volatile.Write(ref heap->CurrentBackgroundGCState, BackgroundGCFinalMarking);
            FireBackgroundEvent(view, BackgroundEvent.SecondNonConcurrentBegin);

            // Corresponds to mark_absorb_new_alloc.
            RunBackgroundStep(view, BackgroundStep.FixAllocationContexts);
            heap->Gen0BricksCleared = 0;
            ClearGen0Bricks(heap);

            // Interior pointers can point to other heaps, so the bricks of gen0 have to be right on all of them.
            if (JoinGCThreads(thread, JoinAfterAbsorb))
            {
                state->InformationalEventEnabled =
                    RunBackgroundStep(view, BackgroundStep.BeginFinalMark) != 0 ? (byte)1 : (byte)0;
                if (state->InformationalEventEnabled != 0)
                {
                    BackgroundGCShared.s_lastMarkTime = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
                }

                RestartGCThreads(thread);
            }

            RunBackgroundStep(view, BackgroundStep.ScanRoots);
            RunBackgroundStep(view, BackgroundStep.ScanFinalizeQueueRoots);
            RunBackgroundStep(view, BackgroundStep.ScanHandles);
            RunBackgroundStep(view, BackgroundStep.RevisitWrittenPages);
            heap->BackgroundGCOverflowCount = 0;

            // Dependent handles need a special algorithm, see ScanDependentHandlesServer. This performs an initial scan without
            // processing any mark stack overflow. This is not guaranteed to complete the operation, but in a common case (where
            // there are no dependent handles that are due to be collected) it optimizes away further scans.
            RunBackgroundStep(view, BackgroundStep.ScanDependentHandlesInitially);
            ScanBackgroundDependentHandles(view);
            heap->BackgroundGCOverflowCount = 0;

#if FEATURE_JAVAMARSHAL
            if (JoinGCThreads(thread, JoinBridgeProcessing))
            {
                RunBackgroundMarkStep(view, MarkStep.ProcessBridgeObjects);
                RestartGCThreads(thread);
            }

            // Each thread gets an equal part of the bridge objects, and the last one also gets the remainder.
            BackgroundMarkView markView = default;
            RunBackgroundStep(view, BackgroundStep.InitializeMarkView, 0, &markView);
            nuint countPerHeap = state->GlobalBridgeObjectCount / (nuint)thread->HeapCount;
            nuint start = (nuint)thread->HeapNumber * countPerHeap;
            nuint end = thread->HeapNumber == thread->HeapCount - 1 ? state->GlobalBridgeObjectCount : start + countPerHeap;
            for (nuint i = start; i < end; i++)
            {
                RhpGCHeapBackgroundMarkSimple(&markView, state->GlobalBridgeList[i]);
            }

            RunBackgroundStep(view, BackgroundStep.DrainMarkQueue);
#endif

            if (JoinGCThreads(thread, JoinNullDeadShortWeak))
            {
                if (state->BackgroundGCTimeInfo is not null)
                {
                    state->BackgroundGCTimeInfo[TimeMarkSizedRef] = 0;
                }

                RecordBackgroundMarkTime(state, TimeMarkRoots);

                // The runtime doesn't have to track written pages anymore once it runs again.
                RunBackgroundStep(view, BackgroundStep.DisableSoftwareWriteWatch);
                RunBackgroundMarkStep(view, MarkStep.AfterScanRoots);
                RestartGCThreads(thread);
            }

            // Null out the target of short weak references that were not promoted.
            RunBackgroundMarkStep(view, MarkStep.ScanShortWeakPointers);
            if (JoinGCThreads(thread, JoinScanFinalization))
            {
                RecordBackgroundMarkTime(state, TimeMarkShortWeak);
                RestartGCThreads(thread);
            }

            RunBackgroundStep(view, BackgroundStep.ScanForFinalization);
            heap->BackgroundGCOverflowCount = 0;

            // Scan dependent handles again to promote any secondaries associated with primaries that were promoted for
            // finalization.
            ScanBackgroundDependentHandles(view);
            if (JoinGCThreads(thread, JoinNullDeadLongWeak))
            {
                RecordBackgroundMarkTime(state, TimeMarkScanFinalization);
                RestartGCThreads(thread);
            }

            // Null out the target of long weak references that were not promoted.
            RunBackgroundMarkStep(view, MarkStep.ScanWeakPointers);
            if (JoinGCThreads(thread, JoinNullDeadSyncblk))
            {
                RunBackgroundMarkStep(view, MarkStep.ScanWeakPointersBySingleThread);
                RecordBackgroundMarkTime(state, TimeMarkLongWeak);
                RestartGCThreads(thread);
            }
        }

        // Records how much there is to sweep.
        private static unsafe void PrepareForBackgroundSweep(BackgroundDriverView* view)
        {
            HeapState* heap = view->Thread.Heap;
            for (int generation = MaxGeneration; generation < TotalGenerationCount; generation++)
            {
                Generation* gen = GenerationOf(heap, generation);
                DynamicData* data = DynamicDataOf(heap, generation);
                data->BeginDataSize = unchecked(
                    SizeOfRegions(HeapSegmentReadWrite(gen->StartSegment)) - (gen->FreeListSpace + gen->FreeObjectSpace));
                data->SurvivedSize = 0;
                data->PinnedSurvivedSize = 0;
                data->ArtificialPinnedSurvivedSize = 0;
                data->AddedPinnedSize = 0;
            }

            for (int generation = 0; generation <= MaxGeneration; generation++)
            {
                heap->BackgroundSohSizeEndMark += SetBackgroundLimits(heap, generation);
            }

            // The sweep of the ephemeral generations races with the allocations of the application, which must not use what is
            // left in the current allocation contexts.
            RunBackgroundStep(view, BackgroundStep.RepairAllocationContexts);
        }

        // Makes the current end of each region the limit up to which the sweep goes. Returns the size of these.
        private static unsafe nuint SetBackgroundLimits(HeapState* heap, int generation)
        {
            nuint size = 0;
            HeapSegment* region = HeapSegmentReadWrite(GenerationOf(heap, generation)->StartSegment);
            Debug.Assert(region is not null);
            for (; region is not null; region = HeapSegmentNextReadWrite(region))
            {
                region->Flags &= ~HeapSegmentFlagsSwept;
                region->BackgroundAllocated = region->Allocated;
                size += (nuint)(region->BackgroundAllocated - region->Mem);
            }

            return size;
        }

        // Corresponds to background_scan_dependent_handles.
        private static unsafe void ScanBackgroundDependentHandles(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            if (thread->IsServer == 0)
            {
                bool unscannedPromotions = true;
                while (RunBackgroundMarkStep(view, MarkStep.UnpromotedDependentHandlesExist) != 0 && unscannedPromotions)
                {
                    unscannedPromotions = RunBackgroundStep(view, BackgroundStep.ProcessMarkOverflow) != 0;
                    if (RunBackgroundMarkStep(view, MarkStep.RescanDependentHandles) != 0)
                    {
                        unscannedPromotions = true;
                    }
                }

                RunBackgroundStep(view, BackgroundStep.ProcessMarkOverflow);
                return;
            }

            // See ScanDependentHandlesServer for how this works.
            Volatile.Write(ref BackgroundGCShared.s_unscannedPromotions, true);
            while (true)
            {
                if (RunBackgroundMarkStep(view, MarkStep.UnpromotedDependentHandlesExist) != 0)
                {
                    Volatile.Write(ref BackgroundGCShared.s_unpromotedHandles, true);
                }

                if (JoinGCThreads(thread, JoinScanDependentHandles))
                {
                    bool scanRequired = Volatile.Read(ref BackgroundGCShared.s_unscannedPromotions) &&
                        Volatile.Read(ref BackgroundGCShared.s_unpromotedHandles);
                    Volatile.Write(ref BackgroundGCShared.s_scanRequired, scanRequired);
                    Volatile.Write(ref BackgroundGCShared.s_unscannedPromotions, false);
                    Volatile.Write(ref BackgroundGCShared.s_unpromotedHandles, false);
                    if (!scanRequired)
                    {
                        ShareBackgroundOverflow(thread);
                    }

                    RestartGCThreads(thread);
                }

                if (RunBackgroundStep(view, BackgroundStep.ProcessMarkOverflow) != 0)
                {
                    Volatile.Write(ref BackgroundGCShared.s_unscannedPromotions, true);
                }

                if (!Volatile.Read(ref BackgroundGCShared.s_scanRequired))
                {
                    break;
                }

                if (JoinGCThreads(thread, JoinRescanDependentHandles))
                {
                    RestartGCThreads(thread);
                }

                if (RunBackgroundMarkStep(view, MarkStep.UnpromotedDependentHandlesExist) != 0 &&
                    RunBackgroundMarkStep(view, MarkStep.RescanDependentHandles) != 0)
                {
                    Volatile.Write(ref BackgroundGCShared.s_unscannedPromotions, true);
                }
            }
        }

        // Turns the objects that weren't marked into free space. The runtime is suspended when this starts, and runs again before
        // the actual sweeping. Corresponds to background_sweep.
        private static unsafe void BackgroundSweep(BackgroundDriverView* view)
        {
            GCThreadView* thread = &view->Thread;
            HeapState* heap = thread->Heap;
            GlobalState* state = thread->State;

            // The free list of the oldest generation normally stays while this sweeps.
            bool rebuildFreeList = thread->IsServer != 0 && state->TriggerBackgroundGCForRethreading != 0;
            for (int generation = 0; generation <= MaxGeneration; generation++)
            {
                ResetForBackgroundSweep(heap, generation, generation != MaxGeneration || rebuildFreeList);
            }

            FireBackgroundEvent(view, BackgroundEvent.SecondNonConcurrentEnd);
            Volatile.Write(ref heap->UohAllocationThreadCount, 0);
            Volatile.Write(ref heap->CurrentBackgroundGCState, BackgroundGCSweepSoh);
            RunGCStep(thread, GCStep.VerifyRegionLists);

            // These tell a foreground GC how far this sweep is.
            heap->CurrentSweepSegment = HeapSegmentReadWrite(GenerationOf(heap, MaxGeneration)->StartSegment);
            heap->CurrentSweepPosition = null;

            // Several threads can get here, so this avoids some of the writes.
            if (Volatile.Read(ref state->CurrentConcurrentGCState) != ConcurrentGCStatePlanning)
            {
                Volatile.Write(ref state->CurrentConcurrentGCState, ConcurrentGCStatePlanning);
            }

            for (int generation = MaxGeneration + 1; generation < TotalGenerationCount; generation++)
            {
                SetBackgroundLimits(heap, generation);
            }

            if (JoinGCThreads(thread, JoinRestartRuntime))
            {
                RestartGCThreads(thread);
            }

            if (thread->HeapNumber == 0)
            {
                RunBackgroundStep(view, BackgroundStep.RestartRuntime);
            }

            FireBackgroundEvent(view, BackgroundEvent.SecondConcurrentBegin);
            BackgroundMarkView markView = default;
            RunBackgroundStep(view, BackgroundStep.InitializeMarkView, 0, &markView);

            // There can't be a foreground GC during this because of the GC lock.
            BackgroundSweepEphemeralGenerations(view, &markView);
            if (JoinGCThreads(thread, JoinAfterEphemeralSweep))
            {
                RunBackgroundStep(view, BackgroundStep.DecideOnHeapWalk);
                RunBackgroundStep(view, BackgroundStep.LeaveGCLock);
                RestartGCThreads(thread);
            }

            RunBackgroundStep(view, BackgroundStep.DisablePreemptiveMode);
            RunBackgroundStep(view, BackgroundStep.InitializeMarkView, 0, &markView);
            BackgroundSweepOlderGenerations(view, &markView, rebuildFreeList);
            FireBackgroundEvent(view, BackgroundEvent.SecondConcurrentEnd);

            HeapSegment* region = HeapSegmentReadWrite(GenerationOf(heap, MaxGeneration)->StartSegment);
            Debug.Assert(region is not null);
            for (; region is not null; region = HeapSegmentNextReadWrite(region))
            {
                region->SavedBackgroundAllocated = region->BackgroundAllocated;
                region->BackgroundAllocated = null;
            }

            // Once threads can allocate UOH objects again they change the fragmentation, and this could see an intermediate value,
            // even one that is greater than the size of the generation.
            RunGCStep(thread, GCStep.ComputeNewDynamicData, MaxGeneration);

            // Adjust the sizes for what was allocated during the sweep.
            GenerationAccountingView accounting = default;
            RunGCStep(thread, GCStep.InitializeAccountingView, 0, &accounting);
            nuint* allocated = (nuint*)&heap->UohAllocatedBackgroundGCPlanning;
            for (int generation = MaxGeneration + 1; generation < TotalGenerationCount; generation++)
            {
                int index = generation - (MaxGeneration + 1);
                Debug.Assert(((nuint*)&heap->UohAllocatedBackgroundGCMarking)[index] == 0);
                Debug.Assert(((nuint*)&heap->UohAllocatedNoBackgroundGC)[index] == 0);
                accounting.Records[generation].SizeBefore += allocated[index];
            }

            Volatile.Write(ref heap->CurrentBackgroundGCState, BackgroundGCNotInProcess);

            // There can be a foreground GC before the global state changes, and that could delete the region.
            heap->CurrentSweepSegment = null;

            RunBackgroundStep(view, BackgroundStep.EnablePreemptiveMode);
            if (JoinGCThreads(thread, JoinSetStateFree))
            {
                Volatile.Write(ref state->CurrentConcurrentGCState, ConcurrentGCStateFree);
                RunBackgroundStep(view, BackgroundStep.UpdateStableSize);
                RestartGCThreads(thread);
            }

            RunBackgroundStep(view, BackgroundStep.DisablePreemptiveMode);
            RunBackgroundStep(view, BackgroundStep.LeaveUohLock);
        }

        private static unsafe void ResetForBackgroundSweep(HeapState* heap, int generation, bool clearFreeList)
        {
            Generation* gen = GenerationOf(heap, generation);
            if (clearFreeList)
            {
                ClearFreeList(&gen->FreeListAllocator);
                gen->FreeListSpace = 0;
                gen->FreeObjectSpace = 0;
            }

            gen->FreeListAllocated = 0;
            gen->EndSegmentAllocated = 0;
            gen->CondemnedAllocated = 0;
            gen->SweepAllocated = 0;

            // So that a foreground GC can allocate in the older generations.
            gen->AllocationContext.Pointer = null;
            gen->AllocationContext.Limit = null;
            gen->AllocationSegment = HeapSegmentReadWrite(gen->StartSegment);
        }

        // Corresponds to allocator::clear.
        private static unsafe void ClearFreeList(FreeListAllocator* allocator)
        {
            allocator->FirstBucket.Head = null;
            allocator->FirstBucket.Tail = null;
            for (uint i = 1; i < allocator->BucketCount; i++)
            {
                allocator->Buckets[i - 1].Head = null;
                allocator->Buckets[i - 1].Tail = null;
            }
        }

        // Corresponds to background_ephemeral_sweep.
        private static unsafe void BackgroundSweepEphemeralGenerations(BackgroundDriverView* view, BackgroundMarkView* markView)
        {
            HeapState* heap = view->Thread.Heap;

            // The application is allocating in gen0, so this collects the free list for it separately and then publishes it.
            AllocationList youngestFreeList = default;
            nuint youngestFreeListSpace = 0;
            nuint youngestFreeObjectSpace = 0;
            for (int generation = 0; generation < MaxGeneration; generation++)
            {
                // The free object space might not be 0 because of the allocator.
                Debug.Assert(GenerationOf(heap, generation)->FreeListSpace == 0);
            }

            for (int generation = MaxGeneration - 1; generation >= 0; generation--)
            {
                Generation* gen = GenerationOf(heap, generation);
                BackgroundSweepViews views = default;
                RunBackgroundStep(view, BackgroundStep.InitializeSweepViews, generation, &views);
                views.Sweep.Mark = markView;
                views.Sweep.FreeLists = &views.FreeLists;
                if (generation == 0)
                {
                    Debug.Assert(gen->FreeListAllocator.BucketCount == 1);
                    views.FreeLists.FirstBucket = &youngestFreeList;
                    views.FreeLists.FreeListSpace = &youngestFreeListSpace;
                    views.FreeLists.FreeObjectSpace = &youngestFreeObjectSpace;
                }

                RhpGCHeapBackgroundSweepEphemeral(&views.Sweep, gen->StartSegment);
                DynamicDataOf(heap, generation)->Fragmentation = gen->FreeListSpace + gen->FreeObjectSpace;
            }

            Generation* youngest = GenerationOf(heap, 0);
            youngest->FreeListSpace = youngestFreeListSpace;
            youngest->FreeObjectSpace = youngestFreeObjectSpace;
            DynamicDataOf(heap, 0)->Fragmentation = youngestFreeListSpace + youngestFreeObjectSpace;

            // The allocator checks the head first, so the tail has to be visible before it.
            youngest->FreeListAllocator.FirstBucket.Tail = youngestFreeList.Tail;
            Volatile.Write(ref *(nint*)&youngest->FreeListAllocator.FirstBucket.Head, (nint)youngestFreeList.Head);
        }

        private static unsafe void BackgroundSweepOlderGenerations(
            BackgroundDriverView* view, BackgroundMarkView* markView, bool rebuildFreeList)
        {
            HeapState* heap = view->Thread.Heap;
            int objectCount = 0;
            for (int generation = MaxGeneration; generation < TotalGenerationCount; generation++)
            {
                Generation* gen = GenerationOf(heap, generation);
                HeapSegment* startRegion = HeapSegmentReadWrite(gen->StartSegment);
                Debug.Assert(startRegion is not null);
                if (generation > MaxGeneration)
                {
                    // Threads can allocate UOH objects while this sweeps the SOH, so the free lists are only cleared now.
                    ResetForBackgroundSweep(heap, generation, clearFreeList: true);
                }

                BackgroundSweepViews views = default;
                RunBackgroundStep(view, BackgroundStep.InitializeSweepViews, generation, &views);
                views.Sweep.Mark = markView;
                views.Sweep.FreeLists = &views.FreeLists;
                views.Sweep.RebuildFreeList = rebuildFreeList ? 1 : 0;
                views.Sweep.MaxObjectCount = MaxObjectsSweptAtOnce;
                views.Sweep.ObjectCount = objectCount;
                RhpGCHeapBackgroundSweepGeneration(&views.Sweep, startRegion);
                objectCount = views.Sweep.ObjectCount;

                gen->AllocationSegment = HeapSegmentReadWrite(gen->StartSegment);
                Debug.Assert(gen->AllocationSegment is not null);
                if (generation == MaxGeneration)
                {
                    FireBackgroundEvent(view, BackgroundEvent.FirstSweepEnd);

                    // From here on no thread can allocate UOH objects. The ones that already do have to be done first.
                    RunBackgroundStep(view, BackgroundStep.EnterUohLock);
                    while (Volatile.Read(ref heap->UohAllocationThreadCount) != 0)
                    {
                        for (uint i = 0; i < view->Thread.SpinCountUnit; i++)
                        {
                            if (Volatile.Read(ref heap->UohAllocationThreadCount) == 0)
                            {
                                break;
                            }

                            InternalCalls.RhpGCHeapYieldProcessor();
                        }

                        if (Volatile.Read(ref heap->UohAllocationThreadCount) != 0)
                        {
                            InternalCalls.RhpGCHeapYieldThread();
                        }
                    }

                    Volatile.Write(ref heap->CurrentBackgroundGCState, BackgroundGCSweepUoh);
                }
            }
        }

        // Corresponds to record_mark_time.
        private static unsafe void RecordBackgroundMarkTime(GlobalState* state, int timeKind)
        {
            if (state->InformationalEventEnabled != 0)
            {
                ulong currentTime = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
                ulong elapsed = currentTime - BackgroundGCShared.s_lastMarkTime;
                state->BackgroundGCTimeInfo[timeKind] = elapsed < uint.MaxValue ? elapsed : uint.MaxValue;
                BackgroundGCShared.s_lastMarkTime = currentTime;
            }
        }

        private static unsafe void FireBackgroundEvent(BackgroundDriverView* view, BackgroundEvent backgroundEvent) =>
            RunBackgroundStep(view, BackgroundStep.FireEvent, (int)backgroundEvent);

        // The value is 1 for the steps that mark if they run concurrently.
        private static unsafe nuint RunBackgroundStep(
            BackgroundDriverView* view, BackgroundStep step, int number = 0, void* pointer = null, nuint value = 0)
        {
            return InternalCalls.RhpGCHeapBackgroundStep(
                view->Thread.Heap, (int)step, number, view->ScanContext, pointer, value);
        }

        // For the parts that are the same as in a foreground GC, once the runtime is suspended.
        private static unsafe nuint RunBackgroundMarkStep(BackgroundDriverView* view, MarkStep step) =>
            InternalCalls.RhpGCHeapMarkStep(view->Thread.Heap, (int)step, MaxGeneration, view->ScanContext, null);
    }
}
