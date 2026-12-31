/*
 * AArch64 (Android arm64-v8a) bridge stubs for ModCore.Native.
 *
 * These stubs replace the x86-64 trampolines that the managed backend
 * (Platforms/Android/AndroidArm64Native.cs) previously generated with TinyCC.
 * They are ordinary AAPCS64 code and only use x16/x17 and the caller-saved
 * temporary registers as scratch, preserving the Hashlink argument registers
 * (x0-x7) wherever they are observable by the managed side.
 *
 * The cs->hl context layout written by dccm_arm64_cs_hl_store_context and
 * restored by dccm_arm64_break_on_trap_hook is private to this file; the
 * managed side only passes around the context top (AsmHelperContext.buffer) and
 * the saved stack pointer (AsmHelperContext.stack_area).
 *
 * Context layout, relative to the context top stored in AsmHelperContext.buffer:
 *   -8   x30 (return address into the managed caller)
 *   -16  x29 (frame pointer)
 *   -32  x19, x20
 *   -48  x21, x22
 *   -64  x23, x24
 *   -80  x25, x26
 *   -96  x27, x28
 *   -112 x18, saved SP
 *   -128 d8,  d9
 *   -144 d10, d11
 *   -160 d12, d13
 *   -176 d14, d15
 *   -184 checksum
 *   -192 checksum
 */
#if defined(__aarch64__) && defined(__ANDROID__)

	.text

#define CFG_DATA        0
#define CFG_ORIG        8
#define CFG_TRAP        16
#define CFG_RET         24
#define CFG_GETSPECIFIC 32
#define CFG_TLSKEY      40

/* NativeThreadLocal field offsets (ModCore.Native/Native.asm.cs). */
#define TLS_RETURN_PTR  0
#define TLS_PREV_ERR    8
#define TLS_THROW_PTR   16

.macro LOAD_CFG reg
	adrp \reg, dccm_arm64_config
	add  \reg, \reg, :lo12:dccm_arm64_config
.endm

/* ------------------------------------------------------------------ */
/* void dccm_arm64_empty_method(void)                                  */
/* ------------------------------------------------------------------ */
	.global dccm_arm64_empty_method
	.type dccm_arm64_empty_method, %function
dccm_arm64_empty_method:
	ret
	.size dccm_arm64_empty_method, .-dccm_arm64_empty_method

/* Not used on Android; the custom longjmp path is Windows-only. */
	.global dccm_arm64_custom_longjump
	.type dccm_arm64_custom_longjump, %function
dccm_arm64_custom_longjump:
	brk #0
	.size dccm_arm64_custom_longjump, .-dccm_arm64_custom_longjump

/* ------------------------------------------------------------------ */
/* cs -> hl context switch                                             */
/*                                                                     */
/* Entered with x16 = AsmHelperContext* and the Hashlink arguments */
/* already in x0-x7.  x30 still holds the return address into managed  */
/* code.  Saves the callee-saved register set, then enters the target  */
/* stored at AsmHelperContext.target.                                  */
/* ------------------------------------------------------------------ */
	.global dccm_arm64_cs_hl_store_context
	.type dccm_arm64_cs_hl_store_context, %function
