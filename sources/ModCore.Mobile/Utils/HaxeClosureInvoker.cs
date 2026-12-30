using Hashlink;
using ModCore.Modules;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Invokes Haxe closures from managed Bilibili SDK bridge functions.
    /// </summary>
    internal static unsafe class HaxeClosureInvoker
    {
        private static nint Export( string name )
        {
            return NativeLibrary.GetExport(HashlinkVM.Instance.LibhlHandle, name);
        }

        public static void InvokeAuthSuccess( nint callback )
        {
            if (callback == 0)
            {
                return;
            }

            var args = stackalloc HL_vdynamic*[4];
            args[0] = AllocInt(0);
            args[1] = AllocBool(true);
            args[2] = AllocString("");
            args[3] = AllocInt(0);
            Invoke(callback, args, 4);
        }

        public static void InvokeAsyncSuccess( nint callback )
        {
            if (callback == 0)
            {
                return;
            }

            var args = stackalloc HL_vdynamic*[3];
            args[0] = AllocBool(true);
            args[1] = AllocString("");
            args[2] = AllocInt(0);
            Invoke(callback, args, 3);
        }

        private static void Invoke( nint callback, HL_vdynamic** args, int count )
        {
            var call = (delegate* unmanaged[Cdecl]<nint, HL_vdynamic**, int, HL_vdynamic*>)Export("hl_dyn_call");
            call(callback, args, count);
        }

        private static HL_vdynamic* AllocInt( int value )
        {
            var type = (HL_type*)Export("hlt_i32");
            var alloc = (delegate* unmanaged[Cdecl]<HL_type*, HL_vdynamic*>)Export("hl_alloc_dynamic");
            var result = alloc(type);
            result->val.@int = value;
            return result;
        }

        private static HL_vdynamic* AllocBool( bool value )
        {
            var alloc = (delegate* unmanaged[Cdecl]<bool, HL_vdynamic*>)Export("hl_alloc_dynbool");
            return alloc(value);
        }

        private static HL_vdynamic* AllocString( string value )
        {
            var alloc = (delegate* unmanaged[Cdecl]<char*, HL_vdynamic*>)Export("hl_alloc_strbytes");
            fixed (char* text = value)
            {
                return alloc(text);
            }
        }
    }
}
