using ModCore.Abstractions;
namespace ModCore.Desktop.Utils
{
    /// <summary>
    /// Implements the desktop splash screen class names for the shared core.
    /// </summary>
    internal sealed class DesktopSplashUtils : ISplashUtils
    {
        /// <inheritdoc/>
        public string SplashStaticClassName => "pr.$LogoSplashscreen";

        /// <inheritdoc/>
        public string SplashClassName => "pr.LogoSplashscreen";
    }
}
