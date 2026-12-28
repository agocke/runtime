// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

//
// Unmanaged helpers exposed by the System.GC managed class.
//

#include "common.h"
#include "gcenv.h"
#include "gcenv.ee.h"
#include "gcheaputilities.h"
#include "gchandleutilities.h"
#include "RestrictedCallouts.h"

#include "forward_declarations.h"
#include "RhConfig.h"

#include "PalLimitedContext.h"
#include "slist.h"
#include "regdisplay.h"
#include "StackFrameIterator.h"
#include "interoplibinterface.h"

#include "thread.h"
#include "threadstore.h"
#include "threadstore.inl"
#include "thread.inl"

#include "gcdesc.h"
#include "managedcallscope.h"

#ifdef FEATURE_EVENT_TRACE
   #include "clretwallmain.h"
#else // FEATURE_EVENT_TRACE
   #include "etmdummy.h"
#endif // FEATURE_EVENT_TRACE

#define RH_LARGE_OBJECT_SIZE 85000

MethodTable g_FreeObjectEEType;
GPTR_DECL(MethodTable, g_pFreeObjectEEType);

GPTR_IMPL(Thread, g_pFinalizerThread);

bool RhInitializeFinalization();
#ifdef TARGET_WINDOWS
bool RhWaitForFinalizerThreadStart();
#endif

EXTERN_C void RhpGCHeapCollect(
    int32_t generation,
    uint32_t lowMemoryP,
    int32_t mode,
    int32_t maxGeneration);

extern "C" int32_t F_CALL_CONV RhpGCHeapGetNumberOfHeapsWorkstation();
extern "C" uint32_t F_CALL_CONV RhpGCHeapGetCollectionFeaturesWorkstation();
extern "C" void F_CALL_CONV RhpGCHeapGetCollectionDataWorkstation(
    int32_t heap_index,
    int32_t generation,
    size_t** collection_count,
    size_t** desired_allocation,
    ptrdiff_t** new_allocation);
extern "C" uint64_t F_CALL_CONV RhpGCHeapGetMemoryOnePercentWorkstation();
extern "C" uint32_t F_CALL_CONV RhpGCHeapIsGcStartedWorkstation();
extern "C" size_t F_CALL_CONV RhpGCHeapGetBlockingCollectionCountWorkstation();
extern "C" uint32_t F_CALL_CONV RhpGCHeapIsBackgroundRunningWorkstation();
extern "C" void F_CALL_CONV RhpGCHeapWaitForBackgroundWorkstation();
extern "C" void F_CALL_CONV RhpGCHeapUohAllocWaitEventWorkstation(
    void* heap, int32_t wait_reason, int32_t begin);
extern "C" uint32_t F_CALL_CONV RhpGCHeapTryBeginSohAllocationWorkstation(
    size_t size, uint32_t flags, gc_alloc_context* allocation_context,
    void* input, void* buckets, uint32_t bucket_capacity);
extern "C" uint32_t F_CALL_CONV RhpGCHeapSohGetTryFitViewWorkstation(void* view);
extern "C" uint32_t F_CALL_CONV RhpGCHeapSohGetShortOnEndOfSegViewWorkstation(void* view);
extern "C" void F_CALL_CONV RhpGCHeapCommitAccountingBeginWorkstation(
    int32_t should_count, int32_t log_attempt, int32_t bucket, void* address, size_t size, int32_t h_number,
    void* segment, void* high_address);
extern "C" uint32_t F_CALL_CONV RhpGCHeapCommitAccountingEndWorkstation(
    int32_t should_count, int32_t exceeded, int32_t global_limit_exceeded, size_t base, size_t size,
    size_t limit, void* address, size_t hard_limit, int32_t* hard_limit_exceeded_p,
    int32_t rollback, size_t rollback_current_total, void* segment, void* high_address, int32_t h_number);
extern "C" void* F_CALL_CONV RhpGCHeapPlanGetNewRegionWorkstation(void* heap, int32_t gen_number);
extern "C" void F_CALL_CONV RhpGCHeapPlanSetRegionGenerationWorkstation(void* heap, void* region, int32_t plan_gen_num);
extern "C" void F_CALL_CONV RhpGCHeapPlanFatalErrorWorkstation();
extern "C" void* F_CALL_CONV RhpGCHeapGetFreeRegionWorkstation(void* heap, int32_t gen_number);
extern "C" void F_CALL_CONV RhpGCHeapReturnFreeRegionWorkstation(void* heap, void* region);
extern "C" void F_CALL_CONV RhpGCHeapDecommitRegionEndWorkstation(void* heap, void* region);
extern "C" void F_CALL_CONV RhpGCHeapPlanResetMemoryWorkstation(void* heap, uint8_t* address, size_t size);
extern "C" void F_CALL_CONV RhpGCHeapFinishRegionWorkstation(void* heap, void* region, int32_t gen_number);
extern "C" void F_CALL_CONV RhpGCHeapPlanRecordCondemnedPlugWorkstation(void* heap, void* older_gen, size_t size);
extern "C" void F_CALL_CONV RhpGCHeapPlanFirePinnedPlugWorkstation(uint8_t* plug_start, uint8_t* plug_end, size_t gap_size);
extern "C" void F_CALL_CONV RhpGCHeapPlanGrowMarkStackWorkstation(void* heap);
extern "C" size_t F_CALL_CONV RhpGCHeapPlanStepWorkstation(void* heap, int32_t step, int32_t condemned_gen_number, void* pointer, size_t value);
extern "C" size_t F_CALL_CONV RhpGCHeapGCStepWorkstation(void* heap, int32_t step, int32_t number, void* pointer, size_t value);
extern "C" size_t F_CALL_CONV RhpGCHeapBackgroundStepWorkstation(void* heap, int32_t step, int32_t number, void* sc, void* pointer, size_t value);
extern "C" size_t F_CALL_CONV RhpGCHeapMarkStepWorkstation(void* heap, int32_t step, int32_t condemned_gen_number, void* sc, void* other_heap);
extern "C" void F_CALL_CONV RhpGCHeapAllowForegroundGCWorkstation(void* heap);
extern "C" size_t F_CALL_CONV RhpGCHeapGetDesiredNewAllocationWorkstation(void* heap, int32_t gen_number, size_t survived, int32_t pass);
extern "C" void F_CALL_CONV RhpGCHeapTrimYoungestDesiredWorkstation(void* heap);
extern "C" uint32_t F_CALL_CONV RhpGCHeapCommitBookkeepingElementWorkstation(uint8_t* address, size_t size, int32_t element);
extern "C" void F_CALL_CONV RhpGCHeapDecommitBookkeepingElementWorkstation(uint8_t* address, size_t size);
extern "C" size_t F_CALL_CONV RhpGCHeapGetTotalGenerationSpaceWorkstation(int32_t gen_number, int32_t kind);
extern "C" int32_t F_CALL_CONV RhpGCHeapServoTuneCondemnedGenerationWorkstation(int32_t gen_number, int32_t* blocking_collection_p, uint32_t* reason_conditions);
extern "C" void F_CALL_CONV RhpGCHeapBackgroundEndRegionWorkstation(void* heap, int32_t gen_number, void* region, void* prev_region, void* next_region, int32_t action);
extern "C" size_t F_CALL_CONV RhpGCHeapBackgroundGetWrittenPagesWorkstation(void* heap, uint8_t* address, size_t size, int32_t concurrent_p);
extern "C" uint32_t F_CALL_CONV RhpGCHeapPlanGrowSegmentWorkstation(void* heap, void* segment, uint8_t* high_address);
extern "C" uint32_t F_CALL_CONV RhpGCHeapPlanGrowLohPinnedQueueWorkstation(void* heap);
extern "C" void* F_CALL_CONV RhpGCHeapSohAdvanceRegionWorkstation(
    gc_alloc_context* allocation_context, void* segment);
extern "C" int32_t F_CALL_CONV RhpGCHeapSohSpinForBackgroundWorkstation();
extern "C" uint32_t F_CALL_CONV RhpGCHeapSohCheckAndWaitForBgcWorkstation(
    int32_t* did_full_compact_gc, int32_t* msl_status);
extern "C" uint32_t F_CALL_CONV RhpGCHeapSohTriggerEphemeralGcWorkstation(int32_t* msl_status);
extern "C" uint32_t F_CALL_CONV RhpGCHeapSohTriggerFullCompactGcWorkstation(
    int32_t* oom_reason, int32_t* msl_status);
extern "C" void F_CALL_CONV RhpGCHeapSohSendFullGcNotificationWorkstation();
extern "C" void F_CALL_CONV RhpGCHeapSohFinishFailureWorkstation(size_t size, int32_t reason);
extern "C" void F_CALL_CONV RhpGCHeapCancelSohAllocationWorkstation(size_t allocation_running_amount_before);
extern "C" Object* F_CALL_CONV RhpGCHeapFinishSohAllocationWorkstation(
    uint8_t* start, size_t limit, size_t allocation_size,
    gc_alloc_context* allocation_context, uint32_t flags, void* segment, size_t requested_size);
extern "C" size_t F_CALL_CONV RhpGCHeapGarbageCollectGenerationWorkstation(uint32_t generation, int32_t reason);
extern "C" int32_t F_CALL_CONV RhpGCHeapUohGetOuterAllocationViewWorkstation(
    gc_alloc_context* thread_context, int32_t generation, void* view);
extern "C" void* F_CALL_CONV RhpGCHeapUohSelectHeapWorkstation(
    void* allocation_context, size_t size, int32_t generation, int32_t hard_limit_retry);
extern "C" void F_CALL_CONV RhpGCHeapUohGetBudgetViewWorkstation(void* heap, int32_t generation, void* view);
extern "C" void F_CALL_CONV RhpGCHeapUohCheckForFullGcWorkstation(void* heap, int32_t generation, size_t size);
extern "C" int32_t F_CALL_CONV RhpGCHeapUohShouldTriggerServoGcWorkstation();
extern "C" int32_t F_CALL_CONV RhpGCHeapUohShouldWaitForBackgroundHighMemoryWorkstation();
extern "C" void F_CALL_CONV RhpGCHeapUohReportObjectAllocationFailureWorkstation(size_t size, int32_t too_large);
extern "C" uint32_t F_CALL_CONV RhpGCHeapUohGetBucketCountWorkstation(void* heap, int32_t generation);
extern "C" void F_CALL_CONV RhpGCHeapUohGetTryFitViewWorkstation(
    void* heap, int32_t generation, void* view, void* buckets, uint32_t bucket_capacity, void* bgc_alloc_lock_view);
extern "C" void F_CALL_CONV RhpGCHeapUohUpdateStateWorkstation(void* heap, int32_t state);
extern "C" void F_CALL_CONV RhpGCHeapUohGetRetryMetricsWorkstation(
    void* heap, uint64_t* allocated_since_compact_gc, uint64_t* total_allocated_since_compact_gc);
