using ModCore.Abstractions;
using ModCore.Mobile.Utils;
using ModCore.Events.Interfaces.VM;
using ModCore.Modules;

namespace ModCore.Mobile.Modules
{
    /// <summary>
    /// Registers the mobile platform implementations for the shared core.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        CoreModuleAttribute.SupportOSKind.Android)]
    internal class MobilePlatformModule : CoreModule<MobilePlatformModule>, IOnGameProxyLoaded
    {
        /// <inheritdoc/>
        public override int Priority => ModulePriorities.PlatformUtils;

        public MobilePlatformModule()
        {
            Platform.Register<MobilePlatformUtils>();
            Platform.Register<MobileSplashUtils>();
        }

        void IOnGameProxyLoaded.OnGameProxyLoaded()
        {
            Platform.Register<MobilePakUtils>();
            Platform.Register<MobileTextUtils>();
            Platform.Register<MobileFileUtils>();
            Platform.Register<MobileOptionsWidgetUtils>();
        }
    }
}