dccm_arm64_cs_hl_store_context:
	ldr  x17, [x16]              /* context top */
	stp  x30, x29, [x17, #-16]
	stp  x19, x20, [x17, #-32]
	stp  x21, x22, [x17, #-48]
	stp  x23, x24, [x17, #-64]
	stp  x25, x26, [x17, #-80]
	stp  x27, x28, [x17, #-96]
	add  x30, sp, #0             /* x30 was saved above; reuse as SP temp */
	stp  x18, x30, [x17, #-112]
	stp  d8,  d9,  [x17, #-128]
	stp  d10, d11, [x17, #-144]
	stp  d12, d13, [x17, #-160]
	stp  d14, d15, [x17, #-176]
	movz x30, #0xcece
	movk x30, #0xcece, lsl #16
	movk x30, #0xcece, lsl #32
	movk x30, #0xcece, lsl #48
	str  x30, [x17, #-184]
	str  x30, [x17, #-192]
	sub  x17, x17, #192
	str  x17, [x16, #16]         /* AsmHelperContext.stack_area = saved context SP */
	ldr  x30, [x17, #176]        /* restore the managed return address (saved at context top - 16) */
	ldr  x17, [x16, #8]          /* AsmHelperContext.target */
	br   x17
	.size dccm_arm64_cs_hl_store_context, .-dccm_arm64_cs_hl_store_context

/* ------------------------------------------------------------------ */
/* hl -> cs return-pointer bookkeeping                                 */
/*                                                                     */
/* Called through `blr` from EmitHlToCsCallbackStub.  Records the      */
/* address of the saved Hashlink LR slot in the per-thread return-      */
/* pointer buffer.  The callback stub calls the managed target, then   */
/* reloads x30 from this slot before returning to Hashlink, so a       */
/* managed exception can replace the slot with the throw trampoline.   */
/* x0-x7 are preserved for the managed callback.                       */
/* ------------------------------------------------------------------ */
	.global dccm_arm64_hl2cs_store_return_ptr
	.type dccm_arm64_hl2cs_store_return_ptr, %function
dccm_arm64_hl2cs_store_return_ptr:
	stp  x29, x30, [sp, #-80]!
	stp  x0, x1, [sp, #16]
	stp  x2, x3, [sp, #32]
	stp  x4, x5, [sp, #48]
	stp  x6, x7, [sp, #64]
	LOAD_CFG x9
	ldr  x0, [x9, #CFG_TLSKEY]
	ldr  x10, [x9, #CFG_GETSPECIFIC]
	blr  x10                     /* x0 = pthread_getspecific(key) */
	cbz  x0, 1f
	ldr  x1, [x0, #TLS_RETURN_PTR]
	cbz  x1, 1f
	ldr  x2, [x1]
	cmp  x2, #1
	b.eq 1f
	add  x9, sp, #88             /* address of the Hashlink LR slot saved by the callback stub */
	str  x9, [x1]
	add  x1, x1, #8
	str  x1, [x0, #TLS_RETURN_PTR]
1:
	ldp  x6, x7, [sp, #64]
	ldp  x4, x5, [sp, #48]
	ldp  x2, x3, [sp, #32]
	ldp  x0, x1, [sp, #16]
	ldp  x29, x30, [sp], #80
	ret
	.size dccm_arm64_hl2cs_store_return_ptr, .-dccm_arm64_hl2cs_store_return_ptr

/* ------------------------------------------------------------------ */
/* hl -> cs exception throw                                            */
/*                                                                     */
/* Installed as a return address (x30).  Loads the pending error object */
/* from TLS into x0 and tail-calls hl_throw/hl_rethrow.                */
/* ------------------------------------------------------------------ */
	.global dccm_arm64_hl2cs_throw_exception
	.type dccm_arm64_hl2cs_throw_exception, %function
dccm_arm64_hl2cs_throw_exception:
	LOAD_CFG x16
	ldr  x0, [x16, #CFG_TLSKEY]
	ldr  x9, [x16, #CFG_GETSPECIFIC]
	blr  x9                      /* x0 = TlsData */
	ldr  x9, [x0, #TLS_THROW_PTR]
	ldr  x0, [x0, #TLS_PREV_ERR]
	br   x9
	.size dccm_arm64_hl2cs_throw_exception, .-dccm_arm64_hl2cs_throw_exception

/* ------------------------------------------------------------------ */
/* break_on_trap hook entry                                            */
/*                                                                     */
/* bool hook(hl_thread_info* t, hl_trap_ctx* trap, vdynamic* v)         */
/*                                                                     */
/* Runs the original break_on_trap and then the managed trap filter.   */
/* A non-null filter result restores the managed context saved by      */
/* dccm_arm64_cs_hl_store_context and re-enters managed code through   */
/* NativeAsmData.return_from_managed.                                  */
/* ------------------------------------------------------------------ */
	.global dccm_arm64_break_on_trap_hook
	.type dccm_arm64_break_on_trap_hook, %function
dccm_arm64_break_on_trap_hook:
	stp  x29, x30, [sp, #-48]!
	mov  x29, sp
	stp  x19, x20, [sp, #16]
	stp  x21, x22, [sp, #32]
	mov  x19, x0
	mov  x20, x1
	mov  x21, x2
	LOAD_CFG x9
	ldr  x9, [x9, #CFG_ORIG]
	ldr  x9, [x9]
	blr  x9                      /* orig_break_on_trap(t, trap, v) */
	mov  x0, x19
	mov  x1, x20
	mov  x2, x21
	LOAD_CFG x9
	ldr  x9, [x9, #CFG_TRAP]
	ldr  x9, [x9]
	blr  x9                      /* trap_filter(t, trap, v) */
	cbz  x0, 2f
	ldr  x16, [x0]               /* context top */
	ldp  x18, x30, [x16, #-112]  /* x18, saved managed SP */
	mov  sp, x30
	ldp  x30, x29, [x16, #-16]
	ldp  x19, x20, [x16, #-32]
	ldp  x21, x22, [x16, #-48]
	ldp  x23, x24, [x16, #-64]
	ldp  x25, x26, [x16, #-80]
	ldp  x27, x28, [x16, #-96]
	ldp  d8,  d9,  [x16, #-128]
	ldp  d10, d11, [x16, #-144]
	ldp  d12, d13, [x16, #-160]
	ldp  d14, d15, [x16, #-176]
	LOAD_CFG x16
	ldr  x16, [x16, #CFG_RET]
	ldr  x16, [x16]
	br   x16
2:
	mov  w0, #0
	ldp  x21, x22, [sp, #32]
	ldp  x19, x20, [sp, #16]
	ldp  x29, x30, [sp], #48
	ret
	.size dccm_arm64_break_on_trap_hook, .-dccm_arm64_break_on_trap_hook

	.section .note.GNU-stack,"",%progbits

#endif
