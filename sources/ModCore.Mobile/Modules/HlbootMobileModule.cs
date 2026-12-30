using HashlinkNET.Dehlc;
using LibObjectFile.Elf;
using ModCore.Events;
using ModCore.Events.Interfaces.VM;
using ModCore.Mobile.Events.Interfaces;
using ModCore.Modules;
using ModCore.Storage;
using Newtonsoft.Json;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace ModCore.Mobile.Modules
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal class HlbootMobileModule : CoreModule<HlbootMobileModule>,
        IOnFindingHlboot,
        IOnHashlinkVMReady
    {
        public override int Priority => ModulePriorities.Hlboot;
        public GameCodeInfo GameCodeInfo { get; set; } = null!;

        private byte[]? hlcData;

        private readonly CacheFile cachedMetadataHlboot = new("hlboot.metadata.dat");
        private readonly CacheFile cachedHLCData = new("gamecode.dat");
        private readonly CacheFile cachedGameCodeInfo = new("gamecode.info.json");

        EventResult<ReadOnlyMemory<byte>> IOnFindingHlboot.OnFindingHlboot()
        {
            if (ContextConfig.Config.hlbcOverride != null)
            {
                return new EventResult<ReadOnlyMemory<byte>>(ContextConfig.Config.hlbcOverride.Value);
            }

            var hlcPath = Environment.GetEnvironmentVariable("DCCM_ANDROID_HLC_NATIVE_PATH");

            if (string.IsNullOrEmpty(hlcPath) || !File.Exists(hlcPath))
            {
                hlcPath = FolderInfo.CurrentNativeRoot.GetFilePath("libnative-lib.so");
            }

            if (!File.Exists(hlcPath))
            {
                hlcPath = FindLoadedModulePath("libnative-lib.so") ?? hlcPath;
            }

            Logger.Information("Game Code: {path}", hlcPath);

            hlcData = File.ReadAllBytes(hlcPath);

            var hlcHash = SHA384.HashData(hlcData);

            cachedMetadataHlboot.UpdateMetadata("hlc", hlcHash);
            cachedMetadataHlboot.UpdateMetadata("core_ver", Core.Version);

            cachedHLCData.UpdateMetadata("hlc", hlcHash);

            if (!cachedHLCData.IsValid)
            {
                cachedHLCData.UpdateCache(hlcData);
            }

            if (!cachedMetadataHlboot.TryGetCache(out var hlboot))
            {
                Logger.Information("Generating metadata hlboot");
                var code = HlcMetadataExtractor.Extract(hlcPath, new() { NormalizeAnonymousEnums = true });
                hlboot = code.ToBytes();
                cachedMetadataHlboot.UpdateCache(hlboot.Span);
                return hlboot;
            }
            else
            {
                return hlboot;
            }
        }

        void IOnHashlinkVMReady.OnHashlinkVMReady()
        {
            Debug.Assert(hlcData != null);

            cachedGameCodeInfo.UpdateMetadata("hlc", hlcData);
            cachedGameCodeInfo.UpdateMetadata("core_ver", Core.Version);

            if (!cachedGameCodeInfo.TryGetCache(out var gameCodeInfoData))
            {
                var info = new GameCodeInfo();

                using var elfStream = new MemoryStream(hlcData, writable: false);
                var elf = ElfFile.Read(elfStream);

                EventSystem.BroadcastEvent<IOnProcessingGameCode, IOnProcessingGameCode.GameCodeContext>(
                    new() { Elf = elf, Raw = hlcData, Info = info });

                gameCodeInfoData = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(info));
                cachedGameCodeInfo.UpdateCache(gameCodeInfoData.Span);
            }

            var gameCodeInfo = JsonConvert.DeserializeObject<GameCodeInfo>(Encoding.UTF8.GetString(gameCodeInfoData.Span));

            Debug.Assert(gameCodeInfo != null);



            GameCodeInfo = gameCodeInfo;
        }

        /// <summary>
        /// Android packages native libraries in the APK's lib directory and
        /// extracts them to an install-specific path that is only known from the
        /// loaded module list, not from the core root.
        /// </summary>
        private static string? FindLoadedModulePath( string fileName )
        {
            using var process = Process.GetCurrentProcess();
            foreach (ProcessModule module in process.Modules)
            {
                if (Path.GetFileName(module.FileName)
                    .Equals(fileName, StringComparison.OrdinalIgnoreCase))
                {
                    return module.FileName;
                }
            }
            return null;
        }
    }
}
