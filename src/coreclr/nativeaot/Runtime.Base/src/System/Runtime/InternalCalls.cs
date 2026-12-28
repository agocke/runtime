// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

//
// This is where we group together all the internal calls.
//

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Internal.Runtime;

#pragma warning disable SYSLIB1054 // Use DllImport here instead of LibraryImport because this file is used by Test.CoreLib

namespace System.Runtime
{
    // Constants used with RhpGetClasslibFunction, to indicate which classlib function
    // we are interested in.
    // Note: make sure you change the def in ICodeManager.h if you change this!
    internal enum ClassLibFunctionId
    {
        GetRuntimeException = 0,
        FailFast = 1,
        ThreadEntryPoint = 2,
        AppendExceptionStackFrame = 3,
        ResolveDispatch = 4,
        GetSystemArrayEEType = 5,
        OnFirstChance = 6,
        OnUnhandledException = 7,
        ObjectiveCMarshalTryGetTaggedMemory = 8,
        ObjectiveCMarshalGetIsTrackedReferenceCallback = 9,
        ObjectiveCMarshalGetOnEnteredFinalizerQueueCallback = 10,
        ObjectiveCMarshalGetUnhandledExceptionPropagationHandler = 11,
    }

    internal static class InternalCalls
    {
        private const string RuntimeLibrary = "*";

        //
        // internalcalls for System.GC.
        //

