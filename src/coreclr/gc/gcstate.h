// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
//
// The state of a heap that is shared with the C# implementation of the GC. This is included by gcpriv.h, inside of
// the namespace of the GC flavor.
//
// The C# side is HeapState in GCHeap.State.cs, which has to declare the same fields in the same order. Both GC
// flavors use the same layout, so a field that only exists for one of them is unused in the other one.
//
// Server GC has a gc_heap instance for each heap, which derives from this state. Workstation GC has static members
// instead of an instance. There, gc_heap has one static instance of this state, and a constant reference for each
// field, so that the native code can use the name of the field in both cases.
//
// FIELD(type, name)
// INITIALIZED_FIELD(type, name, value)   Like FIELD. Workstation GC doesn't start with zero in this field. Server GC
//                                        initializes the fields in init_gc_heap.
// SERVER_*, WORKSTATION_*                The field only exists for this GC flavor.

#define GC_HEAP_STATE_SIZE 848

#define GC_HEAP_STATE_FIELDS(FIELD, INITIALIZED_FIELD, SERVER_FIELD, WORKSTATION_FIELD, WORKSTATION_INITIALIZED_FIELD) \
    FIELD(Volatile<int32_t>, gc_done_event_lock) \
    FIELD(Volatile<bool>, gc_done_event_set) \
    FIELD(int, condemned_generation_num) \
    FIELD(BOOL, blocking_collection) \
    FIELD(BOOL, elevation_requested) \
    FIELD(int, gc_policy) \
    FIELD(size_t, total_promoted_bytes) \
    FIELD(size_t, finalization_promoted_bytes) \
    FIELD(size_t, mark_stack_tos) \
    FIELD(size_t, mark_stack_bos) \
    FIELD(uint8_t*, oldest_pinned_plug) \
    FIELD(uint8_t**, mark_list) \
    FIELD(uint8_t**, mark_list_end) \
    FIELD(uint8_t**, mark_list_index) \
    FIELD(uint8_t***, mark_list_piece_start) \
    FIELD(uint8_t***, mark_list_piece_end) \
    INITIALIZED_FIELD(uint8_t*, min_overflow_address, MAX_PTR) \
    FIELD(uint8_t*, max_overflow_address) \
    FIELD(size_t, alloc_contexts_used) \
    FIELD(BOOL, sufficient_gen0_space_p) \
    INITIALIZED_FIELD(BOOL, decide_promote_gen1_pins_p, TRUE) \
    FIELD(bool, no_gc_oom_p) \
    FIELD(heap_segment*, saved_loh_segment_no_gc) \
    SERVER_FIELD(min_fl_list_info*, min_fl_list) \
    SERVER_FIELD(size_t, num_fl_items_rethreaded_stage2) \
    SERVER_FIELD(size_t*, free_list_space_per_heap) \
    FIELD(Volatile<bgc_state>, current_bgc_state) \
    FIELD(BOOL, processed_eph_overflow_p) \
    FIELD(size_t, c_mark_list_index) \
    FIELD(uint8_t*, next_sweep_obj) \
    FIELD(uint8_t*, current_sweep_pos) \
    FIELD(heap_segment*, current_sweep_seg) \
    FIELD(BOOL, background_overflow_p) \
    FIELD(size_t, bgc_maxgen_end_fl_size) \
    FIELD(int, num_regions_freed_in_sweep) \
    FIELD(size_t, end_gen0_region_space) \
    FIELD(size_t, end_gen0_region_committed_space) \
    FIELD(size_t, gen0_pinned_free_space) \
    FIELD(bool, gen0_large_chunk_found) \
    FIELD(size_t*, survived_per_region) \
    FIELD(size_t*, old_card_survived_per_region) \
    FIELD(bool, special_sweep_p) \
    SERVER_FIELD(Volatile<uint32_t>, card_mark_chunk_index_soh) \
    SERVER_FIELD(Volatile<bool>, card_mark_done_soh) \
    SERVER_FIELD(Volatile<uint32_t>, card_mark_chunk_index_loh) \
    SERVER_FIELD(Volatile<uint32_t>, card_mark_chunk_index_poh) \
    SERVER_FIELD(Volatile<bool>, card_mark_done_uoh) \
    SERVER_FIELD(Volatile<size_t>, n_eph_soh) \
    SERVER_FIELD(Volatile<size_t>, n_gen_soh) \
    SERVER_FIELD(Volatile<size_t>, n_eph_loh) \
    SERVER_FIELD(Volatile<size_t>, n_gen_loh) \
    FIELD(size_t, gen2_removed_no_undo) \
    INITIALIZED_FIELD(size_t, saved_pinned_plug_index, INVALID_SAVED_PINNED_PLUG_INDEX) \
    FIELD(size_t, loh_pinned_queue_tos) \
    FIELD(size_t, loh_pinned_queue_bos) \
    FIELD(BOOL, loh_compacted_p) \
    INITIALIZED_FIELD(size_t, allocation_quantum, CLR_SIZE) \
    FIELD(uint64_t, loh_alloc_since_cg) \
    FIELD(BOOL, last_gc_before_oom) \
    SERVER_FIELD(Volatile<int>, alloc_context_count) \
    SERVER_FIELD(bool, gen0_allocated_after_gc_p) \
    FIELD(size_t, background_soh_alloc_count) \
    FIELD(Volatile<int32_t>, uoh_alloc_thread_count) \
    FIELD(size_t, mark_stack_array_length) \
    FIELD(mark*, mark_stack_array) \
    INITIALIZED_FIELD(int, generation_skip_ratio, 100) \
    FIELD(int, gen0_must_clear_bricks) \
    FIELD(heap_segment*, freeable_uoh_segment) \
    FIELD(BOOL, bgc_thread_running) \
    FIELD(Thread*, bgc_thread) \
    FIELD(uint8_t**, background_mark_stack_tos) \
    FIELD(uint8_t**, background_mark_stack_array) \
    FIELD(size_t, background_mark_stack_array_length) \
    FIELD(uint8_t**, c_mark_list) \
    FIELD(size_t, c_mark_list_length) \
    FIELD(heap_segment*, freeable_soh_segment) \
    FIELD(size_t, loh_pinned_queue_length) \
    INITIALIZED_FIELD(int, loh_pinned_queue_decay, LOH_PIN_DECAY) \
    FIELD(mark*, loh_pinned_queue) \
    FIELD(BOOL, gen0_bricks_cleared) \
    FIELD(uint8_t*, alloc_allocated) \
    FIELD(heap_segment*, ephemeral_heap_segment) \
    FIELD(CFinalize*, finalize_queue) \
    FIELD(size_t, soh_allocation_no_gc) \
    FIELD(size_t, loh_allocation_no_gc) \
    FIELD(uint8_t*, lowest_address) \
    FIELD(uint8_t*, highest_address) \
    FIELD(uint32_t*, card_table) \
    FIELD(short*, brick_table) \
    FIELD(uint32_t*, card_bundle_table) \
    FIELD(uint32_t*, mark_array) \
    SERVER_FIELD(GCHeap*, vm_heap) \
    SERVER_FIELD(int, heap_number) \
    FIELD(uint8_t*, background_saved_lowest_address) \
    FIELD(uint8_t*, background_saved_highest_address) \
    FIELD(exclusive_sync*, bgc_alloc_lock) \
    FIELD(uint64_t, time_bgc_last) \
    FIELD(size_t, maxgen_pinned_compact_before_advance) \
    FIELD(int, gchist_index_per_heap) \
    FIELD(size_t, bgc_overflow_count) \
    FIELD(size_t, background_soh_size_end_mark) \
    FIELD(int, new_gen0_regions_in_plns) \
    FIELD(int, new_regions_in_prr) \
    FIELD(int, new_regions_in_threading) \
    SERVER_FIELD(int, hchist_index_per_heap) \
    SERVER_FIELD(int, bgc_hchist_index_per_heap) \
    FIELD(int, oomhist_index_per_heap) \
    FIELD(uint8_t**, internal_root_array) \
    FIELD(size_t, internal_root_array_index) \
    INITIALIZED_FIELD(BOOL, heap_analyze_success, TRUE) \
    FIELD(uint64_t, total_alloc_bytes_soh) \
    FIELD(uint64_t, total_alloc_bytes_uoh) \
    FIELD(size_t, num_pinned_objects) \
    FIELD(BOOL, verify_pinned_queue_p) \
    FIELD(uint32_t, fgn_maxgen_percent) \
    FIELD(size_t, fgn_last_alloc) \
    WORKSTATION_FIELD(uint8_t*, shigh) \
    WORKSTATION_INITIALIZED_FIELD(uint8_t*, slow, MAX_PTR) \
    WORKSTATION_FIELD(int64_t, allocation_running_time) \
    WORKSTATION_FIELD(size_t, allocation_running_amount)

struct min_fl_list_info;

struct gc_heap_state
{
#define DECLARE_FIELD(type, name) type name;
#define DECLARE_INITIALIZED_FIELD(type, name, value) type name;

    GC_HEAP_STATE_FIELDS(DECLARE_FIELD, DECLARE_INITIALIZED_FIELD, DECLARE_FIELD, DECLARE_FIELD, DECLARE_INITIALIZED_FIELD)

#undef DECLARE_FIELD
#undef DECLARE_INITIALIZED_FIELD
};

#ifdef HOST_64BIT
// GCHeap.State.cs checks the same size.
static_assert(sizeof(gc_heap_state) == GC_HEAP_STATE_SIZE);
#endif // HOST_64BIT
