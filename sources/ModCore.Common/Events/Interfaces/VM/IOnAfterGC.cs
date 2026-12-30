namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// An event raised after the Hashlink VM finishes a major garbage collection.
    /// </summary>
    [Event]
    public interface IOnAfterGC
    {
        /// <summary>
        /// Raised after the Hashlink VM finishes a major garbage collection.
        /// </summary>
        void OnAfterGC();
    }
}
