using Hashlink.Events.Interfaces;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Native;
using System.Runtime.CompilerServices;

namespace Hashlink
{
    public unsafe class HashlinkThread
    {
        [ThreadStatic]
        private static HashlinkThread? current;

        [FixedAddressValueType]
        private static ulong temp_die_stack = 0;

        private class EventListener( HashlinkThread thread ) : IEventReceiver,
            IOnNativeEvent
        {
            public int Priority => 0;

            public void OnNativeEvent( IOnNativeEvent.Event ev )
            {
                if (thread.NativeInfo == null)
                {
                    return;
                }
                if (!thread.Thread.IsAlive)
                {
                    thread.NativeInfo->stack_cur = thread.NativeInfo->stack_top = Unsafe.AsPointer(ref temp_die_stack);

                    thread.Unregister();

                    EventSystem.RemoveReceiver(this);
                    return;
                }
                if (ev.EventId == IOnNativeEvent.EventId.HL_EV_GC_BEFORE_MARK)
                {
                    Native.Current.FixThreadCurrentStackFrame(thread.NativeInfo);

                    if (thread.NativeInfo->stack_cur == null)
                    {
                        thread.NativeInfo->stack_cur = thread.NativeInfo->stack_top = Unsafe.AsPointer(ref temp_die_stack);
                    }
                }
            }
        }

        public static HashlinkThread Current => current ?? throw new InvalidOperationException("No Hashlink thread is registered for the current thread.");

        public Thread Thread {
            get;
        } = Thread.CurrentThread;
        public HL_thread_info* NativeInfo {
            get; private set;
        } = hl_get_thread();
        internal ref Native.NativeThreadLocal NativeData => ref native_tls_data[0];

        private readonly nint[] hl2cs_return_pointers_buffer = GC.AllocateArray<nint>(1024, true);
        private readonly Native.NativeThreadLocal[] native_tls_data = GC.AllocateArray<Native.NativeThreadLocal>(1, true);

        private HashlinkThread()
        {
            EventSystem.AddReceiver(new EventListener(this));

            Native.Current.SetTlsValue(Native.Current.Data->tls_slot_index, (nint)Unsafe.AsPointer(ref NativeData));

            hl2cs_return_pointers_buffer[^1] = 1;
            NativeData.hl2cs_return_pointers = (nint)Unsafe.AsPointer(ref hl2cs_return_pointers_buffer[0]);

        }

        internal int ReturnPointerCount =>
            (int)(NativeData.hl2cs_return_pointers - (nint)Unsafe.AsPointer(ref hl2cs_return_pointers_buffer[0])) / sizeof(nint);
        internal ReadOnlySpan<nint> ReturnPointers => hl2cs_return_pointers_buffer.AsSpan(..ReturnPointerCount);

        internal void CleanupInvalidReturnPointers( nint ptr )
        {
            var bottom = (nint)Unsafe.AsPointer(ref hl2cs_return_pointers_buffer[0]);
            while (NativeData.hl2cs_return_pointers > bottom)
            {
                var val = *(nint*)bottom;
                if (val <= ptr)
                {
                    NativeData.hl2cs_return_pointers = bottom;
                    return;
                }
                if (val == 0 || val == 1)
                {
                    NativeData.hl2cs_return_pointers = bottom - sizeof(nint);
                    return;
                }
                bottom += sizeof(nint);
            }
        }

        internal void Unregister()
        {
            Native.modcorenative_unregister_hl_thread(NativeInfo);

            NativeInfo = null;
        }

        public static void RegisterThread( nint stacktop = 0 )
        {
            if (current != null)
            {
                throw new InvalidOperationException("A Hashlink thread is already registered for the current thread.");
            }

            if (hl_get_thread() == null)
            {
                if (stacktop == 0)
                {
                    stacktop = Native.Current.GetCurrentThreadStackBase();
                }
                if (stacktop == 0)
                {
                    stacktop = (nint)Unsafe.AsPointer(ref stacktop);
                }
                hl_register_thread((void*)stacktop);
                hl_get_thread()->gc_blocking = 1;
            }

            current = new();
            current.NativeInfo->stack_cur = Unsafe.AsPointer(ref stacktop);

            EventSystem.BroadcastEvent<IOnRegisterHashlinkThread>();
        }
        public static bool EnsureThreadRegistered()
        {
            if (current == null)
            {
                RegisterThread();
                return true;
            }
            return false;
        }

    }
}
