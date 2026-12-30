
using dc;
using dc.haxe;
using dc.hxd;
using dc.hxd.res;
using dc.libs.heaps.slib;
using dc.pr;
using dc.ui;
using Hashlink.Marshaling;
using Hashlink.Proxy.Clousre;
using HaxeProxy.Runtime;
using ModCore.Events.Interfaces.VM;

namespace ModCore.Modules
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal | CoreModuleAttribute.CoreModuleKind.Important)]
    internal unsafe class GameStartup : CoreModule<GameStartup>, IOnStartGame
    {
        private void StartGame()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var entry = (HashlinkClosure)HashlinkMarshal.ConvertHashlinkObject(
                    &HashlinkVM.Instance.Context->c
                    )!;
            hl_blocking(true);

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
