using Newtonsoft.Json;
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
        /// Gets or sets the virtual relative address of each defined game-code symbol.
        /// Add the module load base to reach the symbol in memory.
        /// </summary>
        public Dictionary<string, nint> SymTable { get; set; } = [];
        /// <summary>
        /// Gets or sets the GOT slot address of each type's <c>hl_type*</c>, indexed by the
        /// type index of the metadata recovered by HashlinkNET.Dehlc. Add the module load
        /// base to reach the slot; the slot holds the native <c>hl_type*</c> pointer.
        /// A zero entry means the type has no GOT slot.
        /// </summary>
        public nint[] TypeGOTSlots { get; set; } = [];
        /// <summary>
        /// Gets or sets the GLOB_DAT GOT slot addresses for HLC global variables.
        /// </summary>
        [JsonProperty]
        internal nint[] GlobalGOTSlots { get; set; } = [];
        /// <summary>
        /// Gets or sets the original HLC global slot addresses matching <see cref="GlobalGOTSlots"/>.
        /// </summary>
        [JsonProperty]
        internal nint[] GlobalAddresses { get; set; } = [];
        [JsonProperty]
        internal nint[] GlobalAbsAddresses { get; set; } = [];
        [JsonProperty]
        internal nint[] GlobalAbsSlots { get; set; } = [];
        /// <summary>
        /// Gets or sets the virtual relative address of the game code <c>.text</c> section.
        /// </summary>
        [JsonProperty]
        internal nint TextStart { get; set; }
        /// <summary>
        /// Gets or sets the size of the game code <c>.text</c> section.
        /// </summary>
        [JsonProperty]
        internal nint TextSize { get; set; }
        /// <summary>
        /// Gets or sets the imported symbol name for each GOT slot address.
        /// </summary>
        [JsonProperty]
        internal Dictionary<long, string> ImportGOTSlots { get; set; } = [];
        /// <summary>
        /// Gets or sets the target virtual relative address of each entry in
        /// <c>hl_functions_ptrs</c>, indexed by the Hashlink function index.
        /// Add the module load base to call the function.
        /// </summary>
        public nint[] FunctionPtrs { get; set; } = [];
        /// <summary>
        /// Gets or sets the virtual relative address of each Hashlink internal (native)
        /// function, keyed by the Hashlink function index.
        /// </summary>
        public Dictionary<int, nint> NativeFunctions { get; set; } = [];
        /// <summary>
        /// Gets or sets extra data stored by game code processors, keyed by processor-defined names.
        /// </summary>
        public Dictionary<string, JObject> ExtraData { get; set; } = [];
    }
}