extern "C" void F_CALL_CONV RhpGCHeapUohGetOtherHeapRetryDataWorkstation(
    void* heap, int32_t generation, int32_t* enabled, size_t* hard_limit, size_t* current_total_committed,
    size_t* min_size, size_t* commit_min_threshold);
extern "C" void F_CALL_CONV RhpGCHeapUohFinishFailureWorkstation(void* heap, size_t size, int32_t reason);
extern "C" Object* F_CALL_CONV RhpGCHeapUohCompleteObjectWorkstation(
    void* heap, int32_t generation, size_t allocation_size, void* allocation_context, uint32_t flags,
    int32_t alignment, const void* fit_result, gc_alloc_context* thread_context, size_t size, size_t requested_size);
extern "C" int32_t F_CALL_CONV RhpGCHeapUohAcquireSegmentWorkstation(
    void* heap, int32_t generation, size_t segment_size, int32_t* oom_r, int32_t* did_full_compact_gc,
    int32_t* msl_status, int32_t caller_released_msl, size_t last_full_compact_gc_count);
extern "C" void F_CALL_CONV RhpGCHeapUohGetMslViewWorkstation(void* heap, void* view);
extern "C" void F_CALL_CONV RhpGCHeapUohSendFullGcNotificationWorkstation(void* heap);

#ifdef FEATURE_SVR_GC
extern "C" int32_t F_CALL_CONV RhpGCHeapGetNumberOfHeapsServer();
extern "C" uint32_t F_CALL_CONV RhpGCHeapGetCollectionFeaturesServer();
extern "C" void F_CALL_CONV RhpGCHeapGetCollectionDataServer(
    int32_t heap_index,
    int32_t generation,
    size_t** collection_count,
    size_t** desired_allocation,
    ptrdiff_t** new_allocation);
extern "C" uint64_t F_CALL_CONV RhpGCHeapGetMemoryOnePercentServer();
extern "C" uint32_t F_CALL_CONV RhpGCHeapIsGcStartedServer();
extern "C" size_t F_CALL_CONV RhpGCHeapGetBlockingCollectionCountServer();
extern "C" uint32_t F_CALL_CONV RhpGCHeapIsBackgroundRunningServer();
extern "C" void F_CALL_CONV RhpGCHeapWaitForBackgroundServer();
extern "C" void F_CALL_CONV RhpGCHeapUohAllocWaitEventServer(
    void* heap, int32_t wait_reason, int32_t begin);
extern "C" uint32_t F_CALL_CONV RhpGCHeapTryBeginSohAllocationServer(
    size_t size, uint32_t flags, gc_alloc_context* allocation_context,
    void* input, void* buckets, uint32_t bucket_capacity);
extern "C" uint32_t F_CALL_CONV RhpGCHeapSohGetTryFitViewServer(void* view);
extern "C" uint32_t F_CALL_CONV RhpGCHeapSohGetShortOnEndOfSegViewServer(void* view);
extern "C" void F_CALL_CONV RhpGCHeapCommitAccountingBeginServer(
    int32_t should_count, int32_t log_attempt, int32_t bucket, void* address, size_t size, int32_t h_number,
    void* segment, void* high_address);
extern "C" uint32_t F_CALL_CONV RhpGCHeapCommitAccountingEndServer(
    int32_t should_count, int32_t exceeded, int32_t global_limit_exceeded, size_t base, size_t size,
    size_t limit, void* address, size_t hard_limit, int32_t* hard_limit_exceeded_p,
    int32_t rollback, size_t rollback_current_total, void* segment, void* high_address, int32_t h_number);
extern "C" void* F_CALL_CONV RhpGCHeapPlanGetNewRegionServer(void* heap, int32_t gen_number);
extern "C" void F_CALL_CONV RhpGCHeapPlanSetRegionGenerationServer(void* heap, void* region, int32_t plan_gen_num);
extern "C" void F_CALL_CONV RhpGCHeapPlanFatalErrorServer();
extern "C" void* F_CALL_CONV RhpGCHeapGetFreeRegionServer(void* heap, int32_t gen_number);
extern "C" void F_CALL_CONV RhpGCHeapReturnFreeRegionServer(void* heap, void* region);
extern "C" void F_CALL_CONV RhpGCHeapDecommitRegionEndServer(void* heap, void* region);
extern "C" void F_CALL_CONV RhpGCHeapPlanResetMemoryServer(void* heap, uint8_t* address, size_t size);
extern "C" void F_CALL_CONV RhpGCHeapFinishRegionServer(void* heap, void* region, int32_t gen_number);
extern "C" void F_CALL_CONV RhpGCHeapPlanRecordCondemnedPlugServer(void* heap, void* older_gen, size_t size);
extern "C" void F_CALL_CONV RhpGCHeapPlanFirePinnedPlugServer(uint8_t* plug_start, uint8_t* plug_end, size_t gap_size);
extern "C" void F_CALL_CONV RhpGCHeapPlanGrowMarkStackServer(void* heap);
extern "C" size_t F_CALL_CONV RhpGCHeapPlanStepServer(void* heap, int32_t step, int32_t condemned_gen_number, void* pointer, size_t value);
extern "C" size_t F_CALL_CONV RhpGCHeapGCStepServer(void* heap, int32_t step, int32_t number, void* pointer, size_t value);
extern "C" size_t F_CALL_CONV RhpGCHeapBackgroundStepServer(void* heap, int32_t step, int32_t number, void* sc, void* pointer, size_t value);
extern "C" size_t F_CALL_CONV RhpGCHeapMarkStepServer(void* heap, int32_t step, int32_t condemned_gen_number, void* sc, void* other_heap);
extern "C" void F_CALL_CONV RhpGCHeapAllowForegroundGCServer(void* heap);
extern "C" size_t F_CALL_CONV RhpGCHeapGetDesiredNewAllocationServer(void* heap, int32_t gen_number, size_t survived, int32_t pass);
extern "C" void F_CALL_CONV RhpGCHeapTrimYoungestDesiredServer(void* heap);
extern "C" uint32_t F_CALL_CONV RhpGCHeapCommitBookkeepingElementServer(uint8_t* address, size_t size, int32_t element);
extern "C" void F_CALL_CONV RhpGCHeapDecommitBookkeepingElementServer(uint8_t* address, size_t size);
extern "C" size_t F_CALL_CONV RhpGCHeapGetTotalGenerationSpaceServer(int32_t gen_number, int32_t kind);
extern "C" int32_t F_CALL_CONV RhpGCHeapServoTuneCondemnedGenerationServer(int32_t gen_number, int32_t* blocking_collection_p, uint32_t* reason_conditions);
extern "C" void F_CALL_CONV RhpGCHeapBackgroundEndRegionServer(void* heap, int32_t gen_number, void* region, void* prev_region, void* next_region, int32_t action);
extern "C" size_t F_CALL_CONV RhpGCHeapBackgroundGetWrittenPagesServer(void* heap, uint8_t* address, size_t size, int32_t concurrent_p);
extern "C" uint32_t F_CALL_CONV RhpGCHeapPlanGrowSegmentServer(void* heap, void* segment, uint8_t* high_address);
extern "C" uint32_t F_CALL_CONV RhpGCHeapPlanGrowLohPinnedQueueServer(void* heap);
extern "C" void* F_CALL_CONV RhpGCHeapSohAdvanceRegionServer(
    gc_alloc_context* allocation_context, void* segment);
extern "C" int32_t F_CALL_CONV RhpGCHeapSohSpinForBackgroundServer();
extern "C" uint32_t F_CALL_CONV RhpGCHeapSohCheckAndWaitForBgcServer(
    int32_t* did_full_compact_gc, int32_t* msl_status);
extern "C" uint32_t F_CALL_CONV RhpGCHeapSohTriggerEphemeralGcServer(int32_t* msl_status);
extern "C" uint32_t F_CALL_CONV RhpGCHeapSohTriggerFullCompactGcServer(
    int32_t* oom_reason, int32_t* msl_status);
extern "C" void F_CALL_CONV RhpGCHeapSohSendFullGcNotificationServer();
extern "C" void F_CALL_CONV RhpGCHeapSohFinishFailureServer(size_t size, int32_t reason);
extern "C" void F_CALL_CONV RhpGCHeapCancelSohAllocationServer();
extern "C" Object* F_CALL_CONV RhpGCHeapFinishSohAllocationServer(
    uint8_t* start, size_t limit, size_t allocation_size,
    gc_alloc_context* allocation_context, uint32_t flags, void* segment, size_t requested_size);
extern "C" size_t F_CALL_CONV RhpGCHeapGarbageCollectGenerationServer(uint32_t generation, int32_t reason);
extern "C" int32_t F_CALL_CONV RhpGCHeapUohGetOuterAllocationViewServer(
    gc_alloc_context* thread_context, int32_t generation, void* view);
extern "C" void* F_CALL_CONV RhpGCHeapUohSelectHeapServer(
    void* allocation_context, size_t size, int32_t generation, int32_t hard_limit_retry);
extern "C" void F_CALL_CONV RhpGCHeapUohGetBudgetViewServer(void* heap, int32_t generation, void* view);
extern "C" void F_CALL_CONV RhpGCHeapUohCheckForFullGcServer(void* heap, int32_t generation, size_t size);
extern "C" int32_t F_CALL_CONV RhpGCHeapUohShouldTriggerServoGcServer();
extern "C" int32_t F_CALL_CONV RhpGCHeapUohShouldWaitForBackgroundHighMemoryServer();
extern "C" void F_CALL_CONV RhpGCHeapUohReportObjectAllocationFailureServer(size_t size, int32_t too_large);
extern "C" uint32_t F_CALL_CONV RhpGCHeapUohGetBucketCountServer(void* heap, int32_t generation);
extern "C" void F_CALL_CONV RhpGCHeapUohGetTryFitViewServer(
    void* heap, int32_t generation, void* view, void* buckets, uint32_t bucket_capacity, void* bgc_alloc_lock_view);
extern "C" void F_CALL_CONV RhpGCHeapUohUpdateStateServer(void* heap, int32_t state);
extern "C" void F_CALL_CONV RhpGCHeapUohGetRetryMetricsServer(
    void* heap, uint64_t* allocated_since_compact_gc, uint64_t* total_allocated_since_compact_gc);
extern "C" void F_CALL_CONV RhpGCHeapUohGetOtherHeapRetryDataServer(
    void* heap, int32_t generation, int32_t* enabled, size_t* hard_limit, size_t* current_total_committed,
    size_t* min_size, size_t* commit_min_threshold);
