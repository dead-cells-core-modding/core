namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// An event raised after the Hashlink GC marks live objects.
    /// </summary>
    [Event]
    public interface IOnAfterGCMark
    {
        /// <summary>
        /// Raised after the Hashlink GC marks live objects.
        /// </summary>
        void OnAfterGCMark();
    }
}
