namespace ModCore.Abstractions
{
    /// <summary>
    /// Exposes the game class names of the splash screen, which differ between desktop and mobile.
    /// </summary>
    public interface ISplashUtils
    {
        /// <summary>
        /// Gets the static class name of the splash screen process.
        /// </summary>
        string SplashStaticClassName { get; }

        /// <summary>
        /// Gets the instance class name of the splash screen process.
        /// </summary>
        string SplashClassName { get; }
    }
}
