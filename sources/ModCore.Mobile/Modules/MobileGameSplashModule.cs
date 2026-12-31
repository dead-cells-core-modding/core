using dc;
using Hashlink.Proxy.Clousre;
using Hashlink.Proxy.Objects;
using HaxeProxy.Runtime;
using ModCore.Abstractions;
using ModCore.Events.Interfaces;
using ModCore.Mobile.Utils;
using ModCore.Modules;

namespace ModCore.Mobile.Modules
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal, SupportOSKind.Android)]
    internal class MobileGameSplashModule : CoreModule<MobileGameSplashModule>,
        IOnAdvancedModuleInitializing
    {
        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            if (!Core.Config.Value.SkipLogoSplash)
            {
                return;
            }

            var splashUtils = new MobileSplashUtils();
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
            HideLogoField((object)arg1, "logoMT");
            HideLogoField((object)arg1, "logoEvilEmpire");
        }

        private void Hook_LogoSplashscreen_onResize( HashlinkClosure orig, dynamic self )
        {
            HideLogoField((object)self, "logoMT");
            HideLogoField((object)self, "logoEvilEmpire");
        }

        private static void HideLogoField( object self, string fieldName )
        {
            if (self is not HashlinkObject obj || !obj.HasField(fieldName))
            {
                return;
            }

            if (obj.GetFieldValue(fieldName) is HashlinkObject logo && logo.HasField("alpha"))
            {
                logo.SetFieldValue("alpha", 0);
            }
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
