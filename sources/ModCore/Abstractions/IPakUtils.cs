using ModCore.Modules;

namespace ModCore.Abstractions
{
    /// <summary>
    /// Exposes the platform-specific pak file system hooking used by <see cref="FsPak"/>.
    /// </summary>
    public interface IPakUtils
    {
        /// <summary>
        /// Installs the platform-specific pak file system hooks.
        /// </summary>
        /// <param name="fsPak">The pak file system module that receives the hooks.</param>
        void HookFsPak( FsPak fsPak );

        /// <summary>
        /// Loads a pak file into the game's pak file system.
        /// </summary>
        /// <param name="path">The path of the pak file to load.</param>
        void LoadPak( string path );
    }
}
