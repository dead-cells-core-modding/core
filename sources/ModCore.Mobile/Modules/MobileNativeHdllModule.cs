using ModCore.Events.Interfaces;
using ModCore.Mobile.Utils;
using ModCore.Modules;
using ModCore.Modules.Internals;

namespace ModCore.Mobile.Modules
{
    /// <summary>
    /// Registers the managed Android native function implementations used by the mobile game code.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal class MobileNativeHdllModule : CoreModule<MobileNativeHdllModule>, IOnCoreModuleInitializing
    {
        public override int Priority => ModulePriorities.NativeModuleResolver + 1;

        void IOnCoreModuleInitializing.OnCoreModuleInitializing()
        {
            var resolver = NativeModuleResolverModule.Instance;
            resolver.RegisterType("bilibili", typeof(MobileBilibiliHdll));
            resolver.RegisterType("mobile", typeof(MobileHdll));
            resolver.RegisterType("android", typeof(MobileAndroidHdll));
            resolver.RegisterType("util", typeof(MobileUtilHdll));
            resolver.RegisterType("userprefs", typeof(MobileUserPrefsHdll));
            resolver.RegisterType("std", typeof(MobileRegexpHdll));
        }
    }
}