extern "C" void F_CALL_CONV RhpGCHeapUohFinishFailureServer(void* heap, size_t size, int32_t reason);
extern "C" Object* F_CALL_CONV RhpGCHeapUohCompleteObjectServer(
    void* heap, int32_t generation, size_t allocation_size, void* allocation_context, uint32_t flags,
    int32_t alignment, const void* fit_result, gc_alloc_context* thread_context, size_t size, size_t requested_size);
extern "C" int32_t F_CALL_CONV RhpGCHeapUohAcquireSegmentServer(
    void* heap, int32_t generation, size_t segment_size, int32_t* oom_r, int32_t* did_full_compact_gc,
    int32_t* msl_status, int32_t caller_released_msl, size_t last_full_compact_gc_count);
extern "C" void F_CALL_CONV RhpGCHeapUohGetMslViewServer(void* heap, void* view);
extern "C" void F_CALL_CONV RhpGCHeapUohSendFullGcNotificationServer(void* heap);
#endif // FEATURE_SVR_GC

// Perform any runtime-startup initialization needed by the GC, HandleTable or environmental code in gcenv.ee.
// Returns true on success or false if a subsystem failed to initialize.
bool InitializeGC()
{
    // Give some headstart to the finalizer thread by launching it early.
    if (!RhInitializeFinalization())
        return false;

    // Initialize the special MethodTable used to mark free list entries in the GC heap.
    g_FreeObjectEEType.InitializeAsGcFreeType();
    g_pFreeObjectEEType = &g_FreeObjectEEType;

#ifdef FEATURE_SVR_GC
    g_heap_type = (g_pRhConfig->GetgcServer() && PalGetProcessCpuCount() > 1) ? GC_HEAP_SVR : GC_HEAP_WKS;
#else
    g_heap_type = GC_HEAP_WKS;
#endif

    if (g_pRhConfig->GetgcConservative())
    {
        GetRuntimeInstance()->EnableConservativeStackReporting();
    }

    HRESULT hr = GCHeapUtilities::InitializeGC();
    if (FAILED(hr))
        return false;

    // Apparently the Windows linker removes global variables if they are never
    // read from, which is a problem for g_gcDacGlobals since it's expected that
    // only the DAC will read from it. This forces the linker to include
    // g_gcDacGlobals.
    volatile void* _dummy = g_gcDacGlobals;

    // Initialize the GC subsystem.
    hr = g_pGCHeap->Initialize();
    if (FAILED(hr))
        return false;

    // Initialize HandleTable.
    if (!GCHandleUtilities::GetGCHandleManager()->Initialize())
        return false;

#ifdef TARGET_WINDOWS
    // By now finalizer thread should have initialized FLS slot for thread cleanup notifications.
    // And ensured that COM is initialized (must happen before allocating FLS slot).
    // Make sure that this was done.
    if (!RhWaitForFinalizerThreadStart())
        return false;
#endif
    return true;
}

//-------------------------------------------------------------------------------------------------
// Used only by GC initialization, this initializes the MethodTable used to mark free entries in the GC heap. It
// should be an array type with a component size of one (so the GC can easily size it as appropriate) and
// should be marked as not containing any references. The rest of the fields don't matter: the GC does not
// query them and the rest of the runtime will never hold a reference to free object.

void MethodTable::InitializeAsGcFreeType()
{
    m_uFlags = ParameterizedEEType | HasComponentSizeFlag;
    m_usComponentSize = 1;
    m_uBaseSize = sizeof(Array) + SYNC_BLOCK_SKEW;
}

EXTERN_C void QCALLTYPE RhCollect(uint32_t uGeneration, uint32_t uMode, UInt32_BOOL lowMemoryP)
{
    // This must be called via p/invoke rather than RuntimeImport to make the stack crawlable.

    Thread * pCurThread = ThreadStore::GetCurrentThread();

    pCurThread->DeferTransitionFrame();

    ASSERT(!pCurThread->IsDoNotTriggerGcSet());

    if (GCHeapUtilities::IsStandaloneGC())
    {
        pCurThread->DisablePreemptiveMode();
        GCHeapUtilities::GetGCHeap()->GarbageCollect(uGeneration, lowMemoryP, uMode);
        pCurThread->EnablePreemptiveMode();
        return;
    }

    // The UCO call provides the native-to-managed transition, so RhCollect must stay preemptive here.
    RhpGCHeapCollect(
        static_cast<int32_t>(uGeneration),
        lowMemoryP,
        static_cast<int32_t>(uMode),
        GCHeapUtilities::GetGCHeap()->GetMaxGeneration());
}

extern "C" int32_t F_CALL_CONV RhpGCHeapGetNumberOfHeaps()
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapGetNumberOfHeapsServer();
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapGetNumberOfHeapsWorkstation();
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapGetCollectionFeatures()
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapGetCollectionFeaturesServer();
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapGetCollectionFeaturesWorkstation();
}

extern "C" void F_CALL_CONV RhpGCHeapGetCollectionData(
    int32_t heap_index,
    int32_t generation,
    size_t** collection_count,
    size_t** desired_allocation,
    ptrdiff_t** new_allocation)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapGetCollectionDataServer(
            heap_index,
            generation,
            collection_count,
            desired_allocation,
            new_allocation);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapGetCollectionDataWorkstation(
        heap_index,
        generation,
        collection_count,
        desired_allocation,
        new_allocation);
}

extern "C" uint64_t F_CALL_CONV RhpGCHeapGetMemoryOnePercent()
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapGetMemoryOnePercentServer();
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapGetMemoryOnePercentWorkstation();
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapIsGcStarted()
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapIsGcStartedServer();
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapIsGcStartedWorkstation();
}

extern "C" size_t F_CALL_CONV RhpGCHeapGetBlockingCollectionCount()
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapGetBlockingCollectionCountServer();
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapGetBlockingCollectionCountWorkstation();
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapIsBackgroundRunning()
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapIsBackgroundRunningServer();
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapIsBackgroundRunningWorkstation();
}

extern "C" void QCALLTYPE RhpGCHeapWaitForBackground()
{
    Thread* pThread = ThreadStore::GetCurrentThread();
    pThread->DeferTransitionFrame();
    pThread->DisablePreemptiveMode();

#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapWaitForBackgroundServer();
    }
    else
#endif // FEATURE_SVR_GC
    {
        RhpGCHeapWaitForBackgroundWorkstation();
    }

    pThread->EnablePreemptiveMode();
}

extern "C" void QCALLTYPE RhpGCHeapUohAllocWaitEvent(void* heap, int32_t wait_reason, int32_t begin)
{
    Thread* pThread = ThreadStore::GetCurrentThread();
    pThread->DeferTransitionFrame();
    pThread->DisablePreemptiveMode();

#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohAllocWaitEventServer(heap, wait_reason, begin);
    }
    else
#endif // FEATURE_SVR_GC
    {
        RhpGCHeapUohAllocWaitEventWorkstation(heap, wait_reason, begin);
    }

    pThread->EnablePreemptiveMode();
}

extern "C" size_t QCALLTYPE RhpGCHeapGarbageCollectGeneration(uint32_t generation, int32_t reason)
{
    Thread* pThread = ThreadStore::GetCurrentThread();
    pThread->DeferTransitionFrame();
    pThread->DisablePreemptiveMode();

    size_t collectionCount;
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        collectionCount = RhpGCHeapGarbageCollectGenerationServer(generation, reason);
    }
    else
#endif // FEATURE_SVR_GC
    {
        collectionCount = RhpGCHeapGarbageCollectGenerationWorkstation(generation, reason);
    }

    pThread->EnablePreemptiveMode();
    return collectionCount;
}

extern "C" void* F_CALL_CONV RhpGCHeapUohSelectHeap(
    void* allocationContext, size_t size, int32_t generation, int32_t hardLimitRetry)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapUohSelectHeapServer(allocationContext, size, generation, hardLimitRetry);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapUohSelectHeapWorkstation(allocationContext, size, generation, hardLimitRetry);
}

extern "C" void F_CALL_CONV RhpGCHeapUohGetBudgetView(void* heap, int32_t generation, void* view)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohGetBudgetViewServer(heap, generation, view);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapUohGetBudgetViewWorkstation(heap, generation, view);
}

extern "C" void F_CALL_CONV RhpGCHeapUohCheckForFullGc(void* heap, int32_t generation, size_t size)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohCheckForFullGcServer(heap, generation, size);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapUohCheckForFullGcWorkstation(heap, generation, size);
}

extern "C" int32_t F_CALL_CONV RhpGCHeapUohShouldTriggerServoGc()
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapUohShouldTriggerServoGcServer();
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapUohShouldTriggerServoGcWorkstation();
}

extern "C" int32_t F_CALL_CONV RhpGCHeapUohShouldWaitForBackgroundHighMemory()
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapUohShouldWaitForBackgroundHighMemoryServer();
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapUohShouldWaitForBackgroundHighMemoryWorkstation();
}

extern "C" void F_CALL_CONV RhpGCHeapUohReportObjectAllocationFailure(size_t size, int32_t tooLarge)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohReportObjectAllocationFailureServer(size, tooLarge);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapUohReportObjectAllocationFailureWorkstation(size, tooLarge);
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapUohGetBucketCount(void* heap, int32_t generation)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapUohGetBucketCountServer(heap, generation);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapUohGetBucketCountWorkstation(heap, generation);
}

extern "C" void F_CALL_CONV RhpGCHeapUohGetTryFitView(
    void* heap, int32_t generation, void* view, void* buckets, uint32_t bucket_capacity, void* bgc_alloc_lock_view)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohGetTryFitViewServer(heap, generation, view, buckets, bucket_capacity, bgc_alloc_lock_view);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapUohGetTryFitViewWorkstation(heap, generation, view, buckets, bucket_capacity, bgc_alloc_lock_view);
}

extern "C" void F_CALL_CONV RhpGCHeapUohUpdateState(void* heap, int32_t state)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohUpdateStateServer(heap, state);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapUohUpdateStateWorkstation(heap, state);
}

extern "C" void F_CALL_CONV RhpGCHeapUohGetRetryMetrics(
    void* heap, uint64_t* allocated_since_compact_gc, uint64_t* total_allocated_since_compact_gc)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohGetRetryMetricsServer(
            heap, allocated_since_compact_gc, total_allocated_since_compact_gc);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapUohGetRetryMetricsWorkstation(
        heap, allocated_since_compact_gc, total_allocated_since_compact_gc);
}

extern "C" void F_CALL_CONV RhpGCHeapUohGetOtherHeapRetryData(
    void* heap, int32_t generation, int32_t* enabled, size_t* hard_limit, size_t* current_total_committed,
    size_t* min_size, size_t* commit_min_threshold)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohGetOtherHeapRetryDataServer(
            heap, generation, enabled, hard_limit, current_total_committed, min_size, commit_min_threshold);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapUohGetOtherHeapRetryDataWorkstation(
        heap, generation, enabled, hard_limit, current_total_committed, min_size, commit_min_threshold);
}

