
using Microsoft.Win32;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.VM;
using ModCore.Storage;
using MonoMod.Utils;
using Serilog;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ModCore
{
    internal static unsafe class Startup
    {
        private const string Banner =
            """
            ██████╗  ██████╗ ██████╗███╗   ███╗
            ██╔══██╗██╔════╝██╔════╝████╗ ████║
            ██║  ██║██║     ██║     ██╔████╔██║
            ██║  ██║██║     ██║     ██║╚██╔╝██║
            ██████╔╝╚██████╗╚██████╗██║ ╚═╝ ██║
            ╚═════╝  ╚═════╝ ╚═════╝╚═╝     ╚═╝
            """;

        private static readonly Assembly CoreAssembly = typeof(Startup).Assembly;

        private static string Version =>
            CoreAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? CoreAssembly.GetName().Version?.ToString()
            ?? "Unknown";

        private static string Repository =>
            GetMetadata("RepositoryUrl") ?? "Unknown";

        private static string License =>
            GetMetadata("License") ?? "Unknown";


        private static string? GetMetadata( string key ) =>
            CoreAssembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(x => x.Key == key)?.Value;

        public static int StartGame()
        {
            ContextConfig.SetReadonly();

            LogInitializer.InitializeLog();

            if (ContextConfig.Config.consoleOutput)
            {
                Console.WriteLine();
                Console.WriteLine(Banner);
                Console.WriteLine($"Dead Cells Core Modding v{Version}");
                Console.WriteLine($"Repository: {Repository}");
                Console.WriteLine($"License: {License}");
                Console.WriteLine("Not affiliated with Motion Twin.");
                Console.WriteLine();
            }

            Environment.SetEnvironmentVariable("SteamAPPId", "588650");

            Console.Title = "Dead Cells with Core Modding";
            Core.Initialize();

            var logger = Log.Logger.ForContext(typeof(Startup));

            Environment.CurrentDirectory = FolderInfo.GameRoot.FullPath;

            var hlboot = EventSystem.BroadcastEvent<IOnFindingHlboot, int, ReadOnlyMemory<byte>>(0);
            if (!hlboot.HasValue)
            {
                throw new FileNotFoundException(null, "hlboot.dat");
            }

            var codeData = hlboot.Value.Span;
            try
            {
                logger.Information("Initializing game");
                Native.Native.Current.InitializeCore();
                Native.Native.Current.InitializeGame(codeData, out var ctx);

                logger.Information("Starting game");

                EventSystem.BroadcastEvent<IOnNativeEvent, IOnNativeEvent.Event>(
                    new(IOnNativeEvent.EventId.HL_EV_START_GAME, (nint)Unsafe.AsPointer(ref ctx)));
                return 0;

            }
            catch (Exception ex)
            {
                logger.Fatal(ex, "Uncaught .NET Exception");
                Debugger.BreakForUserUnhandledException(ex);
                Console.Error.WriteLine("[DCCM_FORCE_SHOW_ERROR_REPORT]");
                throw;
            }
        }

    }
}
