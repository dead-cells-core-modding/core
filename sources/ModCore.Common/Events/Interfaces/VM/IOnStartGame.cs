namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// An event raised to start the Haxe entry point of the game.
    /// </summary>
    [Event(true)]
    public interface IOnStartGame
    {
        /// <summary>
        /// Raised to start the Haxe entry point of the game.
        /// </summary>
        /// <param name="context">A pointer to the initialized <c>VMContext</c>.</param>
        void OnStartGame( nint context );
    }
}
