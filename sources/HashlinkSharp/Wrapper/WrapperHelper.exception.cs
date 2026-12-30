using Hashlink.Marshaling;
using Hashlink.Marshaling.ObjHandle;
using Hashlink.Proxy.Objects;
using Hashlink.Reflection.Members;
using ModCore.Collections;
using ModCore.Events;
using ModCore.Native;
using ModCore.Native.Events.Interfaces;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Hashlink.Wrapper
{
    internal unsafe partial class WrapperHelper
    {
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_stackTrace")]
        static extern ref object GetStackTrace( Exception ex );
        [StructLayout(LayoutKind.Sequential)]
        private struct StackTraceElement
        {
            public nint ip;
            public nint sp;
            public nint pFunc;
            public int flags;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct ArrayHeader
        {
            public int m_size;
            public int m_keepAliveItemsCount;
            public nint m_thread;
        };
        [StructLayout(LayoutKind.Sequential)]
        private struct EventData
        {
            public void* exception;
            public void* outErrorTable;
        }
        private class ExceptionEventHandler : IEventReceiver,
            IOnPrepareExceptionReturn
        {

            public int Priority => 0;
            [StackTraceHidden]
            public EventResult<nint> OnPrepareExceptionReturn( nint data )
            {
                return PrepareExceptionReturn((void*)data);
            }
        }

        private static readonly ConditionalWeakTable<Exception, HashlinkObjHandle> caughtException = [];
        private static readonly ExecutableMemoryManager<AsmHelperData> asmhelper_shellcode_pool = new();
        private static readonly PinnedArrayList<AsmHelperData> asmhelper_data_pool = new();
        private static readonly Lock error_handler_alloc_lock = new();
        [ThreadStatic]
        private static Dictionary<nint, HashlinkError>? hlerrorCache;

        [ThreadStatic]
        private static List<nint>? error_handler_slots;
        [ThreadStatic]
        private static ErrorHandle* current_error_handler;
        [ThreadStatic]
        internal static Exception? last_exception;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct AsmHelperData
        {
            public fixed byte shellcode[Native.CsToHlCallStubSize];
            public void* buffer;
            public nint target;
            public void* stack_area;
            /// <summary>
            /// Register store used by the architecture-specific context switch
            /// trampolines. It must not overlap <c>HL_trap_ctx.buf</c>: on bionic
            /// (and other ABIs) the whole jmp_buf is used by setjmp/longjmp.
            /// The backends grow this area downward from an 8-byte aligned top;
            /// arm64 uses 192 of the 256 usable bytes.
            /// </summary>
            public fixed byte context[ContextSize + 8];
            /// <summary>
            /// Executable stub that enters the architecture context trampoline
            /// and targets this slot.
            /// </summary>
            public nint shellcode_ptr;
        }
        /// <summary>Size of the register-store context area in bytes.</summary>
        public const int ContextSize = 256;
        public struct ErrorHandle
        {
            public HL_trap_ctx trap_ctx;
            public ErrorHandle* prev;
            public AsmHelperData* data;
            public int depth;
        }

        private static nint PrepareExceptionReturn( void* exc )
        {
            var type = *(void**)exc;
            if (type == NETExcepetionError.ErrorType)
            {
                var ex = (HashlinkNETExceptionObj)HashlinkMarshal.ConvertHashlinkObject(exc)!;
                last_exception = ex.Exception;
            }
            else
            {
                hlerrorCache ??= [];
                if (hlerrorCache.TryGetValue((nint)exc, out var le))
                {
                    last_exception = le;
                }
                else
                {

                    try
                    {
                        var str = hl_to_string((HL_vdynamic*)exc);
                        throw new HashlinkError((nint)exc);
                    }
                    catch (HashlinkError ex)
                    {
                        last_exception = ex;
                        hlerrorCache[(nint)exc] = ex;
                    }
                    var st = HashlinkMarshal.ConvertHashlinkObject<HashlinkArray>(hl_exception_stack())!;
                    var sb = new StringBuilder();
                    var hasNetStack = false;
                    for (int i = 0; i < st.Count; i++)
                    {
                        if (i == 0 &&
                            (nint)st[i]! == 0)
                        {
                            hasNetStack = true;
                            continue;
                        }
                        sb.AppendLine(" at " + Marshal.PtrToStringUni((nint)st[i]!));
                    }
                    if (!hasNetStack)
                    {
                        sb.AppendLine("=====================");
                        sb.AppendLine(new StackTrace(true).ToString());
                    }
                    ((HashlinkError)last_exception).stackTrace = sb.ToString();
                }
            }

            Debug.Assert(current_error_handler != null);
            var handlerData = current_error_handler->data;
            return (nint)(&handlerData->buffer);
        }

        public static void CallbackCleanup()
        {
            var th = HashlinkThread.Current;
            int t = 0;

            th.CleanupInvalidReturnPointers((nint)Unsafe.AsPointer(ref t));

            Debug.Assert(th.ReturnPointerCount >= 0);
        }
        public static void ThrowNetException( Exception ex )
        {
            var th = HashlinkThread.Current;

            th.CleanupInvalidReturnPointers((nint)Unsafe.AsPointer(ref ex));
            *(nint*)th.ReturnPointers[^1] = Native.Current.asm_hl2cs_throw_exception; //Hijacking the return address

            th.NativeData.hl_throw_ptr = Native.Current.phl_rethrow;

            if (ex is HashlinkError err)
            {
                th.NativeData.prev_hl_error_ptr = err.Error;
            }
            else if (caughtException.TryGetValue(ex, out var eh))
            {
                th.NativeData.prev_hl_error_ptr = eh.nativeHLPtr;
            }
            else
            {
                th.NativeData.hl_throw_ptr = Native.Current.phl_throw;
                th.NativeData.prev_hl_error_ptr = new HashlinkNETExceptionObj(ex).HashlinkPointer;
            }
        }

        private static AsmHelperData* GetErrorHandlerData( int depth )
        {
            error_handler_slots ??= [];
            while (error_handler_slots.Count <= depth)
            {
                // PinnedArrayList.Add is not thread-safe, and a new depth can
                // be reached concurrently on several threads.
                lock (error_handler_alloc_lock)
                {
                    var shellcode = asmhelper_shellcode_pool.Alloc()->value.shellcode;
                    var data = (AsmHelperData*)Unsafe.AsPointer(ref asmhelper_data_pool.Add(new()));

                    Native.Current.EmitCsToHlCallStub(
                        new Span<byte>(shellcode, Native.CsToHlCallStubSize), (nint)(&data->buffer));
                    data->shellcode_ptr = (nint)shellcode;

                    error_handler_slots.Add((nint)data);
                }
            }
            return (AsmHelperData*)error_handler_slots[depth];
        }

        [StackTraceHidden]
        public static nint InitErrorHandler( nint target, ref ErrorHandle handle )
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var ti = HashlinkThread.Current.NativeInfo;
            HashlinkThread.Current.CleanupInvalidReturnPointers((nint)Unsafe.AsPointer(ref handle));

            handle.prev = current_error_handler;
            handle.depth = handle.prev == null ? 0 : handle.prev->depth + 1;
            var data = GetErrorHandlerData(handle.depth);
            handle.data = data;

            current_error_handler = (ErrorHandle*)Unsafe.AsPointer(ref handle);

            handle.trap_ctx.prev = ti->trap_current;
            handle.trap_ctx.tcheck = (HL_vdynamic*)Native.Current.Data->trap_magic_number;
            ti->trap_current = (HL_trap_ctx*)Unsafe.AsPointer(ref handle.trap_ctx);

            var contextStart = (nint)Unsafe.AsPointer(ref data->context[0]);
            data->buffer = (void*)((contextStart + ContextSize + 7) & ~7);
            data->target = target;
            data->stack_area = null;

            last_exception = null;

            return data->shellcode_ptr;
        }
        [StackTraceHidden]
        private static void FixExceptionTrace( Exception ex, nint stackTop )
        {
            static ref sbyte[] GetStackTraceData( ref object stackTrace )
            {
                if (stackTrace is sbyte[])
                {
                    return ref Unsafe.As<object, sbyte[]>(ref stackTrace);
                }
                else
                {
                    return ref Unsafe.As<object, sbyte[]>(ref ((object[])(stackTrace))[0]);
                }
            }

            ref object stackTrace = ref GetStackTrace(ex);
            ref sbyte[] stackTraceData = ref GetStackTraceData(ref stackTrace);
            ref var exc_stack_ptrs = ref Native.Current.TlsData->exc_stack_ptrs;
            Span<int> buffer = stackalloc int[0x400];
            int buffer_index = 0;

            fixed (sbyte* oldPtr = stackTraceData)
            {
                var header = (ArrayHeader*)oldPtr;

                var ti = HashlinkThread.Current.NativeInfo;
                var old = new ReadOnlySpan<StackTraceElement>(header + 1, header->m_size);

                {
                    int index = 0;
                    for (int i = 0; i < old.Length; i++)
                    {
                        var curFrame = old[i];
                        while (index < ti->exc_stack_count)
                        {
                            if (index >= 256)
                            {
                                break;
                            }
                            var sp = exc_stack_ptrs[index];
                            if (sp <= 0)
                            {
                                index++;
                                continue;
                            }
                            if (sp >= curFrame.sp)
                            {
                                break;
                            }
                            buffer[buffer_index++] = -(index + 1);
                            exc_stack_ptrs[index++] = -sp;
                        }
                        buffer[buffer_index++] = i;
                    }

                    while (index < ti->exc_stack_count)
                    {
                        if (index >= 256)
                        {
                            break;
                        }
                        var sp = exc_stack_ptrs[index];
                        if (sp < 0)
                        {
                            index++;
                            continue;
                        }
                        if (sp >= stackTop)
                        {
                            break;
                        }
                        buffer[buffer_index++] = -(index + 1);
                        exc_stack_ptrs[index++] = -sp;
                    }

                }

                var newTraceData = GC.AllocateArray<sbyte>(sizeof(ArrayHeader) +
                    sizeof(StackTraceElement) * buffer_index, true);

                stackTraceData = newTraceData;
                var newheader = (ArrayHeader*)Unsafe.AsPointer(ref newTraceData[0]);
                *newheader = *header;
                newheader->m_size = buffer_index;
                var newdata = new Span<StackTraceElement>(newheader + 1, newheader->m_size);

                void* hlbuf = stackalloc char[0x100];

                for (int i = 0; i < buffer_index; i++)
                {
                    var id = buffer[i];
                    if (id >= 0)
                    {
                        newdata[i] = old[id];
                    }
                    else
                    {
                        id = -id - 1;
                        var ip = ti->exc_stack_trace[id];
                        var size = 0x100;

                        string str;
                        module_resolve_symbol((void*)ip, (char*)hlbuf, ref size);
                        str = new string((char*)hlbuf);


                        var lastDot = str.LastIndexOf('.');
                        var className = "global";
                        var funcName = "";
                        if (lastDot == -1)
                        {
                            if (string.IsNullOrEmpty(str))
                            {
                                funcName = "empty";
                            }
                            else
                            {
                                funcName = str[..^2];
                            }

                        }
                        else
                        {
                            className = str[..lastDot];
                            funcName = str[(lastDot + 1)..^2];
                        }
                        var req = new FakeStackTraceManager.RequestInfo("Haxe!" + className, funcName);
                        var fk = FakeStackTraceManager.RequestFakeMethods(req)[req];
                        newdata[i] = new()
                        {
                            sp = -exc_stack_ptrs[id],
                            ip = fk.IP,
                            flags = 2,
                            pFunc = fk.Method.MethodHandle.Value
                        };

                    }
                }
            }
        }

        [StackTraceHidden]
        public static void UnInitErrorHandler( ref ErrorHandle handle )
        {
            var ti = HashlinkThread.Current.NativeInfo;

            Debug.Assert(ti != null);

            HashlinkThread.Current.CleanupInvalidReturnPointers((nint)Unsafe.AsPointer(ref handle));
            if (ti->trap_current == (HL_trap_ctx*)Unsafe.AsPointer(ref handle.trap_ctx))
            {
                ti->trap_current = handle.trap_ctx.prev;
            }
            Debug.Assert(current_error_handler == (ErrorHandle*)Unsafe.AsPointer(ref handle));
            current_error_handler = handle.prev;
            if (last_exception != null)
            {
                var ex = last_exception;
                FixExceptionTrace(last_exception, (nint)Unsafe.AsPointer(ref handle));
                last_exception = null;
                ExceptionDispatchInfo.Throw(ex);
            }
        }
    }
}
