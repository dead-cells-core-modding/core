namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Resolves the extracted original game directory supplied by the Android host.
    /// </summary>
    internal static class MobileGameCache
    {
        /// <summary>
        /// The default public path used by the mobile test host.
        /// </summary>
        public const string DefaultRoot = "/storage/emulated/0/Dead Cells Core Modding/deadcells";

        /// <summary>
        /// Gets the extracted APK directory configured by the host.
        /// </summary>
        public static string ResolveRoot()
        {
            var root = Environment.GetEnvironmentVariable("DCCM_ANDROID_GAME_CACHE_ROOT");
            return string.IsNullOrEmpty(root) ? DefaultRoot : root;
        }

        /// <summary>
        /// Gets the game version configured by the host, if any.
        /// </summary>
        public static string? GameVersion => Environment.GetEnvironmentVariable("DCCM_ANDROID_GAME_VERSION");
    }
}
