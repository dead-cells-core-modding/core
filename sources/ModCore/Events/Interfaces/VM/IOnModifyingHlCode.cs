using HashlinkNET.Bytecode;

namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// Raised after the GameProxy assembly has been generated, allowing handlers
    /// to modify the parsed game bytecode.
    /// <para>
    /// Changes made to <see cref="HlCode"/> are re-serialized and loaded by the
    /// Hashlink VM. The already generated GameProxy is not affected, so its shape
    /// must still match the original bytecode.
    /// </para>
    /// </summary>
    [Event(true)]
    public interface IOnModifyingHlCode
    {
        /// <summary>
        /// Raised after the GameProxy assembly has been generated, allowing the
        /// parsed game bytecode to be modified before it is loaded.
        /// </summary>
        /// <param name="code">The parsed game bytecode to modify.</param>
        public void OnModifyingHlCode( HlCode code );
    }
}
