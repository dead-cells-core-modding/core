namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// An event raised before the Hashlink GC marks live objects.
    /// </summary>
    [Event]
    public interface IOnBeforeGCMark
    {
        /// <summary>
        /// Raised before the Hashlink GC marks live objects.
        /// </summary>
        void OnBeforeGCMark();
    }
}
