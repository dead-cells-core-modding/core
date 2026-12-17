using ModCore.Storage;
using Newtonsoft.Json;

namespace ModCore
{
    internal class CoreConfig
    {
        public bool DCCMWarningPopup { get; set; } = false;

        public string? NewVersionPopup { get; set; }

        public bool GeneratePseudocodeAssembly { get; set; } = false;
        public bool AllowCloseConsole { get; set; } = false;
        public bool UseGameCDBManager { get; set; } = true;
        public bool AllowLockCursor { get; set; } = true;
        // Enabled by default when neither Steam nor GOG native libs are present
        public bool EnableGoldberg { get; set; } = !File.Exists(FolderInfo.GameRoot.GetFilePath("steam.hdll")) &&
                                                    !File.Exists(FolderInfo.GameRoot.GetFilePath("gog.hdll"));
        public bool AutoRefreshFxAtlas { get; set; } = true;
        public bool SkipLogoSplash { get; set; } = false;
        public bool EnableMesaD3D12 { get; set; } = false;
        public bool DontStartAsDeadCells { get; set; } = false;
        public bool UseOldSFX { get; set; } = true;
        public bool EnableDelayerFix { get; set; } = true;
    }
}
