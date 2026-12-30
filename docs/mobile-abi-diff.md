# Mobile Hashlink ABI diff

Generated: 2026-12-31

Inputs:

- `Game3514`: `bilibili_3.5.14.so` extracted from the installed Android game APK
- `Game3517`: `mobile_native/bilibili_3.5.17.so`
- `Libhl`: `bin/core/native/android-arm64/libhl.so`

Only `FUNC` symbols whose names start with `hl_` are compared. Sizes are ELF dynamic symbol sizes from `llvm-readelf --dyn-syms --wide`. A size difference is a change in implementation/code shape, not by itself proof of an ABI break.

## Summary

| Comparison | Left symbols | Right symbols | Common | Left only | Right only | Common with different size |
|---|---:|---:|---:|---:|---:|---:|
| Game3514 vs Game3517 | 702 | 700 | 700 | 2 | 0 | 3 |
| Game3514 vs Libhl | 702 | 450 | 411 | 291 | 39 | 223 |
| Game3517 vs Libhl | 700 | 450 | 411 | 289 | 39 | 223 |

Game3514 and Game3517 contain the same embedded Hashlink runtime for all shared symbols except the generated tables `hl_init_hashes`, `hl_init_roots`, and `hl_init_types`; the only other differences are two uv game-code exports. The bundled `Libhl` is a different Hashlink runtime: 223 of the 411 shared `hl_*` symbols have different code sizes, and 39 runtime exports exist only in Libhl.

Full per-symbol table: `docs/mobile-abi-diff.csv`.

## Key runtime functions

| Symbol | Game3514 | Game3517 | Libhl | Finding |
|---|---:|---:|---:|---|
| `hl_buffer_val` | 8 | 8 | 24 | Old symbol is an 8-byte entry thunk followed by the out-of-line implementation; Libhl uses the newer hl_buffer_rec implementation. Empirically mishandles game Haxe String/HOBJ conversions. |
| `hl_to_string` | 412 | 412 | 132 | Different implementation; direct Haxe String fast path was required to restore `#version 100` in shader source. |
| `hl_get_obj_proto` | 1700 | 1700 | 1312 | Runtime object/method protocol setup changed; game-supplied metadata reaches different toStringFun wiring. |
| `hl_buffer_str` | 72 | 72 | 76 | Changed string-buffer append implementation. |
| `hl_buffer_str_sub` | 308 | 308 | 200 | Changed string-buffer node append implementation. |
| `hl_buffer_char` | 212 | 212 | 136 | Changed character append implementation. |
| `hl_buffer_content` | 152 | 152 | 152 | Same code size; output was still corrupted through changed callers/input values. |
| `hl_alloc_obj` | 264 | 264 | 252 | Object allocation implementation changed. |
| `hl_make_dyn` | 388 | 388 | 396 | Dynamic boxing changed; hook showed no String calls on the failing path. |
| `hl_copy_bytes` | 56 | 56 | 60 | Byte copy/allocation changed. |
| `hl_to_utf8` | 76 | 76 | 76 | Same code size; UTF-16 to UTF-8 entry point. |
| `hl_utf16_to_utf8` | 452 | 452 | 464 | Changed conversion implementation. |
| `hl_from_utf8` | 264 | 264 | 268 | Changed conversion implementation. |
| `hl_register_thread` | 432 | 432 | 216 | Thread registration/stack setup changed. |
| `hl_gc_alloc_gen` | 1468 | 1468 | 1316 | GC allocation changed. |
| `hl_gc_major` | 284 | 284 | 36 | GC major cycle implementation changed. |
| `hl_gc_safepoint` |  |  | 132 | Libhl-only export; the game has no equivalent symbol. |
| `hl_gc_stacks_find` |  |  | 572 | Libhl-only export; the game has no equivalent symbol. |
| `hl_gc_world` |  |  | 60 | Libhl-only export; the game has no equivalent symbol. |

## Symbols present in both Game3514 and Libhl with different code size (223)