extern "C" void F_CALL_CONV RhpGCHeapUohFinishFailure(void* heap, size_t size, int32_t reason)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohFinishFailureServer(heap, size, reason);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapUohFinishFailureWorkstation(heap, size, reason);
}

extern "C" void F_CALL_CONV RhpGCHeapUohGetMslView(void* heap, void* view)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohGetMslViewServer(heap, view);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapUohGetMslViewWorkstation(heap, view);
}

extern uint64_t GetHighPrecisionTimeStamp();

extern "C" uint64_t F_CALL_CONV RhpGCHeapGetHighPrecisionTimestamp()
{
    return GetHighPrecisionTimeStamp();
}

extern "C" void F_CALL_CONV RhpGCHeapUohSendFullGcNotification(void* heap)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapUohSendFullGcNotificationServer(heap);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapUohSendFullGcNotificationWorkstation(heap);
}

// P/Invoke transitions bracket these OS operations; the primitives themselves never change thread mode.
extern "C" uint32_t QCALLTYPE RhpGCHeapWaitForEvent(void* gc_event, uint32_t timeout)
{
    return static_cast<GCEvent*>(gc_event)->Wait(timeout, FALSE);
}

#ifndef EVENTS_IN_CSHARP
// These implement the events of the C# GC on the platforms that don't have a C# implementation. GCEvent just has the
// pointer to its data.
static_assert(sizeof(GCEvent) == sizeof(void*));

extern "C" void* F_CALL_CONV RhpGCEventCreate(int32_t manual_reset, int32_t initial_state)
{
    void* data = nullptr;
    GCEvent* event = reinterpret_cast<GCEvent*>(&data);
    bool created = manual_reset ?
        event->CreateManualEventNoThrow(initial_state != 0) :
        event->CreateAutoEventNoThrow(initial_state != 0);
    return created ? data : nullptr;
}

extern "C" uint32_t F_CALL_CONV RhpGCEventWait(void* data, uint32_t timeout)
{
    return reinterpret_cast<GCEvent*>(&data)->Wait(timeout, false);
}

extern "C" void F_CALL_CONV RhpGCEventSet(void* data)
{
    reinterpret_cast<GCEvent*>(&data)->Set();
}

extern "C" void F_CALL_CONV RhpGCEventReset(void* data)
{
    reinterpret_cast<GCEvent*>(&data)->Reset();
}
#endif // !EVENTS_IN_CSHARP

extern "C" void QCALLTYPE RhpGCHeapYieldThreadForGc()
{
    GCToOSInterface::YieldThread(0);
}

extern "C" void QCALLTYPE RhpGCHeapSleepForGc(uint32_t milliseconds)
{
    GCToOSInterface::Sleep(milliseconds);
}

// Empty preemptive window: the caller's P/Invoke return performs the trap check.
extern "C" void QCALLTYPE RhpGCHeapPreemptiveCheckpoint()
{
}

extern "C" int32_t QCALLTYPE RhpGCHeapUohAcquireSegment(
    void* heap, int32_t generation, size_t segment_size, int32_t* oom_r, int32_t* did_full_compact_gc,
    int32_t* msl_status, int32_t caller_released_msl, size_t last_full_compact_gc_count)
{
    Thread* pThread = ThreadStore::GetCurrentThread();
    pThread->DeferTransitionFrame();
    pThread->DisablePreemptiveMode();

    int32_t result;
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        result = RhpGCHeapUohAcquireSegmentServer(
            heap, generation, segment_size, oom_r, did_full_compact_gc, msl_status, caller_released_msl,
            last_full_compact_gc_count);
    }
    else
#endif // FEATURE_SVR_GC
    {
        result = RhpGCHeapUohAcquireSegmentWorkstation(
            heap, generation, segment_size, oom_r, did_full_compact_gc, msl_status, caller_released_msl,
            last_full_compact_gc_count);
    }

    pThread->EnablePreemptiveMode();
    return result;
}

EXTERN_C int64_t QCALLTYPE RhGetGcTotalMemory()
{
    // This must be called via p/invoke rather than RuntimeImport to make the stack crawlable.

    Thread * pCurThread = ThreadStore::GetCurrentThread();

    pCurThread->DeferTransitionFrame();
    pCurThread->DisablePreemptiveMode();

    int64_t ret = GCHeapUtilities::GetGCHeap()->GetTotalBytesInUse();

    pCurThread->EnablePreemptiveMode();

    return ret;
}

EXTERN_C int32_t QCALLTYPE RhStartNoGCRegion(int64_t totalSize, UInt32_BOOL hasLohSize, int64_t lohSize, UInt32_BOOL disallowFullBlockingGC)
{
    Thread *pCurThread = ThreadStore::GetCurrentThread();
    ASSERT(!pCurThread->IsCurrentThreadInCooperativeMode());

    pCurThread->DeferTransitionFrame();
    pCurThread->DisablePreemptiveMode();

    int result = GCHeapUtilities::GetGCHeap()->StartNoGCRegion(totalSize, hasLohSize, lohSize, disallowFullBlockingGC);

    pCurThread->EnablePreemptiveMode();

    return result;
}

EXTERN_C int32_t QCALLTYPE RhEndNoGCRegion()
{
    ASSERT(!ThreadStore::GetCurrentThread()->IsCurrentThreadInCooperativeMode());

    return GCHeapUtilities::GetGCHeap()->EndNoGCRegion();
}

FCIMPL1(void, RhSuppressFinalize, OBJECTREF refObj)
{
    if (!refObj->GetMethodTable()->HasFinalizer())
        return;
    GCHeapUtilities::GetGCHeap()->SetFinalizationRun(refObj);
}
FCIMPLEND

FCIMPL1(FC_BOOL_RET, RhReRegisterForFinalize, OBJECTREF refObj)
{
    if (!refObj->GetMethodTable()->HasFinalizer())
        FC_RETURN_BOOL(true);
    FC_RETURN_BOOL(GCHeapUtilities::GetGCHeap()->RegisterForFinalization(-1, refObj));
}
FCIMPLEND

FCIMPL0(int32_t, RhGetMaxGcGeneration)
{
    return GCHeapUtilities::GetGCHeap()->GetMaxGeneration();
}
FCIMPLEND

FCIMPL2(int32_t, RhGetGcCollectionCount, int32_t generation, FC_BOOL_ARG getSpecialGCCount)
{
    return GCHeapUtilities::GetGCHeap()->CollectionCount(generation, FC_ACCESS_BOOL(getSpecialGCCount));
}
FCIMPLEND

FCIMPL1(int32_t, RhGetGeneration, OBJECTREF obj)
{
    return GCHeapUtilities::GetGCHeap()->WhichGeneration(obj);
}
FCIMPLEND

FCIMPL1(int64_t, RhGetGenerationSize, int32_t gen)
{
    return (int64_t)(GCHeapUtilities::GetGCHeap()->GetLastGCGenerationSize(gen));
}
FCIMPLEND

FCIMPL0(int64_t, RhGetLastGCPercentTimeInGC)
{
    return GCHeapUtilities::GetGCHeap()->GetLastGCPercentTimeInGC();
}
FCIMPLEND

FCIMPL0(int32_t, RhGetGcLatencyMode)
{
    return GCHeapUtilities::GetGCHeap()->GetGcLatencyMode();
}
FCIMPLEND

FCIMPL1(int32_t, RhSetGcLatencyMode, int32_t newLatencyMode)
{
    return GCHeapUtilities::GetGCHeap()->SetGcLatencyMode(newLatencyMode);
}
FCIMPLEND

FCIMPL1(FC_BOOL_RET, RhIsPromoted, OBJECTREF obj)
{
    FC_RETURN_BOOL(GCHeapUtilities::GetGCHeap()->IsPromoted(obj));
}
FCIMPLEND

FCIMPL0(FC_BOOL_RET, RhIsServerGc)
{
    FC_RETURN_BOOL(GCHeapUtilities::IsServerHeap());
}
FCIMPLEND

FCIMPL2(FC_BOOL_RET, RhRegisterGcCallout, GcRestrictedCalloutKind eKind, void * pCallout)
{
    FC_RETURN_BOOL(RestrictedCallouts::RegisterGcCallout(eKind, pCallout));
}
FCIMPLEND

FCIMPL2(void, RhUnregisterGcCallout, GcRestrictedCalloutKind eKind, void * pCallout)
{
    RestrictedCallouts::UnregisterGcCallout(eKind, pCallout);
}
FCIMPLEND

#ifdef FEATURE_OBJCMARSHAL
FCIMPL1(FC_BOOL_RET, RhRegisterObjectiveCMarshalBeginEndCallback, void * pCallback)
{
    FC_RETURN_BOOL(ObjCMarshalNative::RegisterBeginEndCallback(pCallback));
}
FCIMPLEND
#endif

FCIMPL0(int32_t, RhGetLohCompactionMode)
{
    return GCHeapUtilities::GetGCHeap()->GetLOHCompactionMode();
}
FCIMPLEND

FCIMPL1(void, RhSetLohCompactionMode, int32_t newLohCompactionMode)
{
    GCHeapUtilities::GetGCHeap()->SetLOHCompactionMode(newLohCompactionMode);
}
FCIMPLEND

FCIMPL0(int64_t, RhGetCurrentObjSize)
{
    return GCHeapUtilities::GetGCHeap()->GetCurrentObjSize();
}
FCIMPLEND

FCIMPL0(int64_t, RhGetGCNow)
{
    return GCHeapUtilities::GetGCHeap()->GetNow();
}
FCIMPLEND

FCIMPL1(int64_t, RhGetLastGCStartTime, int32_t generation)
{
    return GCHeapUtilities::GetGCHeap()->GetLastGCStartTime(generation);
}
FCIMPLEND

FCIMPL1(int64_t, RhGetLastGCDuration, int32_t generation)
{
    return GCHeapUtilities::GetGCHeap()->GetLastGCDuration(generation);
}
FCIMPLEND

FCIMPL2(FC_BOOL_RET, RhRegisterForFullGCNotification, int32_t maxGenerationThreshold, int32_t largeObjectHeapThreshold)
{
    ASSERT(maxGenerationThreshold >= 1 && maxGenerationThreshold <= 99);
    ASSERT(largeObjectHeapThreshold >= 1 && largeObjectHeapThreshold <= 99);
    FC_RETURN_BOOL(GCHeapUtilities::GetGCHeap()->RegisterForFullGCNotification(maxGenerationThreshold, largeObjectHeapThreshold));
}
FCIMPLEND

