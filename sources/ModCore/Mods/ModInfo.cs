using ModCore.Storage;
using Newtonsoft.Json;

#pragma warning disable CS1591

namespace ModCore.Mods
{
    /// <summary>
    /// Indicates mod information
    /// </summary>
    public class ModInfo
    {
        [JsonProperty("name")]
        public required string Name { get; set; }
        [JsonProperty("version")]
        public required string Version { get; set; }
        [JsonProperty("type")]
        public required string Type { get; set; }
        /// <summary>
        /// Gets or sets the target platform of the mod: <c>desktop</c>, <c>mobile</c>, or <c>all</c>.
        /// Defaults to <c>desktop</c> for mods that omit the field.
        /// </summary>
        [JsonProperty("platform")]
        public string Platform { get; set; } = "desktop";
        [JsonProperty("dependencies")]
        public List<string> Dependencies { get; set; } = [];
        [JsonProperty("repositoryUrl")]
        public string RepositoryUrl { get; set; } = "";
        [JsonProperty("license")]
        public string License { get; set; } = "";
        [JsonProperty("dccmversion")]
        public string? DCCMVersion { get; set; }

        [JsonIgnore]
        public FolderInfo ModRoot { get; set; } = null!;
        [JsonIgnore]
        public FolderInfo ModDataRoot { get; set; } = null!;
    }
}
