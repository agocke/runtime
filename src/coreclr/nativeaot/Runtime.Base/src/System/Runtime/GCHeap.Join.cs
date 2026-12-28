// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Threading;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        // Lets the GC threads of all heaps wait for each other. Corresponds to t_join, and has to match join_structure in
        // gcinternal.h.
        [StructLayout(LayoutKind.Sequential)]
        internal struct JoinState
        {
            // These have separate cache lines because of how often they are written: never while the threads run, once
            // per join and by every thread in a join.
            internal JoinShared Shared;
            internal JoinWait Wait;
            internal JoinLocks Locks;
        }

        // HS_CACHE_LINE_SIZE
        private const int JoinCacheLineSize = 128;

        [StructLayout(LayoutKind.Sequential, Size = JoinCacheLineSize)]
        internal struct JoinShared
        {
            internal int ThreadCount;
        }

        [StructLayout(LayoutKind.Sequential, Size = JoinCacheLineSize)]
        internal unsafe struct JoinWait
        {
            // The threads of a join wait for the event that the color selects.
            internal GCEventData* Event0;
            internal GCEventData* Event1;
            internal GCEventData* FirstThreadArrivedEvent;
            internal int LockColor;
            internal int WaitDone;
            internal int Joined;
        }

        [StructLayout(LayoutKind.Sequential, Size = JoinCacheLineSize)]
        internal struct JoinLocks
        {
            internal int JoinLock;
            internal int ReverseJoinLock;
            internal int Id;
            // gc_join_flavor
            internal int Flavor;
        }

        // Correspond to join_time, join_type and join_heap_index.
        private const int JoinTimeStart = 0;
        private const int JoinTimeEnd = 1;
        private const int JoinTypeLastJoin = 0;
        private const int JoinTypeJoin = 1;
        private const int JoinTypeRestart = 2;
        private const int JoinTypeFirstReverseJoin = 3;
        private const int JoinHeapRestart = 100;
        private const int JoinHeapReverseRestart = 200;

        [RuntimeExport("RhpGCHeapJoinInitialize")]
        internal static unsafe uint RhpGCHeapJoinInitialize(JoinState* join, int threadCount, int flavor)
        {
            Debug.Assert(sizeof(JoinState) == JoinCacheLineSize * 3);
            join->Shared.ThreadCount = threadCount;
            Volatile.Write(ref join->Wait.LockColor, 0);
            for (int i = 0; i < 3; i++)
            {
                GCEventData** joinedEvent = &join->Wait.Event0 + i;
                if (*joinedEvent is null)
                {
                    Volatile.Write(ref join->Wait.Joined, 0);
                    *joinedEvent = RhpGCEventCreate(1, 0);
                    if (*joinedEvent is null)
                    {
                        return 0;
                    }
                }
            }

            Volatile.Write(ref join->Locks.JoinLock, threadCount);
            Volatile.Write(ref join->Locks.ReverseJoinLock, threadCount);
            Volatile.Write(ref join->Wait.WaitDone, 0);
            join->Locks.Flavor = flavor;
            return 1;
        }

        // Waits until all threads have called this. The last one returns with Joined set, and lets the others continue by
        // calling RhpGCHeapJoinRestart.
        [RuntimeExport("RhpGCHeapJoin")]
        internal static unsafe void RhpGCHeapJoin(JoinState* join, int heapNumber, int joinId, uint spinCountUnit)
        {
            Debug.Assert(Volatile.Read(ref join->Wait.Joined) == 0);
            int color = Volatile.Read(ref join->Wait.LockColor);
            if (Interlocked.Decrement(ref join->Locks.JoinLock) != 0)
            {
                InternalCalls.RhpGCHeapFireJoin(heapNumber, JoinTimeStart, JoinTypeJoin, joinId);

                // The event can still be signaled after waiting for it even though the color hasn't changed, if the thread
                // that is about to reset it was preempted.
                while (color == Volatile.Read(ref join->Wait.LockColor))
                {
                    int spinCount = unchecked((int)(128 * spinCountUnit));
                    for (int j = 0; j < spinCount; j++)
                    {
                        if (color != Volatile.Read(ref join->Wait.LockColor))
                        {
                            break;
                        }

                        InternalCalls.RhpGCHeapYieldProcessor();
                    }

                    // If the color still hasn't changed after spinning, wait for the event.
                    if (color == Volatile.Read(ref join->Wait.LockColor))
                    {
                        WaitForJoinEvent((&join->Wait.Event0)[color]);
                    }
                }

                InternalCalls.RhpGCHeapFireJoin(heapNumber, JoinTimeEnd, JoinTypeJoin, joinId);
            }
            else
            {
                InternalCalls.RhpGCHeapFireJoin(heapNumber, JoinTimeStart, JoinTypeLastJoin, joinId);
                Volatile.Write(ref join->Wait.Joined, 1);
                RhpGCEventReset((&join->Wait.Event0)[color ^ 1]);
                join->Locks.Id = joinId;
            }
        }

        [RuntimeExport("RhpGCHeapJoinRestart")]
        internal static unsafe void RhpGCHeapJoinRestart(JoinState* join)
        {
            InternalCalls.RhpGCHeapFireJoin(JoinHeapRestart, JoinTimeStart, JoinTypeRestart, -1);
            Debug.Assert(Volatile.Read(ref join->Wait.Joined) != 0);
            Volatile.Write(ref join->Wait.Joined, 0);
            Volatile.Write(ref join->Locks.JoinLock, join->Shared.ThreadCount);
            int color = Volatile.Read(ref join->Wait.LockColor);
            Volatile.Write(ref join->Wait.LockColor, color ^ 1);
            RhpGCEventSet((&join->Wait.Event0)[color]);
            InternalCalls.RhpGCHeapFireJoin(JoinHeapRestart, JoinTimeEnd, JoinTypeRestart, -1);
        }

        // Reverse join: returns 1 on the first thread that gets here, which does the work. The other ones wait until it has
        // called RhpGCHeapReverseJoinRestart and get 0. A thread can't call this twice in a row.
        [RuntimeExport("RhpGCHeapReverseJoin")]
        internal static unsafe uint RhpGCHeapReverseJoin(JoinState* join, int heapNumber, int joinId, uint spinCountUnit)
        {
            int threadCount = join->Shared.ThreadCount;
            if (threadCount == 1)
            {
                return 1;
            }

            if (Interlocked.CompareExchange(ref join->Locks.ReverseJoinLock, 0, threadCount) != 0)
            {
                InternalCalls.RhpGCHeapFireJoin(heapNumber, JoinTimeStart, JoinTypeFirstReverseJoin, joinId);
                return 1;
            }

            InternalCalls.RhpGCHeapFireJoin(heapNumber, JoinTimeStart, JoinTypeJoin, joinId);
            do
            {
                int spinCount = unchecked((int)(256 * spinCountUnit));
                for (int j = 0; j < spinCount; j++)
                {
                    if (Volatile.Read(ref join->Wait.WaitDone) != 0)
                    {
                        break;
                    }

                    InternalCalls.RhpGCHeapYieldProcessor();
                }

                if (Volatile.Read(ref join->Wait.WaitDone) == 0)
                {
                    WaitForJoinEvent(join->Wait.FirstThreadArrivedEvent);
                }
            }
            while (Volatile.Read(ref join->Wait.WaitDone) == 0);

            InternalCalls.RhpGCHeapFireJoin(heapNumber, JoinTimeEnd, JoinTypeJoin, joinId);
            return 0;
        }

        [RuntimeExport("RhpGCHeapReverseJoinRestart")]
        internal static unsafe void RhpGCHeapReverseJoinRestart(JoinState* join)
        {
            if (join->Shared.ThreadCount != 1)
            {
                InternalCalls.RhpGCHeapFireJoin(JoinHeapReverseRestart, JoinTimeStart, JoinTypeRestart, -1);
                Volatile.Write(ref join->Wait.WaitDone, 1);
                RhpGCEventSet(join->Wait.FirstThreadArrivedEvent);
                InternalCalls.RhpGCHeapFireJoin(JoinHeapReverseRestart, JoinTimeEnd, JoinTypeRestart, -1);
            }
        }

        // Has to be called before each reverse join.
        [RuntimeExport("RhpGCHeapReverseJoinReset")]
        internal static unsafe void RhpGCHeapReverseJoinReset(JoinState* join)
        {
            int threadCount = join->Shared.ThreadCount;
            if (threadCount != 1)
            {
                Volatile.Write(ref join->Locks.ReverseJoinLock, threadCount);
                Volatile.Write(ref join->Wait.WaitDone, 0);
                RhpGCEventReset(join->Wait.FirstThreadArrivedEvent);
            }
        }

        private static unsafe void WaitForJoinEvent(GCEventData* joinedEvent)
        {
            if (RhpGCEventWait(joinedEvent, InfiniteTimeout) != 0)
            {
                InternalCalls.RhpGCHeapPlanFatalError();
            }
        }
    }
}
