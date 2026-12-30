namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// An event raised when the Hashlink VM has finished initialization.
    /// </summary>
    [Event(true)]
    public interface IOnNativeVMReady
    {
        /// <summary>
        /// Raised when the Hashlink VM has finished initialization.
        /// </summary>
        /// <param name="context">A pointer to the initialized <c>VMContext</c>.</param>
        void OnNativeVMReady( nint context );
    }
}
