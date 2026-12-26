// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
//

//


// sets up vars for GC

#include "common.h"
#include "gcenv.h"

#include "gc.h"
#include "gcscan.h"
#include "gchandletableimpl.h"
#include "gceventstatus.h"

#ifdef FEATURE_NATIVEAOT
extern "C" void F_CALL_CONV RhpGCHeapSetSuspensionPending(
    volatile int32_t* suspension_pending_count,
    uint32_t suspension_pending);
extern "C" int32_t F_CALL_CONV RhpGCHeapGetLastGCPercentTimeInGC(uint32_t percent_time_in_gc);
extern "C" size_t F_CALL_CONV RhpGCHeapGetLastGCGenerationSize(size_t* generation_sizes, int32_t generation);
extern "C" size_t F_CALL_CONV RhpGCHeapGetCurrentObjSize(size_t total_survived_size, size_t total_allocated_size);
extern "C" size_t F_CALL_CONV RhpGCHeapGetLastGCStartTime(uint64_t time_clock);
extern "C" size_t F_CALL_CONV RhpGCHeapGetLastGCDuration(size_t gc_elapsed_time);
extern "C" size_t F_CALL_CONV RhpGCHeapGetNow(uint64_t high_precision_time_stamp);
#endif // FEATURE_NATIVEAOT

#ifdef __INTELLISENSE__
#if defined(FEATURE_SVR_GC)

#define SERVER_GC 1

#else // defined(FEATURE_SVR_GC)

#ifdef SERVER_GC
#undef SERVER_GC
#endif

#endif // defined(FEATURE_SVR_GC)
#endif // __INTELLISENSE__

