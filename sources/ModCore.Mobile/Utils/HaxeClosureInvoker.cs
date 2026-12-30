using Hashlink;
using Hashlink.Proxy;
using Hashlink.Proxy.Clousre;
using Hashlink.Proxy.Objects;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Invokes Haxe closures from managed Bilibili SDK bridge functions through HaxeProxy.
    /// </summary>
    internal static unsafe class HaxeClosureInvoker
    {
        public static void InvokeAuthSuccess( nint callback )
        {
            if (callback == 0)
            {
                return;
            }

            var emptyMessage = new HashlinkString("");
            var message = (nint)((HL_vstring*)emptyMessage.HashlinkPointer)->bytes;
            try
            {
                var closure = new HashlinkClosure(HashlinkObjPtr.Get(callback));
                closure.DynamicInvoke(0, true, message, 0);
            }
            finally
            {
                GC.KeepAlive(emptyMessage);
            }
        }

        public static void InvokeAsyncSuccess( nint callback )
        {
            if (callback == 0)
            {
                return;
            }

            var emptyMessage = new HashlinkString("");
            var message = (nint)((HL_vstring*)emptyMessage.HashlinkPointer)->bytes;
            try
            {
                var closure = new HashlinkClosure(HashlinkObjPtr.Get(callback));
                closure.DynamicInvoke(true, message, 0);
            }
            finally
            {
                GC.KeepAlive(emptyMessage);
            }
        }

        public static void InvokeNetworkStatus( nint callback, bool connected )
        {
            if (callback == 0)
            {
                return;
            }

            var closure = new HashlinkClosure(HashlinkObjPtr.Get(callback));
            closure.DynamicInvoke(connected);
        }
    }
}
