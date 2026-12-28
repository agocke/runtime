// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Threading;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    // What the threads of Server GC do between and around GCs. There's one thread per heap.
    //
    // These threads aren't attached to the runtime, so nothing suspends them or walks their stacks, and this code runs while the
    // application does.
    internal static partial class RuntimeExports
    {
        // Has to match gc_thread_loop_view in collect.cpp.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct GCThreadLoopView
        {
            internal GCDriverView Driver;
            internal HeapCountData* HeapCountData;
            internal int MaxHeapCount;
        }

        // DECOMMIT_TIME_STEP_MILLISECONDS
        private const uint DecommitTimeStepMilliseconds = 100;

        // pause_no_gc
        private const int DriverPauseNoGC = 4;

        // Correspond to hc_record_stage.
        private const int HeapCountRecordSetLastHeaps = 0;
        private const int HeapCountRecordBeforeCheckTimeout = 1;
        private const int HeapCountRecordBeforeCheckGCStart = 2;
        private const int HeapCountRecordStillActive = 4;
        private const int HeapCountRecordBecameActive = 5;
        private const int HeapCountRecordBecameInactive = 6;
        private const int HeapCountRecordInactiveWaiting = 7;
        private const int HeapCountRecordCancelledPrepare = 8;
        private const int HeapCountRecordCancelledBackgroundGC = 9;

        // Never returns. Corresponds to gc_thread_function.
        [RuntimeExport("RhpGCHeapRunGCThread")]
        internal static unsafe void RhpGCHeapRunGCThread(GCThreadLoopView* view)
        {
            GCThreadView* thread = &view->Driver.Thread;
            RefreshThreadLoopView(view);
            GlobalState* state = thread->State;
            while (true)
            {
                RunGCStep(thread, GCStep.CheckBeforeWaiting);
                if (thread->HeapNumber == 0)
                {
                    if (!WaitForGCRequest(view))
                    {
                        continue;
                    }

                    StartGC(view);
                }
                else if (!WaitForStartOfGC(view))
                {
                    continue;
                }

                Debug.Assert(thread->HeapNumber == 0 || state->ProceedWithGC != 0);
                if (state->ProceedWithGC != 0)
                {
                    int savedPauseMode = state->Settings.PauseMode;
                    uint startBackgroundGC = RhpGCHeapRunGarbageCollect(&view->Driver);
                    Debug.Assert(startBackgroundGC == 0);
                    if (savedPauseMode == DriverPauseNoGC)
                    {
                        RunGCStep(thread, GCStep.AllocateForNoGCRegion);
                    }

                    if (state->ProvisionalModeTriggerFullGC != 0)
                    {
                        // Corresponds to garbage_collect_pm_full_gc.
                        Debug.Assert(state->Settings.CondemnedGeneration == MaxGeneration);
                        Debug.Assert(state->Settings.Concurrent == 0);
                        RunBlockingGC(thread);
                    }
                }

                if (thread->HeapNumber == 0)
                {
                    EndGC(thread);
                }
                else
                {
                    WaitUntilThreadsCanRestart(thread);
                    RunGCStep(thread, GCStep.SetGCDone, 0, thread->Heap);
                }
            }
        }

        // The number of heaps changes over time.
        private static unsafe void RefreshThreadLoopView(GCThreadLoopView* view)
        {
            // The heap has to be set for this already.
            RunGCStep(&view->Driver.Thread, GCStep.InitializeThreadLoopView, 0, view);
        }

        // Waits until a thread of the application triggers a GC. Returns false if it did something else instead.
        private static unsafe bool WaitForGCRequest(GCThreadLoopView* view)
        {
            GCThreadView* thread = &view->Driver.Thread;
            GlobalState* state = thread->State;
            HeapCountData* data = view->HeapCountData;
            uint timeout = state->GradualDecommitInProgress != 0 ? DecommitTimeStepMilliseconds : InfiniteTimeout;

            // This can only start to be in progress while the runtime is suspended.
            if (Volatile.Read(ref state->GCBackgroundRunning) == 0 && data->ShouldChangeHeapCount != 0)
            {
                Debug.Assert(state->DynamicAdaptationMode == DynamicAdaptationToApplicationSizes);
                HeapCountSample* sample = &data->Sample0 + data->SampleIndex;
                timeout = unchecked((uint)(sample->ElapsedBetweenGcs / 1000 / 3));
                if (timeout > DecommitTimeStepMilliseconds)
                {
                    timeout = DecommitTimeStepMilliseconds;
                }

                if (timeout < 1)
                {
                    timeout = 1;
                }
            }

            if (RunGCStep(thread, GCStep.WaitForGCRequest, 0, null, timeout) != 0)
            {
                if (data->ShouldChangeHeapCount != 0 && Volatile.Read(ref state->GCBackgroundRunning) == 0)
                {
                    RunGCStep(thread, GCStep.RecordHeapCountHistory, HeapCountRecordBeforeCheckTimeout);
                    CheckHeapCount(view);
                }

                DecommitGradually(thread);
                return false;
            }

            if (data->ShouldChangeHeapCount != 0 && Volatile.Read(ref state->GCBackgroundRunning) == 0)
            {
                // This was a request to do a GC, so one has to follow.
                RunGCStep(thread, GCStep.RecordHeapCountHistory, HeapCountRecordBeforeCheckGCStart);
                CheckHeapCount(view);
            }

            // The threads that should have become idle have to at least reach the place where they are about to wait.
            RefreshThreadLoopView(view);
            if (state->DynamicAdaptationMode == DynamicAdaptationToApplicationSizes && thread->HeapCount != data->LastHeapCount)
            {
                WaitForIdleThreadCount(data, view->MaxHeapCount - thread->HeapCount);
                RunGCStep(thread, GCStep.RecordHeapCountHistory, HeapCountRecordSetLastHeaps);
                data->LastHeapCount = thread->HeapCount;
            }

            return true;
        }

        private static unsafe void WaitForIdleThreadCount(HeapCountData* data, int idleThreadCount)
        {
            const int SpinCount = 1024;
            while (Volatile.Read(ref data->IdleThreadCount) != idleThreadCount)
            {
                for (int i = 0; i < SpinCount && Volatile.Read(ref data->IdleThreadCount) != idleThreadCount; i++)
                {
                    InternalCalls.RhpGCHeapYieldProcessor();
                }

                if (Volatile.Read(ref data->IdleThreadCount) != idleThreadCount)
                {
                    InternalCalls.RhpGCHeapYieldThread();
                }
            }
        }

        // Suspends the runtime, and lets the other threads start if there's a GC to do.
        private static unsafe void StartGC(GCThreadLoopView* view)
        {
            GCThreadView* thread = &view->Driver.Thread;
            GlobalState* state = thread->State;
            state->SuspendedStartTime = InternalCalls.RhpGCHeapGetHighPrecisionTimestamp();
            RunGCStep(thread, GCStep.SuspendRuntime);
            state->ProceedWithGC = 1;
            if (RunGCStep(thread, GCStep.ShouldProceedWithGC) == 0)
            {
                RunGCStep(thread, GCStep.CountGCForNoGCRegion);
                state->ProceedWithGC = 0;
                return;
            }

            RunGCStep(thread, GCStep.InitializeSettings);

            // The other threads must not take this for a request to change the number of heaps, see WaitForStartOfGC.
            Debug.Assert(state->DynamicAdaptationMode != DynamicAdaptationToApplicationSizes ||
                view->HeapCountData->NewHeapCount == thread->HeapCount);

            // What this GC has to do was only decided after the runtime was suspended.
            RefreshThreadLoopView(view);
            RunGCStep(thread, GCStep.SetStartEvent);
        }

        // Waits until the first thread starts a GC. Returns false if it changed the number of heaps instead.
        private static unsafe bool WaitForStartOfGC(GCThreadLoopView* view)
        {
            GCThreadView* thread = &view->Driver.Thread;
            GlobalState* state = thread->State;
            HeapCountData* data = view->HeapCountData;
            RunGCStep(thread, GCStep.WaitForStartEvent);
            RefreshThreadLoopView(view);
            if (state->DynamicAdaptationMode != DynamicAdaptationToApplicationSizes || data->NewHeapCount == thread->HeapCount)
            {
                return true;
            }

            // Threads that have been participating have work to do for the change. The ones that will be participating have to be
            // woken up now instead of at some later time.
            int oldHeapCount = thread->HeapCount;
            int newHeapCount = data->NewHeapCount;
            if (thread->HeapNumber >= (newHeapCount > oldHeapCount ? newHeapCount : oldHeapCount))
            {
                RunGCStep(thread, GCStep.WaitWhileIdle, HeapCountRecordInactiveWaiting);
                return false;
            }

            RunGCStep(thread, GCStep.ChangeHeapCount, newHeapCount);
            if (newHeapCount < oldHeapCount)
            {
                // The join only expects the remaining threads from now on.
                if (thread->HeapNumber < newHeapCount)
                {
                    RunGCStep(thread, GCStep.RecordHeapCountHistory, HeapCountRecordStillActive);
                }
                else
                {
                    RunGCStep(thread, GCStep.WaitWhileIdle, HeapCountRecordBecameInactive);
                }
            }
            else
            {
                RunGCStep(thread, GCStep.RecordHeapCountHistory,
                    thread->HeapNumber < oldHeapCount ? HeapCountRecordStillActive : HeapCountRecordBecameActive);
            }

            return false;
        }

        // Changes the number of heaps to the one that was decided on, if that's possible. Corresponds to check_heap_count.
        private static unsafe void CheckHeapCount(GCThreadLoopView* view)
        {
            GCThreadView* thread = &view->Driver.Thread;
            GlobalState* state = thread->State;
            HeapCountData* data = view->HeapCountData;
            RefreshThreadLoopView(view);
            int heapCount = thread->HeapCount;
            data->NewHeapCount = data->HeapCountToChangeTo;
            Debug.Assert(data->NewHeapCount != heapCount);
            if (data->NewHeapCount != heapCount)
            {
                // Threads can't allocate while the number of heaps changes.
                RunGCStep(thread, GCStep.SuspendRuntime, 0, null, 1);
                if (Volatile.Read(ref state->GCBackgroundRunning) != 0)
                {
                    RunGCStep(thread, GCStep.RecordHeapCountHistory, HeapCountRecordCancelledBackgroundGC);
                    state->HeapCountChangeCancelledCountBackgroundGC++;
                    data->NewHeapCount = heapCount;
                }
            }

            if (data->NewHeapCount != heapCount &&
                RunGCStep(thread, GCStep.PrepareToChangeHeapCount, data->NewHeapCount) == 0)
            {
                // There aren't sufficient resources.
                RunGCStep(thread, GCStep.RecordHeapCountHistory, HeapCountRecordCancelledPrepare);
                state->HeapCountChangeCancelledCountPrepare++;
                data->NewHeapCount = heapCount;
            }

            if (data->NewHeapCount == heapCount)
            {
                data->ProcessedSamplesCount = data->CurrentSamplesCount;
                data->ProcessedGen2SamplesCount = data->CurrentGen2SamplesCount;
                data->ShouldChangeHeapCount = 0;
                RunGCStep(thread, GCStep.RestartRuntime);
                return;
            }

            int newHeapCount = data->NewHeapCount;
            Debug.Assert(data->InitOnly == 0);

            // Nothing can prevent the change anymore. All of the old and new threads take part in it.
            RunGCStep(thread, GCStep.SetJoinThreadCount, newHeapCount > heapCount ? newHeapCount : heapCount);
            if (heapCount < newHeapCount)
            {
                RunGCStep(thread, GCStep.WakeIdleThreads, newHeapCount);
            }

            // The other threads see that the numbers are different, so they don't take this for a request to do a GC.
            RunGCStep(thread, GCStep.SetStartEvent);
            RunGCStep(thread, GCStep.ChangeHeapCount, newHeapCount);
            RunGCStep(thread, GCStep.RestartRuntime);
            data->ShouldChangeHeapCount = 0;
        }

        // The part of the end of a GC that the first thread does.
        private static unsafe void EndGC(GCThreadView* thread)
        {
            GlobalState* state = thread->State;
            if (state->ProceedWithGC != 0 && Volatile.Read(ref state->Settings.Concurrent) == 0)
            {
                RunGCStep(thread, GCStep.FinishGC);
            }

            RecoverBackgroundGCSettings(thread);
            RunGCStep(thread, GCStep.ReleaseMoreSpaceLocks);
            Volatile.Write(ref state->GCStarted, 0);
            RunGCStep(thread, GCStep.RestartRuntimeAfterGC);
            Volatile.Write(ref state->InternalGCDone, (byte)1);
            if (state->ProceedWithGC != 0)
            {
                RunGCStep(thread, GCStep.SetGCDone, 0, thread->Heap);
            }
            else
            {
                // The other threads didn't wake up without a GC, so this has to be done for them.
                for (int i = 0; i < thread->HeapCount; i++)
                {
                    RunGCStep(thread, GCStep.SetGCDone, 0, thread->Heaps[i]);
                }
            }

            DecommitGradually(thread);
        }

        private static unsafe void DecommitGradually(GCThreadView* thread)
        {
            if (thread->State->GradualDecommitInProgress != 0)
            {
                thread->State->GradualDecommitInProgress =
                    RunGCStep(thread, GCStep.Decommit, 0, null, DecommitTimeStepMilliseconds) != 0 ? 1 : 0;
            }
        }

        // Waits until the first thread is far enough with restarting the runtime that threads of the application can run.
        private static unsafe void WaitUntilThreadsCanRestart(GCThreadView* thread)
        {
            int spinCount = 32 * (thread->HeapCount - 1);
            while (!CanThreadsRestart(thread))
            {
                for (int i = 0; i < spinCount && !CanThreadsRestart(thread); i++)
                {
                    InternalCalls.RhpGCHeapYieldProcessor();
                }

                if (!CanThreadsRestart(thread))
                {
                    InternalCalls.RhpGCHeapYieldThread();
                }
            }
        }

        private static unsafe bool CanThreadsRestart(GCThreadView* thread) =>
            Volatile.Read(ref thread->State->InternalGCDone) != 0 || RunGCStep(thread, GCStep.IsSafeToRestartThreads) != 0;
    }
}
