using Hashlink;
using Hashlink.Marshaling;
using Hashlink.Proxy.Clousre;
using ModCore.Events.Interfaces.VM;
using ModCore.Modules;

namespace ModCore.Desktop.Modules
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Desktop)]
    internal unsafe class GameStartup : CoreModule<GameStartup>, IOnStartGame
    {
        private void StartGame()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var entry = (HashlinkClosure)HashlinkMarshal.ConvertHashlinkObject(
                    &HashlinkVM.Instance.Context->c
                    )!;
            HashlinkNative.hl_blocking(true);

            var action = entry.CreateDelegate<Action>();
            action();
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