FCIMPL0(FC_BOOL_RET, RhCancelFullGCNotification)
{
    FC_RETURN_BOOL(GCHeapUtilities::GetGCHeap()->CancelFullGCNotification());
}
FCIMPLEND

EXTERN_C int32_t QCALLTYPE RhWaitForFullGCApproach(int32_t millisecondsTimeout)
{
    // This must be called via p/invoke rather than RuntimeImport to make the stack crawlable while it waits.
    ASSERT(millisecondsTimeout >= -1);

    Thread* pCurThread = ThreadStore::GetCurrentThread();
    ASSERT(!pCurThread->IsCurrentThreadInCooperativeMode());

    pCurThread->DeferTransitionFrame();
    pCurThread->DisablePreemptiveMode();

    int32_t result = GCHeapUtilities::GetGCHeap()->WaitForFullGCApproach(millisecondsTimeout);

    pCurThread->EnablePreemptiveMode();

    return result;
}

EXTERN_C int32_t QCALLTYPE RhWaitForFullGCComplete(int32_t millisecondsTimeout)
{
    // This must be called via p/invoke rather than RuntimeImport to make the stack crawlable while it waits.
    ASSERT(millisecondsTimeout >= -1);

    Thread* pCurThread = ThreadStore::GetCurrentThread();
    ASSERT(!pCurThread->IsCurrentThreadInCooperativeMode());

    pCurThread->DeferTransitionFrame();
    pCurThread->DisablePreemptiveMode();

    int32_t result = GCHeapUtilities::GetGCHeap()->WaitForFullGCComplete(millisecondsTimeout);

    pCurThread->EnablePreemptiveMode();

    return result;
}

FCIMPL0(int64_t, RhGetGCSegmentSize)
{
    size_t first = GCHeapUtilities::GetGCHeap()->GetValidSegmentSize(true);
    size_t second = GCHeapUtilities::GetGCHeap()->GetValidSegmentSize(false);

    return (first > second) ? first : second;
}
FCIMPLEND

FCIMPL0(int64_t, RhGetAllocatedBytesForCurrentThread)
{
    Thread *pThread = ThreadStore::GetCurrentThread();
    gc_alloc_context *ac = pThread->GetAllocContext();
    int64_t currentAllocated = ac->alloc_bytes + ac->alloc_bytes_uoh - (ac->alloc_limit - ac->alloc_ptr);
    return currentAllocated;
}
FCIMPLEND

struct RH_GC_GENERATION_INFO
{
    uint64_t sizeBefore;
    uint64_t fragmentationBefore;
    uint64_t sizeAfter;
    uint64_t fragmentationAfter;
};

struct RH_GH_MEMORY_INFO
{
public:
    uint64_t highMemLoadThresholdBytes;
    uint64_t totalAvailableMemoryBytes;
    uint64_t lastRecordedMemLoadBytes;
    uint64_t lastRecordedHeapSizeBytes;
    uint64_t lastRecordedFragmentationBytes;
    uint64_t totalCommittedBytes;
    uint64_t promotedBytes;
    uint64_t pinnedObjectCount;
    uint64_t finalizationPendingCount;
    uint64_t index;
    uint32_t generation;
    uint32_t pauseTimePercent;
    uint8_t isCompaction;
    uint8_t isConcurrent;
    RH_GC_GENERATION_INFO generationInfo[5];
    uint64_t pauseDurations[2];
};

FCIMPL2(void, RhGetMemoryInfo, RH_GH_MEMORY_INFO* pData, int kind)
{
    uint64_t* genInfoRaw = (uint64_t*)&(pData->generationInfo[0]);
    uint64_t* pauseInfoRaw = (uint64_t*)&(pData->pauseDurations[0]);

    return GCHeapUtilities::GetGCHeap()->GetMemoryInfo(
        &(pData->highMemLoadThresholdBytes),
        &(pData->totalAvailableMemoryBytes),
        &(pData->lastRecordedMemLoadBytes),
        &(pData->lastRecordedHeapSizeBytes),
        &(pData->lastRecordedFragmentationBytes),
        &(pData->totalCommittedBytes),
        &(pData->promotedBytes),
        &(pData->pinnedObjectCount),
        &(pData->finalizationPendingCount),
        &(pData->index),
        &(pData->generation),
        &(pData->pauseTimePercent),
        (bool*)&(pData->isCompaction),
        (bool*)&(pData->isConcurrent),
        genInfoRaw,
        pauseInfoRaw,
        kind);
}
FCIMPLEND


// The MethodTable is remembered in some slow-path allocation paths. This value is used in event tracing.
// It may statistically correlate with the most allocated type on the given stack/thread.
static PLATFORM_THREAD_LOCAL
MethodTable* tls_pLastAllocationEEType = NULL;

MethodTable* GetLastAllocEEType()
{
    return tls_pLastAllocationEEType;
}

FCIMPL0(int64_t, RhGetTotalAllocatedBytes)
{
    uint64_t allocated_bytes = GCHeapUtilities::GetGCHeap()->GetTotalAllocatedBytes() - Thread::GetDeadThreadsNonAllocBytes();

    // highest reported allocated_bytes. We do not want to report a value less than that even if unused_bytes has increased.
    static uint64_t high_watermark;

    uint64_t current_high = high_watermark;
    while (allocated_bytes > current_high)
    {
        uint64_t orig = PalInterlockedCompareExchange64((int64_t*)&high_watermark, allocated_bytes, current_high);
        if (orig == current_high)
            return allocated_bytes;

        current_high = orig;
    }

    return current_high;
}
FCIMPLEND

EXTERN_C void QCALLTYPE RhEnumerateConfigurationValues(void* configurationContext, ConfigurationValueFunc callback)
{
    IGCHeap* pHeap = GCHeapUtilities::GetGCHeap();
    pHeap->EnumerateConfigurationValues(configurationContext, callback);
}

GCHeapHardLimitInfo g_gcHeapHardLimitInfo;
bool g_gcHeapHardLimitInfoSpecified = false;

FCIMPL1(void, RhRefreshMemoryLimit, GCHeapHardLimitInfo heapHardLimitInfo)
{
    IGCHeap* pHeap = GCHeapUtilities::GetGCHeap();
    g_gcHeapHardLimitInfo = heapHardLimitInfo;
    g_gcHeapHardLimitInfoSpecified = true;
    pHeap->RefreshMemoryLimit();
}
FCIMPLEND

EXTERN_C uint64_t QCALLTYPE RhGetGenerationBudget(int generation)
{
    IGCHeap* pHeap = GCHeapUtilities::GetGCHeap();
    return pHeap->GetGenerationBudget(generation);
}

EXTERN_C void QCALLTYPE RhEnableNoGCRegionCallback(NoGCRegionCallbackFinalizerWorkItem* pCallback, int64_t totalSize)
{
    IGCHeap* pHeap = GCHeapUtilities::GetGCHeap();
    pHeap->EnableNoGCRegionCallback(pCallback, totalSize);
}

EXTERN_C int64_t QCALLTYPE RhGetTotalAllocatedBytesPrecise()
{
    int64_t allocated;

    // We need to suspend/restart the EE to get each thread's
    // non-allocated memory from their allocation contexts

    GCToEEInterface::SuspendEE(SUSPEND_REASON::SUSPEND_FOR_GC);

    allocated = GCHeapUtilities::GetGCHeap()->GetTotalAllocatedBytes() - Thread::GetDeadThreadsNonAllocBytes();

    FOREACH_THREAD(pThread)
    {
        gc_alloc_context* ac = pThread->GetAllocContext();
        allocated -= ac->alloc_limit - ac->alloc_ptr;
    }
    END_FOREACH_THREAD

    GCToEEInterface::RestartEE(true);

    return allocated;
}

void FireAllocationSampled(GC_ALLOC_FLAGS flags, size_t size, size_t samplingBudgetOffset, Object* orObject)
{
#ifdef FEATURE_EVENT_TRACE
    void* typeId = GetLastAllocEEType();
    // Note: Just as for AllocationTick, the type name cannot be retrieved
    WCHAR* name = nullptr;

    if (typeId != nullptr)
    {
        unsigned int allocKind =
            (flags & GC_ALLOC_PINNED_OBJECT_HEAP) ? 2 :
            (flags & GC_ALLOC_LARGE_OBJECT_HEAP) ? 1 :
            0;  // SOH
        FireEtwAllocationSampled(allocKind, GetClrInstanceId(), typeId, name, (BYTE*)orObject, size, samplingBudgetOffset);
    }
#endif
}

static void ComputeAllocationSampling(
    ee_alloc_context* pEEAllocContext,
    gc_alloc_context* pAllocContext,
    size_t size,
    bool& isSampled,
    size_t& samplingBudget,
    bool& randomizedSamplingEnabled)
{
    isSampled = false;
    samplingBudget = 0;
    randomizedSamplingEnabled = ee_alloc_context::IsRandomizedSamplingEnabled();
    if (randomizedSamplingEnabled)
    {
        // The number bytes we can allocate before we need to emit a sampling event.
        // This calculation is only valid if combined_limit < alloc_limit.
        samplingBudget = (size_t)(pEEAllocContext->combined_limit - pAllocContext->alloc_ptr);

        // The number of bytes available in the current allocation context
        size_t availableSpace = (size_t)(pAllocContext->alloc_limit - pAllocContext->alloc_ptr);

        // Check to see if the allocated object overlaps a sampled byte
        // in this AC. This happens when both:
        // 1) The AC contains a sampled byte (combined_limit < alloc_limit)
        // 2) The object is large enough to overlap it (samplingBudget < aligned_size)
        //
        // Note that the AC could have no remaining space for allocations (alloc_ptr =
        // alloc_limit = combined_limit). When a thread hasn't done any SOH allocations
        // yet it also starts in an empty state where alloc_ptr = alloc_limit =
        // combined_limit = nullptr. The (1) check handles both of these situations
        // properly as an empty AC can not have a sampled byte inside of it.
        isSampled =
            (pEEAllocContext->combined_limit < pAllocContext->alloc_limit) &&
            (samplingBudget < size);

        // if the object overflows the AC, we need to sample the remaining bytes
        // the sampling budget only included at most the bytes inside the AC
        if (size > availableSpace && !isSampled)
        {
            samplingBudget = ee_alloc_context::ComputeGeometricRandom() + availableSpace;
            isSampled = (samplingBudget < size);
        }
    }
}

