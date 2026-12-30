using Hashlink;
using Hashlink.Marshaling;
using ModCore.Events.Interfaces.VM;
using ModCore.Modules;

namespace ModCore.Mobile.Modules
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal unsafe class GameStartup : CoreModule<GameStartup>, IOnStartGame
    {
        private void StartGame()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var entry = GameCodeRuntimePatchModule.Instance.GetGameCodeSymbol("hl_entry_point");
            HashlinkNative.hl_blocking(true);
            ((delegate* unmanaged[Cdecl]<void>)entry)();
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
