// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Threading;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private const int MslLockFree = -1;
        private const int MslLockTaken = 0;
        private const int MslLockDecommissioned = 1;
        private const int MslRetryDifferentHeap = 1;
        private const uint InfiniteTimeout = uint.MaxValue;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool IsGcInProgress(UohMslView* view)
        {
            return Volatile.Read(ref *view->GcInProgress) != 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool ShouldMoveHeap(UohMslView* view)
        {
            return view->IsMultipleHeaps != 0 &&
                Volatile.Read(ref *view->Lock) == MslLockDecommissioned;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe int EnterSpinLockMsl(UohMslView* view)
        {
            if (Interlocked.CompareExchange(ref *view->Lock, MslLockTaken, MslLockFree) == MslLockFree)
            {
                return 0;
            }

            return EnterSpinLockMslHelper(view);
        }

        private static unsafe int EnterSpinLockMslHelper(UohMslView* view)
        {
            do
            {
                uint i = 0;
                while (Volatile.Read(ref *view->Lock) != MslLockFree)
                {
                    if (ShouldMoveHeap(view))
                    {
                        return MslRetryDifferentHeap;
                    }

                    if ((++i & 7) != 0 && !IsGcInProgress(view))
                    {
                        if (view->NumProcessors > 1)
                        {
                            uint spinCount = unchecked((uint)Volatile.Read(ref *(int*)view->YpSpinCountUnit));
                            if (view->IsMultipleHeaps == 0)
                            {
                                spinCount = unchecked(32 * spinCount);
                            }

                            for (uint j = 0; j < spinCount; j++)
                            {
                                if (Volatile.Read(ref *view->Lock) == MslLockFree || IsGcInProgress(view))
                                {
                                    break;
                                }
                                InternalCalls.RhpGCHeapYieldProcessor();
                            }

                            if (Volatile.Read(ref *view->Lock) != MslLockFree && !IsGcInProgress(view))
                            {
                                SafeSwitchToThread();
                            }
                        }
                        else
                        {
                            SafeSwitchToThread();
                        }
                    }
                    else
                    {
                        WaitLongerNoInstru((int)i, view);
                    }
                }
            }
            while (Interlocked.CompareExchange(ref *view->Lock, MslLockTaken, MslLockFree) != MslLockFree);

            return 0;
        }

        private static unsafe void WaitLongerNoInstru(int i, UohMslView* view)
        {
            // Managed callers are always cooperative, so the native bToggleGC is always true and the
            // g_fSuspensionPending > 0 WaitUntilGCComplete branch is unreachable. Each P/Invoke below is the
            // enable_preemptive/disable_preemptive pair; its return performs the trap check.
            if (Volatile.Read(ref *view->SuspensionPending) == 0)
            {
                if (view->NumProcessors > 1)
                {
                    InternalCalls.RhpGCHeapYieldProcessor();
                    if ((i & 0x1f) != 0)
                    {
                        InternalCalls.RhpGCHeapYieldThreadForGc();
                    }
                    else
                    {
                        InternalCalls.RhpGCHeapSleepForGc(5);
                    }
                }
                else
                {
                    InternalCalls.RhpGCHeapSleepForGc(5);
                }
            }
            else
            {
                InternalCalls.RhpGCHeapPreemptiveCheckpoint();
            }

#if DEBUG
            if (Volatile.Read(ref *view->GcStarted) != 0)
            {
                WaitForGcDone(view);
            }
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void SafeSwitchToThread()
        {
            InternalCalls.RhpGCHeapYieldThreadForGc();
        }

        private static unsafe uint WaitForGcDone(UohMslView* view)
        {
            uint result = 0;
            while (Volatile.Read(ref *view->GcStarted) != 0)
            {
                InternalCalls.RhpGCHeapUohGetMslView(view->Heap, view);
                result = InternalCalls.RhpGCHeapWaitForEvent(view->GcDoneEvent, InfiniteTimeout);
            }

            return result;
        }

        private static unsafe void LeaveSpinLock(UohMslView* view)
        {
            if (view->ReleasedByGc is not null)
            {
                Volatile.Write(ref *view->ReleasedByGc, view->CurrentThreadCreatedByGc);
                Volatile.Write(ref *view->HoldingThread, (nint)(-1));
            }

            if (Volatile.Read(ref *view->Lock) != MslLockFree)
            {
                Volatile.Write(ref *view->Lock, MslLockFree);
            }
        }
    }
}
