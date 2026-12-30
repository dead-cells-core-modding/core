#if X64
using Hashlink;
using ModCore.Storage;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ModCore.Native
{
    [SupportedOSPlatform("linux")]
    internal unsafe partial class LinuxX64Native : Native
    {
        // ── mprotect constants ──────────────────────────────────────────
        private const int PROT_READ = 0x1;
        private const int PROT_WRITE = 0x2;
        private const int PROT_EXEC = 0x4;
        private const int PROT_NONE = 0x0;

        // ── syscall numbers (x86_64) ────────────────────────────────────
        private const long SYS_gettid = 186;

        // ── LibraryImport declarations ──────────────────────────────────
        //  Replace explicit NativeLibrary.GetExport + delegate* calls with
        //  source-generated P/Invoke thunks (.NET 7+).

        [LibraryImport("libc.so")]
        private static partial int mprotect( nint addr, nuint len, int prot );

        [LibraryImport("libc.so")]
        private static partial nint pthread_self();

        [LibraryImport("libc.so")]
        private static partial int pthread_key_create( int* key, nint destructor );

        [LibraryImport("libc.so")]
        private static partial int pthread_setspecific( int key, nint value );

        [LibraryImport("libc.so")]
        private static partial int pthread_getattr_np( nint* thread, nint* attr );

        [LibraryImport("libc.so")]
        private static partial int pthread_attr_getstack( nint attr, nint* stackaddr, nuint* stacksize );

        [LibraryImport("libc.so")]
        private static partial int pthread_attr_destroy( nint attr );

        // ── Statically-resolved native symbols ──────────────────────────
        // Stored via NativeMemory.Alloc so generated asm can reference them
        // by absolute address without fighting .NET static-field indirection.
        private static readonly nint* _pthreadGetspecificPtr;
        private static readonly int* _pthreadKeyPtr;
        private static readonly nint* _syscallPtr;

        // Dedicated lock objects (pointers aren't reference types in C#).
        private static readonly Lock _keyLock = new();
        private static readonly Lock _mapsLock = new();

        static LinuxX64Native()
        {
            if (!NativeLibrary.TryLoad("libc.so", out nint libc))
            {
                libc = NativeLibrary.Load("libc.so.6");
            }

            _pthreadGetspecificPtr = (nint*)NativeMemory.Alloc((nuint)sizeof(nint));
            *_pthreadGetspecificPtr = NativeLibrary.GetExport(libc, "pthread_getspecific");

            _syscallPtr = (nint*)NativeMemory.Alloc((nuint)sizeof(nint));
            *_syscallPtr = NativeLibrary.GetExport(libc, "syscall");

            _pthreadKeyPtr = (int*)NativeMemory.Alloc((nuint)sizeof(int));
            *_pthreadKeyPtr = -1;
        }

        // ── Library loading ─────────────────────────────────────────────

        public override bool TryLoadLibrary( string path, out nint handle )
        {
            if ("libhl".Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase))
            {
                if (NativeLibrary.TryLoad(path + ".so", out handle))
                {
                    return true;
                }
            }
            if (NativeLibrary.TryLoad(path, out handle))
            {
                return true;
            }

            if (NativeLibrary.TryLoad(path + ".so", out handle))
            {
                return true;
            }

            if (NativeLibrary.TryLoad(FolderInfo.CurrentNativeRoot.GetFilePath(path), out handle))
            {
                return true;
            }

            if (NativeLibrary.TryLoad(FolderInfo.CurrentNativeRoot.GetFilePath(path + ".so"), out handle))
            {
                return true;
            }

            return false;
        }

        // ── Native hooks ─────────────────────────────────────────────────

        protected override void InitializeAsm()
        {
            var lib = LoadLibrary("modcorenative");
            LoadStubSymbols(lib, "dccm_x64_");

            *Data = new()
            {
                tls_slot_index = AllocTls()
            };

            if (!NativeLibrary.TryLoad("libc.so", out var libc))
            {
                libc = NativeLibrary.Load("libc.so.6");
            }
            var pthreadGetspecific = NativeLibrary.GetExport(libc, "pthread_getspecific");

            var configure = (delegate* unmanaged< nint, nint, nint, nint, nint, nuint, void >)NativeLibrary.GetExport(
                lib, "dccm_x64_configure");
            configure(
                (nint)Data,
                (nint)(&Data->orig_break_on_trap),
                (nint)(&Data->trap_filter),
                (nint)(&Data->return_from_managed),
                pthreadGetspecific,
                (nuint)Data->tls_slot_index);
        }

        /// <summary>Suppress default Hashlink throw handling — we manage it ourselves.</summary>
        [UnmanagedCallersOnly]
        private static int Hook_throw_handler( int code ) => 0;

        protected override void InitializeNativeHooks()
        {
            base.InitializeNativeHooks();
        }

        // ── TLS (pthread_key) ───────────────────────────────────────────

        private static void AllocPthreadKey()
        {
            lock (_keyLock)
            {
                if (*_pthreadKeyPtr >= 0)
                {
                    return;
                }

                int key = 0;
                int rc = pthread_key_create(&key, 0);
                if (rc != 0)
                {
                    throw new InvalidOperationException($"pthread_key_create failed: {rc}");
                }

                *_pthreadKeyPtr = key;
            }
        }

        public override int AllocTls()
        {
            if (*_pthreadKeyPtr < 0)
            {
                AllocPthreadKey();
            }

            return *_pthreadKeyPtr;
        }

        public override nint GetTlsValue( int index )
        {
            var fn = (delegate* unmanaged< int, nint >)*_pthreadGetspecificPtr;
            return fn(index);
        }

        public override void SetTlsValue( int index, nint val )
        {
            pthread_setspecific(index, val);
        }

        // ── Memory page protection ──────────────────────────────────────
        //  Cache the original protection per page so RestorePageProtect
        //  can put it back.  mprotect() itself does not return the old
        //  value, so we derive a reasonable default when the cache misses.

        private static readonly Dictionary<nint, int> _pageProtCache = [];

        public override void MakePageWritable( nint ptr, out int old )
        {
            nint pageStart = ptr & ~(Environment.SystemPageSize - 1);
            lock (_pageProtCache)
            {
                if (!_pageProtCache.TryGetValue(pageStart, out old))
                {
                    // Default assumption for JIT code pages: R + X
                    old = PROT_READ | PROT_EXEC;
                }
            }

            mprotect(pageStart, (nuint)Environment.SystemPageSize,
                     PROT_READ | PROT_WRITE | PROT_EXEC);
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
            return 0;
        }

        public override void FixThreadCurrentStackFrame( HL_thread_info* t )
        {
            if (!Environment.Is64BitProcess)
            {
                throw new PlatformNotSupportedException("FixThreadCurrentStackFrame requires a 64-bit process.");
            }

            // Current thread: simple self-reference.
            int myTid = GetCurrentThreadId();
            if (t->thread_id == myTid)
            {
                t->stack_cur = &t;
                return;
            }

            // Remote thread: use pthread_getattr_np to get its stack range,
            // then set stack_cur to a conservative (high) address within it.
            //
            // On Linux t->thread_id is typically the kernel TID (gettid()),
            // NOT a pthread_t, so we cannot directly call pthread_getattr_np.
            // As a fallback we approximate via /proc/self/task/<tid>/stat
            // to read the kernel-reported stack pointer (field 28: kstkesp).
            nint approxStack = ReadThreadKstkEsp(t->thread_id);
            if (approxStack != 0)
            {
                t->stack_cur = (void*)approxStack;
            }
            else
            {
                // Last resort: mark the whole stack range valid.
                t->stack_cur = (void*)GetCurrentThreadStackBase();
            }
        }

        /// <summary>
        /// Read the 28th field (kstkesp — kernel-reported userland stack
        /// pointer) from /proc/self/task/<tid>/stat.  Returns 0 on failure.
        /// </summary>
        private static nint ReadThreadKstkEsp( int tid )
        {
            try
            {
                string stat = File.ReadAllText($"/proc/self/task/{tid}/stat");
                // Fields are space-separated.  Field 2 (comm) may contain
                // spaces inside parentheses, so parse from the right.
                int closeParen = stat.LastIndexOf(')');
                if (closeParen < 0)
                {
                    return 0;
                }
                // After ") " there are 25 more fields; we want the 28th
                // overall = (28 - 2 - 1) = 25th after the closing paren.
                var tail = stat.AsSpan(closeParen + 2); // skip ") "
                int field = 0;
                int start = 0;
                for (int i = 0; i < tail.Length; i++)
                {
                    if (tail[i] == ' ')
                    {
                        if (field == 25) // kstkesp is field 28 (0-indexed: 27)
                        {
                            return nint.Parse(tail[start..i]);
                        }
                        field++;
                        start = i + 1;
                    }
                }
            }
            catch { }
            return 0;
        }

        /// <summary>
        /// Get the kernel TID for the calling thread.
        /// </summary>
        protected static int GetCurrentThreadId()
        {
            var syscall = (delegate* unmanaged< long, nint >)*_syscallPtr;
            return (int)syscall(SYS_gettid);
        }

        // ── Pointer validity ────────────────────────────────────────────

        // Cached /proc/self/maps snapshot for fast IsBadPtr checks.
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
                catch { return false; } // conservative: assume valid
            }

            (nint start, nint end)[] maps;
            lock (_mapsLock)
            { maps = _cachedMaps!; }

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
        //
        //  On Linux hlboot.dat is typically baked into the ELF via objcopy
        //  as a raw binary section, or shipped as a loose file next to the
        //  executable.  We try both.

        public override ReadOnlySpan<byte> GetHlbootDataFromExe( string exePath )
        {
            throw new NotImplementedException();
        }

        // ── ASM: raw callback stubs ─────────────────────────────────────
        //
        //  These are the same x64 encodings used by the Windows backend; the
        //  only difference is that the stubs reference Linux-generated asm
        //  trampolines.  An arm64 backend would provide its own emitters.

        public override void EmitHlToCsCallbackStub( Span<byte> destination, nint storeReturnPtr )
        {
            // mov rax, imm64   ; call rax
            destination[0] = 0x48;
            destination[1] = 0xB8;
            destination[10] = 0xFF;
            destination[11] = 0xD0;
            Unsafe.WriteUnaligned(ref destination[2], (long)storeReturnPtr);
        }

        public override void EmitCsToHlCallStub( Span<byte> destination, nint contextSlot )
        {
            // mov rax, imm64   ; push qword [rax] ; mov rax, imm64   ; jmp rax
            destination[0] = 0x48;
            destination[1] = 0xB8;
            destination[10] = 0xFF;
            destination[11] = 0x30;
            destination[12] = 0x48;
            destination[13] = 0xB8;
            destination[22] = 0xFF;
            destination[23] = 0xE0;
            Unsafe.WriteUnaligned(ref destination[2], (long)contextSlot);
            Unsafe.WriteUnaligned(ref destination[14], (long)asm_cs_hl_store_context);
        }
    }
}
#endif
