using dc;
using dc.libs;
using ModCore.Modules;
using System.Reflection;

namespace ModCore
{
    /// <summary>
    /// Provides information about the running game.
    /// </summary>
    public static class GameInfo
    {
        /// <summary>
        /// Specifies the current platform types for the game.
        /// </summary>
        public enum PlatformKind
        {
            /// <summary>
            /// Represents an unknown or unspecified value
            /// </summary>
            Unknown,

            /// <summary>
            /// Represents Steam
            /// </summary>
            Steam,

            /// <summary>
            /// Represents GOG
            /// </summary>
            GOG,

            /// <summary>
            /// Represents Mobile Bilibili
            /// </summary>
            MobileBilibili
        }
        /// <summary>
        /// Gets the current version number of the game.
        /// </summary>
        public static int GameVersion {
            get {
                if (OperatingSystem.IsAndroid())
                {
                    var text = Environment.GetEnvironmentVariable("DCCM_ANDROID_GAME_VERSION");
                    if (Version.TryParse(text?.Split('-')[0], out var version))
                    {
                        return (version.Major * 10) + version.Minor;
                    }
                    return 0;
                }
                return Main.Class.GAME_VERSION;
            }
        }

        /// <summary>
        /// Gets the build date of the game.
        /// </summary>
        public static string BuildDate =>
            OperatingSystem.IsAndroid() ? "unknown" : GitVersion.Class.BUILD_DT.ToString();

        private static readonly long dccmBuildTimeUnixMs = GetDCCMBuildTimeUnixMs();

        /// <summary>
        /// Gets the version of the DCCM.
        /// </summary>
        public static Version DCCMVersion { get; } = typeof(GameInfo).Assembly.GetName().Version!;

        /// <summary>
        /// Gets an opaque version identifier of the DCCM in the form
        /// <c>{Core.Version}-{build time}</c>, where the build time is a Unix timestamp
        /// in milliseconds. It is intended for logging and cache metadata.
        /// </summary>
        public static string DCCMVersionText { get; } = $"{Core.Version}-{dccmBuildTimeUnixMs}";

        /// <summary>
        /// Gets the current platform on which the game is running.
        /// </summary>
        public static PlatformKind Platform { get; internal set; } = PlatformKind.Unknown;

        /// <summary>
        /// Gets a value indicating whether the game is running with mobile platform.
        /// </summary>
        public static bool IsMobile => ModCore.Abstractions.Platform.PlatformUtils.IsMobile;

        /// <summary>
        /// Gets a value indicating whether the game is running with desktop platform.
        /// </summary>
        public static bool IsDesktop => !IsMobile;

        /// <summary>
        /// Gets the computed HLBoot hash value as a byte array.
        /// </summary>
        public static byte[] HlbootHash { get; internal set; } = [];

        private static long GetDCCMBuildTimeUnixMs()
        {
            var value = typeof(GameInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(attribute => attribute.Key == "DCCMBuildTimeUnixMs")?.Value;
            return long.TryParse(value, out var buildTime) ? buildTime : 0;
        }
    }
}
