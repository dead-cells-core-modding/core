using HashlinkNET.Dehlc;
using LibObjectFile.Elf;
using ModCore.Events;
using ModCore.Events.Interfaces.VM;
using ModCore.Mobile.Events.Interfaces;
using ModCore.Mobile.Utils;
using ModCore.Modules;
using ModCore.Storage;
using Newtonsoft.Json;
using System.Diagnostics;
using System.Runtime.InteropServices;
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

        private const string GameCodeInfoVersion = "1";
        private const string GameCodePatchVersion = "1";

        private byte[]? hlcData;
        private byte[]? patchedHLCData;

        private readonly CacheFile cachedMetadataHlboot = new("hlboot.metadata.dat");
        private readonly CacheFile cachedHLCData = new("gamecode.dat");
        private readonly CacheFile cachedPatchHLCData = new("gamecode.patch.dat");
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
                hlcPath = AndroidGameApkExtractor.Prepare();
                if (string.IsNullOrEmpty(hlcPath) || !File.Exists(hlcPath))
                {
                    hlcPath = FolderInfo.CurrentNativeRoot.GetFilePath("libnative-lib.so");
                }
            }

            Logger.Information("Game Code: {path}", hlcPath);

            hlcData = File.ReadAllBytes(hlcPath);

            var hlcHash = SHA384.HashData(hlcData);

            cachedHLCData.UpdateMetadata("hlc", hlcHash);

            if (!cachedHLCData.IsValid)
            {
                cachedHLCData.UpdateCache(hlcData);
            }

            cachedPatchHLCData.UpdateMetadata("hlc", hlcHash);
            cachedPatchHLCData.UpdateMetadata("core_ver", GameInfo.DCCMVersionText);
            cachedPatchHLCData.UpdateMetadata("patch_ver", GameCodePatchVersion);

            if (!cachedPatchHLCData.TryGetCache(out var gameCode))
            {
                using var patchStream = new MemoryStream(hlcData, writable: false);
                var patchElf = ElfFile.Read(patchStream);

                EventSystem.BroadcastEvent<IOnPatchingGameCode, IOnPatchingGameCode.GameCodeContext>(
                    new() { Elf = patchElf, Raw = hlcData });

                using var patchedStream = new MemoryStream();
                patchElf.Write(patchedStream);
                gameCode = patchedStream.ToArray();
                cachedPatchHLCData.UpdateCache(gameCode.Span);
            }

            patchedHLCData = gameCode.ToArray();

            cachedMetadataHlboot.UpdateMetadata("hlc", hlcHash);
            cachedMetadataHlboot.UpdateMetadata("core_ver", GameInfo.DCCMVersionText);
            cachedMetadataHlboot.UpdateMetadata("patch", patchedHLCData);

            if (!cachedMetadataHlboot.TryGetCache(out var hlboot))
            {
                Logger.Information("Generating metadata hlboot");
                var code = HlcMetadataExtractor.Extract(patchedHLCData, new() { NormalizeAnonymousEnums = true });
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
            Debug.Assert(patchedHLCData != null);

            cachedGameCodeInfo.UpdateMetadata("hlc", hlcData);
            cachedGameCodeInfo.UpdateMetadata("core_ver", GameInfo.DCCMVersionText);
            cachedGameCodeInfo.UpdateMetadata("info_ver", GameCodeInfoVersion);
            cachedGameCodeInfo.UpdateMetadata("patch", patchedHLCData);

            if (!cachedGameCodeInfo.TryGetCache(out var gameCodeInfoData))
            {
                var info = new GameCodeInfo();

                using var elfStream = new MemoryStream(patchedHLCData, writable: false);
                var elf = ElfFile.Read(elfStream);

                EventSystem.BroadcastEvent<IOnProcessingGameCode, IOnProcessingGameCode.GameCodeContext>(
                    new() { Elf = elf, Raw = patchedHLCData, Info = info });

                gameCodeInfoData = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(info));
                cachedGameCodeInfo.UpdateCache(gameCodeInfoData.Span);
            }

            var gameCodeInfo = JsonConvert.DeserializeObject<GameCodeInfo>(Encoding.UTF8.GetString(gameCodeInfoData.Span));

            Debug.Assert(gameCodeInfo != null);

            GameCodeInfo = gameCodeInfo;

            var patchedRoot = FolderInfo.CurrentNativeRoot.GetFilePath("hlc_patch");

            Directory.CreateDirectory(patchedRoot);

            var patchedPath = Path.Combine(patchedRoot, "patch_gamecode.so");

            File.WriteAllBytes(patchedPath, patchedHLCData);

            var gcHandle = NativeLibrary.Load(patchedPath);
            var gcBase = Native.Native.Current.GetModuleBaseAddress(gcHandle, Path.GetFileName(patchedPath));

            using var runtimeElfStream = new MemoryStream(patchedHLCData, writable: false);
            var runtimeElf = ElfFile.Read(runtimeElfStream);
            EventSystem.BroadcastEvent<IOnPatchingRuntimeGameCode, IOnPatchingRuntimeGameCode.GameCodeContext>(
                new()
                {
                    Elf = runtimeElf,
                    Raw = patchedHLCData,
                    Handle = gcHandle,
                    BaseAddress = gcBase,
                    Info = GameCodeInfo,
                });
        }

    }
}