#ifdef SERVER_GC
namespace SVR {
#else // SERVER_GC
namespace WKS {
#endif // SERVER_GC

#include "gcimpl.h"
#include "gcpriv.h"

#ifdef FEATURE_NATIVEAOT
extern "C" uint64_t F_CALL_CONV RhpGCHeapGetGenerationBudget(
    uint8_t** heap_source,
    int32_t heap_count,
    size_t dynamic_data_table_offset,
    size_t dynamic_data_size,
    size_t desired_allocation_offset,
    int32_t generation);
extern "C" void F_CALL_CONV RhpGCHeapUpdatePostGCGenerationStats(
    uint8_t** heap_source,
    int32_t heap_count,
    uint8_t* generation_source,
    uint8_t* dynamic_data_source,
    uint8_t* ephemeral_heap_segment_location,
    size_t generation_table_offset,
    size_t generation_size,
    size_t generation_start_segment_offset,
    size_t generation_allocation_start_offset,
    size_t ephemeral_heap_segment_offset,
    size_t aligned_min_obj_size,
    size_t dynamic_data_table_offset,
    size_t dynamic_data_size,
    size_t promoted_size_offset,
    size_t freach_previous_promotion_offset,
    int32_t condemned_generation,
    int32_t max_generation,
    int32_t loh_generation,
    int32_t total_generation_count,
    uint32_t use_regions,
    size_t* generation_sizes,
    size_t* generation_promoted_sizes,
    size_t* promoted_finalization_mem);
extern "C" void F_CALL_CONV RhpGCHeapUpdatePostGCTimeCounters(
    uint64_t* total_time_in_gc,
    uint64_t* total_time_since_last_gc_end,
    uint32_t* percent_time_in_gc_since_last_gc,
    uint64_t current_perf_counter_timer);

static_assert(sizeof(size_t) == sizeof(void*));
static_assert(alignof(size_t) == alignof(void*));
static_assert(sizeof(uint8_t*) == sizeof(void*));
static_assert(alignof(uint8_t*) == alignof(void*));
static_assert(sizeof(dynamic_data) % alignof(dynamic_data) == 0);
static_assert(sizeof(decltype(((dynamic_data*)nullptr)->desired_allocation)) == sizeof(size_t));
static_assert(alignof(decltype(((dynamic_data*)nullptr)->desired_allocation)) == alignof(size_t));
static_assert(offsetof(dynamic_data, desired_allocation) % alignof(decltype(((dynamic_data*)nullptr)->desired_allocation)) == 0);
static_assert(offsetof(dynamic_data, desired_allocation) + sizeof(decltype(((dynamic_data*)nullptr)->desired_allocation)) <= sizeof(dynamic_data));
static_assert(sizeof(decltype(((dynamic_data*)nullptr)->promoted_size)) == sizeof(size_t));
static_assert(alignof(decltype(((dynamic_data*)nullptr)->promoted_size)) == alignof(size_t));
static_assert(offsetof(dynamic_data, promoted_size) % alignof(decltype(((dynamic_data*)nullptr)->promoted_size)) == 0);
static_assert(offsetof(dynamic_data, promoted_size) + sizeof(decltype(((dynamic_data*)nullptr)->promoted_size)) <= sizeof(dynamic_data));
static_assert(sizeof(decltype(((dynamic_data*)nullptr)->freach_previous_promotion)) == sizeof(size_t));
static_assert(alignof(decltype(((dynamic_data*)nullptr)->freach_previous_promotion)) == alignof(size_t));
static_assert(offsetof(dynamic_data, freach_previous_promotion) % alignof(decltype(((dynamic_data*)nullptr)->freach_previous_promotion)) == 0);
static_assert(offsetof(dynamic_data, freach_previous_promotion) + sizeof(decltype(((dynamic_data*)nullptr)->freach_previous_promotion)) <= sizeof(dynamic_data));
static_assert(sizeof(generation) % alignof(generation) == 0);
static_assert(sizeof(decltype(((generation*)nullptr)->start_segment)) == sizeof(void*));
static_assert(alignof(decltype(((generation*)nullptr)->start_segment)) == alignof(void*));
static_assert(offsetof(generation, start_segment) % alignof(decltype(((generation*)nullptr)->start_segment)) == 0);
static_assert(offsetof(generation, start_segment) + sizeof(decltype(((generation*)nullptr)->start_segment)) <= sizeof(generation));
#ifndef USE_REGIONS
static_assert(sizeof(decltype(((generation*)nullptr)->allocation_start)) == sizeof(void*));
static_assert(alignof(decltype(((generation*)nullptr)->allocation_start)) == alignof(void*));
static_assert(offsetof(generation, allocation_start) % alignof(decltype(((generation*)nullptr)->allocation_start)) == 0);
static_assert(offsetof(generation, allocation_start) + sizeof(decltype(((generation*)nullptr)->allocation_start)) <= sizeof(generation));
#endif // !USE_REGIONS
static_assert(sizeof(int32_t) == sizeof(int));
static_assert(alignof(int32_t) == alignof(int));
#endif // FEATURE_NATIVEAOT

#ifndef DACCESS_COMPILE

uint64_t g_TotalTimeInGC = 0;
uint64_t g_TotalTimeSinceLastGCEnd = 0;

uint32_t g_percentTimeInGCSinceLastGC = 0;

size_t g_GenerationSizes[total_generation_count];
size_t g_GenerationPromotedSizes[total_generation_count];

void GCHeap::UpdatePreGCCounters()
{
#ifdef MULTIPLE_HEAPS
    gc_heap* hp = 0;
#else
    gc_heap* hp = pGenGCHeap;
#endif //MULTIPLE_HEAPS

    // Publish perf stats
    g_TotalTimeInGC = minipal_hires_ticks();

    gc_mechanisms *pSettings = &gc_heap::settings;

    uint32_t count = (uint32_t)pSettings->gc_index;
    uint32_t depth = (uint32_t)pSettings->condemned_generation;
    uint32_t reason = (uint32_t)pSettings->reason;
    gc_etw_type type = gc_etw_type_ngc;
    if (pSettings->concurrent)
    {
        type = gc_etw_type_bgc;
    }
#ifdef BACKGROUND_GC
    else if (depth < max_generation && pSettings->background_p)
    {
        type = gc_etw_type_fgc;
    }
#endif // BACKGROUND_GC

    FIRE_EVENT(GCStart_V2, count, depth, reason, static_cast<uint32_t>(type));
    ReportGenerationBounds();
}

void GCHeap::ReportGenerationBounds()
{
    if (EVENT_ENABLED(GCGenerationRange))
    {
        g_theGCHeap->DiagDescrGenerations([](void*, int generation, uint8_t* rangeStart, uint8_t* rangeEnd, uint8_t* rangeEndReserved)
        {
            ASSERT((0 <= generation) && (generation <= poh_generation));
            uint64_t range = static_cast<uint64_t>(rangeEnd - rangeStart);
            uint64_t rangeReserved = static_cast<uint64_t>(rangeEndReserved - rangeStart);
            FIRE_EVENT(GCGenerationRange, (uint8_t)generation, rangeStart, range, rangeReserved);
        }, nullptr);
    }
}

void GCHeap::UpdatePostGCCounters()
{
    totalSurvivedSize = gc_heap::get_total_survived_size();

#ifdef FEATURE_NATIVEAOT
    static_assert(sizeof(decltype(((gc_heap*)nullptr)->ephemeral_heap_segment)) == sizeof(void*));
    static_assert(alignof(decltype(((gc_heap*)nullptr)->ephemeral_heap_segment)) == alignof(void*));
#endif // FEATURE_NATIVEAOT

    //
    // The following is for instrumentation.
    //
    // Calculate the common ones for ETW and perf counters.
#ifdef FEATURE_EVENT_TRACE
#ifdef MULTIPLE_HEAPS
    //take the first heap....
    gc_heap* hp1 = gc_heap::g_heaps[0];
    gc_mechanisms *pSettings = &hp1->settings;
#else
    gc_heap* hp1 = pGenGCHeap;
    gc_mechanisms *pSettings = &gc_heap::settings;
#endif //MULTIPLE_HEAPS

    int condemned_gen = pSettings->condemned_generation;

    memset (g_GenerationSizes, 0, sizeof (g_GenerationSizes));
    memset (g_GenerationPromotedSizes, 0, sizeof (g_GenerationPromotedSizes));

    size_t total_num_gc_handles = g_dwHandles;
    uint32_t total_num_sync_blocks = GCToEEInterface::GetActiveSyncBlockCount();

    size_t promoted_finalization_mem = 0;
    size_t total_num_pinned_objects = gc_heap::get_total_pinned_objects();

    // if a max gen garbage collection was performed, resync the GC Handle counter;
    // if threads are currently suspended, we do not need to obtain a lock on each handle table
    if (condemned_gen == max_generation)
        total_num_gc_handles = HndCountAllHandles(!IsGCInProgress());

    // per generation calculation.
#ifdef FEATURE_NATIVEAOT
#ifdef MULTIPLE_HEAPS
    static_assert(offsetof(gc_heap, dynamic_data_table) % alignof(dynamic_data) == 0);
    static_assert(offsetof(gc_heap, dynamic_data_table) + sizeof(dynamic_data) * total_generation_count <= sizeof(gc_heap));
    static_assert(offsetof(gc_heap, generation_table) % alignof(generation) == 0);
    static_assert(offsetof(gc_heap, generation_table) + sizeof(generation) * total_generation_count <= sizeof(gc_heap));
    static_assert(offsetof(gc_heap, ephemeral_heap_segment) % alignof(decltype(((gc_heap*)nullptr)->ephemeral_heap_segment)) == 0);
    static_assert(offsetof(gc_heap, ephemeral_heap_segment) + sizeof(decltype(((gc_heap*)nullptr)->ephemeral_heap_segment)) <= sizeof(gc_heap));

    RhpGCHeapUpdatePostGCGenerationStats(
        reinterpret_cast<uint8_t**>(gc_heap::g_heaps),
        gc_heap::n_heaps,
        nullptr,
        nullptr,
        nullptr,
#else
    uint8_t* heap_source[] = { reinterpret_cast<uint8_t*>(pGenGCHeap) };
    RhpGCHeapUpdatePostGCGenerationStats(
        heap_source,
        1,
        reinterpret_cast<uint8_t*>(pGenGCHeap->generation_of(0)),
        reinterpret_cast<uint8_t*>(pGenGCHeap->dynamic_data_of(0)),
        reinterpret_cast<uint8_t*>(&pGenGCHeap->ephemeral_heap_segment),
#endif // MULTIPLE_HEAPS
#ifdef MULTIPLE_HEAPS
        offsetof(gc_heap, generation_table),
#else
        0,
#endif // MULTIPLE_HEAPS
        sizeof(generation),
        offsetof(generation, start_segment),
#ifdef USE_REGIONS
        0,
        0,
        0,
#else // USE_REGIONS
        offsetof(generation, allocation_start),
#ifdef MULTIPLE_HEAPS
        offsetof(gc_heap, ephemeral_heap_segment),
#else
        0,
#endif // MULTIPLE_HEAPS
        Align(min_obj_size),
#endif // USE_REGIONS
#ifdef MULTIPLE_HEAPS
        offsetof(gc_heap, dynamic_data_table),
#else
        0,
#endif // MULTIPLE_HEAPS
        sizeof(dynamic_data),
        offsetof(dynamic_data, promoted_size),
        offsetof(dynamic_data, freach_previous_promotion),
        condemned_gen,
        max_generation,
        loh_generation,
        total_generation_count,
#ifdef USE_REGIONS
        1,
#else // USE_REGIONS
        0,
#endif // USE_REGIONS
        g_GenerationSizes,
        g_GenerationPromotedSizes,
        &promoted_finalization_mem);
#else // FEATURE_NATIVEAOT
    for (int gen_index = 0; gen_index < total_generation_count; gen_index++)
    {
#ifdef MULTIPLE_HEAPS
        int hn = 0;
        for (hn = 0; hn < gc_heap::n_heaps; hn++)
        {
            gc_heap* hp = gc_heap::g_heaps[hn];
#else
        {
            gc_heap* hp = pGenGCHeap;
#endif //MULTIPLE_HEAPS
            dynamic_data* dd = hp->dynamic_data_of (gen_index);

            g_GenerationSizes[gen_index] += hp->generation_size (gen_index);

            if (gen_index <= condemned_gen)
            {
                g_GenerationPromotedSizes[gen_index] += dd_promoted_size (dd);
            }

            if ((gen_index == loh_generation) && (condemned_gen == max_generation))
            {
                g_GenerationPromotedSizes[gen_index] += dd_promoted_size (dd);
            }

            if (gen_index == 0)
            {
                promoted_finalization_mem +=  dd_freach_previous_promotion (dd);
            }
        }
    }
#endif // FEATURE_NATIVEAOT

    ReportGenerationBounds();

    FIRE_EVENT(GCEnd_V1, static_cast<uint32_t>(pSettings->gc_index), condemned_gen);

#ifdef SIMPLE_DPRINTF
    dprintf (2, ("GC#%zu: 0: %zu(%zu); 1: %zu(%zu); 2: %zu(%zu); 3: %zu(%zu)",
        (size_t)pSettings->gc_index,
        g_GenerationSizes[0], g_GenerationPromotedSizes[0],
        g_GenerationSizes[1], g_GenerationPromotedSizes[1],
        g_GenerationSizes[2], g_GenerationPromotedSizes[2],
        g_GenerationSizes[3], g_GenerationPromotedSizes[3]));
#endif //SIMPLE_DPRINTF

    FIRE_EVENT(GCHeapStats_V2,
        g_GenerationSizes[0], g_GenerationPromotedSizes[0],
        g_GenerationSizes[1], g_GenerationPromotedSizes[1],
        g_GenerationSizes[2], g_GenerationPromotedSizes[2],
        g_GenerationSizes[3], g_GenerationPromotedSizes[3],
        g_GenerationSizes[4], g_GenerationPromotedSizes[4],
        promoted_finalization_mem,
        GetFinalizablePromotedCount(),
        static_cast<uint32_t>(total_num_pinned_objects),
        total_num_sync_blocks,
        static_cast<uint32_t>(total_num_gc_handles));

#endif // FEATURE_EVENT_TRACE

    // Compute Time in GC
    uint64_t _currentPerfCounterTimer = minipal_hires_ticks();

#ifdef FEATURE_NATIVEAOT
    RhpGCHeapUpdatePostGCTimeCounters(
        &g_TotalTimeInGC,
        &g_TotalTimeSinceLastGCEnd,
        &g_percentTimeInGCSinceLastGC,
        _currentPerfCounterTimer);
#else
    g_TotalTimeInGC = _currentPerfCounterTimer - g_TotalTimeInGC;
    uint64_t _timeInGCBase = (_currentPerfCounterTimer - g_TotalTimeSinceLastGCEnd);

    if (_timeInGCBase < g_TotalTimeInGC)
        g_TotalTimeInGC = 0;        // isn't likely except on some SMP machines-- perhaps make sure that
                                    //  _timeInGCBase >= g_TotalTimeInGC by setting affinity in GET_CYCLE_COUNT

    while (_timeInGCBase > UINT32_MAX)
    {
        _timeInGCBase = _timeInGCBase >> 8;
        g_TotalTimeInGC = g_TotalTimeInGC >> 8;
    }

    // Update percent time spent in GC

    if (_timeInGCBase != 0)
        g_percentTimeInGCSinceLastGC = (int)(g_TotalTimeInGC * 100 / _timeInGCBase);
    else
        g_percentTimeInGCSinceLastGC = 0;
    g_TotalTimeSinceLastGCEnd = _currentPerfCounterTimer;
#endif // FEATURE_NATIVEAOT
}

int GCHeap::GetLastGCPercentTimeInGC()
{
#ifdef FEATURE_NATIVEAOT
    managed_call_scope call_scope;
    return RhpGCHeapGetLastGCPercentTimeInGC(g_percentTimeInGCSinceLastGC);
#else
    return (int)(g_percentTimeInGCSinceLastGC);
#endif // FEATURE_NATIVEAOT
}

size_t GCHeap::GetLastGCGenerationSize(int gen)
{
#ifdef FEATURE_NATIVEAOT
    managed_call_scope call_scope;
    return RhpGCHeapGetLastGCGenerationSize(g_GenerationSizes, gen);
#else
    return g_GenerationSizes[gen];
#endif // FEATURE_NATIVEAOT
}

size_t GCHeap::GetCurrentObjSize()
{
#ifdef FEATURE_NATIVEAOT
    managed_call_scope call_scope;
    return RhpGCHeapGetCurrentObjSize(totalSurvivedSize, gc_heap::get_total_allocated());
#else
    return (totalSurvivedSize + gc_heap::get_total_allocated());
#endif // FEATURE_NATIVEAOT
}

size_t GCHeap::GetLastGCStartTime(int generation)
{
#ifdef FEATURE_NATIVEAOT
#ifdef MULTIPLE_HEAPS
    gc_heap* hp = gc_heap::g_heaps[0];
#else
    gc_heap* hp = pGenGCHeap;
#endif //MULTIPLE_HEAPS

    managed_call_scope call_scope;
    return RhpGCHeapGetLastGCStartTime(dd_time_clock(hp->dynamic_data_of(generation)));
#else
#ifdef MULTIPLE_HEAPS
    gc_heap* hp = gc_heap::g_heaps[0];
#else
    gc_heap* hp = pGenGCHeap;
#endif //MULTIPLE_HEAPS

    return (size_t)(dd_time_clock (hp->dynamic_data_of (generation)) / 1000);
#endif // FEATURE_NATIVEAOT
}

size_t GCHeap::GetLastGCDuration(int generation)
{
#ifdef FEATURE_NATIVEAOT
#ifdef MULTIPLE_HEAPS
    gc_heap* hp = gc_heap::g_heaps[0];
#else
    gc_heap* hp = pGenGCHeap;
#endif //MULTIPLE_HEAPS

    managed_call_scope call_scope;
    return RhpGCHeapGetLastGCDuration(dd_gc_elapsed_time(hp->dynamic_data_of(generation)));
#else
#ifdef MULTIPLE_HEAPS
    gc_heap* hp = gc_heap::g_heaps[0];
#else
    gc_heap* hp = pGenGCHeap;
#endif //MULTIPLE_HEAPS

    return (size_t)(dd_gc_elapsed_time (hp->dynamic_data_of (generation)) / 1000);
#endif // FEATURE_NATIVEAOT
}

size_t GCHeap::GetNow()
{
#ifdef FEATURE_NATIVEAOT
    managed_call_scope call_scope;
    return RhpGCHeapGetNow(GetHighPrecisionTimeStamp());
#else
    return (size_t)(GetHighPrecisionTimeStamp() / 1000);
#endif // FEATURE_NATIVEAOT
}

bool GCHeap::IsGCInProgressHelper (bool bConsiderGCStart)
{
    return GcInProgress || (bConsiderGCStart? VolatileLoad(&gc_heap::gc_started) : FALSE);
}

uint32_t GCHeap::WaitUntilGCComplete(bool bConsiderGCStart)
{
    if (bConsiderGCStart)
    {
        if (gc_heap::gc_started)
        {
            gc_heap::wait_for_gc_done();
        }
    }

    uint32_t dwWaitResult = NOERROR;

    if (GcInProgress)
    {
        ASSERT( WaitForGCEvent->IsValid() );

#ifdef DETECT_DEADLOCK
        // wait for GC to complete
BlockAgain:
        dwWaitResult = WaitForGCEvent->Wait(DETECT_DEADLOCK_TIMEOUT, FALSE );

        if (dwWaitResult == WAIT_TIMEOUT) {
            //  Even in retail, stop in the debugger if available.
            GCToOSInterface::DebugBreak();
            goto BlockAgain;
        }

#else  //DETECT_DEADLOCK

        dwWaitResult = WaitForGCEvent->Wait(INFINITE, FALSE );

#endif //DETECT_DEADLOCK
    }

    return dwWaitResult;
}

void GCHeap::SetGCInProgress(bool fInProgress)
{
    GcInProgress = fInProgress;
}

void GCHeap::SetWaitForGCEvent()
{
    WaitForGCEvent->Set();
}

void GCHeap::ResetWaitForGCEvent()
{
    WaitForGCEvent->Reset();
}

void GCHeap::WaitUntilConcurrentGCComplete()
{
#ifdef BACKGROUND_GC
    if (pGenGCHeap->settings.concurrent)
        pGenGCHeap->background_gc_wait();
#endif //BACKGROUND_GC
}

bool GCHeap::IsConcurrentGCInProgress()
{
#ifdef BACKGROUND_GC
    return !!pGenGCHeap->settings.concurrent;
#else
    return false;
#endif //BACKGROUND_GC
}

#ifdef FEATURE_EVENT_TRACE
void gc_heap::fire_etw_allocation_event (size_t allocation_amount,
                                         int gen_number,
                                         uint8_t* object_address,
                                         size_t object_size)
{
    FIRE_EVENT(GCAllocationTick_V4,
                allocation_amount,
                (uint32_t)gen_to_oh (gen_number),
                heap_number,
                object_address,
                object_size);
}

void gc_heap::fire_etw_pin_object_event (uint8_t* object, uint8_t** ppObject)
{
    FIRE_EVENT(PinObjectAtGCTime, object, ppObject);
}
#endif // FEATURE_EVENT_TRACE

uint32_t gc_heap::user_thread_wait (GCEvent *event, BOOL no_mode_change, int time_out_ms)
{
    Thread* pCurThread = NULL;
    bool bToggleGC = false;
    uint32_t dwWaitResult = NOERROR;

    if (!no_mode_change)
    {
        bToggleGC = GCToEEInterface::EnablePreemptiveGC();
    }

    dwWaitResult = event->Wait(time_out_ms, FALSE);

    if (bToggleGC)
    {
        GCToEEInterface::DisablePreemptiveGC();
    }

    return dwWaitResult;
}

#ifdef BACKGROUND_GC
// Wait for background gc to finish
uint32_t gc_heap::background_gc_wait (alloc_wait_reason awr, int time_out_ms)
{
    dprintf(2, ("Waiting end of background gc"));
    assert (background_gc_done_event.IsValid());
    fire_alloc_wait_event_begin (awr);
    uint32_t dwRet = user_thread_wait (&background_gc_done_event, FALSE, time_out_ms);
    fire_alloc_wait_event_end (awr);
    dprintf(2, ("Waiting end of background gc is done"));

    return dwRet;
}

#endif //BACKGROUND_GC


/******************************************************************************/
IGCHeapInternal* CreateGCHeap() {
    return new(nothrow) GCHeap();   // we return wks or svr
}

void GCHeap::DiagTraceGCSegments()
{
#ifdef FEATURE_EVENT_TRACE
    heap_segment* seg = 0;
#ifdef MULTIPLE_HEAPS
    // walk segments in each heap
    for (int i = 0; i < gc_heap::n_heaps; i++)
    {
        gc_heap* h = gc_heap::g_heaps [i];
#else
    {
        gc_heap* h = pGenGCHeap;
#endif //MULTIPLE_HEAPS

        for (seg = generation_start_segment (h->generation_of (max_generation)); seg != 0; seg = heap_segment_next(seg))
        {
            uint8_t* address = heap_segment_mem (seg);
            size_t size = heap_segment_reserved (seg) - heap_segment_mem (seg);
            gc_etw_segment_type type = heap_segment_read_only_p (seg) ? gc_etw_segment_read_only_heap : gc_etw_segment_small_object_heap;
            FIRE_EVENT(GCCreateSegment_V1, address, size, static_cast<uint32_t>(type));
        }

        // uoh segments
        for (int i = uoh_start_generation; i < total_generation_count; i++)
        {
            for (seg = generation_start_segment (h->generation_of (i)); seg != 0; seg = heap_segment_next(seg))
            {
                uint8_t* address = heap_segment_mem (seg);
                size_t size = heap_segment_reserved (seg) - heap_segment_mem (seg);
                gc_etw_segment_type segment_type = (i == loh_generation) ?
                    gc_etw_segment_large_object_heap :
                    gc_etw_segment_pinned_object_heap;
                FIRE_EVENT(GCCreateSegment_V1, address, size, static_cast<uint32_t>(segment_type));
            }
        }
    }
#endif // FEATURE_EVENT_TRACE
}

void GCHeap::DiagDescrGenerations (gen_walk_fn fn, void *context)
{
    pGenGCHeap->descr_generations_to_profiler(fn, context);
}

segment_handle GCHeap::RegisterFrozenSegment(segment_info *pseginfo)
{
    heap_segment * seg = new (nothrow) heap_segment;
    if (!seg)
    {
        return NULL;
    }

    uint8_t* base_mem = (uint8_t*)pseginfo->pvMem;
    heap_segment_mem(seg) = base_mem + pseginfo->ibFirstObject;
    heap_segment_allocated(seg) = base_mem + pseginfo->ibAllocated;
    heap_segment_committed(seg) = base_mem + pseginfo->ibCommit;
    heap_segment_reserved(seg) = base_mem + pseginfo->ibReserved;
    heap_segment_next(seg) = 0;
    heap_segment_used(seg) = heap_segment_allocated(seg);
    heap_segment_plan_allocated(seg) = 0;
#ifdef USE_REGIONS
    heap_segment_gen_num(seg) = max_generation;
#endif //USE_REGIONS
    seg->flags = heap_segment_flags_readonly;

#ifdef MULTIPLE_HEAPS
    gc_heap* heap = gc_heap::g_heaps[0];
    heap_segment_heap(seg) = heap;
#else
    gc_heap* heap = pGenGCHeap;
#endif //MULTIPLE_HEAPS

    if (heap->insert_ro_segment(seg) == FALSE)
    {
        delete seg;
        return NULL;
    }

    return reinterpret_cast< segment_handle >(seg);
}

void GCHeap::UnregisterFrozenSegment(segment_handle seg)
{
#ifdef MULTIPLE_HEAPS
    gc_heap* heap = gc_heap::g_heaps[0];
#else
    gc_heap* heap = pGenGCHeap;
#endif //MULTIPLE_HEAPS

    heap->remove_ro_segment(reinterpret_cast<heap_segment*>(seg));
}

bool GCHeap::IsInFrozenSegment(Object *object)
{
    uint8_t* o = (uint8_t*)object;
    heap_segment * hs = gc_heap::find_segment (o, FALSE);
    //We create a frozen object for each frozen segment before the segment is inserted
    //to segment list; during ngen, we could also create frozen objects in segments which
    //don't belong to current GC heap.
    //So we return true if hs is NULL. It might create a hole about detecting invalidate
    //object. But given all other checks present, the hole should be very small
    return !hs || heap_segment_read_only_p (hs);
}

void GCHeap::UpdateFrozenSegment(segment_handle seg, uint8_t* allocated, uint8_t* committed)
{
#ifdef MULTIPLE_HEAPS
    gc_heap* heap = gc_heap::g_heaps[0];
#else
    gc_heap* heap = pGenGCHeap;
#endif //MULTIPLE_HEAPS
    heap->update_ro_segment (reinterpret_cast<heap_segment*>(seg), allocated, committed);
}

bool GCHeap::RuntimeStructuresValid()
{
    return GCScan::GetGcRuntimeStructuresValid();
}

void GCHeap::SetSuspensionPending(bool fSuspensionPending)
{
#ifdef FEATURE_NATIVEAOT
    managed_call_scope call_scope;
    RhpGCHeapSetSuspensionPending(&g_fSuspensionPending, fSuspensionPending ? 1 : 0);
#else
    if (fSuspensionPending)
    {
        Interlocked::Increment(&g_fSuspensionPending);
    }
    else
    {
        Interlocked::Decrement(&g_fSuspensionPending);
    }
#endif // FEATURE_NATIVEAOT
}

void GCHeap::ControlEvents(GCEventKeyword keyword, GCEventLevel level)
{
    GCEventStatus::Set(GCEventProvider_Default, keyword, level);
}

void GCHeap::ControlPrivateEvents(GCEventKeyword keyword, GCEventLevel level)
{
    GCEventStatus::Set(GCEventProvider_Private, keyword, level);
}

uint64_t GCHeap::GetGenerationBudget(int generation)
{
#ifdef FEATURE_NATIVEAOT
#ifdef MULTIPLE_HEAPS
    static_assert(offsetof(gc_heap, dynamic_data_table) % alignof(dynamic_data) == 0);
    static_assert(offsetof(gc_heap, dynamic_data_table) + sizeof(dynamic_data) * total_generation_count <= sizeof(gc_heap));

    managed_call_scope call_scope;
    return RhpGCHeapGetGenerationBudget(
        reinterpret_cast<uint8_t**>(gc_heap::g_heaps),
        gc_heap::n_heaps,
        offsetof(gc_heap, dynamic_data_table),
        sizeof(dynamic_data),
        offsetof(dynamic_data, desired_allocation),
        generation);
#else
    uint8_t* dynamic_data_source = reinterpret_cast<uint8_t*>(pGenGCHeap->dynamic_data_of(0));
    managed_call_scope call_scope;
    return RhpGCHeapGetGenerationBudget(
        &dynamic_data_source,
        1,
        0,
        sizeof(dynamic_data),
        offsetof(dynamic_data, desired_allocation),
        generation);
#endif // MULTIPLE_HEAPS
#else
    uint64_t budget = 0;
#ifdef MULTIPLE_HEAPS
    for (int i = 0; i < gc_heap::n_heaps; i++)
    {
        gc_heap* hp = gc_heap::g_heaps [i];
#else
    {
        gc_heap* hp = pGenGCHeap;
#endif
        dynamic_data* dd = hp->dynamic_data_of (generation);
        budget += dd_desired_allocation (dd);
    }
    return budget;
#endif // FEATURE_NATIVEAOT
}

#endif // !DACCESS_COMPILE

}
