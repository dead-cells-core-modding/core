using ModCore.Abstractions;
using HashlinkNET.Bytecode;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Implements the mobile platform identity for the shared core.
    /// </summary>
    internal sealed class MobilePlatformUtils : IPlatformUtils
    {
        /// <inheritdoc/>
        public bool IsMobile => true;

        /// <inheritdoc/>
        public bool SupportsBytecodeModification => false;

        /// <inheritdoc/>
        public GameInfo.PlatformKind GetPlatformKind( HlCode code )
        {
            return code.FindType("dc.pl.BilibiliSDK") is not null
                ? GameInfo.PlatformKind.MobileBilibili
                : GameInfo.PlatformKind.Unknown;
        }
    }
}
