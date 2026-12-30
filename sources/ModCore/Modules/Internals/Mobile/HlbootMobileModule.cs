using HashlinkNET.Dehlc;
using ModCore.Events;
using ModCore.Events.Interfaces.VM;
using ModCore.Storage;

namespace ModCore.Modules.Internals.Mobile
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        CoreModuleAttribute.SupportOSKind.Android)]
    internal class HlbootMobileModule : CoreModule<HlbootMobileModule>, IOnFindingHlboot
    {
        public override int Priority => ModulePriorities.Hlboot;

        private readonly CacheFile cachedMetadataHlboot = new("hlboot.metadata.dat");

        EventResult<ReadOnlyMemory<byte>> IOnFindingHlboot.OnFindingHlboot()
        {
            if (ContextConfig.Config.hlbcOverride != null)
            {
                return new EventResult<ReadOnlyMemory<byte>>(ContextConfig.Config.hlbcOverride.Value);
            }

            var hlcPath = FolderInfo.CurrentNativeRoot.GetFilePath("libnative-lib.so");

            var hlcData = File.ReadAllBytes(hlcPath);

            cachedMetadataHlboot.UpdateMetadata("hlc", hlcData);

            if(!cachedMetadataHlboot.TryGetCache(out var hlboot))
            {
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
    }
}
