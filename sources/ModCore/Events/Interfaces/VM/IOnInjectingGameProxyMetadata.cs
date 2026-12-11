using HashlinkNET.Bytecode;
using ModCore.Storage;

namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// Raised before the GameProxy cache validity is checked, allowing handlers to
    /// inject or update cache metadata.
    /// </summary>
    [Event]
    internal interface IOnInjectingGameProxyMetadata
    {
        /// <summary>
        /// Describes the code and cache being processed.
        /// </summary>
        /// <param name="Code">The parsed game code.</param>
        /// <param name="Hlboot">The raw hlboot bytes.</param>
        /// <param name="ProxyCache">The GameProxy cache whose metadata may be updated.</param>
        public readonly record struct Data(
            HlCode Code,
            ReadOnlyMemory<byte> Hlboot,
            CacheFile ProxyCache );

        /// <summary>
        /// Raised before the GameProxy cache validity is checked.
        /// </summary>
        /// <param name="data">The code and cache being processed.</param>
        public void OnInjectingGameProxyMetadata( Data data );
    }
}