static void CompleteObjectAllocation(
    Thread* pThread,
    Object* pObject,
    MethodTable* pEEType,
    size_t size,
    uint32_t flags,
    uintptr_t numElements,
    uint32_t isSampled,
    size_t samplingBudget,
    uint32_t randomizedSamplingEnabled,
    Object** pResult)
{
    if (pObject != nullptr)
    {
        pObject->SetMethodTable(pEEType);
        if (pEEType->HasComponentSize())
        {
            ASSERT(numElements == (uint32_t)numElements);
            ((Array*)pObject)->SetNumComponents((uint32_t)numElements);
        }

        if (isSampled != 0)
        {
            FireAllocationSampled((GC_ALLOC_FLAGS)flags, size, samplingBudget, pObject);
        }

        pThread->GetEEAllocContext()->UpdateCombinedLimit(randomizedSamplingEnabled != 0);

        if ((flags & GC_ALLOC_USER_OLD_HEAP) != 0)
        {
            GCHeapUtilities::GetGCHeap()->PublishObject((uint8_t*)pObject);
        }
    }

    *pResult = pObject;
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapTryBeginSohAllocation(
    MethodTable* pEEType,
    size_t size,
    uint32_t flags,
    gc_alloc_context* threadContext,
    void* input,
    void* buckets,
    uint32_t bucketCapacity)
{
    if (GCHeapUtilities::IsStandaloneGC())
    {
        return 0;
    }

    ASSERT(ThreadStore::GetCurrentThread()->IsCurrentThreadInCooperativeMode());
    ASSERT(ThreadStore::GetCurrentThread()->IsGCAllocationCriticalSet());
    tls_pLastAllocationEEType = pEEType;

#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapTryBeginSohAllocationServer(
            size, flags, threadContext, input, buckets, bucketCapacity);
    }
#endif // FEATURE_SVR_GC

    return RhpGCHeapTryBeginSohAllocationWorkstation(
        size, flags, threadContext, input, buckets, bucketCapacity);
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapSohGetTryFitView(void* view)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapSohGetTryFitViewServer(view);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapSohGetTryFitViewWorkstation(view);
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapSohGetShortOnEndOfSegView(void* view)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapSohGetShortOnEndOfSegViewServer(view);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapSohGetShortOnEndOfSegViewWorkstation(view);
}

extern "C" void F_CALL_CONV RhpGCHeapCommitAccountingBegin(
    int32_t shouldCount, int32_t logAttempt, int32_t bucket, void* address, size_t size, int32_t heapNumber,
    void* segment, void* highAddress)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapCommitAccountingBeginServer(
            shouldCount, logAttempt, bucket, address, size, heapNumber, segment, highAddress);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapCommitAccountingBeginWorkstation(
        shouldCount, logAttempt, bucket, address, size, heapNumber, segment, highAddress);
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapCommitAccountingEnd(
    int32_t shouldCount, int32_t exceeded, int32_t globalLimitExceeded, size_t base, size_t size,
    size_t limit, void* address, size_t hardLimit, int32_t* hardLimitExceeded, int32_t rollback,
    size_t rollbackCurrentTotal, void* segment, void* highAddress, int32_t heapNumber)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapCommitAccountingEndServer(
            shouldCount, exceeded, globalLimitExceeded, base, size, limit, address, hardLimit,
            hardLimitExceeded, rollback, rollbackCurrentTotal, segment, highAddress, heapNumber);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapCommitAccountingEndWorkstation(
        shouldCount, exceeded, globalLimitExceeded, base, size, limit, address, hardLimit,
        hardLimitExceeded, rollback, rollbackCurrentTotal, segment, highAddress, heapNumber);
}

extern "C" void* F_CALL_CONV RhpGCHeapPlanGetNewRegion(void* heap, int32_t genNumber)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapPlanGetNewRegionServer(heap, genNumber);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapPlanGetNewRegionWorkstation(heap, genNumber);
}

extern "C" void F_CALL_CONV RhpGCHeapPlanSetRegionGeneration(void* heap, void* region, int32_t planGenNum)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapPlanSetRegionGenerationServer(heap, region, planGenNum);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapPlanSetRegionGenerationWorkstation(heap, region, planGenNum);
}

extern "C" void* F_CALL_CONV RhpGCHeapGetFreeRegion(void* heap, int32_t genNumber)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapGetFreeRegionServer(heap, genNumber);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapGetFreeRegionWorkstation(heap, genNumber);
}

extern "C" void F_CALL_CONV RhpGCHeapReturnFreeRegion(void* heap, void* region)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapReturnFreeRegionServer(heap, region);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapReturnFreeRegionWorkstation(heap, region);
}

extern "C" void F_CALL_CONV RhpGCHeapDecommitRegionEnd(void* heap, void* region)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapDecommitRegionEndServer(heap, region);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapDecommitRegionEndWorkstation(heap, region);
}

extern "C" void F_CALL_CONV RhpGCHeapPlanResetMemory(void* heap, uint8_t* address, size_t size)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapPlanResetMemoryServer(heap, address, size);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapPlanResetMemoryWorkstation(heap, address, size);
}

extern "C" void F_CALL_CONV RhpGCHeapFinishRegion(void* heap, void* region, int32_t genNumber)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapFinishRegionServer(heap, region, genNumber);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapFinishRegionWorkstation(heap, region, genNumber);
}

extern "C" void F_CALL_CONV RhpGCHeapPlanFatalError()
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapPlanFatalErrorServer();
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapPlanFatalErrorWorkstation();
}

extern "C" void F_CALL_CONV RhpGCHeapPlanRecordCondemnedPlug(void* heap, void* olderGen, size_t size)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapPlanRecordCondemnedPlugServer(heap, olderGen, size);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapPlanRecordCondemnedPlugWorkstation(heap, olderGen, size);
}

extern "C" void F_CALL_CONV RhpGCHeapPlanFirePinnedPlug(uint8_t* plugStart, uint8_t* plugEnd, size_t gapSize)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapPlanFirePinnedPlugServer(plugStart, plugEnd, gapSize);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapPlanFirePinnedPlugWorkstation(plugStart, plugEnd, gapSize);
}

extern "C" void F_CALL_CONV RhpGCHeapAllowForegroundGC(void* heap)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapAllowForegroundGCServer(heap);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapAllowForegroundGCWorkstation(heap);
}

extern "C" size_t F_CALL_CONV RhpGCHeapBackgroundGetWrittenPages(void* heap, uint8_t* address, size_t size, int32_t concurrent_p)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapBackgroundGetWrittenPagesServer(heap, address, size, concurrent_p);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapBackgroundGetWrittenPagesWorkstation(heap, address, size, concurrent_p);
}

extern "C" void F_CALL_CONV RhpGCHeapBackgroundEndRegion(void* heap, int32_t gen_number, void* region, void* prev_region, void* next_region, int32_t action)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapBackgroundEndRegionServer(heap, gen_number, region, prev_region, next_region, action);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapBackgroundEndRegionWorkstation(heap, gen_number, region, prev_region, next_region, action);
}

extern "C" size_t F_CALL_CONV RhpGCHeapGetDesiredNewAllocation(void* heap, int32_t gen_number, size_t survived, int32_t pass)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapGetDesiredNewAllocationServer(heap, gen_number, survived, pass);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapGetDesiredNewAllocationWorkstation(heap, gen_number, survived, pass);
}

extern "C" size_t F_CALL_CONV RhpGCHeapGetTotalGenerationSpace(int32_t gen_number, int32_t kind)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapGetTotalGenerationSpaceServer(gen_number, kind);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapGetTotalGenerationSpaceWorkstation(gen_number, kind);
}

extern "C" int32_t F_CALL_CONV RhpGCHeapServoTuneCondemnedGeneration(int32_t gen_number, int32_t* blocking_collection_p, uint32_t* reason_conditions)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapServoTuneCondemnedGenerationServer(gen_number, blocking_collection_p, reason_conditions);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapServoTuneCondemnedGenerationWorkstation(gen_number, blocking_collection_p, reason_conditions);
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapIsPromoted(Object* obj)
{
    return GCHeapUtilities::GetGCHeap()->IsPromoted(obj) ? 1 : 0;
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapEagerFinalized(Object* obj)
{
    return GCToEEInterface::EagerFinalized(obj) ? 1 : 0;
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapCommitBookkeepingElement(uint8_t* address, size_t size, int32_t element)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapCommitBookkeepingElementServer(address, size, element);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapCommitBookkeepingElementWorkstation(address, size, element);
}

extern "C" void F_CALL_CONV RhpGCHeapDecommitBookkeepingElement(uint8_t* address, size_t size)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapDecommitBookkeepingElementServer(address, size);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapDecommitBookkeepingElementWorkstation(address, size);
}

extern "C" void F_CALL_CONV RhpGCHeapTrimYoungestDesired(void* heap)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapTrimYoungestDesiredServer(heap);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapTrimYoungestDesiredWorkstation(heap);
}

extern "C" void F_CALL_CONV RhpGCHeapPlanGrowMarkStack(void* heap)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapPlanGrowMarkStackServer(heap);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapPlanGrowMarkStackWorkstation(heap);
}

extern "C" size_t F_CALL_CONV RhpGCHeapMarkStep(void* heap, int32_t step, int32_t condemnedGeneration, void* scanContext, void* otherHeap)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapMarkStepServer(heap, step, condemnedGeneration, scanContext, otherHeap);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapMarkStepWorkstation(heap, step, condemnedGeneration, scanContext, otherHeap);
}

extern "C" size_t F_CALL_CONV RhpGCHeapPlanStep(void* heap, int32_t step, int32_t condemnedGeneration, void* pointer, size_t value)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapPlanStepServer(heap, step, condemnedGeneration, pointer, value);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapPlanStepWorkstation(heap, step, condemnedGeneration, pointer, value);
}

extern "C" size_t F_CALL_CONV RhpGCHeapGCStep(void* heap, int32_t step, int32_t number, void* pointer, size_t value)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapGCStepServer(heap, step, number, pointer, value);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapGCStepWorkstation(heap, step, number, pointer, value);
}

extern "C" size_t F_CALL_CONV RhpGCHeapBackgroundStep(void* heap, int32_t step, int32_t number, void* scanContext, void* pointer, size_t value)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapBackgroundStepServer(heap, step, number, scanContext, pointer, value);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapBackgroundStepWorkstation(heap, step, number, scanContext, pointer, value);
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapPlanGrowSegment(void* heap, void* segment, uint8_t* highAddress)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapPlanGrowSegmentServer(heap, segment, highAddress);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapPlanGrowSegmentWorkstation(heap, segment, highAddress);
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapPlanGrowLohPinnedQueue(void* heap)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapPlanGrowLohPinnedQueueServer(heap);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapPlanGrowLohPinnedQueueWorkstation(heap);
}

extern "C" void* F_CALL_CONV RhpGCHeapSohAdvanceRegion(
    gc_alloc_context* allocationContext, void* segment)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        return RhpGCHeapSohAdvanceRegionServer(allocationContext, segment);
    }
#endif // FEATURE_SVR_GC
    return RhpGCHeapSohAdvanceRegionWorkstation(allocationContext, segment);
}

