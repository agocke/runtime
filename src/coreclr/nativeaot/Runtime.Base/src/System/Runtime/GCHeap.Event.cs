// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        // GCHelpers.cpp has a native implementation for the other platforms. Has to match EVENTS_IN_CSHARP in
        // managedcallscope.h.
#if TARGET_LINUX && TARGET_64BIT
        // The results of waiting for an event.
        private const uint WaitObject0 = 0;
        private const uint WaitTimeout = 258;
        private const uint WaitFailed = uint.MaxValue;

        // Memory for a pthread_cond_t, pthread_mutex_t or pthread_condattr_t. events.cpp asserts that it's large enough.
        [StructLayout(LayoutKind.Sequential, Size = 64)]
        internal struct PthreadObject
        {
            private ulong _data;
        }

        // Corresponds to GCEvent::Impl. This is always in memory from calloc, which aligns it well enough.
        [StructLayout(LayoutKind.Sequential)]
        internal struct GCEventData
        {
            internal PthreadObject Condition;
            internal PthreadObject Mutex;
            internal int ManualReset;
            internal int State;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TimeSpec
        {
            internal nint Seconds;
            internal nint Nanoseconds;
        }

        // Returns null if there isn't enough memory, or if the event can't be initialized.
        [RuntimeExport("RhpGCEventCreate")]
        internal static unsafe GCEventData* RhpGCEventCreate(int manualReset, int initialState)
        {
            GCEventData* gcEvent = (GCEventData*)LibC.calloc(1, (nuint)sizeof(GCEventData));
            if (gcEvent is null)
            {
                return null;
            }

            gcEvent->ManualReset = manualReset;
            gcEvent->State = initialState;
            if (!InitializeEvent(gcEvent))
            {
                LibC.free(gcEvent);
                return null;
            }

            return gcEvent;
        }

        private static unsafe bool InitializeEvent(GCEventData* gcEvent)
        {
            PthreadObject attributes;
            int status = LibC.pthread_condattr_init(&attributes);
            if (status != 0)
            {
                Debug.Assert(false);
                return false;
            }

            // Ensure that pthread_cond_timedwait uses CLOCK_MONOTONIC.
            status = LibC.pthread_condattr_setclock(&attributes, LibC.ClockMonotonic);
            if (status != 0)
            {
                Debug.Assert(false);
                return false;
            }

            status = LibC.pthread_mutex_init(&gcEvent->Mutex, null);
            if (status != 0)
            {
                Debug.Assert(false);
                return false;
            }

            status = LibC.pthread_cond_init(&gcEvent->Condition, &attributes);
            if (status != 0)
            {
                Debug.Assert(false);
                status = LibC.pthread_mutex_destroy(&gcEvent->Mutex);
                Debug.Assert(status == 0);
                return false;
            }

            return true;
        }

        [RuntimeExport("RhpGCEventClose")]
        internal static unsafe void RhpGCEventClose(GCEventData* gcEvent)
        {
            int status = LibC.pthread_mutex_destroy(&gcEvent->Mutex);
            Debug.Assert(status == 0);

            status = LibC.pthread_cond_destroy(&gcEvent->Condition);
            Debug.Assert(status == 0);
        }

        // The timeout is in milliseconds. A thread that can be suspended has to be in preemptive mode when it calls this.
        [RuntimeExport("RhpGCEventWait")]
        internal static unsafe uint RhpGCEventWait(GCEventData* gcEvent, uint timeout)
        {
            TimeSpec endTime;
            if (timeout != InfiniteTimeout)
            {
                LibC.clock_gettime(LibC.ClockMonotonic, &endTime);
                AddMilliseconds(&endTime, timeout);
            }

            int status = 0;
            LibC.pthread_mutex_lock(&gcEvent->Mutex);
            while (gcEvent->State == 0)
            {
                status = timeout == InfiniteTimeout
                    ? LibC.pthread_cond_wait(&gcEvent->Condition, &gcEvent->Mutex)
                    : LibC.pthread_cond_timedwait(&gcEvent->Condition, &gcEvent->Mutex, &endTime);
                if (status != 0)
                {
                    // The wait failed or timed out.
                    break;
                }
            }

            if (status == 0 && gcEvent->ManualReset == 0)
            {
                // Clear the state for auto-reset events so that only one waiter gets released.
                gcEvent->State = 0;
            }

            LibC.pthread_mutex_unlock(&gcEvent->Mutex);
            return status == 0 ? WaitObject0 : status == LibC.ErrorTimedOut ? WaitTimeout : WaitFailed;
        }

        [RuntimeExport("RhpGCEventSet")]
        internal static unsafe void RhpGCEventSet(GCEventData* gcEvent)
        {
            LibC.pthread_mutex_lock(&gcEvent->Mutex);
            gcEvent->State = 1;
            // Unblock all threads waiting for the condition variable.
            LibC.pthread_cond_broadcast(&gcEvent->Condition);
            LibC.pthread_mutex_unlock(&gcEvent->Mutex);
        }

        [RuntimeExport("RhpGCEventReset")]
        internal static unsafe void RhpGCEventReset(GCEventData* gcEvent)
        {
            LibC.pthread_mutex_lock(&gcEvent->Mutex);
            gcEvent->State = 0;
            LibC.pthread_mutex_unlock(&gcEvent->Mutex);
        }

        private static unsafe void AddMilliseconds(TimeSpec* time, uint milliseconds)
        {
            const ulong NanosecondsPerSecond = 1000000000;
            const ulong NanosecondsPerMillisecond = 1000000;
            ulong nanoseconds = (ulong)time->Nanoseconds + milliseconds * NanosecondsPerMillisecond;
            if (nanoseconds >= NanosecondsPerSecond)
            {
                time->Seconds += (nint)(nanoseconds / NanosecondsPerSecond);
                nanoseconds %= NanosecondsPerSecond;
            }

            time->Nanoseconds = (nint)nanoseconds;
        }

        // The C library functions that the GC calls. The GC calls them without a transition, because it either runs on
        // threads that aren't suspended, or has changed the mode of the thread already. Variadic functions can't be
        // called like this.
        private static unsafe class LibC
        {
            internal const int ClockMonotonic = 1;
            internal const int ErrorTimedOut = 110;

            private const string RuntimeLibrary = "*";

            [RuntimeImport(RuntimeLibrary, "calloc")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern void* calloc(nuint count, nuint size);

            [RuntimeImport(RuntimeLibrary, "free")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern void free(void* memory);

            [RuntimeImport(RuntimeLibrary, "clock_gettime")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int clock_gettime(int clock, void* time);

            [RuntimeImport(RuntimeLibrary, "pthread_condattr_init")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_condattr_init(void* attributes);

            [RuntimeImport(RuntimeLibrary, "pthread_condattr_setclock")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_condattr_setclock(void* attributes, int clock);

            [RuntimeImport(RuntimeLibrary, "pthread_cond_init")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_cond_init(void* condition, void* attributes);

            [RuntimeImport(RuntimeLibrary, "pthread_cond_destroy")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_cond_destroy(void* condition);

            [RuntimeImport(RuntimeLibrary, "pthread_cond_wait")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_cond_wait(void* condition, void* mutex);

            [RuntimeImport(RuntimeLibrary, "pthread_cond_timedwait")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_cond_timedwait(void* condition, void* mutex, void* endTime);

            [RuntimeImport(RuntimeLibrary, "pthread_cond_broadcast")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_cond_broadcast(void* condition);

            [RuntimeImport(RuntimeLibrary, "pthread_mutex_init")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_mutex_init(void* mutex, void* attributes);

            [RuntimeImport(RuntimeLibrary, "pthread_mutex_destroy")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_mutex_destroy(void* mutex);

            [RuntimeImport(RuntimeLibrary, "pthread_mutex_lock")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_mutex_lock(void* mutex);

            [RuntimeImport(RuntimeLibrary, "pthread_mutex_unlock")]
            [MethodImpl(MethodImplOptions.InternalCall)]
            internal static extern int pthread_mutex_unlock(void* mutex);
        }
#else // TARGET_LINUX && TARGET_64BIT
        // Corresponds to GCEvent::Impl.
        internal struct GCEventData
        {
        }

        // Returns null if there isn't enough memory, or if the event can't be initialized.
        [RuntimeImport("*", "RhpGCEventCreate")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe GCEventData* RhpGCEventCreate(int manualReset, int initialState);

        [RuntimeImport("*", "RhpGCEventWait")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCEventWait(GCEventData* gcEvent, uint timeout);

        [RuntimeImport("*", "RhpGCEventSet")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCEventSet(GCEventData* gcEvent);

        [RuntimeImport("*", "RhpGCEventReset")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCEventReset(GCEventData* gcEvent);
#endif // TARGET_LINUX && TARGET_64BIT
    }
}