| Symbol | Game3514 | Game3517 | Libhl |
|---|---:|---:|---:|
| `hl_add_root` | 412 | 412 | 172 |
| `hl_alloc_array` | 156 | 156 | 164 |
| `hl_alloc_bytes` | 24 | 24 | 36 |
| `hl_alloc_carray` | 368 | 368 | 356 |
| `hl_alloc_closure_ptr` | 256 | 256 | 140 |
| `hl_alloc_dynamic` | 68 | 68 | 76 |
| `hl_alloc_enum_dyn` | 268 | 268 | 244 |
| `hl_alloc_executable_memory` | 28 | 28 | 52 |
| `hl_alloc_obj` | 264 | 264 | 252 |
| `hl_array_blit` | 92 | 92 | 96 |
| `hl_assert` | 24 | 24 | 64 |
| `hl_blocking` | 356 | 356 | 216 |
| `hl_breakpoint` | 4 | 4 | 60 |
| `hl_buffer_char` | 212 | 212 | 136 |
| `hl_buffer_cstr` | 124 | 124 | 132 |
| `hl_buffer_str` | 72 | 72 | 76 |
| `hl_buffer_str_sub` | 308 | 308 | 200 |
| `hl_buffer_val` | 8 | 8 | 24 |
| `hl_bytes_blit` | 20 | 20 | 36 |
| `hl_bytes_compare` | 20 | 20 | 36 |
| `hl_bytes_fill` | 16 | 16 | 32 |
| `hl_bytes_find` | 368 | 368 | 120 |
| `hl_bytes_rfind` | 116 | 116 | 120 |
| `hl_cache_free` | 132 | 132 | 136 |
| `hl_call_method` | 780 | 780 | 744 |
| `hl_call_stack_raw` | 32 | 32 | 52 |
| `hl_condition_acquire` | 8 | 8 | 52 |
| `hl_condition_broadcast` | 8 | 8 | 24 |
| `hl_condition_release` | 8 | 8 | 24 |
| `hl_condition_signal` | 8 | 8 | 24 |
| `hl_condition_timed_wait` | 208 | 208 | 236 |
| `hl_condition_wait` | 16 | 16 | 56 |
| `hl_copy_bytes` | 56 | 56 | 60 |
| `hl_date_from_string` | 308 | 308 | 20 |
| `hl_date_get_inf` | 244 | 244 | 68 |
| `hl_date_get_utc_inf` | 244 | 244 | 68 |
| `hl_date_new` | 108 | 108 | 20 |
| `hl_date_to_string` | 192 | 192 | 24 |
| `hl_deque_add` | 108 | 108 | 112 |
| `hl_deque_pop` | 136 | 136 | 180 |
| `hl_deque_push` | 108 | 108 | 116 |
| `hl_detect_debugger` | 8 | 8 | 228 |
| `hl_dyn_call_obj` | 824 | 824 | 668 |
| `hl_dyn_call_safe` | 212 | 212 | 216 |
| `hl_dyn_castd` | 372 | 372 | 356 |
| `hl_dyn_castf` | 372 | 372 | 356 |
| `hl_dyn_casti` | 344 | 344 | 324 |
| `hl_dyn_casti64` | 360 | 360 | 332 |
| `hl_dyn_castp` | 1204 | 1204 | 1196 |
| `hl_dyn_compare` | 888 | 888 | 776 |
| `hl_dyn_getd` | 248 | 248 | 212 |
| `hl_dyn_getf` | 248 | 248 | 212 |
| `hl_dyn_geti` | 368 | 368 | 324 |
| `hl_dyn_geti64` | 352 | 352 | 340 |
| `hl_dyn_getp` | 280 | 280 | 240 |
| `hl_dyn_op` | 1052 | 1052 | 1040 |
| `hl_dyn_seti` | 340 | 340 | 356 |
| `hl_dyn_seti64` | 336 | 336 | 352 |
| `hl_dyn_setp` | 304 | 304 | 264 |
| `hl_enum_parameters` | 160 | 160 | 164 |
| `hl_exception_stack` | 252 | 252 | 256 |
| `hl_fatal_error` | 76 | 76 | 88 |
| `hl_field_name` | 108 | 108 | 68 |
| `hl_file_contents` | 292 | 292 | 304 |
| `hl_file_read` | 104 | 104 | 100 |
| `hl_file_read_char` | 136 | 136 | 132 |
| `hl_file_write` | 104 | 104 | 100 |
| `hl_file_write_char` | 124 | 124 | 120 |
| `hl_flush_proto` | 164 | 164 | 180 |
| `hl_free_executable_memory` | 8 | 8 | 24 |
| `hl_from_utf8` | 264 | 264 | 268 |
| `hl_ftos` | 168 | 168 | 140 |
| `hl_gc_alloc_gen` | 1468 | 1468 | 1316 |
| `hl_gc_dump_memory` | 2176 | 2176 | 888 |
| `hl_gc_get_memsize` | 120 | 120 | 108 |
| `hl_gc_get_page` | 84 | 84 | 96 |
| `hl_gc_major` | 284 | 284 | 36 |
| `hl_gc_mark_grow` | 200 | 200 | 204 |
| `hl_get_closure_value` | 80 | 80 | 108 |
| `hl_get_obj_proto` | 1700 | 1700 | 1312 |
| `hl_get_obj_rt` | 1824 | 1824 | 1768 |
| `hl_global_free` | 4 | 4 | 24 |
| `hl_global_init` | 412 | 412 | 24 |
| `hl_global_lock` | 24 | 24 | 48 |
| `hl_hash` | 8 | 8 | 24 |
| `hl_hash_gen` | 576 | 576 | 360 |
| `hl_hbexists` | 212 | 212 | 28 |
| `hl_hbget` | 220 | 220 | 28 |
| `hl_hbkeys` | 180 | 180 | 188 |
| `hl_hbremove` | 348 | 348 | 448 |
| `hl_hbset` | 4 | 4 | 20 |
| `hl_hbvalues` | 180 | 180 | 188 |
| `hl_hi64exists` | 128 | 128 | 28 |
| `hl_hi64get` | 128 | 128 | 28 |
| `hl_hi64keys` | 172 | 172 | 184 |
| `hl_hi64remove` | 304 | 304 | 400 |
| `hl_hi64set` | 4 | 4 | 20 |
| `hl_hi64values` | 176 | 176 | 184 |
| `hl_hiexists` | 120 | 120 | 28 |
| `hl_higet` | 120 | 120 | 28 |
| `hl_hikeys` | 180 | 180 | 184 |
| `hl_hiremove` | 296 | 296 | 392 |
| `hl_hiset` | 4 | 4 | 20 |
| `hl_hivalues` | 176 | 176 | 184 |
| `hl_hoalloc` | 48 | 48 | 84 |
| `hl_hoclear` | 16 | 16 | 20 |
| `hl_hoexists` | 220 | 220 | 56 |
| `hl_hoget` | 228 | 228 | 56 |
| `hl_hokeys` | 180 | 180 | 188 |
| `hl_horemove` | 400 | 400 | 424 |
| `hl_hoset` | 112 | 112 | 56 |
| `hl_host_to_string` | 8 | 8 | 24 |
| `hl_hovalues` | 180 | 180 | 188 |
| `hl_init_enum` | 568 | 568 | 504 |
| `hl_init_virtual` | 528 | 528 | 424 |
| `hl_is_dynamic` | 20 | 20 | 24 |
| `hl_is_gc_ptr` | 160 | 160 | 116 |
| `hl_lock_release` | 60 | 60 | 64 |
| `hl_make_closure` | 172 | 172 | 160 |
| `hl_make_dyn` | 388 | 388 | 396 |
| `hl_make_fun_wrapper` | 156 | 156 | 160 |
| `hl_make_var_args` | 40 | 40 | 56 |
| `hl_malloc` | 216 | 216 | 212 |
| `hl_math_acos` | 4 | 4 | 20 |
| `hl_math_asin` | 4 | 4 | 20 |
| `hl_math_atan` | 4 | 4 | 20 |
| `hl_math_atan2` | 4 | 4 | 20 |
| `hl_math_ceil` | 8 | 8 | 24 |
| `hl_math_cos` | 4 | 4 | 20 |
| `hl_math_exp` | 4 | 4 | 20 |
| `hl_math_floor` | 8 | 8 | 24 |
| `hl_math_log` | 4 | 4 | 20 |
| `hl_math_pow` | 4 | 4 | 20 |
| `hl_math_round` | 16 | 16 | 24 |
| `hl_math_sin` | 4 | 4 | 20 |
| `hl_math_tan` | 4 | 4 | 20 |
| `hl_mem_compact` | 5228 | 5228 | 592 |
| `hl_mutex_acquire` | 84 | 84 | 76 |
| `hl_mutex_release` | 8 | 8 | 24 |
| `hl_no_closure` | 92 | 92 | 60 |
| `hl_obj_copy` | 296 | 296 | 316 |
| `hl_obj_delete_field` | 268 | 268 | 184 |
| `hl_obj_fields` | 476 | 476 | 448 |
| `hl_obj_get_field` | 64 | 64 | 80 |
| `hl_obj_has_field` | 328 | 328 | 172 |
| `hl_obj_set_field` | 260 | 260 | 232 |
| `hl_parse_float` | 132 | 132 | 116 |
| `hl_parse_int` | 408 | 408 | 348 |
| `hl_process_close` | 68 | 68 | 32 |
| `hl_process_exit` | 208 | 208 | 240 |
| `hl_process_kill` | 12 | 12 | 28 |
| `hl_process_run` | 516 | 516 | 544 |
| `hl_process_stderr_read` | 44 | 44 | 148 |
| `hl_process_stdin_write` | 44 | 44 | 128 |
| `hl_process_stdout_read` | 44 | 44 | 148 |
| `hl_regexp_match` | 112 | 112 | 104 |
| `hl_regexp_matched_num` | 28 | 28 | 24 |
| `hl_regexp_matched_pos` | 104 | 104 | 144 |
| `hl_regexp_new_options` | 468 | 468 | 464 |
| `hl_register_thread` | 432 | 432 | 216 |
| `hl_remove_root` | 372 | 372 | 112 |
| `hl_resolve_symbol` | 12 | 12 | 32 |
| `hl_rnd_alloc` | 20 | 20 | 36 |
| `hl_rnd_init_system` | 156 | 156 | 140 |
| `hl_safe_cast` | 520 | 520 | 504 |
| `hl_same_type` | 248 | 248 | 244 |
| `hl_semaphore_acquire` | 8 | 8 | 52 |
| `hl_semaphore_release` | 8 | 8 | 24 |
| `hl_semaphore_try_acquire` | 224 | 224 | 248 |
| `hl_set_thread_flags` | 64 | 64 | 52 |
| `hl_socket_connect` | 192 | 192 | 164 |
| `hl_socket_recv` | 148 | 148 | 128 |
| `hl_socket_recv_char` | 176 | 176 | 152 |
| `hl_socket_recv_from` | 236 | 236 | 216 |
| `hl_socket_select` | 1148 | 1148 | 368 |
| `hl_socket_send` | 108 | 108 | 80 |
| `hl_socket_send_char` | 152 | 152 | 132 |
| `hl_socket_send_to` | 164 | 164 | 140 |
| `hl_socket_set_timeout` | 184 | 184 | 148 |
| `hl_string_compare` | 8 | 8 | 24 |
| `hl_sys_args` | 180 | 180 | 100 |
| `hl_sys_env` | 268 | 268 | 220 |
| `hl_sys_exe_path` | 204 | 204 | 152 |
| `hl_sys_exit` | 120 | 120 | 44 |
| `hl_sys_full_path` | 124 | 124 | 96 |
| `hl_sys_get_char` | 260 | 260 | 212 |
| `hl_sys_get_cwd` | 204 | 204 | 184 |
| `hl_sys_get_env` | 4 | 4 | 20 |
| `hl_sys_getpid` | 4 | 4 | 20 |
| `hl_sys_has_debugger` | 24 | 24 | 16 |
| `hl_sys_hl_file` | 20 | 20 | 16 |
| `hl_sys_init` | 28 | 28 | 4 |
| `hl_sys_locale` | 12 | 12 | 28 |
| `hl_sys_print` | 76 | 76 | 88 |
| `hl_sys_profile_event` | 20 | 20 | 36 |
| `hl_sys_read_dir` | 344 | 344 | 324 |
| `hl_sys_set_flags` | 4 | 4 | 12 |
| `hl_thread_create` | 20 | 20 | 36 |
| `hl_thread_current` | 4 | 4 | 20 |
| `hl_thread_start` | 292 | 292 | 200 |
| `hl_throw` | 340 | 340 | 324 |
| `hl_tls_get` | 56 | 56 | 48 |
| `hl_tls_set` | 160 | 160 | 144 |
| `hl_to_string` | 412 | 412 | 132 |
| `hl_to_utf16` | 256 | 256 | 92 |
| `hl_to_virtual` | 1644 | 1644 | 1240 |
| `hl_track_lock` | 132 | 132 | 72 |
| `hl_type_enum_values` | 200 | 200 | 160 |
| `hl_type_instance_fields` | 712 | 712 | 612 |
| `hl_type_safe_cast` | 4 | 4 | 24 |
| `hl_type_str` | 100 | 100 | 96 |
| `hl_ucs2_lower` | 168 | 168 | 176 |
| `hl_ucs2_upper` | 172 | 172 | 176 |
| `hl_ucs2length` | 8 | 8 | 24 |
| `hl_unregister_thread` | 388 | 388 | 276 |
| `hl_url_decode` | 1244 | 1244 | 540 |
| `hl_url_encode` | 684 | 684 | 444 |
| `hl_utf16_to_utf8` | 452 | 452 | 464 |
| `hl_utf8_to_utf16` | 272 | 272 | 108 |
| `hl_value_cast` | 180 | 180 | 148 |
| `hl_value_to_string` | 292 | 292 | 144 |
| `hl_wrapper_call` | 872 | 872 | 1016 |
| `hl_write_dyn` | 504 | 504 | 524 |

