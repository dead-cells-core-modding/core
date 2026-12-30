using ModCore.Events;
using ModCore.Events.Interfaces.VM;
using ModCore.Modules;
using ModCore.Storage;

namespace ModCore.Desktop.Modules
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        CoreModuleAttribute.SupportOSKind.Desktop)]
    internal class HlbootDesktopModule : CoreModule<HlbootDesktopModule>, IOnFindingHlboot
    {
        public override int Priority => ModulePriorities.Hlboot;

        EventResult<ReadOnlyMemory<byte>> IOnFindingHlboot.OnFindingHlboot()
        {
            if (ContextConfig.Config.hlbcOverride != null)
            {
                return new EventResult<ReadOnlyMemory<byte>>(ContextConfig.Config.hlbcOverride.Value);
            }

            var hlbootPath = Environment.GetEnvironmentVariable("DCCM_HLBOOT_PATH");
            if (string.IsNullOrEmpty(hlbootPath))
            {
                hlbootPath = FolderInfo.GameRoot.GetFilePath("hlboot.dat");
            }

            Logger.Information("Finding hlboot.dat");
            if (File.Exists(hlbootPath))
            {
                return new EventResult<ReadOnlyMemory<byte>>(File.ReadAllBytes(hlbootPath));
            }

            if (OperatingSystem.IsWindows())
            {
                var exeName = "deadcells_gl.exe";
                Logger.Information("Loading hlboot.dat from {name}", exeName);
                var data = Native.Native.Current.GetHlbootDataFromExe(FolderInfo.GameRoot.GetFilePath(exeName));
                if (!data.IsEmpty)
                {
                    return new EventResult<ReadOnlyMemory<byte>>(data.ToArray());
                }
            }

            return default;
        }
    }
}
