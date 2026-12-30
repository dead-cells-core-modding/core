; x86-64 bridge stubs for ModCore.Native, assembled by NASM.
;
; One source covers both x64 platforms:
;   nasm -f elf64  -> Linux  (System V AMD64 ABI)
;   nasm -f win64  -> Windows (MS x64 ABI)
; The AArch64 (Android) stubs live in arm64/stubs.S because NASM does not
; support AArch64.
;
; These replace the stubs that the x64 backends previously generated at runtime
; with TinyCC. Runtime addresses (pthread_getspecific, the pthread key / TEB TLS
; slot index and the NativeAsmData field slots) are read from dccm_x64_config,
; filled in by dccm_x64_configure.

bits 64
default rel

extern dccm_x64_config

%ifidn __OUTPUT_FORMAT__, win64
global dccm_x64_empty_method
global dccm_x64_cs_hl_store_context
global dccm_x64_hl2cs_store_return_ptr
global dccm_x64_hl2cs_throw_exception
global dccm_x64_break_on_trap_hook
global dccm_x64_custom_longjump
%else
global dccm_x64_empty_method:function
global dccm_x64_cs_hl_store_context:function
global dccm_x64_hl2cs_store_return_ptr:function
global dccm_x64_hl2cs_throw_exception:function
global dccm_x64_break_on_trap_hook:function
global dccm_x64_custom_longjump:function
%endif

%ifidn __OUTPUT_FORMAT__, win64
    %define WIN64 1
%else
    %define WIN64 0
%endif

%define CFG_DATA        0
%define CFG_ORIG        8
%define CFG_TRAP        16
%define CFG_RET         24
%define CFG_GETSPECIFIC 32
%define CFG_TLSKEY      40

; NativeThreadLocal field offsets (ModCore.Native/Native.asm.cs).
%define TLS_RETURN_PTR  0
%define TLS_PREV_ERR    8
%define TLS_THROW_PTR   16

; Loads TlsData + offset into rax while preserving the argument registers that
; the Hashlink callback convention may rely on.
%macro DCCM_TLS_LOAD 1
%if WIN64
    push rcx
    lea r11, [dccm_x64_config]
    mov r11, [r11 + CFG_DATA]               ; NativeAsmData*
    mov r11d, dword [r11]                   ; tls_slot_index
    cmp r11d, 0x40
    jb %%small
    mov rax, [gs:0x1780]
    mov rax, [rax + r11*8 - 512]
    jmp %%loaded
%%small:
    mov rax, [gs:r11*8 + 0x1480]
%%loaded:
    lea rax, [rax + %1]
    pop rcx
%else
    push r12
    push rcx
    push rdx
    push rsi
    push rdi
    mov r12, rsp
    and rsp, -16
    lea r11, [dccm_x64_config]
    mov edi, dword [r11 + CFG_TLSKEY]
    mov rax, [r11 + CFG_GETSPECIFIC]
    call rax
    mov rsp, r12
    lea rax, [rax + %1]
    pop rdi
    pop rsi
    pop rdx
    pop rcx
    pop r12
%endif
%endmacro

section .text

; ------------------------------------------------------------------
; void dccm_x64_empty_method(void)
; ------------------------------------------------------------------
dccm_x64_empty_method:
    ret

; ------------------------------------------------------------------
; cs -> hl context switch. Entered through the EmitCsToHlCallStub code,
; which pushes the current call's AsmHelperContext pointer and jumps here.
; ------------------------------------------------------------------
dccm_x64_cs_hl_store_context:
    pop r11                     ; AsmHelperContext* for this call
    mov r10, [rsp]              ; return IP
    mov rax, rsp                ; original stack pointer
    mov rsp, [r11]              ; switch to the register store buffer
    push r10
    mov r10, -825307442         ; STACK_CHUCK_SUM
    push r10
    push rax
    push r10
    push rbx
    push rbp
    push rdi
    push rsi
    push r12
    push r13
    push r14
    push r15
    push r10
    mov [r11 + 16], rsp         ; AsmHelperContext.stack_area
    mov rsp, rax
    jmp qword [r11 + 8]         ; AsmHelperContext.target

