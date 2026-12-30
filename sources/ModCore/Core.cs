
using Hashlink.Virtuals;
using ModCore.Abstractions;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Modules;
using ModCore.Storage;
using Newtonsoft.Json;
using Serilog;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace ModCore
{
    internal static partial class Core
    {
        private static bool init = false;
        public static readonly List<string> dllSearchPath = [
            Path.GetDirectoryName(typeof(Core).Assembly.Location)!,
            ];
        public static Config<CoreConfig> Config { get; } = new("modcore");
        public static string Version { get; } = typeof(Core).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ??
                "Unknown";
        public static Thread MainThread { get; } = Thread.CurrentThread;
        public static void ThrowIfNotMainThread()
        {
            if (Thread.CurrentThread != MainThread)
            {
                throw new InvalidOperationException("This operation must be performed on the main thread.");
            }
        }

        public static bool InMainThread => Thread.CurrentThread == MainThread;

        private const CoreModuleAttribute.SupportOSKind AllPlatformOS =
            CoreModuleAttribute.SupportOSKind.Windows |
            CoreModuleAttribute.SupportOSKind.Linux |
            CoreModuleAttribute.SupportOSKind.Android;

        private static CoreModuleAttribute.SupportOSKind? currentPlatformOS;

        /// <summary>
        /// Gets the OS flags for the current platform.
        /// <c>DCCM_FORCE_PLATFORM</c> overrides auto-detection when set.
        /// </summary>
        public static CoreModuleAttribute.SupportOSKind CurrentPlatformOS => currentPlatformOS ??= ResolveCurrentPlatformOS();

        private static CoreModuleAttribute.SupportOSKind ResolveCurrentPlatformOS()
        {
            var forced = Environment.GetEnvironmentVariable("DCCM_FORCE_PLATFORM");
            if (!string.IsNullOrEmpty(forced))
            {
                if (!Enum.TryParse<CoreModuleAttribute.SupportOSKind>(forced, true, out var os) ||
                    os == 0 || (os & ~AllPlatformOS) != 0)
                {
                    throw new InvalidOperationException(
                        $"Invalid DCCM_FORCE_PLATFORM value '{forced}'. Expected one of: Windows, Linux, Android, Desktop.");
                }
                Log.Logger.Warning("Current platform is forced to {platform} by DCCM_FORCE_PLATFORM", os);
                return os;
            }

            if (OperatingSystem.IsWindows())
            {
                return CoreModuleAttribute.SupportOSKind.Windows;
            }
            if (OperatingSystem.IsAndroid())
            {
                return CoreModuleAttribute.SupportOSKind.Android;
            }
            if (OperatingSystem.IsLinux())
            {
                return CoreModuleAttribute.SupportOSKind.Linux;
            }
            throw new PlatformNotSupportedException();
        }

        /// <summary>
        /// Loads the core modules of the requested kind from every assembly in the current AppDomain
        /// that references this core assembly (the core assembly itself, its platform assemblies and
        /// other core add-ins).
        /// </summary>
        /// <param name="kind">The module kind to load.</param>
        public static void LoadCoreModules( CoreModuleAttribute.CoreModuleKind kind )
        {
            var disabledModules = new HashSet<string>(Environment.GetEnvironmentVariable("DCCM_DISABLE_CORE_MODULES")?.Split(';') ?? []);

            var os = CurrentPlatformOS;
            var coreAssembly = typeof(Core).Assembly;
            var coreAssemblyName = coreAssembly.GetName().Name;

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.IsDynamic || (asm != coreAssembly &&
                    !asm.GetReferencedAssemblies().Any(x => x.Name == coreAssemblyName)))
                {
                    continue;
                }

                foreach (var type in asm.SafeGetAllTypes())
                {
                    if (type == null)
                    {
                        continue;
                    }
                    Debug.Assert(type.FullName != null);
                    if (disabledModules.Contains(type.FullName) || disabledModules.Contains(type.Name))
                    {
                        continue;
                    }
                    if (!type.IsSubclassOf(typeof(Module)) || type.IsAbstract)
                    {
                        continue;
                    }
                    var attr = type.GetCustomAttribute<CoreModuleAttribute>();
                    if (attr == null)
                    {
                        continue;
                    }
                    if ((attr.Kind & kind) != kind)
                    {
                        continue;
                    }
                    if (ContextConfig.Config.noModsMode)
                    {
                        if (!attr.Kind.HasFlag(CoreModuleAttribute.CoreModuleKind.Important))
                        {
                            Log.Logger.Warning("Skip core module: {type}", type.FullName);
                            continue;
                        }
                    }
                    if ((attr.SupportOS & os) == 0)
                    {
                        continue;
                    }
                    Log.Logger.Information("Loading core module: {type}", type.FullName);
                    Activator.CreateInstance(type);
                }
            }
        }



        internal static void Initialize()
        {
            if (init)
            {
                return;
            }
            init = true;
            AppDomain.CurrentDomain.AssemblyResolve += CurrentDomain_AssemblyResolve;

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            Environment.SetEnvironmentVariable("DCCM_CoreLoaded", "true");

            InitializeNative();

            Log.Logger.Information("Runtime: {FrameworkDescription} {RuntimeIdentifier}",
                   RuntimeInformation.FrameworkDescription, RuntimeInformation.RuntimeIdentifier);
            Log.Logger.Information("Core Version: {version}",
                Version);

            Log.Logger.Information("Core Config: {config}", JsonConvert.SerializeObject(Config.Value,
                Config.SerializerOptions));

            Log.Logger.Information("Is No Mods Mode: {b}", ContextConfig.Config.noModsMode);
            if (ContextConfig.Config.noModsMode)
            {
                Log.Logger.Warning("The game is currently in No Mods mode and will not load any mods!");
            }

            var newVersion = Environment.GetEnvironmentVariable("DCCM_STEAMWORKSHOP_REQUIRE_UPDATE");
            if (!string.IsNullOrEmpty(newVersion))
            {
                Log.Logger.Warning("New DCCM is avaliable: v{ver}", newVersion);
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var ntdll = NativeLibrary.Load("ntdll.dll");
                if (NativeLibrary.TryGetExport(ntdll, "wine_get_version", out var wineVerFunc))
                {
                    unsafe
                    {
                        var ver = Marshal.PtrToStringUTF8((nint)((delegate* unmanaged< byte* >)wineVerFunc)()) ?? "Unknown";
                        Log.Logger.Information("The game is running on Proton/Wine: {ver}", ver);
                    }
                }
            }

            Log.Logger.Information("Initalizing");

            AppDomain.CurrentDomain.ProcessExit += CurrentDomain_ProcessExit;

            Log.Logger.Information("Loading core modules");

            Platform.EnsureLoaded();
            LoadCoreModules(CoreModuleAttribute.CoreModuleKind.Preload);

            EventSystem.BroadcastEvent<IOnCoreModuleInitializing>();

            Log.Logger.Information("Loaded modding core");
        }


        private static Assembly? CurrentDomain_AssemblyResolve( object? sender, ResolveEventArgs args )
        {
            var asmName = new AssemblyName(args.Name);
            foreach (var p in dllSearchPath)
            {
                var fileName = Path.Combine(
                    p,
                    asmName.Name + ".dll");
                if (File.Exists(fileName))
                {
                    try
                    {
                        return Assembly.LoadFrom(fileName);
                    }
                    catch (Exception)
                    {
                        return null;
                    }
                }
            }
            return null;
        }

        private static void CurrentDomain_ProcessExit( object? sender, EventArgs e )
        {
            EventSystem.BroadcastEvent<IOnSaveConfig>();
        }
    }
}
