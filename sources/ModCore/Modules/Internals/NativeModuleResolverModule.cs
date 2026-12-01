using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.VM;
using ModCore.Native;
using ModCore.Storage;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ModCore.Modules.Internals
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important)]
    internal unsafe class NativeModuleResolverModule : CoreModule<NativeModuleResolverModule>,
        IOnCoreModuleInitializing,
        IOnResolveNativeFunction,
        IOnResolveNativeLib
    {
        public override int Priority => ModulePriorities.NativeModuleResolver;

        private readonly Dictionary<string, Dictionary<string, nint>> knownNativeFunctions = [];

        private void RegisterType( string libname, Type type )
        {
            if (!knownNativeFunctions.TryGetValue(libname, out var dict))
            {
                dict = [];
                knownNativeFunctions.Add(libname, dict);
            }
            foreach (var v in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                var attr = v.GetCustomAttribute<UnmanagedCallersOnlyAttribute>();
                if (attr == null)
                {
                    continue;
                }
                var name = string.IsNullOrEmpty(attr.EntryPoint) ? v.Name : attr.EntryPoint;
                dict.Add(name, v.MethodHandle.GetFunctionPointer());
            }

        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static int NativeReturnFalse()
        {
            return 0;
        }
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static int NativeReturnTrue()
        {
            return 1;
        }

        private static readonly delegate* unmanaged[Cdecl]< int > ptr_NativeReturnFalse = &NativeReturnFalse;
        private static readonly delegate* unmanaged[Cdecl]< int > ptr_NativeReturnTrue = &NativeReturnTrue;
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void NativeNotImplemented()
        {
            new NotImplementedException("This native function stub is not implemented.").HashlinkThrow();
        }
        private static readonly delegate* unmanaged[Cdecl]< void > ptr_NativeNotImplemented = &NativeNotImplemented;



        void IOnCoreModuleInitializing.OnCoreModuleInitializing()
        {

        }


        EventResult<nint> IOnResolveNativeFunction.OnResolveNativeFunction( IOnResolveNativeFunction.NativeFunctionInfo info )
        {
            if (info.libname == "steam" && !ContextConfig.Default.noModsMode)
            {
                if (info.name == "is_user_logged_in")
                {
                    return (nint)ptr_NativeReturnTrue;
                }
                else if (info.name == "get_achievement")
                {
                    return (nint)ptr_NativeReturnTrue;
                }
                else if (info.name == "set_achievement")
                {
                    return (nint)ptr_NativeReturnTrue;
                }
            }
            if (info.libname == "ui")
            {
                if (info.name == "ui_close_console")
                {
                    if (!Core.Config.Value.AllowCloseConsole)
                    {
                        return (nint)ptr_NativeReturnTrue;
                    }
                }
            }
            if (info.libname == "sdl")
            {
                if (info.name == "set_relative_mouse_mode")
                {
                    if (!Core.Config.Value.AllowLockCursor)
                    {
                        return (nint)ptr_NativeReturnFalse;
                    }
                }
            }
            if (knownNativeFunctions.TryGetValue(info.libname, out var dict))
            {
                if (dict.TryGetValue(info.name, out var result))
                {
                    return result;
                }
            }
            return default;
        }

        [SupportedOSPlatform("windows")]
        private void TryLoadSDLWindows()
        {
            if ((bool.TryParse(Environment.GetEnvironmentVariable("DCCM_USE_MESA_D3D12"), out var useD3D12) && useD3D12) ||
                Core.Config.Value.EnableMesaD3D12)
            {
                Logger.Information("Use mesa d3d12");
                NativeLibrary.Load(FolderInfo.CurrentNativeRoot.GetFilePath("mesa-d3d12/opengl32.dll"));
            }


            NativeLibrary.Load(FolderInfo.CurrentNativeRoot.GetFilePath("SDL3.dll"));
        }

        private void TryLoadSteam()
        {
            GameInfo.Platform = GameInfo.PlatformKind.Steam;

            if (Core.Config.Value.EnableGoldberg)
            {
                Logger.Information("Goldberg Enabled");
                var path = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ?
                    FolderInfo.CurrentNativeRoot.GetFilePath("goldberg/steam_api64.dll") :
                    FolderInfo.CurrentNativeRoot.GetFilePath("goldberg/libsteam_api.so");
                Logger.Information("Try loading Goldberg from {path}", path);
                if (NativeLibrary.TryLoad(path, out _))
                {
                    return;
                }
                Logger.Information("Unable to load Goldberg");
            }


        }

        EventResult<nint> IOnResolveNativeLib.OnResolveNativeLib( string name )
        {
            if (name == "std" || name == "builtin")
            {
                return Native.Native.Current.LoadLibrary("libhl");
            }

            if (name == "steam")
            {
                TryLoadSteam();
            }

            if (name == "gog")
            {
                GameInfo.Platform = GameInfo.PlatformKind.GOG;
            }

            if (name == "directx")
            {
                Logger.Fatal("DirectX is not supported on this platform");
                return default;
            }

            if (name == "sdl" && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                TryLoadSDLWindows();
            }

            var path = FolderInfo.CurrentNativeRoot.GetFilePath(name + ".hdll");
            if (!File.Exists(path))
            {
                return default;
            }
            Logger.Information("Loading native module from {path}", path);
            return NativeLibrary.Load(path);
        }
    }
}
