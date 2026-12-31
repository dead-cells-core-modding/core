using dc;
using Hashlink.Proxy.Clousre;
using HaxeProxy.Runtime;
using ModCore.Abstractions;
using ModCore.Desktop.Utils;
using ModCore.Events.Interfaces;
using ModCore.Modules;

namespace ModCore.Desktop.Modules
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal, SupportOSKind.Desktop)]
    internal class DesktopGameSplashModule : CoreModule<DesktopGameSplashModule>,
        IOnAdvancedModuleInitializing
    {
        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            if (!Core.Config.Value.SkipLogoSplash)
            {
                return;
            }

            var splashUtils = new DesktopSplashUtils();
            HashlinkHooks.Instance.CreateHook(splashUtils.SplashStaticClassName, "__constructor__",
                Hook_LogoSplashscreen_onConstructor);
            HashlinkHooks.Instance.CreateHook(splashUtils.SplashClassName, "onResize",
                Hook_LogoSplashscreen_onResize);

            Hook_Main.onSecondFrame += Hook_Main_onSecondFrame;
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
