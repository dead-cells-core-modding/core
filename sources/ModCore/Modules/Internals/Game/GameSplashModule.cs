using dc;
using dc.libs.heaps.slib;
using dc.pr;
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
                Hook__LogoSplashscreen.__constructor__ += Hook_LogoSplashscreen_onConstructor;
                Hook_LogoSplashscreen.onResize += Hook_LogoSplashscreen_onResize;
                Hook_Main.onSecondFrame += Hook_Main_onSecondFrame;
            }
        }

        private void Hook_LogoSplashscreen_onConstructor( Hook__LogoSplashscreen.orig___constructor__ orig,
             LogoSplashscreen arg1, Ref<double> delay )
        {
            orig(arg1, delay);
            arg1.logoMT.alpha = 0;
            arg1.logoEvilEmpire.alpha = 0;
        }

        private void Hook_LogoSplashscreen_onResize( Hook_LogoSplashscreen.orig_onResize orig, LogoSplashscreen self )
        {
            self.logoMT.alpha = 0;
            self.logoEvilEmpire.alpha = 0;
        }

        private void Hook_Main_onSecondFrame( Hook_Main.orig_onSecondFrame orig, Main self )
        {
            orig(self);
            Assets.Class.preInit();
            var lss = (LogoSplashscreen)self.curProcess;
            lss.nextProcess();

        }
    }
}
