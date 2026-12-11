using Newtonsoft.Json;

namespace ModCore.Mods
{
    /// <summary>
    /// Mod metadata for a side-loaded resource pak mod.
    /// </summary>
    public class SideResModInfo : ModInfo
    {
        /// <summary>
        /// The pak files to load from the mod root.
        /// </summary>
        [JsonProperty("paks")]
        public required List<string> Paks { get; set; }

        /// <summary>
        /// Whether the mod is distributed through the Steam Workshop.
        /// </summary>
        [JsonProperty("workshop")]
        public bool Workshop { get; set; }
    }
}
