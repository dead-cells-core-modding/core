using HashlinkNET.Bytecode;

namespace ModCore.Abstractions
{
    /// <summary>
    /// Exposes platform identity information that differs between the desktop and mobile game builds.
    /// </summary>
    public interface IPlatformUtils
    {
        /// <summary>
        /// Gets a value indicating whether the game is the mobile build.
        /// </summary>
        bool IsMobile { get; }

        /// <summary>
        /// Gets a value indicating whether the game executes Hashlink bytecode and accepts
        /// <see cref="Events.Interfaces.VM.IOnModifyingHlCode"/> changes.
        /// </summary>
        bool SupportsBytecodeModification { get; }

        /// <summary>
        /// Determines the distribution platform of the game from its loaded bytecode.
        /// </summary>
        /// <param name="code">The loaded game bytecode.</param>
        /// <returns>The detected platform, or <see cref="GameInfo.PlatformKind.Unknown"/> when it cannot be determined.</returns>
        GameInfo.PlatformKind GetPlatformKind( HlCode code );
    }
}
