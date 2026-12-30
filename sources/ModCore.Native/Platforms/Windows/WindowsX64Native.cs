#if X64
using Hashlink;
using ModCore.Storage;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.Diagnostics.Debug;
using static Windows.Win32.PInvoke;

#pragma warning disable CA1416

namespace ModCore.Native
{
    [SupportedOSPlatform("windows")]
    internal unsafe partial class WindowsX64Native : Native
    {
        [LibraryImport("modcorenative", EntryPoint = "init_veh")]
        private static partial void InitVEH( nint createDumpCommand );

        public override void MakePageWritable( nint ptr, out int old )
        {
            var pageStart = ptr & ~(Environment.SystemPageSize - 1);
            VirtualProtect((void*)pageStart, (nuint)Environment.SystemPageSize,
                Windows.Win32.System.Memory.PAGE_PROTECTION_FLAGS.PAGE_EXECUTE_READWRITE, out var oldFlags);
            old = (int)oldFlags;
        }

        public override void RestorePageProtect( nint ptr, int val )
        {
            var pageStart = ptr & ~(Environment.SystemPageSize - 1);
            VirtualProtect((void*)pageStart, (nuint)Environment.SystemPageSize,
                (Windows.Win32.System.Memory.PAGE_PROTECTION_FLAGS)val, out _);
        }

        public override nint GetCurrentThreadStackBase()
        {
            GetCurrentThreadStackLimits(out _, out var highLimit);
            return (nint)highLimit;
        }

        [UnmanagedCallersOnly]
        protected static int Hook_throw_handler( int code )
        {
            return 0;
        }

        public override void InitializeNative()
        {
            base.InitializeNative();

            {
                var dmpPath = FolderInfo.Cache.GetFilePath("crash.dmp");
                if (File.Exists(dmpPath))
                {
                    File.Delete(dmpPath);
                }

                //Console.Error.WriteLine("[DCCMDBG-CRASH]" + dmpPath);

                //var rtRoot = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
                //var createDumpPath = Path.Combine(rtRoot, "createdump.exe");
                //var createDumpCmd = $"\"{createDumpPath}\" -f \"{dmpPath}\" -n";

                //InitVEH(Marshal.StringToHGlobalUni(createDumpCmd));
            }
        }

        protected override void InitializeAsm()
        {
            var lib = LoadLibrary("modcorenative");
            LoadStubSymbols(lib, "dccm_x64_");

            *Data = new()
            {
                tls_slot_index = AllocTls()
            };

            var configure = (delegate* unmanaged< nint, nint, nint, nint, nint, nuint, void >)NativeLibrary.GetExport(
                lib, "dccm_x64_configure");
            configure(
                (nint)Data,
                (nint)(&Data->orig_break_on_trap),
                (nint)(&Data->trap_filter),
                (nint)(&Data->return_from_managed),
                0,
                0);
        }

        public override string[] GetDisplayDevices()
        {
            List<string> devices = [];
            DISPLAY_DEVICEW ddevice = new()
            {
                cb = (uint)sizeof(DISPLAY_DEVICEW)
            };

            uint index = 0;
            while (EnumDisplayDevices(null, index++, ref ddevice, 0))
            {
                devices.Add(new string(ddevice.DeviceString.Value).Trim());
            }
            return [.. devices];
        }

        protected override void InitializeNativeHooks()
        {
            base.InitializeNativeHooks();

            try
            {
                CreateNativeHookForHL("global_handler", nameof(Hook_throw_handler), out _);
            }
            catch (Exception) { }
        }

        public override ReadOnlySpan<byte> GetHlbootDataFromExe( string exePath )
        {
            var hExe = LoadLibraryEx(exePath,
                 Windows.Win32.System.LibraryLoader.LOAD_LIBRARY_FLAGS.LOAD_LIBRARY_AS_DATAFILE |
                 Windows.Win32.System.LibraryLoader.LOAD_LIBRARY_FLAGS.LOAD_LIBRARY_AS_IMAGE_RESOURCE);

            if (hExe.IsInvalid)
            {
                return default;
            }

            var res = FindResource(hExe, "hlboot.dat", "#10");
            if (res.IsNull)
            {
                hExe.Dispose();
                return default;
            }

            var size = SizeofResource(hExe, res);
            var hres = LoadResource(hExe, res);
            if (hres.IsInvalid)
            {
                hExe.Dispose();
                return default;
            }
            var ptr = LockResource(hres);

            hExe.SetHandleAsInvalid();
            hres.SetHandleAsInvalid();
            return new(ptr, (int)size);
        }

        public override void FixThreadCurrentStackFrame( HL_thread_info* t )
        {
            if (!Environment.Is64BitProcess)
            {
                throw new PlatformNotSupportedException("FixThreadCurrentStackFrame requires a 64-bit process.");
            }
            if (t->thread_id == GetCurrentThreadId())
            {
                t->stack_cur = &t;
                return;
            }


            using var th = OpenThread_SafeHandle(Windows.Win32.System.Threading.THREAD_ACCESS_RIGHTS.THREAD_GET_CONTEXT
                | Windows.Win32.System.Threading.THREAD_ACCESS_RIGHTS.THREAD_SUSPEND_RESUME, false, (uint)t->thread_id);

            if (th.IsInvalid) // Thread exited
            {
                t->stack_cur = null;
                t->stack_top = null;
                return;
            }

            CONTEXT* context = stackalloc CONTEXT[1];
            RETRY:
            SuspendThread(th);

            *context = new();

            context->ContextFlags = CONTEXT_FLAGS.CONTEXT_CONTROL_AMD64;

            var err = GetThreadContext(th, ref context[0]);

            if (err == 0)
            {
                t->stack_cur = null;
                t->stack_top = null;
                return;
            }

            var rsp = context->Rsp;

            Debug.Assert(rsp != 0);

            t->stack_cur = (void*)rsp;

            ResumeThread(th);

            if (context->Rip >= (ulong)ASM_low && context->Rip <= (ulong)ASM_high)
            {
                Thread.Sleep(1);
                goto RETRY;
            }
        }

        public override void SetTlsValue( int index, nint val )
        {
            TlsSetValue((uint)index, (void*)val);
        }

        public override nint GetTlsValue( int index )
        {
            return (nint)TlsGetValue((uint)index);
        }

        public override int AllocTls()
        {
            return (int)TlsAlloc();
        }

        public override bool IsBadPtr( nint ptr )
        {
            return PInvoke.IsBadReadPtr((void*)ptr, 8) && IsBadWritePtr((void*)ptr, 8) && IsBadCodePtr((FARPROC)ptr);
        }

        public override bool IsBadReadPtr( nint ptr )
        {
            return PInvoke.IsBadReadPtr((void*)ptr, 8);
        }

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
