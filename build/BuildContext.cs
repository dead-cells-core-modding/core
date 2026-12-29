using System.Runtime.InteropServices;
using Cake.Common;
using Cake.Common.Build;
using Cake.Common.Tools.Command;
using Cake.Core;
using Cake.Core.IO;
using Cake.Core.Tooling;
using Cake.Frosting;
using SysPath = System.IO.Path;

namespace DCCM.Build;

/// <summary>
/// Shared state and paths used by every build task.
/// </summary>
public sealed class BuildContext : FrostingContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BuildContext"/> class.
    /// </summary>
    /// <param name="context">The underlying Cake context.</param>
    public BuildContext(ICakeContext context)
        : base(context)
    {
    }

    /// <summary>Gets the build configuration (Debug or Release).</summary>
    public string BuildConfiguration => this.Argument("configuration", this.BuildSystem().IsLocalBuild ? "Debug" : "Release");

    /// <summary>Gets the host OS platform key (win, linux or android).</summary>
    public string CurrentOSPlatform =>
        OperatingSystem.IsAndroid() ? "android" :
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "win" :
        RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? "linux" :
        throw new NotSupportedException($"Unsupported host OS platform: {RuntimeInformation.OSDescription}");

    /// <summary>Gets the target architecture key (x64 or arm64).</summary>
    public string CurrentArchPlatform => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X64 => "x64",
        Architecture.Arm64 => "arm64",
        _ => throw new PlatformNotSupportedException($"Unsupported process architecture: {RuntimeInformation.ProcessArchitecture}")
    };

    /// <summary>Gets the target platform key (win, linux or android). Defaults to the host OS.</summary>
    public string TargetPlatform => this.Argument("platform", CurrentOSPlatform);

    /// <summary>Gets the target architecture key (x64 or arm64). Defaults to the host architecture, or arm64 for Android.</summary>
    public string TargetArchPlatform
    {
        get
        {
            var arch = this.Argument("arch", TargetPlatform == "android" ? "arm64" : CurrentArchPlatform);
            if (TargetPlatform == "android" && arch != "arm64")
            {
                throw new PlatformNotSupportedException(
                    $"Android native builds only support arm64 (arm64-v8a); arm32 is not supported. Got arch '{arch}'.");
            }
            return arch;
        }
    }

    /// <summary>Gets the repository root directory.</summary>
    public DirectoryPath RootDirectory => Environment.WorkingDirectory;

    // Sources

    /// <summary>Gets the directory containing the precompiled game boot bytecode.</summary>
    public DirectoryPath HlbootPath => RootDirectory.Combine("hlboots");

    /// <summary>Gets the directory containing the desktop hlboots.</summary>
    public DirectoryPath DesktopHlbootPath => HlbootPath.Combine("desktop");

    /// <summary>Gets the directory containing the HL/C compiled mobile native libraries (.so inputs).</summary>
    public DirectoryPath MobileNativePath => RootDirectory.Combine("mobile_native");

    /// <summary>Gets the directory containing generated mobile metadata hlboots.</summary>
    public DirectoryPath MobileHlbootPath => HlbootPath.Combine("mobile");

    /// <summary>Gets the managed sources directory.</summary>
    public DirectoryPath SourceRoot => RootDirectory.Combine("sources");

    /// <summary>Gets the native sources directory.</summary>
    public DirectoryPath NativeSrcRoot => SourceRoot.Combine("native");

    /// <summary>Gets the MDK sources directory.</summary>
    public DirectoryPath MdksSrcRoot => RootDirectory.Combine("mdk");

    /// <summary>Gets the DCCMTool project file.</summary>
    public FilePath DccmToolProject => MdksSrcRoot.CombineWithFilePath("DCCMTool/DCCMTool.csproj");

    /// <summary>Gets the MDK solution file.</summary>
    public FilePath MdksSolution => MdksSrcRoot.CombineWithFilePath("mdk.slnx");

    /// <summary>Gets the Mesa D3D12 directory.</summary>
    public DirectoryPath MesaD3D12Root => RootDirectory.Combine("3rd/Mesa-d3d12");

    /// <summary>Gets the Goldberg directory for the target platform.</summary>
    public DirectoryPath GoldbergRoot => RootDirectory.Combine($"3rd/Goldberg/{TargetPlatform}-{TargetArchPlatform}");

    /// <summary>Gets the TinyCC source directory.</summary>
    public DirectoryPath TinyCCRoot => NativeSrcRoot.Combine("3rd/tinycc");

    // Binaries

    /// <summary>Gets the TinyCC output directory.</summary>
    public DirectoryPath TinyCCBinRoot => NativeBinRoot.Combine("tinycc");

    /// <summary>Gets the top-level bin directory.</summary>
    public DirectoryPath BinRoot => RootDirectory.Combine("bin");

    /// <summary>Gets the core bin directory.</summary>
    public DirectoryPath CoreBinRoot => BinRoot.Combine("core");

    /// <summary>Gets the host bin directory.</summary>
    public DirectoryPath HostBinRoot => CoreBinRoot.Combine("host");

    /// <summary>Gets the native bin directory for the target platform.</summary>
    public DirectoryPath NativeBinRoot => CoreBinRoot.Combine($"native/{TargetPlatform}-{TargetArchPlatform}");

    /// <summary>Gets the MDK self build bin directory.</summary>
    public DirectoryPath MdkSelfBinRoot => MdksSrcRoot.Combine("bin");

    /// <summary>Gets the proxy reference bin directory.</summary>
    public DirectoryPath ProxyBinRoot => MdkSelfBinRoot.Combine("ref");

    /// <summary>Gets the directory containing the generated desktop proxy reference assembly.</summary>
    public DirectoryPath DesktopProxyBinRoot => ProxyBinRoot.Combine("desktop");

    /// <summary>Gets the directory containing the generated mobile proxy reference assembly.</summary>
    public DirectoryPath MobileProxyBinRoot => ProxyBinRoot.Combine("mobile");

    /// <summary>Gets the directory containing the generated all-platform proxy reference assembly (common API of desktop and mobile).</summary>
    public DirectoryPath AllProxyBinRoot => ProxyBinRoot.Combine("all");

    /// <summary>Gets the published MDK bin directory.</summary>
    public DirectoryPath MdkBinRoot => CoreBinRoot.Combine("mdk");

    // Workshop

    /// <summary>Gets a temporary directory used while assembling workshop artifacts.</summary>
    public DirectoryPath WorkshopTemp { get; } = new DirectoryPath(SysPath.GetTempFileName() + ".dir");

    /// <summary>Gets the downloaded Windows x64 archive path.</summary>
    public FilePath WorkshopBinWin64Zip => WorkshopTemp.CombineWithFilePath("win-x64.zip");

    /// <summary>Gets the downloaded Linux x64 archive path.</summary>
    public FilePath WorkshopBinLinux64Zip => WorkshopTemp.CombineWithFilePath("linux-x64.zip");

    /// <summary>Gets the workshop publish staging directory.</summary>
    public DirectoryPath WorkshopPublishRoot => RootDirectory.Combine("workshop-publish");

    /// <summary>Gets the dummy Steam start shell directory.</summary>
    public DirectoryPath WorkshopDummySteamStartShell => WorkshopPublishRoot.Combine("core/host/startup/steam");

    /// <summary>Gets the Windows x64 publish content directory.</summary>
    public DirectoryPath WorkshopPublishWin64Content => WorkshopPublishRoot.Combine("win-x64/content");

    /// <summary>Gets the Linux x64 publish content directory.</summary>
    public DirectoryPath WorkshopPublishLinux64Content => WorkshopPublishRoot.Combine("linux-x64/content");

    // Release info

    /// <summary>Gets the merged release info path.</summary>
    public FilePath ReleaseInfoPath => BinRoot.CombineWithFilePath("ReleaseInfo.md");

    /// <summary>Gets the Chinese release info path.</summary>
    public FilePath ReleaseInfoChinesePath => BinRoot.CombineWithFilePath("ReleaseInfo.zh.md");

    /// <summary>Gets the English release info path.</summary>
    public FilePath ReleaseInfoEnglishPath => BinRoot.CombineWithFilePath("ReleaseInfo.en.md");

    /// <summary>
    /// Runs the DCCMTool project in Release configuration with launch profiles disabled.
    /// </summary>
    /// <param name="appArguments">The arguments passed to DCCMTool after <c>--</c>.</param>
    /// <remarks>
    /// <c>DotNetRun</c> has no option for <c>--no-launch-profile</c>, and DCCMTool ships a
    /// local launch profile with hard-coded arguments, so the raw command is used instead.
    /// </remarks>
    public void RunDccmTool(params string[] appArguments)
    {
        var arguments = new ProcessArgumentBuilder()
            .Append("run")
            .Append("--project").AppendQuoted(DccmToolProject.FullPath)
            .Append("--no-launch-profile")
            .Append("-c").Append("Release")
            .Append("--");

        foreach (var argument in appArguments)
        {
            arguments.AppendQuoted(argument);
        }

        this.Command(
            ["dotnet", "dotnet.exe"],
            arguments,
            settingsCustomization: settings => settings.WithWorkingDirectory(RootDirectory));
    }
}
