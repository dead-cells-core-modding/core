namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// An event raised before the Hashlink VM starts a major garbage collection.
    /// </summary>
    [Event]
    public interface IOnBeforeGC
    {
        /// <summary>
        /// Raised before the Hashlink VM starts a major garbage collection.
        /// </summary>
        void OnBeforeGC();
    }
}
