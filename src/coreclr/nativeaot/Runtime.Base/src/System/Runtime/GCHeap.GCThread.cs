// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Threading;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        // What each phase of a GC needs on a GC thread. Corresponds to gc_thread_view.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct GCThreadView
        {
            // The heap of this thread, and all of the heaps.
            internal HeapState* Heap;
            internal HeapState** Heaps;
            internal GlobalState* State;
            // Null for Workstation GC.
            internal JoinState* Join;
            internal int HeapCount;
            internal int HeapNumber;
            internal int IsServer;
            internal uint SpinCountUnit;
        }

        // bgc_initialized
        private const int BackgroundGCInitialized = 1;

        private static unsafe Generation* GenerationOf(HeapState* heap, int generation) =>
            (Generation*)&heap->Generations + generation;

        private static unsafe DynamicData* DynamicDataOf(HeapState* heap, int generation) =>
            (DynamicData*)&heap->DynamicData + generation;

        // Returns true on the thread that has to do the work which the other threads wait for, and then to call
        // RestartGCThreads.
        private static unsafe bool JoinGCThreads(GCThreadView* thread, int joinId)
        {
            JoinState* join = thread->Join;
            if (join is null)
            {
                return true;
            }

            RhpGCHeapJoin(join, thread->HeapNumber, joinId, thread->SpinCountUnit);
            return Volatile.Read(ref join->Wait.Joined) != 0;
        }

        private static unsafe void RestartGCThreads(GCThreadView* thread)
        {
            if (thread->Join is not null)
            {
                RhpGCHeapJoinRestart(thread->Join);
            }
        }

        // Corresponds to is_bgc_in_progress. All heaps enter and leave the initialized state while the runtime is suspended, so
        // it's enough to check one of them.
        private static unsafe bool IsBackgroundGCInProgress(GCThreadView* thread)
        {
            return Volatile.Read(ref thread->State->GCBackgroundRunning) != 0 ||
                Volatile.Read(ref thread->Heaps[0]->CurrentBackgroundGCState) == BackgroundGCInitialized;
        }
    }
}
