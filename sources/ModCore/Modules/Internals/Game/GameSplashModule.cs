using dc;
using dc.libs.heaps.slib;
using dc.pr;
using Hashlink.Proxy.Clousre;
using HaxeProxy.Runtime;
using ModCore.Events.Interfaces;

namespace ModCore.Modules.Internals.Game
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal)]
    internal class GameSplashModule : CoreModule<GameSplashModule>,
        IOnAdvancedModuleInitializing
    {
        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            if (Core.Config.Value.SkipLogoSplash)
            {
                (var staticClassName, var instClassName) = GameInfo.IsMobile ?
                    ("pl.$SplashScreen", "pl.SplashScreen")
                    : ("pr.$LogoSplashscreen", "pr.LogoSplashscreen")
                    ;

                HashlinkHooks.Instance.CreateHook("pr.$LogoSplashscreen", "__constructor__", Hook_LogoSplashscreen_onConstructor);
                HashlinkHooks.Instance.CreateHook("pr.LogoSplashscreen", "onResize", Hook_LogoSplashscreen_onResize);

                Hook_Main.onSecondFrame += Hook_Main_onSecondFrame;
            }
        }

        private void Hook_LogoSplashscreen_onConstructor( Action<object, Ref<double>> orig,
             dynamic arg1, Ref<double> delay )
        {
            orig((object)arg1, delay);
            arg1.logoMT.alpha = 0;
            arg1.logoEvilEmpire.alpha = 0;
        }

        private void Hook_LogoSplashscreen_onResize( HashlinkClosure orig, dynamic self )
        {
            self.logoMT.alpha = 0;
            self.logoEvilEmpire.alpha = 0;
        }

        private void Hook_Main_onSecondFrame( Hook_Main.orig_onSecondFrame orig, Main self )
        {
            orig(self);
            Assets.Class.preInit();
            var lss = (dynamic)self.curProcess;
            lss.nextProcess();

        }
    }
}