## Libhl-only runtime exports (39)

These are exported by Libhl but not by the game code. They cannot be redirected to a game-runtime equivalent; a caller resolving the game symbol will keep the game implementation.

| Symbol | Libhl |
|---|---:|
| `hl_array_bytes` | 8 |
| `hl_bsort_i64` | 84 |
| `hl_bytes_get_memsize` | 20 |
| `hl_carray_blit` | 184 |
| `hl_date_from_string2` | 32 |
| `hl_date_from_time2` | 28 |
| `hl_date_get_inf2` | 124 |
| `hl_date_get_time2` | 24 |
| `hl_date_get_tz_offset2` | 208 |
| `hl_date_get_utc_inf2` | 124 |
| `hl_date_new2` | 32 |
| `hl_date_now2` | 124 |
| `hl_date_to_string2` | 40 |
| `hl_flush_executable_memory` | 24 |
| `hl_gc_get_live_objects` | 192 |
| `hl_gc_get_mark_threads` | 216 |
| `hl_gc_get_roots` | 24 |
| `hl_gc_iter_live` | 96 |
| `hl_gc_other_stacks` | 180 |
| `hl_gc_remap_add` | 76 |
| `hl_gc_remap_apply` | 276 |
| `hl_gc_remap_reserve` | 32 |
| `hl_gc_safepoint` | 132 |
| `hl_gc_set_remap_hook` | 220 |
| `hl_gc_stacks_find` | 572 |
| `hl_gc_world` | 60 |
| `hl_guid_str` | 248 |
| `hl_hot_sync_statics` | 44 |
| `hl_is_ptr` | 20 |
| `hl_print_uncaught_exception` | 148 |
| `hl_register_guid_name` | 204 |
| `hl_sys_load_plugin` | 52 |
| `hl_sys_resolve_type` | 44 |
| `hl_sys_stat2` | 200 |
| `hl_sys_timestamp_ms` | 132 |
| `hl_sys_vtune_init` | 36 |
| `hl_type_data_size` | 52 |
| `hl_type_get_field` | 488 |
| `hl_value_address` | 60 |

## Game-only exports (291)

Most of these are Haxe-generated game methods rather than Hashlink runtime functions. They cannot be redirected to Libhl and are expected to remain game implementations. The complete list is in `docs/mobile-abi-diff.csv`; the 39 Libhl-only exports are listed in the next section and include newer GC/diagnostic APIs not present in the game runtime.

## Conclusion

The local ABI mismatch is not between game 3.5.14 and 3.5.17; their embedded Hashlink runtime is the same. The mismatch is between the game-embedded runtime and the separately built `libhl.so`. Swapping only selected `hl_*` exports therefore mixes two runtime implementations and corrupts Haxe String/object conversion. Build the bundled libhl from the matching Hashlink runtime source/version, or provide a compatibility layer for all changed runtime entry points, before debugging higher-level GL/render logic.


