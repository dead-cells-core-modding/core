using Hashlink;
using Hashlink.Marshaling;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.Game;
using ModCore.Events.Interfaces.VM;
using ModCore.Modules.Internals;
using Serilog;
using Steamworks;
using System.Runtime.InteropServices;
using System.Text;


namespace ModCore.Modules
{
    /// <summary>
    /// Manages the Hashlink virtual machine, its native library, and native resolution hooks.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important)]
    public unsafe class HashlinkVM : CoreModule<HashlinkVM>,
        IOnCoreModuleInitializing,
        IOnHashlinkVMReady,
        IOnNativeVMReady,
        IOnResolveNativeFunction
    {
        /// <inheritdoc/>
        public override int Priority => ModulePriorities.HashlinkVM;

        /// <summary>
        /// Get the library handle of libhl
        /// </summary>
        public nint LibhlHandle { get; private set; }
        /// <summary>
        /// Get the thread that first initializes DCCM (may not be the main thread)
        /// </summary>
        public Thread MainThread { get; private set; } = null!;


        internal Native.Native.VMContext* Context { get; private set; }


        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void hl_sys_print_handler( char* msg );
        private static readonly hl_sys_print_handler hl_sys_print_del = Hook_hl_sys_print;
        private static readonly ILogger hlprintLogger = Log.ForContext("SourceContext", "Game");
        private static readonly StringBuilder hlprintBuffer = new();

        private static void Hook_hl_sys_print( char* msg )
        {
            char ch;
            while ((ch = *msg++) != 0)
            {
                if (ch == '\n')
                {
                    hlprintLogger.Information(hlprintBuffer.ToString());
                    hlprintBuffer.Clear();
                }
                else
                {
                    hlprintBuffer.Append(ch);
                }
            }
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void hl_sys_exit_handler( int code );
        private readonly static hl_sys_exit_handler hl_sys_exit_del = Hook_hl_sys_exit;

        private static void Hook_hl_sys_exit( int code )
        {
            EventSystem.BroadcastEvent<IOnSaveConfig>();
            EventSystem.BroadcastEvent<IOnGameExit>();

            Logger.Information("Game is exiting");

            if (GameInfo.Platform == GameInfo.PlatformKind.Steam)
            {
                try
                {
                    SteamAPI.Shutdown();
                }
                catch
                {
                }
            }

            Environment.Exit(code);
        }

        void IOnCoreModuleInitializing.OnCoreModuleInitializing()
        {
            Logger.Information("Initalizing HashlinkModule");

            MainThread = Thread.CurrentThread;

            LibhlHandle = Native.Native.Current.LoadLibrary("libhl");

            Logger.Information("Hooking functions");


        }

        void IOnHashlinkVMReady.OnHashlinkVMReady()
        {
            Logger.Information("Initializing Haxe Utils Utils");

            HashlinkMarshal.Initialize(Context->m, HaxeProxyGeneratorModule.Instance.Code);
        }

        void IOnNativeVMReady.OnNativeVMReady( nint context )
        {
            Context = (Native.Native.VMContext*)context;
            EventSystem.BroadcastEvent<IOnHashlinkVMReady>();
        }

        EventResult<nint> IOnResolveNativeFunction.OnResolveNativeFunction( IOnResolveNativeFunction.NativeFunctionInfo info )
        {
            if (info.libname == "std")
            {
                if (info.name == "sys_print")
                {
                    return Marshal.GetFunctionPointerForDelegate(hl_sys_print_del);
                }
                if (info.name == "sys_exit")
                {
                    return Marshal.GetFunctionPointerForDelegate(hl_sys_exit_del);
                }
            }
            return default;
        }
    }
}
