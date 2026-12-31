using System.Diagnostics;
using System.Runtime.InteropServices;
using Hashlink.Marshaling;
using Hashlink.Proxy;
using Hashlink.Reflection.Types;
using ModCore.Events;

namespace Hashlink.Wrapper
{
    internal unsafe partial class WrapperHelper
    {
        private readonly static nint* TRAP_MAGIC_NUMBER = (nint*)NativeMemory.Alloc((nuint)sizeof(nint) * 4, 16);
        static WrapperHelper()
        {
            EventSystem.AddReceiver(new ExceptionEventHandler());

            ModCore.Native.Native.Current.Data->trap_magic_number = (nint)TRAP_MAGIC_NUMBER;
            *TRAP_MAGIC_NUMBER = 0x4e455445; // "NETE"
            *(TRAP_MAGIC_NUMBER + 1) = 0;
        }

        public static object? GetObjectFromPtr( nint ptr )
        {
            return HashlinkMarshal.ConvertHashlinkObject(HashlinkObjPtr.Get(ptr), null);
        }

        public static T GetObjectFrom<T>( object obj ) where T : class, IExtraDataItem
        {
            Debug.Assert(obj.GetType() != null);
            if (obj is T result)
            {
                return result;
            }
            if (obj is IExtraData ied)
            {
                return ied.GetData<T>();
            }
            return (T)(dynamic)obj;
        }

        public static nint AsPointer( object obj, int typeIdx )
        {
            return AsPointerWithType(obj, HashlinkMarshal.Module.Types[typeIdx]);
        }

        public static nint AsPointerWithType( object obj, HashlinkType type )
        {
            Debug.Assert(type.TypeKind.IsManagedPointer());

            nint result = 0;
            HashlinkMarshal.WriteData(&result, obj, type);
            return result;
        }

        public static void SetBlocking( bool b )
        {
            HashlinkMarshal.EnsureThreadRegistered();
            hl_blocking(b);
        }

        public static void EnterCall( ref ErrorHandle handle )
        {
            HashlinkMarshal.EnsureThreadRegistered();
            handle.gcBlocking = hl_get_thread() == null ? 0 : hl_get_thread()->gc_blocking;
            if (handle.gcBlocking > 0)
            {
                hl_blocking(false);
            }
        }

        public static void ExitCall( ref ErrorHandle handle )
        {
            if (handle.gcBlocking > 0)
            {
                hl_blocking(true);
                handle.gcBlocking = 0;
            }
        }

        public static bool CheckBool( int b )
        {
            var val = b & 1;
            return val != 0;
        }
    }
}
