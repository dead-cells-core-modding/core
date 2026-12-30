namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// An event raised when the framework searches for the hlboot bytecode.
    /// </summary>
    [Event(false)]
    public interface IOnFindingHlboot
    {
        /// <summary>
        /// Raised when the framework searches for the hlboot bytecode.
        /// </summary>
        /// <param name="hlbootPath">The default path where hlboot.dat is expected.</param>
        /// <returns>The hlboot bytecode, or the default value to continue with the default lookup.</returns>
        EventResult<ReadOnlyMemory<byte>> OnFindingHlboot( string hlbootPath );
    }
}
