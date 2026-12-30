
using Hashlink;
using System.Runtime.InteropServices;

namespace ModCore.Native
{
    internal unsafe partial class Native
    {
        public const int STACK_CHUCK_SUM = unchecked((int)0xcececece);

        public nint ASM_low;
        public nint ASM_high;

        [StructLayout(LayoutKind.Sequential)]
        public struct NativeAsmData
        {
            // Tls
            public int tls_slot_index;

            // Hook GetProcAddress

            public nint phLibhl;

            // Hook break_on_trap
            public nint trap_magic_number;
            public nint orig_break_on_trap;
            public nint trap_filter;
            public nint return_from_managed;

            // hl2cs helper
            public nint hl_throw;
            public nint capture_current_frame;

            public nint longjmp;
            public nint setjmp;

        }

        /// <summary>
        /// Per-thread state looked up through <see cref="NativeAsmData.tls_slot_index"/>.
        /// The native stubs read <c>hl2cs_return_pointers</c>,
        /// <c>prev_hl_error_ptr</c> and <c>hl_throw_ptr</c> by their sequential
        /// offsets (0, 8, 16), so this field order is part of the stub ABI.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct NativeThreadLocal
        {
            public nint hl2cs_return_pointers;

            public nint prev_hl_error_ptr;
            public nint hl_throw_ptr;

            public HL_thread_info.EXC_STACK_ARRAY exc_stack_ptrs;
        }

        public NativeThreadLocal* TlsData => (NativeThreadLocal*)GetTlsValue(Data->tls_slot_index);

        public NativeAsmData* Data { get; } = (NativeAsmData*)NativeMemory.AlignedAlloc(
            (nuint)sizeof(NativeAsmData), 16);

        /// <summary>
        /// Binds <c>asm_*</c> to the architecture stubs exported by modcorenative
        /// and reserves the TLS slot in <see cref="Data"/>.
        /// </summary>
        protected abstract void InitializeAsm();

        /// <summary>
        /// Binds the architecture-specific stub exports with the supplied symbol prefix
        /// (for example <c>dccm_x64_</c> or <c>dccm_arm64_</c>).
        /// </summary>
        /// <param name="lib">The modcorenative library handle.</param>
        /// <param name="prefix">The exported stub symbol prefix.</param>
        public nint asm_empty_method;
        public nint asm_cs_hl_store_context;
        public nint asm_hl2cs_store_return_ptr;
        public nint asm_hl2cs_throw_exception;
        public nint asm_hook_break_on_trap_Entry;
        public nint asm_custom_longjump;

        protected void LoadStubSymbols( nint lib, string prefix )
        {
            asm_empty_method = NativeLibrary.GetExport(lib, prefix + "empty_method");
            asm_cs_hl_store_context = NativeLibrary.GetExport(lib, prefix + "cs_hl_store_context");
            asm_hl2cs_store_return_ptr = NativeLibrary.GetExport(lib, prefix + "hl2cs_store_return_ptr");
            asm_hl2cs_throw_exception = NativeLibrary.GetExport(lib, prefix + "hl2cs_throw_exception");
            asm_hook_break_on_trap_Entry = NativeLibrary.GetExport(lib, prefix + "break_on_trap_hook");
            asm_custom_longjump = NativeLibrary.GetExport(lib, prefix + "custom_longjump");

            Span<nint> addresses = [asm_empty_method, asm_cs_hl_store_context, asm_hl2cs_store_return_ptr,
                asm_hl2cs_throw_exception, asm_hook_break_on_trap_Entry, asm_custom_longjump];
            long low = long.MaxValue;
            long high = 0;
            foreach (var address in addresses)
            {
                low = Math.Min(low, (long)address);
                high = Math.Max(high, (long)address);
            }
            ASM_low = (nint)low;
            ASM_high = (nint)(high + 0x100);
        }

/// <summary>
        /// Size, in bytes, of the architecture-specific stub emitted by
        /// <see cref="EmitHlToCsCallbackStub"/>. The value matches the
        /// active backend's machine code.
        /// </summary>
#if ARM64
        // stp x29,x30,[sp,#-16]!; movz/movk x16 (storeReturnPtr); blr x16;
        // ldp x29,x30,[sp],#16; ldr x16 (literal); br x16; nop -> 40 bytes.
        public const int HlToCsCallbackStubSize = 40;
#else
        public const int HlToCsCallbackStubSize = 12;
#endif

        /// <summary>
        /// Size, in bytes, of the architecture-specific stub emitted by
        /// <see cref="EmitCsToHlCallStub"/>. The value matches the
        /// active backend's machine code.
        /// </summary>
#if ARM64
        // movz/movk x16 (context slot); ldr x16, [x16]; movz/movk x17 (trampoline); br x17 -> 40 bytes.
        public const int CsToHlCallStubSize = 40;
#else
        // mov rax, slot; push qword [rax]; mov rax, trampoline; jmp rax -> 24 bytes.
        public const int CsToHlCallStubSize = 24;
#endif

        /// <summary>
        /// Emits an architecture-specific stub that installs a
        /// Hashlink-to-managed return pointer via <paramref name="storeReturnPtr"/>
        /// and then transfers control to the target stored immediately after the stub.
        /// </summary>
        /// <param name="destination">The buffer that receives the stub.</param>
        /// <param name="storeReturnPtr">The address of <see cref="asm_hl2cs_store_return_ptr"/>.</param>
        public abstract void EmitHlToCsCallbackStub( Span<byte> destination, nint storeReturnPtr );

        /// <summary>
        /// Emits an architecture-specific stub that loads the per-call context
        /// pointer from <paramref name="contextSlot"/> and jumps into the
        /// <see cref="asm_cs_hl_store_context"/> trampoline.
        /// </summary>
        /// <param name="destination">The buffer that receives the stub.</param>
        /// <param name="contextSlot">The address of the slot that holds the current context pointer.</param>
        public abstract void EmitCsToHlCallStub( Span<byte> destination, nint contextSlot );

        public abstract nint GetCurrentThreadStackBase();
        public abstract void SetTlsValue( int index, nint val );
        public abstract nint GetTlsValue( int index );
        public abstract int AllocTls();
    }
}
