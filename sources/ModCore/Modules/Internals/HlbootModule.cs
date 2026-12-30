using ModCore.Events;
using ModCore.Events.Interfaces.VM;
using ModCore.Storage;
using System.Runtime.InteropServices;

namespace ModCore.Modules.Internals
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important)]
    internal class HlbootModule : CoreModule<HlbootModule>
    {
        public override int Priority => ModulePriorities.Hlboot;

        /// <summary>
        /// Reads the hlboot bytecode from the configured override, the hlboot path, or the game executable.
        /// </summary>
        /// <returns>The raw hlboot bytecode.</returns>
        /// <exception cref="FileNotFoundException">The hlboot bytecode could not be found.</exception>
        public ReadOnlySpan<byte> LoadHlbootData()
        {
            if (ContextConfig.Config.hlbcOverride != null)
            {
                return ContextConfig.Config.hlbcOverride.Value.Span;
            }

            var hlbootPath = Environment.GetEnvironmentVariable("DCCM_HLBOOT_PATH");
            if (string.IsNullOrEmpty(hlbootPath))
            {
                hlbootPath = FolderInfo.GameRoot.GetFilePath("hlboot.dat");
            }

            var result = EventSystem.BroadcastEvent<IOnFindingHlboot, string, ReadOnlyMemory<byte>>(hlbootPath);
            if (result.HasValue)
            {
                return result.Value.Span;
            }

            Logger.Information("Finding hlboot.dat");
            if (File.Exists(hlbootPath))
            {
                return File.ReadAllBytes(hlbootPath);
            }

            if (GameInfo.IsDesktop)
            {
                if (OperatingSystem.IsWindows())
                {
                    var exeName = "deadcells_gl.exe";
                    Logger.Information("Loading hlboot.dat from {name}", exeName);
                    var data = Native.Native.Current.GetHlbootDataFromExe(FolderInfo.GameRoot.GetFilePath(exeName));
                    if (!data.IsEmpty)
                    {
                        return data;
                    }
                }
            }
            else
            {
                //
            }
            throw new FileNotFoundException(null, "hlboot.dat");
        }
    }
}
