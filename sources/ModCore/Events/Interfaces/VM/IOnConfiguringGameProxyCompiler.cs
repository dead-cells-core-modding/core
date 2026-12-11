using HashlinkNET.Bytecode;
using HashlinkNET.Compiler;

namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// Raised before the GameProxy assembly is generated, allowing handlers to
    /// modify the compiler configuration.
    /// </summary>
    [Event]
    internal interface IOnConfiguringGameProxyCompiler
    {
        /// <summary>
        /// Describes the code and compiler being configured.
        /// </summary>
        /// <param name="Code">The parsed game code.</param>
        /// <param name="Hlboot">The raw hlboot bytes.</param>
        /// <param name="Config">The compiler configuration that may be modified.</param>
        public readonly record struct Data(
            HlCode Code,
            ReadOnlyMemory<byte> Hlboot,
            CompileConfig Config );

        /// <summary>
        /// Raised before the GameProxy assembly is generated.
        /// </summary>
        /// <param name="data">The code and compiler being configured.</param>
        public void OnConfiguringGameProxyCompiler( Data data );
    }
}
