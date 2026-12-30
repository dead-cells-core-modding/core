using ModCore.Events.Interfaces;
using ModCore.Mobile.Utils;
using ModCore.Modules;
using ModCore.Modules.Internals;
using Hashlink;
using Hashlink.Marshaling;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ModCore.Mobile.Modules
{
    /// <summary>
    /// Registers the managed Android native function implementations used by the mobile game code.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal unsafe class MobileNativeHdllModule : CoreModule<MobileNativeHdllModule>, IOnCoreModuleInitializing
    {
        public override int Priority => ModulePriorities.NativeModuleResolver + 1;

        void IOnCoreModuleInitializing.OnCoreModuleInitializing()
        {
            var resolver = NativeModuleResolverModule.Instance;
            resolver.RegisterType("bilibili", typeof(MobileBilibiliHdll));
            resolver.RegisterType("mobile", typeof(MobileHdll));
            resolver.RegisterType("android", typeof(MobileAndroidHdll));
            resolver.RegisterType("util", typeof(MobileUtilHdll));
            resolver.RegisterType("userprefs", typeof(MobileUserPrefsHdll));
            resolver.RegisterType("std", typeof(MobileRegexpHdll));

            var libhl = HashlinkVM.Instance.LibhlHandle;
            if (libhl == 0)
            {
                return;
            }

            bufferStrPointer = NativeLibrary.GetExport(libhl, "hl_buffer_str");

            if (NativeLibrary.TryGetExport(libhl, "hl_buffer_val", out var bufferValExport))
            {
                bufferValHook = NativeHooks.Instance.CreateHook(
                    bufferValExport,
                    (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&Hook_hl_buffer_val,
                    applyByDefault: true);
                bufferValOriginal = bufferValHook.Original;
            }
            if (NativeLibrary.TryGetExport(libhl, "hl_buffer_str", out var bufferStrExport))
            {
                bufferStrHook = NativeHooks.Instance.CreateHook(
                    bufferStrExport,
                    (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&Hook_hl_buffer_str,
                    applyByDefault: true);
                bufferStrOriginal = bufferStrHook.Original;
            }
        }

        private static nint bufferValOriginal;
        private static nint bufferStrOriginal;
        private static nint bufferStrPointer;
        private static NativeHooks.HookHandle? bufferValHook;
        private static NativeHooks.HookHandle? bufferStrHook;
        [ThreadStatic]
        private static int appendDepth;

        private static void AppendStringBytes( nint buffer, nint stringObject )
        {
            ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferStrPointer)(
                buffer, (nint)((HL_vstring*)stringObject)->bytes);
        }

        private static void AppendValue( nint buffer, nint value )
        {
            if (++appendDepth > 16)
            {
                appendDepth--;
                return;
            }

            try
            {
                var module = HashlinkMarshal.Module;
                if (value == 0 || module == null)
                {
                    ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferValOriginal)(buffer, value);
                    return;
                }

                var stringType = module.KnownTypes.String.NativeType;
                var dynamic = (HL_vdynamic*)value;
                if (dynamic->type == stringType)
                {
                    AppendStringBytes(buffer, value);
                    return;
                }

                if (dynamic->type != null &&
                    dynamic->type->kind is TypeKind.HOBJ or TypeKind.HSTRUCT)
                {
                    var proto = HashlinkNative.hl_get_obj_proto(dynamic->type);
                    if (proto != null && proto->toStringFun != null)
                    {
                        var fn = (delegate* unmanaged[Cdecl]<nint, nint>)(nint)proto->toStringFun;
                        var result = fn(value);
                        if (result != 0)
                        {
                            // The game's Haxe methods return String objects, while
                            // newer libhl buffer helpers expect raw UTF-16 bytes.
                            AppendStringBytes(buffer, result);
                            return;
                        }
                    }
                }

                ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferValOriginal)(buffer, value);
            }
            finally
            {
                appendDepth--;
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void Hook_hl_buffer_val( nint buffer, nint value )
        {
            try
            {
                AppendValue(buffer, value);
            }
            catch (Exception ex)
            {
                Logger.Warning(ex, "hl_buffer_val compatibility fallback");
                ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferValOriginal)(buffer, value);
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void Hook_hl_buffer_str( nint buffer, nint value )
        {
            var originalValue = value;
            try
            {
                var module = HashlinkMarshal.Module;
                if (value != 0 && module != null &&
                    *(nint*)value == (nint)module.KnownTypes.String.NativeType)
                {
                    value = (nint)((HL_vstring*)value)->bytes;
                }
            }
            catch (Exception ex)
            {
                Logger.Warning(ex, "hl_buffer_str compatibility fallback");
                value = originalValue;
            }
            ((delegate* unmanaged[Cdecl]<nint, nint, void>)bufferStrOriginal)(buffer, value);
        }

    }
}
