using ModCore.Abstractions;
using HashlinkNET.Bytecode;

namespace ModCore.Desktop.Utils
{
    /// <summary>
    /// Implements the desktop platform identity for the shared core.
    /// </summary>
    internal sealed class DesktopPlatformUtils : IPlatformUtils
    {
        /// <inheritdoc/>
        public bool IsMobile => false;

        /// <inheritdoc/>
        public bool SupportsBytecodeModification => true;

        /// <inheritdoc/>
        public GameInfo.PlatformKind GetPlatformKind( HlCode code )
        {
            return GameInfo.PlatformKind.Unknown;
        }
    }
}
