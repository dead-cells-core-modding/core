
using Hashlink;
using ModCore.Storage;
using Serilog;
using Serilog.Core;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ModCore.Native
{
    internal unsafe partial class Native
    {
        public const int STACK_CHUCK_SUM = unchecked((int)0xcececece);

        public nint ASM_low;
        public nint ASM_high;

        private AsmAssembler? assembler;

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

        [StructLayout(LayoutKind.Sequential)]
        public struct NativeThreadLocal
        {
            public nint hl2cs_return_pointers;

            public nint prev_hl_error_ptr;
            public nint hl_throw_ptr;

            public HL_thread_info.EXC_STACK_ARRAY exc_stack_ptrs;
        }

        public NativeThreadLocal* TlsData => (NativeThreadLocal*)GetTlsValue(Data->tls_slot_index);

        public NativeAsmData* Data {
            get;
        } = (NativeAsmData*)NativeMemory.AlignedAlloc(
            (nuint)sizeof(NativeAsmData), 16);

        protected readonly NativeThreadLocal* tls_template = (NativeThreadLocal*)NativeMemory.Alloc(
            (nuint)sizeof(NativeThreadLocal));

        protected virtual void InitializeAsm()
        {
            LoadLibrary(FolderInfo.CurrentNativeRoot.GetFilePath("libtcc"));

            assembler = new();

            *Data = new()
            {
                tls_slot_index = AllocTls()
            };
            var st = GetType();

            var dict = new Dictionary<string, FieldInfo>();

            assembler.DefineGlobalSymbol("ASM_SYM_Begin");

            foreach (var v in st.GetFields(BindingFlags.Instance | BindingFlags.Public))
            {
                if (v.FieldType != typeof(nint) ||
                    !v.Name.StartsWith("asm_", StringComparison.Ordinal))
                {
                    continue;
                }
                var generator = st.GetMethod("Generate_" + v.Name, BindingFlags.Instance | BindingFlags.NonPublic);

                Debug.Assert(generator != null);

                var symName = "SYM_" + v.Name;
                assembler.DefineGlobalSymbol(symName);

                dict.Add(symName, v);

                generator.Invoke(this, [assembler]);
            }
            assembler.DefineGlobalSymbol("ASM_SYM_End");

            assembler.Compiler.OnError += Compiler_OnError;
            assembler.Compile();

            ASM_high = assembler.GetSymbol("ASM_SYM_End");
            ASM_low = assembler.GetSymbol("ASM_SYM_Begin");

            foreach ((var sym, var f) in dict)
            {
                f.SetValue(this, assembler.GetSymbol(sym));
            }

        }

        private void Compiler_OnError( string? obj )
        {
            Debug.WriteLine("[Assembler]" + obj);
            Log.Error("[Assembler]{msg}", obj);
        }

        public nint asm_empty_method;
        protected virtual void Generate_asm_empty_method( AsmAssembler c )
        {
            c.AddLine("ret");
        }
        public nint asm_cs_hl_store_context;
        public nint asm_hl2cs_store_return_ptr;
        public nint asm_hl2cs_throw_exception;
        public nint asm_hook_break_on_trap_Entry;
        public nint asm_custom_longjump;

        /// <summary>
        /// Size, in bytes, of the architecture-specific stub emitted by
        /// <see cref="EmitHlToCsCallbackStub"/>. The current value matches the
        /// x64 backends.
        /// </summary>
        public const int HlToCsCallbackStubSize = 12;

        /// <summary>
        /// Size, in bytes, of the architecture-specific stub emitted by
        /// <see cref="EmitCsToHlCallStub"/>. The current value matches the
        /// x64 backends.
        /// </summary>
        public const int CsToHlCallStubSize = 23;

        /// <summary>
        /// Emits an architecture-specific stub that installs a
        /// Hashlink-to-managed return pointer via <paramref name="storeReturnPtr"/>
        /// and then transfers control to the target stored immediately after the stub.
        /// </summary>
        /// <param name="destination">The buffer that receives the stub.</param>
        /// <param name="storeReturnPtr">The address of <see cref="asm_hl2cs_store_return_ptr"/>.</param>
        public abstract void EmitHlToCsCallbackStub( Span<byte> destination, nint storeReturnPtr );

        /// <summary>
        /// Emits an architecture-specific stub that loads <paramref name="bufferPtr"/>
        /// and jumps into the <see cref="asm_cs_hl_store_context"/> trampoline.
        /// </summary>
        /// <param name="destination">The buffer that receives the stub.</param>
        /// <param name="bufferPtr">The address of the context buffer to push.</param>
        public abstract void EmitCsToHlCallStub( Span<byte> destination, nint bufferPtr );

        protected void Assert( AsmAssembler c )
        {
            var suc = c.CreateLabel();
            c.je(suc);
            c.int3();
            c.Label(ref suc);
        }

        public abstract nint GetCurrentThreadStackBase();
        public abstract void SetTlsValue( int index, nint val );
        public abstract nint GetTlsValue( int index );
        public abstract int AllocTls();
        protected abstract void AsmGetTlsDataPtrRax<T>( AsmAssembler c, ref T offset );
        protected abstract void Generate_asm_hl2cs_throw_exception( AsmAssembler c );
        protected abstract void Generate_asm_hl2cs_store_return_ptr( AsmAssembler c );
        protected abstract void Generate_asm_hook_break_on_trap_Entry( AsmAssembler c );
        protected abstract void Generate_asm_cs_hl_store_context( AsmAssembler c );
        protected abstract void Generate_asm_custom_longjump( AsmAssembler c );
    }
}
