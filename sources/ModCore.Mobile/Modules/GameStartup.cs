using Hashlink;
using Hashlink.Marshaling;
using Hashlink.Proxy.Clousre;
using ModCore.Events.Interfaces.VM;
using ModCore.Modules;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ModCore.Mobile.Modules
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal unsafe class GameStartup : CoreModule<GameStartup>, IOnStartGame
    {
        private static NativeHooks.HookHandle? funInitHook;
        private static HashlinkClosure? funInitClosure;
        private static Exception? funInitException;

        private void StartGame()
        {
            HashlinkMarshal.EnsureThreadRegistered();
            InstallFunInitHook();

            var entry = GameCodeRuntimePatchModule.Instance.GetGameCodeSymbol("hl_entry_point");
            HashlinkNative.hl_blocking(true);
            Logger.Information("Lifecycle Mobile: calling hl_entry_point");
            ((delegate* unmanaged[Cdecl]<void>)entry)();
            Logger.Information("Lifecycle Mobile: hl_entry_point returned");
        }

        private static void InstallFunInitHook()
        {
            if (funInitHook != null)
            {
                return;
            }

            var function = GameCodeRuntimePatchModule.Instance.GetGameCodeFunction("fun$init");
            var source = GameCodeRuntimePatchModule.Instance.GetGameCodeSymbol("fun$init");
            var hook = NativeHooks.Instance.CreateHook(
                source,
                (nint)(delegate* unmanaged[Cdecl]<void>)&Hook_fun_init,
                applyByDefault: true);
            funInitHook = hook;
            funInitClosure = function.CreateClosure(hook.Original);
            Logger.Information(
                "Lifecycle Mobile: fun$init hook installed (findex={FunctionIndex}, original=0x{Original:X})",
                function.FunctionIndex,
                hook.Original);
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void Hook_fun_init()
        {
            funInitException = null;
            try
            {
                Logger.Information("Lifecycle Mobile: fun$init enter");
                funInitClosure!.DynamicInvoke();
                Logger.Information("Lifecycle Mobile: fun$init leave");
            }
            catch (Exception ex)
            {
                funInitException = ex;
                Logger.Error(ex, "Lifecycle Mobile: fun$init failed");
            }
        }

        void IOnStartGame.OnStartGame( nint context )
        {
            try
            {
                StartGame();
            }
            catch (Exception ex)
            {
                Logger.Fatal(ex, "Fatal Error");
                System.Console.Error.WriteLine("[DCCM_FORCE_SHOW_ERROR_REPORT]");
                Environment.Exit(-1);
                throw;
            }
        }
    }
}