extern "C" int32_t QCALLTYPE RhpGCHeapSohSpinForBackground()
{
    Thread* pThread = ThreadStore::GetCurrentThread();
    pThread->DeferTransitionFrame();
    pThread->DisablePreemptiveMode();

    int32_t status;
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        status = RhpGCHeapSohSpinForBackgroundServer();
    }
    else
#endif // FEATURE_SVR_GC
    {
        status = RhpGCHeapSohSpinForBackgroundWorkstation();
    }

    pThread->EnablePreemptiveMode();
    return status;
}

extern "C" uint32_t QCALLTYPE RhpGCHeapSohCheckAndWaitForBgc(
    int32_t* didFullCompactGc, int32_t* mslStatus)
{
    Thread* pThread = ThreadStore::GetCurrentThread();
    pThread->DeferTransitionFrame();
    pThread->DisablePreemptiveMode();

    uint32_t result;
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        result = RhpGCHeapSohCheckAndWaitForBgcServer(didFullCompactGc, mslStatus);
    }
    else
#endif // FEATURE_SVR_GC
    {
        result = RhpGCHeapSohCheckAndWaitForBgcWorkstation(didFullCompactGc, mslStatus);
    }

    pThread->EnablePreemptiveMode();
    return result;
}

extern "C" uint32_t QCALLTYPE RhpGCHeapSohTriggerEphemeralGc(int32_t* mslStatus)
{
    Thread* pThread = ThreadStore::GetCurrentThread();
    pThread->DeferTransitionFrame();
    pThread->DisablePreemptiveMode();

    uint32_t result;
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        result = RhpGCHeapSohTriggerEphemeralGcServer(mslStatus);
    }
    else
#endif // FEATURE_SVR_GC
    {
        result = RhpGCHeapSohTriggerEphemeralGcWorkstation(mslStatus);
    }

    pThread->EnablePreemptiveMode();
    return result;
}

extern "C" uint32_t QCALLTYPE RhpGCHeapSohTriggerFullCompactGc(int32_t* oomReason, int32_t* mslStatus)
{
    Thread* pThread = ThreadStore::GetCurrentThread();
    pThread->DeferTransitionFrame();
    pThread->DisablePreemptiveMode();

    uint32_t result;
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        result = RhpGCHeapSohTriggerFullCompactGcServer(oomReason, mslStatus);
    }
    else
#endif // FEATURE_SVR_GC
    {
        result = RhpGCHeapSohTriggerFullCompactGcWorkstation(oomReason, mslStatus);
    }

    pThread->EnablePreemptiveMode();
    return result;
}

extern "C" void F_CALL_CONV RhpGCHeapSohSendFullGcNotification()
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapSohSendFullGcNotificationServer();
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapSohSendFullGcNotificationWorkstation();
}

extern "C" void F_CALL_CONV RhpGCHeapSohFinishFailure(size_t size, int32_t reason)
{
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapSohFinishFailureServer(size, reason);
        return;
    }
#endif // FEATURE_SVR_GC
    RhpGCHeapSohFinishFailureWorkstation(size, reason);
}

extern "C" void F_CALL_CONV RhpGCHeapCancelSohAllocation(size_t allocation_running_amount_before)
{
    ASSERT(!GCHeapUtilities::IsStandaloneGC());
    ASSERT(ThreadStore::GetCurrentThread()->IsGCAllocationCriticalSet());

#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        RhpGCHeapCancelSohAllocationServer();
        return;
    }
#endif // FEATURE_SVR_GC

    RhpGCHeapCancelSohAllocationWorkstation(allocation_running_amount_before);
}

extern "C" void F_CALL_CONV RhpGCHeapFinishSohAllocation(
    uint8_t* start,
    size_t limit,
    size_t allocationSize,
    gc_alloc_context* allocationContext,
    uint32_t flags,
    void* segment,
    MethodTable* pEEType,
    size_t size,
    uintptr_t numElements,
    uint32_t isSampled,
    size_t samplingBudget,
    uint32_t randomizedSamplingEnabled,
    Object** pResult)
{
    Thread* pThread = ThreadStore::GetCurrentThread();
    ASSERT(pThread->IsCurrentThreadInCooperativeMode());
    ASSERT(pThread->IsGCAllocationCriticalSet());
    ASSERT(!GCHeapUtilities::IsStandaloneGC());

    Object* pObject;
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        pObject = RhpGCHeapFinishSohAllocationServer(
            start, limit, allocationSize, allocationContext, flags, segment, size);
    }
    else
#endif // FEATURE_SVR_GC
    {
        pObject = RhpGCHeapFinishSohAllocationWorkstation(
            start, limit, allocationSize, allocationContext, flags, segment, size);
    }

    CompleteObjectAllocation(
        pThread, pObject, pEEType, size, flags, numElements, isSampled, samplingBudget,
        randomizedSamplingEnabled, pResult);
}

extern "C" void QCALLTYPE RhpGCHeapAllocNative(
    MethodTable* pEEType,
    size_t size,
    uint32_t flags,
    uintptr_t numElements,
    Object** pResult)
{
    Thread* pThread = ThreadStore::GetCurrentThread();

    pThread->DeferTransitionFrame();
    pThread->DisablePreemptiveMode();

    ASSERT(!pThread->IsDoNotTriggerGcSet());

    tls_pLastAllocationEEType = pEEType;
    ee_alloc_context* pEEAllocContext = pThread->GetEEAllocContext();
    gc_alloc_context* pAllocContext = pEEAllocContext->GetGCAllocContext();
    bool isSampled;
    size_t samplingBudget;
    bool randomizedSamplingEnabled;
    ComputeAllocationSampling(
        pEEAllocContext, pAllocContext, size, isSampled, samplingBudget, randomizedSamplingEnabled);

    Object* pObject = GCHeapUtilities::GetGCHeap()->Alloc(
        pAllocContext,
        size,
        (GC_ALLOC_FLAGS)flags);

    CompleteObjectAllocation(
        pThread, pObject, pEEType, size, flags, numElements, isSampled, samplingBudget,
        randomizedSamplingEnabled, pResult);
    pThread->EnablePreemptiveMode();
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapTryBeginUohAllocation(
    MethodTable* pEEType, size_t size, uint32_t flags, gc_alloc_context* threadContext, int32_t generation, void* view)
{
    if (GCHeapUtilities::IsStandaloneGC())
    {
        return 0;
    }

    tls_pLastAllocationEEType = pEEType;
    int32_t supported;
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        supported = RhpGCHeapUohGetOuterAllocationViewServer(threadContext, generation, view);
    }
    else
#endif // FEATURE_SVR_GC
    {
        supported = RhpGCHeapUohGetOuterAllocationViewWorkstation(threadContext, generation, view);
    }

    if (supported == 0)
    {
        return 0;
    }

    ASSERT(size < GCHeapUtilities::GetGCHeap()->GetLOHThreshold() || (flags & GC_ALLOC_LARGE_OBJECT_HEAP));
    ASSERT((flags & GC_ALLOC_ALIGN8_BIAS) == 0);
    ASSERT(65536 < GCHeapUtilities::GetGCHeap()->GetLOHThreshold());
    UNREFERENCED_PARAMETER(size);
    UNREFERENCED_PARAMETER(flags);
    return 1;
}

extern "C" void F_CALL_CONV RhpGCHeapFinishUohAllocation(
    void* heap,
    int32_t generation,
    size_t allocationSize,
    void* allocationContext,
    uint32_t flags,
    int32_t alignment,
    const void* fitResult,
    size_t alignedSize,
    MethodTable* pEEType,
    size_t size,
    uintptr_t numElements,
    uint32_t isSampled,
    size_t samplingBudget,
    uint32_t randomizedSamplingEnabled,
    Object** pResult)
{
    Thread* pThread = ThreadStore::GetCurrentThread();
    ASSERT(pThread->IsCurrentThreadInCooperativeMode());
    ASSERT(pThread->IsGCAllocationCriticalSet());
    ASSERT(!GCHeapUtilities::IsStandaloneGC());

    Object* pObject;
#ifdef FEATURE_SVR_GC
    if (GCHeapUtilities::IsServerHeap())
    {
        pObject = RhpGCHeapUohCompleteObjectServer(
            heap, generation, allocationSize, allocationContext, flags, alignment, fitResult,
            pThread->GetAllocContext(), alignedSize, size);
    }
    else
#endif // FEATURE_SVR_GC
    {
        pObject = RhpGCHeapUohCompleteObjectWorkstation(
            heap, generation, allocationSize, allocationContext, flags, alignment, fitResult,
            pThread->GetAllocContext(), alignedSize, size);
    }

    CompleteObjectAllocation(
        pThread, pObject, pEEType, size, flags, numElements, isSampled, samplingBudget,
        randomizedSamplingEnabled, pResult);
}

extern "C" ee_alloc_context* F_CALL_CONV RhpGCHeapGetThreadEEAllocContext()
{
    return ThreadStore::GetCurrentThread()->GetEEAllocContext();
}

