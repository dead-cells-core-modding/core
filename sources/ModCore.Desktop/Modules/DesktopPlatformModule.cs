using ModCore.Abstractions;
using ModCore.Desktop.Utils;
using ModCore.Events.Interfaces.VM;
using ModCore.Modules;

namespace ModCore.Desktop.Modules
{
    /// <summary>
    /// Registers the desktop platform implementations for the shared core.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        CoreModuleAttribute.SupportOSKind.Desktop)]
    internal class DesktopPlatformModule : CoreModule<DesktopPlatformModule>, IOnGameProxyLoaded
    {
        /// <inheritdoc/>
        public override int Priority => ModulePriorities.PlatformUtils;

        public DesktopPlatformModule()
        {
            Platform.Register<DesktopPlatformUtils>();
            Platform.Register<DesktopSplashUtils>();
        }

        void IOnGameProxyLoaded.OnGameProxyLoaded()
        {
            Platform.Register<DesktopPakUtils>();
            Platform.Register<DesktopTextUtils>();
            Platform.Register<DesktopFileUtils>();
            Platform.Register<DesktopOptionsWidgetUtils>();
        }
    }
}
