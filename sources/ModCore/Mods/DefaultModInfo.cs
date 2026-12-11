using Newtonsoft.Json;
using System.Reflection;

namespace ModCore.Mods
{
    /// <summary>
    /// Mod metadata for a standard Dead Cells Core Modding mod.
    /// </summary>
    public class DefaultModInfo : ModInfo
    {
        /// <summary>
        /// The full name of the type that serves as the mod entry point.
        /// </summary>
        [JsonProperty("main")]
        public string MainModType { get; set; } = "";

        /// <summary>
        /// The assembly files to load from the mod root.
        /// </summary>
        [JsonProperty("assemblies")]
        public required List<string> Assemblies { get; set; }

        /// <summary>
        /// The assemblies loaded for this mod.
        /// </summary>
        [JsonIgnore]
        public List<Assembly> LoadedAssemblies { get; } = [];
    }
}