; ------------------------------------------------------------------
; hl -> cs return-pointer bookkeeping. Entered through the emitted
; callback stub (`call storeReturnPtr`); pop rax; jmp [rax] turns the
; stub's return address (which holds the callback target) into a jump.
; ------------------------------------------------------------------
dccm_x64_hl2cs_store_return_ptr:
    DCCM_TLS_LOAD TLS_RETURN_PTR
    cmp rax, 0x1000
    jl .done
    mov r11, [rax]
    test r11, r11
    jz .done
    mov r10, [r11]
    cmp r10, 1
    je .done
    lea r10, [rsp + 8]
    mov [r11], r10
    add r11, 8
    mov [rax], r11
.done:
    pop rax
    jmp qword [rax]

; ------------------------------------------------------------------
; hl -> cs exception throw
; ------------------------------------------------------------------
dccm_x64_hl2cs_throw_exception:
    DCCM_TLS_LOAD TLS_PREV_ERR
%if WIN64
    mov rcx, [rax]
    mov r11, 0
    mov [rax], r11
%else
    mov rdi, [rax]
%endif
    sub rsp, 56
    DCCM_TLS_LOAD TLS_THROW_PTR
    jmp qword [rax]

; ------------------------------------------------------------------
; break_on_trap hook entry
; ------------------------------------------------------------------
dccm_x64_break_on_trap_hook:
%if WIN64
    push rcx
    push rdx
    push r8
    push r9
    sub rsp, 40
%else
    push rdi
    push rsi
    push rdx
    push rcx
    push r8
    push r9
    sub rsp, 8
%endif
    lea r11, [dccm_x64_config]
    mov rax, [r11 + CFG_ORIG]
    mov r11, [rax]
    call r11
%if WIN64
    add rsp, 40
    pop r9
    pop r8
    pop rdx
    pop rcx
    sub rsp, 40
%else
    add rsp, 8
    pop r9
    pop r8
    pop rcx
    pop rdx
    pop rsi
    pop rdi
    sub rsp, 8
%endif
    lea r11, [dccm_x64_config]
    mov rax, [r11 + CFG_TRAP]
    mov r11, [rax]
    call r11
%if WIN64
    add rsp, 40
%else
    add rsp, 8
%endif
    cmp rax, 0xff
    jl .fallback
    mov rsp, [rax + 16]
    pop r10
    cmp r10, -825307442
    je .ok1
    int3
.ok1:
    pop r15
    pop r14
    pop r13
    pop r12
    pop rsi
    pop rdi
    pop rbp
    pop rbx
    pop r10
    cmp r10, -825307442
    je .ok2
    int3
.ok2:
    pop rax
    pop r10
    cmp r10, -825307442
    je .ok3
    int3
.ok3:
    pop r11
    mov rsp, rax
    mov [rsp], r11              ; fix the return address
    lea r11, [dccm_x64_config]
    mov rax, [r11 + CFG_RET]
    mov rax, [rax]
    jmp rax
.fallback:
    xor eax, eax
    ret

; ------------------------------------------------------------------
; custom longjmp for the Hashlink VM on Windows x64
; rcx = jmp_buf, rdx = return value.
; ------------------------------------------------------------------
dccm_x64_custom_longjump:
%if WIN64
    mov rax, rdx
    mov rdx, [rcx + 0x00]
    mov rbx, [rcx + 0x08]
    mov rsp, [rcx + 0x10]
    mov rbp, [rcx + 0x18]
    mov rsi, [rcx + 0x20]
    mov rdi, [rcx + 0x28]
    mov r12, [rcx + 0x30]
    mov r13, [rcx + 0x38]
    mov r14, [rcx + 0x40]
    mov r15, [rcx + 0x48]
    ldmxcsr [rcx + 0x58]
    fldcw [rcx + 0x5C]
    movsd xmm6, [rcx + 0x60]
    movsd xmm7, [rcx + 0x70]
    movsd xmm8, [rcx + 0x80]
    movsd xmm9, [rcx + 0x90]
    movsd xmm10, [rcx + 0xA0]
    movsd xmm11, [rcx + 0xB0]
    movsd xmm12, [rcx + 0xC0]
    movsd xmm13, [rcx + 0xD0]
    movsd xmm14, [rcx + 0xE0]
    movsd xmm15, [rcx + 0xF0]
    push qword [rcx + 0x50]
    ret
%else
    int3
%endif

%if !WIN64
section .note.GNU-stack noalloc noexec nowrite progbits
%endif
