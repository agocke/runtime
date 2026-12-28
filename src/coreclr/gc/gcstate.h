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

#define GC_HEAP_STATE_SIZE 4688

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
    FIELD(generation_array, generation_table) \
    FIELD(dynamic_data_array, dynamic_data_table) \
    FIELD(gen2_alloc_list_array, gen2_alloc_list) \
    FIELD(loh_alloc_list_array, loh_alloc_list) \
    FIELD(poh_alloc_list_array, poh_alloc_list) \
    FIELD(region_free_list_array, free_regions) \
    FIELD(soh_region_counts, regions_per_gen) \
    FIELD(soh_region_counts, planned_regions_per_gen) \
    FIELD(soh_region_counts, sip_maxgen_regions_per_gen) \
    FIELD(ephemeral_region_array, reserved_free_regions_sip) \
    FIELD(uoh_sizes, bgc_begin_uoh_size) \
    FIELD(uoh_sizes, end_uoh_size) \
    FIELD(uoh_sizes, uoh_a_no_bgc) \
    FIELD(uoh_sizes, uoh_a_bgc_marking) \
    FIELD(uoh_sizes, uoh_a_bgc_planning) \
    FIELD(uoh_sizes, bgc_uoh_current_size) \
    WORKSTATION_FIELD(uint8_t*, shigh) \
    WORKSTATION_INITIALIZED_FIELD(uint8_t*, slow, MAX_PTR) \
    WORKSTATION_FIELD(int64_t, allocation_running_time) \
    WORKSTATION_FIELD(size_t, allocation_running_amount)

// The size of heap_segment, which is HeapSegment in GCHeap.cs. The size of a heap includes the size of generation,
// dynamic_data and region_free_list.
#define HEAP_SEGMENT_SIZE 184

// The size of mark without the field that only debug builds have. This is PinnedPlug in GCHeap.State.cs.
#define PINNED_PLUG_SIZE 144

// The state that all of the heaps share. gc_heap declares global_state with these fields, and references to them. This
// is GlobalState in GCHeap.State.cs. Both GC flavors start with the same values.
#define GC_GLOBAL_STATE_SIZE 1024

