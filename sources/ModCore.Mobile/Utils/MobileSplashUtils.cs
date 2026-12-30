using ModCore.Abstractions;
namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Implements the mobile splash screen class names for the shared core.
    /// </summary>
    internal sealed class MobileSplashUtils : ISplashUtils
    {
        /// <inheritdoc/>
        public string SplashStaticClassName => "pl.$SplashScreen";

        /// <inheritdoc/>
        public string SplashClassName => "pl.SplashScreen";
    }
}
