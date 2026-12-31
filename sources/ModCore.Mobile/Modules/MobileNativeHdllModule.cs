using ModCore.Events.Interfaces;
using ModCore.Mobile.Utils;
using ModCore.Modules;
using ModCore.Modules.Internals;
using Hashlink;
using Hashlink.Marshaling;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ModCore.Mobile.Modules
{
    /// <summary>
    /// Registers the managed Android native function implementations used by the mobile game code.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal unsafe partial class MobileNativeHdllModule : CoreModule<MobileNativeHdllModule>, IOnCoreModuleInitializing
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
            bufferAllocPointer = NativeLibrary.GetExport(libhl, "hl_alloc_buffer");
            bufferContentPointer = NativeLibrary.GetExport(libhl, "hl_buffer_content");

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
            if (NativeLibrary.TryGetExport(libhl, "hl_value_to_string", out var valueToStringExport))
            {
                valueToStringHook = NativeHooks.Instance.CreateHook(
                    valueToStringExport,
                    (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint>)&Hook_hl_value_to_string,
                    applyByDefault: true);
                valueToStringOriginal = valueToStringHook.Original;
            }
        }

        private static nint bufferValOriginal;
        private static nint bufferStrOriginal;
        private static nint valueToStringOriginal;
        private static nint bufferAllocPointer;
        private static nint bufferContentPointer;
        private static nint bufferStrPointer;
        private static NativeHooks.HookHandle? bufferValHook;
        private static NativeHooks.HookHandle? bufferStrHook;
        private static NativeHooks.HookHandle? valueToStringHook;
        [ThreadStatic]
        private static int appendDepth;
    }
}
