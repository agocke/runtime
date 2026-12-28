// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

#pragma once

#ifdef FEATURE_NATIVEAOT
// Has to match the condition in GCHeap.Event.cs.
#if defined(TARGET_LINUX) && defined(HOST_64BIT)
#define EVENTS_IN_CSHARP
#endif // TARGET_LINUX && HOST_64BIT

extern "C" uint32_t F_CALL_CONV RhpGCHeapTryEnterManagedCall();
extern "C" void F_CALL_CONV RhpGCHeapLeaveAllocationCritical();

// Must be alive around every call from native GC code into managed code that a thread other than a GC thread can make.
// Such a thread is in cooperative mode without a transition frame, so a suspension would stop it in the managed code
// (or hijack its return into native code), and the stack walk can't get past the native frames.
class managed_call_scope
{
public:
    managed_call_scope() : entered (RhpGCHeapTryEnterManagedCall() != 0) {}
    ~managed_call_scope()
    {
        if (entered)
        {
            RhpGCHeapLeaveAllocationCritical();
        }
    }

    managed_call_scope (const managed_call_scope&) = delete;
    managed_call_scope& operator= (const managed_call_scope&) = delete;

private:
    const bool entered;
};
#endif // FEATURE_NATIVEAOT