        // Force a garbage collection.
        [DllImport(RuntimeLibrary)]
        internal static extern void RhCollect(int generation, InternalGCCollectionMode mode, Interop.BOOL lowMemoryP = Interop.BOOL.FALSE);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetNumberOfHeaps")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern int RhpGCHeapGetNumberOfHeaps();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetCollectionFeatures")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern uint RhpGCHeapGetCollectionFeatures();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetCollectionData")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapGetCollectionData(
            int heapNumber,
            int generation,
            nuint** collectionCount,
            nuint** desiredAllocation,
            nint** newAllocation);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetMemoryOnePercent")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern ulong RhpGCHeapGetMemoryOnePercent();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapIsGcStarted")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern uint RhpGCHeapIsGcStarted();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetBlockingCollectionCount")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern nuint RhpGCHeapGetBlockingCollectionCount();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapIsBackgroundRunning")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern uint RhpGCHeapIsBackgroundRunning();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetThreadEEAllocContext")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern IntPtr RhpGCHeapGetThreadEEAllocContext();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetLOHThreshold")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern nuint RhpGCHeapGetLOHThreshold();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapIsRandomizedSamplingEnabled")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern uint RhpGCHeapIsRandomizedSamplingEnabled();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapComputeGeometricRandom")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern uint RhpGCHeapComputeGeometricRandom();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapIsThreadDoNotTriggerGc")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern uint RhpGCHeapIsThreadDoNotTriggerGc();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapYieldProcessor")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapYieldProcessor();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapSleepForGcNoTransition")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapSleepForGcNoTransition(uint milliseconds);

        // Fires the GCJoin event if it is enabled.
        [RuntimeImport(RuntimeLibrary, "RhpGCHeapFireJoin")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapFireJoin(int heap, int time, int type, int joinId);

        // Fires the GCMarkWithType event if it is enabled.
        [RuntimeImport(RuntimeLibrary, "RhpGCHeapFireMark")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapFireMark(int heap, int rootKind, nuint promotedBytes);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapPlanStep")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe nuint RhpGCHeapPlanStep(
            RuntimeExports.HeapState* heap,
            int step,
            int condemnedGeneration,
            void* pointer,
            nuint value);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGCStep")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe nuint RhpGCHeapGCStep(
            RuntimeExports.HeapState* heap,
            int step,
            int number,
            void* pointer,
            nuint value);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapBackgroundStep")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe nuint RhpGCHeapBackgroundStep(
            RuntimeExports.HeapState* heap,
            int step,
            int number,
            void* scanContext,
            void* pointer,
            nuint value);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapMarkStep")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe nuint RhpGCHeapMarkStep(
            RuntimeExports.HeapState* heap,
            int step,
            int condemnedGeneration,
            void* scanContext,
            RuntimeExports.HeapState* otherHeap);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapYieldThread")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapYieldThread();

        // These calls need a fresh P/Invoke transition frame before native code can block or trigger GC.
        [DllImport(RuntimeLibrary)]
        internal static extern void RhpGCHeapWaitForBackground();

        [DllImport(RuntimeLibrary)]
        internal static extern nuint RhpGCHeapGarbageCollectGeneration(uint generation, int reason);

        [DllImport(RuntimeLibrary)]
        internal static extern unsafe void RhpGCHeapAllocNative(
            MethodTable* pEEType,
            nuint size,
            uint flags,
            nuint numElements,
            void* pResult);

        //
        // internalcalls for System.Runtime.__Finalizer.
        //

        // Fetch next object which needs finalization or return null if we've reached the end of the list.
        [RuntimeImport(RuntimeLibrary, "RhpGetNextFinalizableObject")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern object RhpGetNextFinalizableObject();

        //
        // internalcalls for System.Runtime.InteropServices.GCHandle.
        //

        // Allocate handle.
        [RuntimeImport(RuntimeLibrary, "RhpHandleAlloc")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern IntPtr RhpHandleAlloc(object value, GCHandleType type);

        [RuntimeImport(RuntimeLibrary, "RhHandleGet")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern object RhHandleGet(IntPtr handle);

        [RuntimeImport(RuntimeLibrary, "RhHandleSet")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern IntPtr RhHandleSet(IntPtr handle, object value);

        //
        // internal calls for allocation
        //
        [RuntimeImport(RuntimeLibrary, "RhpNewFast")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe object RhpNewFast(MethodTable* pEEType);  // BEWARE: not for finalizable objects!

        [RuntimeImport(RuntimeLibrary, "RhpNewFinalizable")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe object RhpNewFinalizable(MethodTable* pEEType);

        [RuntimeImport(RuntimeLibrary, "RhpNewArrayFast")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe object RhpNewArrayFast(MethodTable* pEEType, nint length);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapTryBeginSohAllocation")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCHeapTryBeginSohAllocation(
            MethodTable* pEEType,
            nuint size,
            uint flags,
            void* allocationContext,
            RuntimeExports.FreeListInput* input,
            RuntimeExports.FreeListBucket* buckets,
            uint bucketCapacity);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapSohGetTryFitView")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCHeapSohGetTryFitView(RuntimeExports.SohTryFitView* view);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapSohGetShortOnEndOfSegView")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCHeapSohGetShortOnEndOfSegView(RuntimeExports.SohTryFitView* view);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapCommitAccountingBegin")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapCommitAccountingBegin(
            int shouldCount, int logAttempt, int bucket, byte* address, nuint size, int heapNumber,
            RuntimeExports.HeapSegment* segment, byte* highAddress);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapCommitAccountingEnd")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCHeapCommitAccountingEnd(
            int shouldCount, int exceeded, int globalLimitExceeded, nuint baseValue, nuint size, nuint limit,
            byte* address, nuint hardLimit, int* hardLimitExceeded, int rollback, nuint rollbackCurrentTotal,
            RuntimeExports.HeapSegment* segment, byte* highAddress, int heapNumber);

        // The plan phase calls these during a GC, so they must not do a P/Invoke transition.
        [RuntimeImport(RuntimeLibrary, "RhpGCHeapPlanGrowSegment")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCHeapPlanGrowSegment(
            byte* heap, RuntimeExports.HeapSegment* segment, byte* highAddress);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapPlanGetNewRegion")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe RuntimeExports.HeapSegment* RhpGCHeapPlanGetNewRegion(
            byte* heap, int generation);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapPlanSetRegionGeneration")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapPlanSetRegionGeneration(
            byte* heap, RuntimeExports.HeapSegment* region, int planGeneration);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetFreeRegion")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe RuntimeExports.HeapSegment* RhpGCHeapGetFreeRegion(
            byte* heap, int generation);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapReturnFreeRegion")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapReturnFreeRegion(
            byte* heap, RuntimeExports.HeapSegment* region);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapDecommitRegionEnd")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapDecommitRegionEnd(
            byte* heap, RuntimeExports.HeapSegment* region);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapPlanResetMemory")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapPlanResetMemory(byte* heap, byte* address, nuint size);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapFinishRegion")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapFinishRegion(
            byte* heap, RuntimeExports.HeapSegment* region, int generation);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapPlanFatalError")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapPlanFatalError();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapPlanRecordCondemnedPlug")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapPlanRecordCondemnedPlug(
            byte* heap, byte* olderGeneration, nuint size);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapPlanFirePinnedPlug")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapPlanFirePinnedPlug(
            byte* plugStart, byte* plugEnd, nuint gapSize);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapAllowForegroundGC")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapAllowForegroundGC(byte* heap);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapBackgroundGetWrittenPages")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe nuint RhpGCHeapBackgroundGetWrittenPages(
            byte* heap, byte* address, nuint size, int concurrent);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapBackgroundEndRegion")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapBackgroundEndRegion(
            byte* heap,
            int generation,
            RuntimeExports.HeapSegment* region,
            RuntimeExports.HeapSegment* previousRegion,
            RuntimeExports.HeapSegment* nextRegion,
            int action);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetDesiredNewAllocation")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe nuint RhpGCHeapGetDesiredNewAllocation(
            byte* heap, int generation, nuint survived, int pass);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetTotalGenerationSpace")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern nuint RhpGCHeapGetTotalGenerationSpace(int generation, int kind);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapServoTuneCondemnedGeneration")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe int RhpGCHeapServoTuneCondemnedGeneration(
            int generation, int* blockingCollection, uint* reasonConditions);

        // Commits a page in a segment of the handle table. Returns its size, or 0 if that failed.
        [RuntimeImport(RuntimeLibrary, "RhpGCHeapCommitHandlePage")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe nuint RhpGCHeapCommitHandlePage(byte* address);

        // Calls a HANDLESCANPROC.
        [RuntimeImport(RuntimeLibrary, "RhpGCHeapScanHandle")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapScanHandle(
            nuint scanProcedure, nuint* handle, nuint* userData, nuint parameter1, nuint parameter2);

        // Calls a promote_func, which marks or relocates the object that a root refers to.
        [RuntimeImport(RuntimeLibrary, "RhpGCHeapCallPromoteFunction")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapCallPromoteFunction(
            nuint promoteFunction, nuint* root, nuint scanContext, uint flags);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetDependentHandleContext")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe RuntimeExports.DependentHandleContext* RhpGCHeapGetDependentHandleContext(nuint scanContext);

        // Returns null if there is no memory.
        [RuntimeImport(RuntimeLibrary, "RhpGCHeapAllocateHandleScanQueueNode")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe RuntimeExports.HandleScanQueueNode* RhpGCHeapAllocateHandleScanQueueNode();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapVerifyHandleObject")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapVerifyHandleObject(byte* obj);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapHandleTableCorrupted")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapHandleTableCorrupted();

        // The generation of an object that a handle refers to. Objects outside of the GC heap are in the max generation.
        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetHandleAge")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe int RhpGCHeapGetHandleAge(byte* obj);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapIsPromoted")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCHeapIsPromoted(byte* obj);

        // Finalizes an object right away if its type wants this. Returns whether it did.
        [RuntimeImport(RuntimeLibrary, "RhpGCHeapEagerFinalized")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCHeapEagerFinalized(byte* obj);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapCommitBookkeepingElement")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCHeapCommitBookkeepingElement(byte* address, nuint size, int element);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapDecommitBookkeepingElement")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapDecommitBookkeepingElement(byte* address, nuint size);

        [RuntimeImport(RuntimeLibrary, "sqrt")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern double sqrt(double x);

        [RuntimeImport(RuntimeLibrary, "pow")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern double pow(double x, double y);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapTrimYoungestDesired")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapTrimYoungestDesired(byte* heap);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapPlanGrowMarkStack")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapPlanGrowMarkStack(byte* heap);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapPlanGrowLohPinnedQueue")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCHeapPlanGrowLohPinnedQueue(byte* heap);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapSohAdvanceRegion")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe RuntimeExports.HeapSegment* RhpGCHeapSohAdvanceRegion(
            void* allocationContext, RuntimeExports.HeapSegment* segment);

        // These helpers may block while waiting for the allocation lock or background GC.
        [DllImport(RuntimeLibrary)]
        internal static extern int RhpGCHeapSohSpinForBackground();

        [DllImport(RuntimeLibrary)]
        internal static extern unsafe uint RhpGCHeapSohCheckAndWaitForBgc(int* didFullCompactGc, int* mslStatus);

        [DllImport(RuntimeLibrary)]
        internal static extern unsafe uint RhpGCHeapSohTriggerEphemeralGc(int* mslStatus);

        [DllImport(RuntimeLibrary)]
        internal static extern unsafe uint RhpGCHeapSohTriggerFullCompactGc(int* oomReason, int* mslStatus);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapSohSendFullGcNotification")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapSohSendFullGcNotification();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapSohFinishFailure")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapSohFinishFailure(nuint size, int oomReason);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapCancelSohAllocation")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapCancelSohAllocation(nuint allocationRunningAmountBefore);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapFinishSohAllocation")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapFinishSohAllocation(
            byte* start,
            nuint limit,
            nuint allocationSize,
            void* allocationContext,
            uint flags,
            RuntimeExports.HeapSegment* segment,
            MethodTable* pEEType,
            nuint size,
            nuint numElements,
            uint isSampled,
            nuint samplingBudget,
            uint randomizedSamplingEnabled,
            void* pResult);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapTryBeginUohAllocation")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe uint RhpGCHeapTryBeginUohAllocation(
            MethodTable* pEEType, nuint size, uint flags, void* threadContext, int generation,
            RuntimeExports.UohOuterAllocationView* view);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapFinishUohAllocation")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapFinishUohAllocation(
            void* heap, int generation, nuint allocationSize, void* allocationContext, uint flags, int alignment,
            RuntimeExports.UohTryFitResult* fitResult, nuint alignedSize, MethodTable* pEEType, nuint size,
            nuint numElements, uint isSampled, nuint samplingBudget, uint randomizedSamplingEnabled, void* result);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohSelectHeap")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void* RhpGCHeapUohSelectHeap(
            void* allocationContext, nuint size, int generation, int hardLimitRetry);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohGetBudgetView")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapUohGetBudgetView(
            void* heap, int generation, RuntimeExports.UohBudgetView* view);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohCheckForFullGc")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapUohCheckForFullGc(void* heap, int generation, nuint size);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohShouldTriggerServoGc")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern int RhpGCHeapUohShouldTriggerServoGc();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohShouldWaitForBackgroundHighMemory")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern int RhpGCHeapUohShouldWaitForBackgroundHighMemory();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohReportObjectAllocationFailure")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapUohReportObjectAllocationFailure(nuint size, int tooLarge);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohGetBucketCount")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe int RhpGCHeapUohGetBucketCount(void* heap, int generation);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohGetTryFitView")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapUohGetTryFitView(
            void* heap, int generation, RuntimeExports.UohTryFitView* view, RuntimeExports.FreeListBucket* buckets,
            uint bucketCapacity, RuntimeExports.ExclusiveSyncView* bgcAllocLockView);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohUpdateState")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapUohUpdateState(void* heap, int state);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapEnterAllocationCritical")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapEnterAllocationCritical();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapLeaveAllocationCritical")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpGCHeapLeaveAllocationCritical();

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohSendFullGcNotification")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapUohSendFullGcNotification(void* heap);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohGetRetryMetrics")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapUohGetRetryMetrics(
            void* heap, ulong* allocatedSinceCompactGc, ulong* totalAllocatedSinceCompactGc);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohGetOtherHeapRetryData")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapUohGetOtherHeapRetryData(
            void* heap, int generation, int* enabled, nuint* hardLimit, nuint* currentTotalCommitted,
            nuint* minSize, nuint* commitMinThreshold);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohFinishFailure")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapUohFinishFailure(void* heap, nuint size, int oomReason);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapUohGetMslView")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpGCHeapUohGetMslView(void* heap, RuntimeExports.UohMslView* view);

        [RuntimeImport(RuntimeLibrary, "RhpGCHeapGetHighPrecisionTimestamp")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern ulong RhpGCHeapGetHighPrecisionTimestamp();

        // QCALLTYPE preserves the UOH allocation wait reason; the OS wait itself uses RhpGCHeapWaitForEvent.
        [DllImport(RuntimeLibrary)]
        internal static extern unsafe void RhpGCHeapUohAllocWaitEvent(void* heap, int waitReason, int begin);

        // Normal P/Invoke transitions provide the preemptive-mode window around each blocking OS operation.
        [DllImport(RuntimeLibrary)]
        internal static extern unsafe uint RhpGCHeapWaitForEvent(void* gcEvent, uint timeout);

        [DllImport(RuntimeLibrary)]
        internal static extern void RhpGCHeapYieldThreadForGc();

        [DllImport(RuntimeLibrary)]
        internal static extern void RhpGCHeapSleepForGc(uint milliseconds);

        [DllImport(RuntimeLibrary)]
        internal static extern void RhpGCHeapPreemptiveCheckpoint();

        [DllImport(RuntimeLibrary)]
        internal static extern unsafe int RhpGCHeapUohAcquireSegment(
            void* heap, int generation, nuint segmentSize, int* oomReason, int* didFullCompactGc, int* mslStatus,
            int callerReleasedMsl, nuint lastFullCompactGcCount);

#if FEATURE_64BIT_ALIGNMENT
        [RuntimeImport(RuntimeLibrary, "RhpNewFastAlign8")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe object RhpNewFastAlign8(MethodTable * pEEType);  // BEWARE: not for finalizable objects!

        [RuntimeImport(RuntimeLibrary, "RhpNewFinalizableAlign8")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe object RhpNewFinalizableAlign8(MethodTable* pEEType);

        [RuntimeImport(RuntimeLibrary, "RhpNewArrayFastAlign8")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe object RhpNewArrayFastAlign8(MethodTable* pEEType, nint length);

        [RuntimeImport(RuntimeLibrary, "RhpNewFastMisalign")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe object RhpNewFastMisalign(MethodTable * pEEType);
#endif // FEATURE_64BIT_ALIGNMENT

        [MethodImplAttribute(MethodImplOptions.InternalCall)]
        [RuntimeImport(RuntimeLibrary, "RhpGcSafeZeroMemory")]
        internal static extern unsafe ref byte RhpGcSafeZeroMemory(ref byte dmem, nuint size);

        [MethodImplAttribute(MethodImplOptions.InternalCall)]
        [RuntimeImport(RuntimeLibrary, "RhBulkMoveWithWriteBarrier")]
        internal static extern unsafe void RhBulkMoveWithWriteBarrier(ref byte dmem, ref byte smem, nuint size);

#if FEATURE_GC_STRESS
        //
        // internal calls for GC stress
        //
        [RuntimeImport(RuntimeLibrary, "RhpInitializeGcStress")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpInitializeGcStress();
#endif // FEATURE_GC_STRESS

        [RuntimeImport(RuntimeLibrary, "RhpEHEnumInitFromStackFrameIterator")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe bool RhpEHEnumInitFromStackFrameIterator(ref StackFrameIterator pFrameIter, out EH.MethodRegionInfo pMethodRegionInfo, void* pEHEnum);

        [RuntimeImport(RuntimeLibrary, "RhpEHEnumNext")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe bool RhpEHEnumNext(void* pEHEnum, void* pEHClause);

        [RuntimeImport(RuntimeLibrary, "RhpGetClasslibFunctionFromCodeAddress")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void* RhpGetClasslibFunctionFromCodeAddress(IntPtr address, ClassLibFunctionId id);

        [RuntimeImport(RuntimeLibrary, "RhpGetClasslibFunctionFromEEType")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void* RhpGetClasslibFunctionFromEEType(MethodTable* pEEType, ClassLibFunctionId id);

        //
        // StackFrameIterator
        //

        [RuntimeImport(RuntimeLibrary, "RhpSfiInit")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe bool RhpSfiInit(ref StackFrameIterator pThis, void* pStackwalkCtx, bool instructionFault, bool* fIsExceptionIntercepted);

        [RuntimeImport(RuntimeLibrary, "RhpSfiNext")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe bool RhpSfiNext(ref StackFrameIterator pThis, uint* uExCollideClauseIdx, bool* fUnwoundReversePInvoke, bool* fIsExceptionIntercepted);

        //
        // Miscellaneous helpers.
        //

        [RuntimeImport(RuntimeLibrary, "RhpCallCatchFunclet")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe IntPtr RhpCallCatchFunclet(
            object exceptionObj, byte* pHandlerIP, void* pvRegDisplay, ref EH.ExInfo exInfo);

        [RuntimeImport(RuntimeLibrary, "RhpCallFinallyFunclet")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpCallFinallyFunclet(byte* pHandlerIP, void* pvRegDisplay);

        [RuntimeImport(RuntimeLibrary, "RhpCallFilterFunclet")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe bool RhpCallFilterFunclet(
            object exceptionObj, byte* pFilterIP, void* pvRegDisplay);

#if FEATURE_OBJCMARSHAL
        [RuntimeImport(RuntimeLibrary, "RhpCallPropagateExceptionCallback")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe IntPtr RhpCallPropagateExceptionCallback(
            IntPtr callbackContext, IntPtr callback, void* pvRegDisplay, ref EH.ExInfo exInfo, IntPtr pPreviousTransitionFrame);
#endif // FEATURE_OBJCMARSHAL

        [RuntimeImport(RuntimeLibrary, "RhpFallbackFailFast")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpFallbackFailFast();

        [RuntimeImport(RuntimeLibrary, "RhpSetThreadDoNotTriggerGC")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpSetThreadDoNotTriggerGC();

        [System.Diagnostics.Conditional("DEBUG")]
        [RuntimeImport(RuntimeLibrary, "RhpValidateExInfoStack")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpValidateExInfoStack();

#if TARGET_WINDOWS
        [RuntimeImport(RuntimeLibrary, "RhpFirstChanceExceptionNotification")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern void RhpFirstChanceExceptionNotification();
#endif

#if TARGET_WINDOWS
        [RuntimeImport(RuntimeLibrary, "RhpCopyContextFromExInfo")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe void RhpCopyContextFromExInfo(void* pOSContext, int cbOSContext, EH.PAL_LIMITED_CONTEXT* pPalContext);
#endif

        [RuntimeImport(RuntimeLibrary, "RhCurrentNativeThreadId")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        internal static extern unsafe IntPtr RhCurrentNativeThreadId();

        //------------------------------------------------------------------------------------------------------------
        // PInvoke-based internal calls
        //
        // These either do not need to be called in cooperative mode or, in some cases, MUST be called in preemptive
        // mode.
        // We use DllImport here instead of DllImport as we don't want to add a dependency on source-generated
        // interop support to Test.CoreLib.
        //------------------------------------------------------------------------------------------------------------

        // Block the current thread until at least one object needs to be finalized (returns true) or
        // memory is low (returns false and the finalizer thread should initiate a garbage collection).
        [DllImport(RuntimeLibrary)]
        internal static extern uint RhpWaitForFinalizerRequest();

        // Indicate that the current round of finalizations is complete.
        [DllImport(RuntimeLibrary)]
        internal static extern void RhpSignalFinalizationComplete(uint fCount, int observedFullGcCount);
    }
}
