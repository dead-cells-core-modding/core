using dc;
using dc.haxe;
using dc.haxe.ds;
using dc.hxd;
using Hashlink;
using HashlinkNET.Bytecode;
using HaxeProxy.Runtime;
using HaxeProxy.Runtime.Internals;
using ModCore;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.Game;
using ModCore.Events.Interfaces.VM;
using ModCore.Modules;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace TestRunner
{
    public class GameContext : IEventReceiver, IOnBeforeGameInit,
        IOnAdvancedModuleInitializing,
        IOnModifyingHlCode
    {
        private readonly ManualResetEvent gameInitEvent = new(false);
        private readonly Thread gameThread;

        int IEventReceiver.Priority => 100000;

        /// <summary>
        /// The value the body of <see cref="ModifiedPseudocodeMethod"/> is rewritten to return.
        /// </summary>
        public const int ModifiedSpecialValue = 0x0C0FFEE;

        /// <summary>
        /// A fixed GameProxy method whose opcodes are rewritten during code loading.
        /// </summary>
        public static MethodInfo? ModifiedPseudocodeMethod { get; private set; }

        /// <summary>
        /// The findex of <see cref="ModifiedPseudocodeMethod"/>.
        /// </summary>
        public static int ModifiedFunctionIndex { get; private set; }

        private void GameThread()
        {
            //Console.WriteLine("Setup Core Config");
            Core.Config.Value = new()
            {
                AllowCloseConsole = false,
                EnableGoldberg = true,
                SkipLogoSplash = true,
                GeneratePseudocodeAssembly = true
            };
            ContextConfig.Config = ContextConfig.Default with
            {
                consoleOutput = Debugger.IsAttached || Environment.GetEnvironmentVariable("DCCM_TEST_OUTPUT") == "1",
                disableWorkerProcessUtils = true,
                suppressFatalWindows = true,
                dontStartAsDeadCells = true
            };
            //Console.WriteLine("Setup receiver");
            EventSystem.AddReceiver(this);
            //Console.WriteLine("Start game");
            Startup.StartGame();
        }

        void IOnBeforeGameInit.OnBeforeGameInit()
        {
            gameInitEvent.Set();
            while (true)
            {
                Thread.Yield();
            }
        }

        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {

            HaxeProxyUtils.UseCSharpVersionCode(typeof(dc.hxd.System), false);
            HaxeProxyUtils.UseCSharpVersionCode(typeof(_System), false);
            HaxeProxyUtils.UseCSharpVersionCode(typeof(EntryPoint), false);
            HaxeProxyUtils.UseCSharpVersionCode(typeof(_EntryPoint), false);
            HaxeProxyUtils.UseCSharpVersionCode(typeof(_Boot), false);
            HaxeProxyUtils.UseCSharpVersionCode(typeof(Boot), false);
            HaxeProxyUtils.UseCSharpVersionCode(typeof(_Type), false);
            HaxeProxyUtils.UseCSharpVersionCode(typeof(EnumValueMap), false);
            HaxeProxyUtils.UseCSharpVersionCode(typeof(BalancedTree), false);
        }

        void IOnModifyingHlCode.OnModifyingHlCode( HlCode code )
        {
            // GameProxy is already loaded at this point, so the HashlinkFIndex of
            // the fixed target method can be read from its generated type.
            var asm = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "GameProxy");
            var method = asm?.GetType("dc.pow._CollectorSpin")
                ?.GetMethod("s_getTierDamage",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            if (method?.GetCustomAttribute<HashlinkFIndexAttribute>() is not { } fidx)
            {
                throw new InvalidOperationException(
                    "The fixed test function 'dc.pow._CollectorSpin.s_getTierDamage' was not found in GameProxy.");
            }

            var func = code.GetFunctionById(fidx.Index)
                ?? throw new InvalidOperationException($"Hashlink function {fidx.Index} was not found.");

            var intIndex = code.Ints.IndexOf(ModifiedSpecialValue);
            if (intIndex < 0)
            {
                intIndex = code.Ints.Count;
                code.Ints.Add(ModifiedSpecialValue);
            }

            // Clear the body and replace it with:
            //   register0 = ints[intIndex];
            //   return register0;
            func.Opcodes =
            [
                new HlOpcode(HlOpcodeKind.Int, 0, intIndex),
                new HlOpcode(HlOpcodeKind.Ret, 0),
            ];

            // The debug info and assignments are sized to the original opcode
            // count, so they must be regenerated to match the new body or the
            // re-serialized stream would be misaligned.
            if (code.HasDebug)
            {
                var file = func.Debug is { Length: > 0 } debug
                    ? debug[0].FileName
                    : code.DebugFiles.FirstOrDefault();
                var line = func.Debug is { Length: > 0 } debug2 ? debug2[0].Line : 0;
                func.Debug =
                [
                    new HlFunDebug(file, line),
                    new HlFunDebug(file, line),
                ];
                func.Assigns = [];
            }

            ModifiedPseudocodeMethod = method;
            ModifiedFunctionIndex = fidx.Index;
        }

        public GameContext()
        {
            //Console.WriteLine("Setup enviroment variables");
            var gamePath = Environment.GetEnvironmentVariable("DEAD_CELLS_GAME_PATH");
            if (string.IsNullOrEmpty(gamePath))
            {
                throw new InvalidOperationException(
                    "DEAD_CELLS_GAME_PATH environment variable is not set. " +
                    "Please set it to the Dead Cells game installation directory, e.g.:\n" +
                    "  export DEAD_CELLS_GAME_PATH=\"path to Dead Cells\"");
            }
            var testRoot = Path.Combine(gamePath, "coremod", "test");
            Environment.SetEnvironmentVariable("DCCM_OverridePath_CORE_ROOT",
                Path.Combine(gamePath, "coremod"));
            Environment.SetEnvironmentVariable("DCCM_OverridePath_CORE_CONFIG",
                Path.Combine(testRoot, "config"));
            Environment.SetEnvironmentVariable("DCCM_OverridePath_CORE_LOGS",
                Path.Combine(testRoot, "logs"));

            //Console.WriteLine("Start game thread");
            gameThread = new Thread(GameThread)
            {
                Name = "Game Thread",
                IsBackground = true
            };

            gameThread.Start();
            gameInitEvent.WaitOne();
            HashlinkThread.RegisterThread();
        }
    }
}
