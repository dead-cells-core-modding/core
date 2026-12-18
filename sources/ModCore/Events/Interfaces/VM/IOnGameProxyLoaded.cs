namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// Raised after the GameProxy assembly has been loaded but before the game
    /// bytecode is read by the Hashlink VM.
    /// <para>
    /// Mods are constructed here so their event receivers are registered before
    /// code-loading events such as <see cref="IOnModifyingHlCode"/>. Mod
    /// initialization is still deferred until the VM is ready.
    /// </para>
    /// </summary>
    [Event(true)]
    internal interface IOnGameProxyLoaded
    {
        /// <summary>
        /// Raised after the GameProxy assembly has been loaded.
        /// </summary>
        public void OnGameProxyLoaded();
    }
}
