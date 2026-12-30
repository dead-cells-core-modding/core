using Newtonsoft.Json.Linq;

namespace ModCore.Mobile
{
    /// <summary>
    /// Cached information about the mobile game code, filled by handlers of
    /// <see cref="Events.Interfaces.IOnProcessingGameCode"/>.
    /// </summary>
    public class GameCodeInfo
    {
        /// <summary>
        /// Gets or sets the native symbol table of the game code.
        /// </summary>
        public Dictionary<string, nint> SymTable { get; set; } = [];
        /// <summary>
        /// Gets or sets extra data stored by game code processors, keyed by processor-defined names.
        /// </summary>
        public Dictionary<string, JObject> ExtraData { get; set; } = [];
    }
}