extern "C" size_t F_CALL_CONV RhpGCHeapGetLOHThreshold()
{
    return GCHeapUtilities::GetGCHeap()->GetLOHThreshold();
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapIsRandomizedSamplingEnabled()
{
    return ee_alloc_context::IsRandomizedSamplingEnabled() ? 1 : 0;
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapComputeGeometricRandom()
{
    return ee_alloc_context::ComputeGeometricRandom();
}

extern "C" uint32_t F_CALL_CONV RhpGCHeapIsThreadDoNotTriggerGc()
{
    return ThreadStore::GetCurrentThread()->IsDoNotTriggerGcSet() ? 1 : 0;
}

extern "C" void F_CALL_CONV RhpGCHeapEnterAllocationCritical()
{
    ThreadStore::GetCurrentThread()->EnterGCAllocationCritical();
}

extern "C" void F_CALL_CONV RhpGCHeapLeaveAllocationCritical()
{
    ThreadStore::GetCurrentThread()->LeaveGCAllocationCritical();
}

// Native GC code calls this before it calls into managed code on a thread that can be suspended, see managed_call_scope.
// Returns 0 when the thread is protected already, or doesn't need it because nothing suspends it.
extern "C" uint32_t F_CALL_CONV RhpGCHeapTryEnterManagedCall()
{
    Thread* pThread = ThreadStore::GetCurrentThreadIfAvailable();
    if ((pThread == nullptr) || pThread->IsGCSpecial() || (pThread == ThreadStore::GetSuspendingThread()) ||
        !pThread->IsCurrentThreadInCooperativeMode() || pThread->IsDoNotTriggerGcSet() ||
        pThread->IsGCAllocationCriticalSet())
    {
        return 0;
    }

    pThread->EnterGCAllocationCritical();
    return 1;
}

// Called without a transition while a GC allocation critical section holds an allocation lock, as native spin_and_switch does.
extern "C" void F_CALL_CONV RhpGCHeapYieldProcessor()
{
    PalYieldProcessor();
}

extern "C" void F_CALL_CONV RhpGCHeapYieldThread()
{
    GCToOSInterface::YieldThread(0);
}

// Avoid the P/Invoke transition: its return would wait for the in-progress collection to finish.
extern "C" void F_CALL_CONV RhpGCHeapSleepForGcNoTransition(uint32_t milliseconds)
{
    GCToOSInterface::Sleep(milliseconds);
}

static Object* GcAllocInternal(MethodTable* pEEType, uint32_t uFlags, uintptr_t numElements, Thread* pThread)
{
    ASSERT(!pThread->IsDoNotTriggerGcSet());
    ASSERT(pThread->IsCurrentThreadInCooperativeMode());

    if (pEEType->ContainsGCPointers())
    {
        uFlags |= GC_ALLOC_CONTAINS_REF;
        uFlags &= ~GC_ALLOC_ZEROING_OPTIONAL;
    }

    size_t cbSize = pEEType->GetBaseSize();

    if (pEEType->HasComponentSize())
    {
        // Impose limits on maximum array length to prevent corner case integer overflow bugs
        // Keep in sync with Array.MaxLength in BCL.
        if (pEEType->IsSzArray()) // multi-dimensional arrays are checked up-front
        {
            const int MaxArrayLength = 0x7FFFFFC7;
            if (numElements > MaxArrayLength)
                return NULL;
        }

#ifndef HOST_64BIT
        // if the element count is <= 0x10000, no overflow is possible because the component size is
        // <= 0xffff, and thus the product is <= 0xffff0000, and the base size is only ~12 bytes
        if (numElements > 0x10000)
        {
            // Perform the size computation using 64-bit integeres to detect overflow
            uint64_t size64 = (uint64_t)cbSize + ((uint64_t)numElements * (uint64_t)pEEType->RawGetComponentSize());
            size64 = (size64 + (sizeof(uintptr_t) - 1)) & ~(sizeof(uintptr_t) - 1);

            cbSize = (size_t)size64;
            if (cbSize != size64)
            {
                return NULL;
            }
        }
        else
#endif // !HOST_64BIT
        {
            cbSize = cbSize + ((size_t)numElements * (size_t)pEEType->RawGetComponentSize());
            cbSize = ALIGN_UP(cbSize, sizeof(uintptr_t));
        }
    }
    else
    {
        ASSERT(numElements == 0);
    }

    if ((cbSize >= RH_LARGE_OBJECT_SIZE) && (cbSize >= GCHeapUtilities::GetGCHeap()->GetLOHThreshold()))
    {
        uFlags |= GC_ALLOC_LARGE_OBJECT_HEAP;

#ifdef HOST_64BIT
        const size_t max_object_size = (INT64_MAX - 7 - min_obj_size);
#else
        const size_t max_object_size = (INT32_MAX - 7 - min_obj_size);
#endif

        if (cbSize >= max_object_size)
            return NULL;
    }

    // Save the MethodTable for instrumentation purposes.
    tls_pLastAllocationEEType = pEEType;

    // check for dynamic allocation sampling
    ee_alloc_context* pEEAllocContext = pThread->GetEEAllocContext();
    gc_alloc_context* pAllocContext = pEEAllocContext->GetGCAllocContext();
    bool isSampled;
    size_t samplingBudget;
    bool isRandomizedSamplingEnabled;
    ComputeAllocationSampling(
        pEEAllocContext, pAllocContext, cbSize, isSampled, samplingBudget, isRandomizedSamplingEnabled);

    Object* pObject = GCHeapUtilities::GetGCHeap()->Alloc(pAllocContext, cbSize, uFlags);
    if (pObject == NULL)
        return NULL;

    pObject->SetMethodTable(pEEType);
    if (pEEType->HasComponentSize())
    {
        ASSERT(numElements == (uint32_t)numElements);
        ((Array*)pObject)->SetNumComponents((uint32_t)numElements);
    }

    if (isSampled)
    {
        FireAllocationSampled((GC_ALLOC_FLAGS)uFlags, cbSize, samplingBudget, pObject);
    }

    // There are a variety of conditions that may have invalidated the previous combined_limit value
    // such as not allocating the object in the AC memory region (UOH allocations), moving the AC, adding
    // extra alignment padding, allocating a new AC, or allocating an object that consumed the sampling budget.
    // Rather than test for all the different invalidation conditions individually we conservatively always
    // recompute it. If sampling isn't enabled this inlined function is just trivially setting
    // combined_limit=alloc_limit.
    pEEAllocContext->UpdateCombinedLimit(isRandomizedSamplingEnabled);

    if (uFlags & GC_ALLOC_USER_OLD_HEAP)
        GCHeapUtilities::GetGCHeap()->PublishObject((uint8_t*)pObject);

#ifdef _DEBUG
    // We assume that the allocation quantum is never big enough for LARGE_OBJECT_SIZE.
    gc_alloc_context* acontext = pThread->GetAllocContext();
    ASSERT(acontext->alloc_limit - acontext->alloc_ptr <= RH_LARGE_OBJECT_SIZE);
#endif

    return pObject;
}

// Allocate an object on the GC heap.
//  pEEType         -  type of the object
//  uFlags          -  GC type flags (see gc.h GC_ALLOC_*)
//  numElements     -  number of array elements
//  pTransitionFrame-  transition frame to make stack crawlable
// Returns a pointer to the object allocated or NULL on failure.
EXTERN_C void* RhpGcAlloc(MethodTable* pEEType, uint32_t uFlags, intptr_t numElements, PInvokeTransitionFrame* pTransitionFrame)
{
    Thread* pThread = ThreadStore::GetCurrentThread();

    // The allocation fast path is an asm helper that runs in coop mode and handles most allocation cases.
    // The helper can also be tail-called. That is desirable for the fast path.
    //
    // Here we are on the slow(er) path when we need to call into GC. The fast path pushes a frame and calls here.
    // In extremely rare cases the caller of the asm helper is hijacked and the helper is tail-called.
    // As a result the asm helper may capture a hijacked return address into the transition frame.
    // We do not want to put the burden of preventing such scenario on the fast path. Instead we will
    // check for "hijacked frame" here and un-hijack m_RIP.
    // We do not need to re-hijack when we are done, since m_RIP is discarded in POP_COOP_PINVOKE_FRAME
#if defined(TARGET_X86) || defined(TARGET_AMD64)
    if (Thread::IsHijackTarget(pTransitionFrame->m_RIP))
    {
        ASSERT(pThread->IsHijacked());
        pTransitionFrame->m_RIP = pThread->GetHijackedReturnAddress();
    }
#else

    // NOTE: The x64 fixup above would not be sufficient on ARM64 and similar architectures since
    //       m_RIP is used to restore LR in POP_COOP_PINVOKE_FRAME.
    //       However, this entire scenario is not a problem on architectures where the return address is
    //       in a register as that makes tail-calling methods not hijackable.
    //       (see:GetReturnAddressHijackInfo for detailed reasons in the context of ARM64)
    ASSERT(!Thread::IsHijackTarget(pTransitionFrame->m_RIP));

#endif

    pThread->SetDeferredTransitionFrame(pTransitionFrame);

    return GcAllocInternal(pEEType, uFlags, numElements, pThread);
}

FCIMPL0(int64_t, RhGetTotalPauseDuration)
{
    return GCHeapUtilities::GetGCHeap()->GetTotalPauseDuration();
}
FCIMPLEND

FCIMPL1(void, RhRegisterForGCReporting, GCFrameRegistration* pRegistration)
{
    Thread* pThread = ThreadStore::GetCurrentThread();

    ASSERT(pRegistration->m_pThread == NULL);
    pRegistration->m_pThread = pThread;

    pThread->PushGCFrameRegistration(pRegistration);
}
FCIMPLEND

FCIMPL1(void, RhUnregisterForGCReporting, GCFrameRegistration* pRegistration)
{
    Thread* pThread = pRegistration->m_pThread;
    if (pThread == NULL)
        return;

    ASSERT(pThread == ThreadStore::GetCurrentThread());
    pThread->PopGCFrameRegistration(pRegistration);
}
FCIMPLEND

EXTERN_C void* QCALLTYPE RhRegisterFrozenSegment(void* pSection, size_t allocSize, size_t commitSize, size_t reservedSize)
{
    ASSERT(allocSize <= commitSize);
    ASSERT(commitSize <= reservedSize);

    segment_info seginfo;

    seginfo.pvMem = pSection;
    seginfo.ibFirstObject = sizeof(ObjHeader);
    seginfo.ibAllocated = allocSize;
    seginfo.ibCommit = commitSize;
    seginfo.ibReserved = reservedSize;

    return GCHeapUtilities::GetGCHeap()->RegisterFrozenSegment(&seginfo);
}

EXTERN_C void QCALLTYPE RhUpdateFrozenSegment(void* pSegmentHandle, uint8_t* allocated, uint8_t* committed)
{
    ASSERT(allocated <= committed);

    GCHeapUtilities::GetGCHeap()->UpdateFrozenSegment((segment_handle)pSegmentHandle, allocated, committed);
}

EXTERN_C void QCALLTYPE RhUnregisterFrozenSegment(void* pSegmentHandle)
{
    GCHeapUtilities::GetGCHeap()->UnregisterFrozenSegment((segment_handle)pSegmentHandle);
}

FCIMPL1(uint32_t, RhGetGCDescSize, MethodTable* pMT)
{
    if (!pMT->ContainsGCPointersOrCollectible())
        return 0;

    return (uint32_t)CGCDesc::GetCGCDescFromMT(pMT)->GetSize();
}
FCIMPLEND

#ifdef FEATURE_GC_STRESS

// static
EXTERN_C UInt32_BOOL g_fGcStressStarted;
UInt32_BOOL g_fGcStressStarted = UInt32_FALSE; // UInt32_BOOL because asm code reads it

// static
EXTERN_C void F_CALL_CONV RhpStressGc()
{
    // The GarbageCollect operation below may trash the last win32 error. We save the error here so that it can be
    // restored after the GC operation;
    int32_t lastErrorOnEntry = PalGetLastError();

    if (g_fGcStressStarted && !ThreadStore::GetCurrentThread()->IsSuppressGcStressSet() && !ThreadStore::GetCurrentThread()->IsDoNotTriggerGcSet())
    {
        GCHeapUtilities::GetGCHeap()->GarbageCollect();
    }

    // Restore the saved error
    PalSetLastError(lastErrorOnEntry);
}

FCIMPL0(void, RhpInitializeGcStress)
{
    g_fGcStressStarted = UInt32_TRUE;
}
FCIMPLEND
#endif // FEATURE_GC_STRESS