#define GC_GLOBAL_STATE_FIELDS(FIELD, INITIALIZED_FIELD, SERVER_FIELD) \
    FIELD(gc_mechanisms, settings) \
    FIELD(uint8_t**, global_bridge_list) \
    FIELD(size_t, num_global_bridge_objs) \
    FIELD(bool, mark_list_overflow) \
    FIELD(BOOL, proceed_with_gc_p) \
    FIELD(bool, maxgen_size_inc_p) \
    FIELD(BOOL, g_low_memory_status) \
    FIELD(Volatile<bool>, internal_gc_done) \
    SERVER_FIELD(BOOL, gradual_decommit_in_progress_p) \
    SERVER_FIELD(int*, g_mark_stack_busy) \
    INITIALIZED_FIELD(Volatile<c_gc_state>, current_c_gc_state, c_gc_state_free) \
    FIELD(Volatile<BOOL>, gc_background_running) \
    FIELD(BOOL, do_ephemeral_gc_p) \
    FIELD(BOOL, do_concurrent_p) \
    FIELD(uint32_t, cm_in_progress) \
    FIELD(BOOL, dont_restart_ee_p) \
    FIELD(uint64_t, total_uoh_a_last_bgc) \
    FIELD(size_t, region_count) \
    FIELD(Volatile<uint8_t*>, ephemeral_low) \
    FIELD(Volatile<uint8_t*>, ephemeral_high) \
    FIELD(uint8_t*, gc_low) \
    FIELD(uint8_t*, gc_high) \
    SERVER_FIELD(uint64_t, before_distribute_free_regions_time) \
    FIELD(FinalizerWorkItem*, finalizer_work) \
    FIELD(uint64_t, entry_available_physical_mem) \
    INITIALIZED_FIELD(gc_loh_compaction_mode, loh_compaction_mode, loh_compaction_default) \
    FIELD(size_t, mark_list_size) \
    FIELD(size_t, g_mark_list_total_size) \
    FIELD(uint8_t**, g_mark_list) \
    FIELD(uint8_t**, g_mark_list_copy) \
    FIELD(bool, provisional_mode_triggered) \
    FIELD(bool, pm_trigger_full_gc) \
    FIELD(uint64_t, gc_last_ephemeral_decommit_time) \
    FIELD(BOOL, keep_bgc_threads_p) \
    FIELD(uint8_t*, bookkeeping_covered_committed) \
    FIELD(region_info*, map_region_to_generation) \
    FIELD(region_info*, map_region_to_generation_skewed) \
    FIELD(size_t, g_mark_list_piece_size) \
    FIELD(size_t, g_mark_list_piece_total_size) \
    FIELD(uint8_t***, g_mark_list_piece) \
    SERVER_FIELD(size_t, current_total_soh_stable_size) \
    SERVER_FIELD(uint64_t, last_suspended_end_time) \
    SERVER_FIELD(uint64_t, change_heap_count_time) \
    SERVER_FIELD(size_t, gc_index_full_gc_end) \
    SERVER_FIELD(bool, trigger_initial_gen2_p) \
    SERVER_FIELD(bool, trigger_bgc_for_rethreading_p) \
    SERVER_FIELD(int, total_bgc_threads) \
    SERVER_FIELD(int, last_bgc_n_heaps) \
    SERVER_FIELD(int, last_total_bgc_threads) \
    FIELD(size_t, current_total_committed) \
    INITIALIZED_FIELD(gc_latency_level, latency_level, latency_level_default) \
    FIELD(uint32_t, high_memory_load_th) \
    FIELD(uint32_t, m_high_memory_load_th) \
    FIELD(uint32_t, v_high_memory_load_th) \
    FIELD(uint32_t, almost_high_memory_load_th) \
    FIELD(bool, is_restricted_physical_mem) \
    FIELD(uint64_t, mem_one_percent) \
    FIELD(uint64_t, total_physical_mem) \
    FIELD(int, generation_skip_ratio_threshold) \
    FIELD(int, conserve_mem_setting) \
    FIELD(bool, spin_count_unit_config_p) \
    FIELD(size_t, soh_segment_size) \
    FIELD(size_t, segment_info_size) \
    FIELD(bool, hard_limit_config_p) \
    FIELD(size_t, heap_hard_limit) \
    FIELD(bool, use_large_pages_p) \
    FIELD(bool, large_pages_emulation_mode_p) \
    FIELD(bool, never_decommit_p) \
    SERVER_FIELD(gc_heap**, g_heaps) \
    SERVER_FIELD(bool, gc_thread_no_affinitize_p) \
    SERVER_FIELD(size_t, min_gen0_balance_delta) \
    SERVER_FIELD(size_t, min_balance_threshold) \
    SERVER_FIELD(size_t, max_decommit_step_size) \
    FIELD(bool, gc_can_use_concurrent) \
    FIELD(uint8_t*, bookkeeping_start) \
    FIELD(size_t, regions_range) \
    FIELD(bool, enable_special_regions_p) \
    FIELD(BOOL, loh_compaction_always_p) \
    FIELD(size_t, youngest_gen_desired_th) \
    SERVER_FIELD(int, dynamic_adaptation_mode) \
    FIELD(int, gchist_index) \
    FIELD(bool, pm_stress_on) \
    FIELD(size_t, provisional_triggered_gc_count) \
    FIELD(size_t, provisional_off_gc_count) \
    FIELD(size_t, num_provisional_triggered) \
    FIELD(size_t, current_total_committed_bookkeeping) \
    FIELD(uint64_t, suspended_start_time) \
    FIELD(uint64_t, end_gc_time) \
    FIELD(uint64_t, total_suspended_time) \
    FIELD(uint64_t, process_start_time) \
    FIELD(uint64_t, last_alloc_reset_suspended_end_time) \
    FIELD(size_t, max_peak_heap_size) \
    FIELD(Volatile<size_t>, llc_size) \
    FIELD(Volatile<int>, last_bgc_info_index) \
    FIELD(Volatile<bool>, is_last_recorded_bgc) \
    INITIALIZED_FIELD(int, saved_bgc_tuning_reason, -1) \
    SERVER_FIELD(size_t, hc_change_cancelled_count_prep) \
    SERVER_FIELD(uint64_t, total_change_heap_count) \
    SERVER_FIELD(uint64_t, total_change_heap_count_time) \
    SERVER_FIELD(int, bgc_th_creation_hist_index) \
    SERVER_FIELD(size_t, bgc_th_count_created) \
    SERVER_FIELD(size_t, bgc_th_count_created_th_existed) \
    SERVER_FIELD(size_t, bgc_th_count_creation_failed) \
    SERVER_FIELD(size_t, bgc_init_gc_index) \
    SERVER_FIELD(Volatile<short>, bgc_init_n_heaps) \
    SERVER_FIELD(size_t, hc_change_cancelled_count_bgc) \
    FIELD(bool, informational_event_enabled_p) \
    FIELD(uint64_t*, gc_time_info) \
    FIELD(uint64_t*, bgc_time_info) \
    FIELD(etw_loh_compact_info*, loh_compact_info) \
    FIELD(size_t, physical_memory_from_config) \
    FIELD(size_t, gen0_min_budget_from_config) \
    FIELD(size_t, gen0_max_budget_from_config) \
    FIELD(int, high_mem_percent_from_config) \
    FIELD(bool, use_frozen_segments_p) \
    INITIALIZED_FIELD(BOOL, reset_mm_p, TRUE) \
    FIELD(uint32_t, fgn_loh_percent) \
    FIELD(Volatile<bool>, full_gc_approach_event_set) \
    FIELD(BOOL, fgn_last_gc_was_concurrent) \
    FIELD(bool, temp_disable_concurrent_p) \
    FIELD(Volatile<BOOL>, gc_started) \
    FIELD(size_t, min_segment_size_shr) \
    FIELD(size_t, reserved_memory) \
    FIELD(size_t, reserved_memory_limit) \
    SERVER_FIELD(int, n_heaps) \
    SERVER_FIELD(int, n_max_heaps) \
    FIELD(sorted_table*, seg_table) \
    FIELD(gc_mechanisms, saved_bgc_settings)

struct min_fl_list_info;

#define NUM_GEN2_ALIST (12)
#define NUM_LOH_ALIST (7)
#define NUM_POH_ALIST (19)
typedef generation generation_array[total_generation_count];
typedef dynamic_data dynamic_data_array[total_generation_count];
typedef alloc_list gen2_alloc_list_array[NUM_GEN2_ALIST - 1];
typedef alloc_list loh_alloc_list_array[NUM_LOH_ALIST - 1];
typedef alloc_list poh_alloc_list_array[NUM_POH_ALIST - 1];
typedef region_free_list region_free_list_array[count_free_region_kinds];
typedef int soh_region_counts[max_generation + 1];
typedef heap_segment* ephemeral_region_array[max_generation];
typedef size_t uoh_sizes[uoh_generation_count];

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
