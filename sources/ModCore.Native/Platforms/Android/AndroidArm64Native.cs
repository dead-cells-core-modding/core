#if ANDROID && ARM64
using Hashlink;
using ModCore.Storage;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ModCore.Native
{
    /// <summary>
    /// Native platform backend for Android arm64 (bionic). The bridge stubs are
    /// provided by <c>modcorenative.so</c> (see <c>sources/native/modcorenative/arm64</c>).
    /// </summary>
    [SupportedOSPlatform("android")]
    internal sealed unsafe partial class AndroidArm64Native : Native
    {
        private const int PROT_READ = 0x1;
        private const int PROT_WRITE = 0x2;
        private const int PROT_EXEC = 0x4;

        // aarch64 __NR_gettid.
        private const long SYS_gettid = 178;

        [LibraryImport("libc")]
        private static partial int mprotect( nint addr, nuint len, int prot );

        [LibraryImport("libc")]
        private static partial nint pthread_self();

        [LibraryImport("libc")]
        private static partial int pthread_key_create( int* key, nint destructor );

        [LibraryImport("libc")]
        private static partial int pthread_setspecific( int key, nint value );

        [LibraryImport("libc")]
        private static partial nint pthread_getspecific( int key );

        [LibraryImport("libc")]
        private static partial int pthread_getattr_np( nint thread, nint* attr );

        [LibraryImport("libc")]
        private static partial int pthread_attr_getstack( nint attr, nint* stackaddr, nuint* stacksize );

        [LibraryImport("libc")]
        private static partial int pthread_attr_destroy( nint attr );

        private static readonly Lock _keyLock = new();
        private static readonly Lock _mapsLock = new();

        private static int pthreadKey = -1;
        private static nint syscallPtr;

        // ── Library loading ─────────────────────────────────────────────

        public override bool TryLoadLibrary( string path, out nint handle )
        {
            if (NativeLibrary.TryLoad(path, out handle))
            {
                return true;
            }

            // Native libraries live in the APK's lib/<abi> directory and are
            // addressed by file name (for example "libhl.so").
            var fileName = Path.GetFileName(path);
            if (!fileName.EndsWith(".so", StringComparison.OrdinalIgnoreCase) &&
                NativeLibrary.TryLoad(fileName + ".so", out handle))
            {
                return true;
            }

            // modcorenative is packaged as libmodcorenative.so on Android so
            // that it follows the lib*.so naming the package manager extracts.
            if (!fileName.StartsWith("lib", StringComparison.Ordinal) &&
                NativeLibrary.TryLoad("lib" + fileName + ".so", out handle))
            {
                return true;
            }

            return false;
        }

        public override nint LoadLibrary( string path )
        {
            if (TryLoadLibrary(path, out var handle))
            {
                return handle;
            }
            var fileName = Path.GetFileName(path);
            try
            {
                return NativeLibrary.Load(fileName + ".so");
            }
            catch (DllNotFoundException) when (!fileName.StartsWith("lib", StringComparison.Ordinal))
            {
                return NativeLibrary.Load("lib" + fileName + ".so");
            }
        }

        // ── TLS ─────────────────────────────────────────────────────────

        private static void AllocPthreadKey()
        {
            lock (_keyLock)
            {
                if (pthreadKey >= 0)
                {
                    return;
                }

                int key = 0;
                var rc = pthread_key_create(&key, 0);
                if (rc != 0)
                {
                    throw new InvalidOperationException($"pthread_key_create failed: {rc}");
                }

                pthreadKey = key;
            }
        }

        public override int AllocTls()
        {
            AllocPthreadKey();
            return pthreadKey;
        }

        public override nint GetTlsValue( int index )
        {
            return pthread_getspecific(index);
        }

        public override void SetTlsValue( int index, nint val )
        {
            pthread_setspecific(index, val);
        }

        // ── Bridge stub setup ───────────────────────────────────────────

        protected override void InitializeAsm()
        {
            var lib = LoadLibrary("modcorenative");

            var configure = (delegate* unmanaged< nint, nint, nint, nint, nint, nuint, void >)NativeLibrary.GetExport(
                lib, "dccm_arm64_configure");

            LoadStubSymbols(lib, "dccm_arm64_");

            *Data = new()
            {
                tls_slot_index = AllocTls()
            };

            if (!NativeLibrary.TryLoad("libc.so", out var libc))
            {
                libc = NativeLibrary.Load("libc");
            }
            var pthreadGetspecific = NativeLibrary.GetExport(libc, "pthread_getspecific");

            configure(
                (nint)Data,
                (nint)(&Data->orig_break_on_trap),
                (nint)(&Data->trap_filter),
                (nint)(&Data->return_from_managed),
                pthreadGetspecific,
                (nuint)Data->tls_slot_index);
        }

        // The AArch64 JIT does not have the x64-only internals (align_function,
        // emit_jump_dyn) and its frames are not x64 frame chains.
        protected override void InitializeJitHooks()
        {
        }

        protected override bool SupportsX64JitFrameLayout => false;

        // ── Memory page protection ──────────────────────────────────────

        private static readonly Dictionary<nint, int> _pageProtCache = [];

        public override void MakePageWritable( nint ptr, out int old )
        {
            nint pageStart = ptr & ~(Environment.SystemPageSize - 1);
            lock (_pageProtCache)
            {
                if (!_pageProtCache.TryGetValue(pageStart, out old))
                {
                    old = PROT_READ | PROT_EXEC;
                }
            }

            // Android denies making page mappings executable at runtime (execmod).
            // The caller only needs write access while patching; restore the original
            // protection through RestorePageProtect.
            mprotect(pageStart, (nuint)Environment.SystemPageSize, PROT_READ | PROT_WRITE);
        }

        public override void RestorePageProtect( nint ptr, int val )
        {
            nint pageStart = ptr & ~(Environment.SystemPageSize - 1);
            mprotect(pageStart, (nuint)Environment.SystemPageSize, val);

            lock (_pageProtCache)
            {
                _pageProtCache[pageStart] = val;
            }
        }

        // ── Stack helpers ───────────────────────────────────────────────

        public override nint GetCurrentThreadStackBase()
        {
            nint* attr = stackalloc nint[8];
            if (pthread_getattr_np(pthread_self(), (nint*)attr) != 0)
            {
                return 0;
            }

            try
            {
                nint stackAddr = 0;
                nuint stackSize = 0;
                if (pthread_attr_getstack((nint)attr, &stackAddr, &stackSize) != 0)
                {
                    return 0;
                }
                return stackAddr + (nint)stackSize;
            }
            finally
            {
                pthread_attr_destroy((nint)attr);
            }
        }

        private static int GetCurrentThreadId()
        {
            if (syscallPtr == 0)
            {
                if (!NativeLibrary.TryLoad("libc.so", out var libc))
                {
                    libc = NativeLibrary.Load("libc");
                }
                syscallPtr = NativeLibrary.GetExport(libc, "syscall");
            }

            var syscall = (delegate* unmanaged< long, long >)syscallPtr;
            return (int)syscall(SYS_gettid);
        }

        public override void FixThreadCurrentStackFrame( HL_thread_info* t )
        {
            int myTid = GetCurrentThreadId();
            if (t->thread_id == myTid)
            {
                t->stack_cur = &t;
                return;
            }

            nint approxStack = ReadThreadStartStack(t->thread_id);
            if (approxStack != 0)
            {
                t->stack_cur = (void*)approxStack;
            }
            else
            {
                t->stack_cur = (void*)GetCurrentThreadStackBase();
            }
        }

        /// <summary>
        /// Reads the startstack field from <c>/proc/self/task/&lt;tid&gt;/stat</c>.
        /// Returns 0 when the thread cannot be inspected.
        /// </summary>
        private static nint ReadThreadStartStack( int tid )
        {
            try
            {
                string stat = File.ReadAllText($"/proc/self/task/{tid}/stat");
                int closeParen = stat.LastIndexOf(')');
                if (closeParen < 0)
                {
                    return 0;
                }

                var tail = stat.AsSpan(closeParen + 2);
                int field = 0;
                int start = 0;
                for (int i = 0; i < tail.Length; i++)
                {
                    if (tail[i] != ' ')
                    {
                        continue;
                    }

                    if (field == 25) // field 28 of stat (startstack)
                    {
                        return nint.Parse(tail[start..i]);
                    }

                    field++;
                    start = i + 1;
                }
            }
            catch
            {
            }
            return 0;
        }

        // ── Pointer validity ────────────────────────────────────────────

        private static (nint start, nint end)[]? _cachedMaps;
        private static int _mapsCachedOnThread = -1;

        public override bool IsBadReadPtr( nint ptr )
        {
            return IsBadPtr(ptr);
        }

        public override bool IsBadPtr( nint ptr )
        {
            if (ptr == 0)
            {
                return true;
            }

            int tid = GetCurrentThreadId();
            bool refresh;
            lock (_mapsLock)
            {
                refresh = _cachedMaps == null || _mapsCachedOnThread != tid;
            }

            if (refresh)
            {
                try
                {
                    var lines = File.ReadAllLines("/proc/self/maps");
                    var list = new List<(nint, nint)>(lines.Length);
                    foreach (var line in lines)
                    {
                        int dash = line.IndexOf('-');
                        int space = line.IndexOf(' ');
                        if (dash < 0 || space < 0)
                        {
                            continue;
                        }

                        nint s = (nint)long.Parse(line.AsSpan(0, dash),
                                                   System.Globalization.NumberStyles.HexNumber);
                        nint e = (nint)long.Parse(line.AsSpan(dash + 1, space - dash - 1),
                                                   System.Globalization.NumberStyles.HexNumber);
                        list.Add((s, e));
                    }

                    lock (_mapsLock)
                    {
                        _cachedMaps = [.. list];
                        _mapsCachedOnThread = tid;
                    }
                }
                catch
                {
                    return false;
                }
            }

            (nint start, nint end)[] maps;
            lock (_mapsLock)
            {
                maps = _cachedMaps!;
            }

            foreach (var (s, e) in maps)
            {
                if (ptr >= s && ptr < e)
                {
                    return false;
                }
            }
            return true;
        }

        // ── HL boot data extraction ─────────────────────────────────────

        public override ReadOnlySpan<byte> GetHlbootDataFromExe( string exePath )
        {
            throw new NotImplementedException();
        }

        // ── Raw callback stub emitters ──────────────────────────────────

        private static void WriteInstruction( Span<byte> destination, uint instruction )
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination, instruction);
        }

        private static void WriteLoadImm64( Span<byte> destination, int register, ulong value )
        {
            WriteInstruction(destination,
                0xD2800000u | ((uint)(value & 0xFFFF) << 5) | (uint)register);
            WriteInstruction(destination[4..],
                0xF2800000u | (1u << 21) | ((uint)((value >> 16) & 0xFFFF) << 5) | (uint)register);
            WriteInstruction(destination[8..],
                0xF2800000u | (2u << 21) | ((uint)((value >> 32) & 0xFFFF) << 5) | (uint)register);
            WriteInstruction(destination[12..],
                0xF2800000u | (3u << 21) | ((uint)((value >> 48) & 0xFFFF) << 5) | (uint)register);
        }

        public override void EmitHlToCsCallbackStub( Span<byte> destination, nint storeReturnPtr )
        {
            // stp x29, x30, [sp, #-16]!      ; keep the Hashlink FP/LR slot
            // movz/movk x16, storeReturnPtr  ; record address of the saved LR slot
            // blr x16
            // ldr x16, [pc, #16]             ; literal at stub + 40
            // blr x16                        ; invoke the managed callback
            // ldp x29, x30, [sp], #16        ; reload the possibly rewritten LR
            // ret                            ; Hashlink return or throw trampoline
            // [stub + 40] .quad realTarget
            WriteInstruction(destination, 0xA9BF7BFD);
            WriteLoadImm64(destination[4..], 16, (ulong)storeReturnPtr);
            WriteInstruction(destination[20..], 0xD63F0200); // blr x16
            WriteInstruction(destination[24..], 0x58000090); // ldr x16, [pc, #16]
            WriteInstruction(destination[28..], 0xD63F0200); // blr x16
            WriteInstruction(destination[32..], 0xA8C17BFD); // ldp x29, x30, [sp], #16
            WriteInstruction(destination[36..], 0xD65F03C0); // ret
            // The managed callback target is stored at destination[40] (HlCallback.realTarget).
        }

        public override void EmitCsToHlCallStub( Span<byte> destination, nint contextSlot )
        {
            // movz/movk x16, contextSlot ; ldr x16, [x16] ; movz/movk x17, asm_cs_hl_store_context ; br x17
            WriteLoadImm64(destination, 16, (ulong)contextSlot);
            WriteInstruction(destination[16..], 0xF9400210); // ldr x16, [x16]
            WriteLoadImm64(destination[20..], 17, (ulong)asm_cs_hl_store_context);
            WriteInstruction(destination[36..], 0xD61F0220); // br x17
        }

    }
}
#endif
