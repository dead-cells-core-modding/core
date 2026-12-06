using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Cake.Common.Diagnostics;
using Cake.Common.IO;
using Cake.Common.Net;
using Cake.Common.Tools.Command;
using Cake.Common.Tools.DotNet;
using Cake.Common.Tools.DotNet.Build;
using Cake.Common.Tools.DotNet.Publish;
using Cake.Common.Tools.DotNet.Run;
using Cake.Core;
using Cake.Core.IO;
using Cake.Core.Tooling;
using Cake.Frosting;
using IOFile = System.IO.File;
using SysPath = System.IO.Path;

namespace DCCM.Build;

#region Common

/// <summary>
/// Generates the game proxy assemblies from the hlboots using DCCMTool.
/// </summary>
[TaskName("GenerateGameProxy")]
public sealed class GenerateGameProxyTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        var tempDir = new DirectoryPath(SysPath.GetTempFileName() + ".dir");
        context.CleanDirectory(tempDir);
        context.EnsureDirectoryExists(context.ProxyBinRoot);

        var generatedProxies = new List<FilePath>();

        foreach (var dat in context.GetFiles($"{context.HlbootPath.FullPath}/*.dat"))
        {
            var name = $"GameProxy_{dat.GetFilenameWithoutExtension().FullPath}";
            var proxyPath = tempDir.CombineWithFilePath(name + ".dll");

            var arguments = new ProcessArgumentBuilder()
                .Append("generate-game-persudo")
                .AppendSwitchQuoted("-i", dat.FullPath)
                .AppendSwitchQuoted("-o", tempDir.FullPath)
                .AppendSwitchQuoted("-n", name)
                .Append("-r");

            context.DotNetRun(context.DccmToolProject.FullPath, arguments, new DotNetRunSettings
            {
                Configuration = "Release"
            });

            generatedProxies.Add(proxyPath);
        }

        var subAssemblyArguments = new ProcessArgumentBuilder()
            .Append("internal")
            .Append("generate-sub-assembly")
            .AppendSwitchQuoted("-i", tempDir.CombineWithFilePath("GameProxy_hlboot-opengl-steam.dll").FullPath);

        foreach (var proxy in generatedProxies)
        {
            subAssemblyArguments.AppendSwitchQuoted("-i", proxy.FullPath);
        }

        subAssemblyArguments.AppendSwitchQuoted("-o", context.ProxyBinRoot.CombineWithFilePath("GameProxy.dll").FullPath);

        context.DotNetRun(context.DccmToolProject.FullPath, subAssemblyArguments, new DotNetRunSettings
        {
            Configuration = "Release"
        });
    }
}

#endregion

#region MDK Build

/// <summary>
/// Builds and publishes the Mod Development Kit.
/// </summary>
[TaskName("BuildMDK")]
[IsDependentOn(typeof(GenerateGameProxyTask))]
public sealed class BuildMDKTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        context.DotNetBuild(context.MdksSolution.FullPath, new DotNetBuildSettings
        {
            Configuration = "Debug"
        });

        context.DotNetPublish(context.MdksSolution.FullPath, new DotNetPublishSettings
        {
            Configuration = "Release"
        });

        context.Information("Copying mdk");

        context.CopyDirectory(context.MdkSelfBinRoot, context.MdkBinRoot);
    }
}

#endregion

#region Native Build

/// <summary>
/// Builds the native runtime with CMake and scans non-public native members.
/// </summary>
[TaskName("BuildNative")]
public sealed class BuildNativeTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        context.EnsureDirectoryExists(context.TinyCCBinRoot);

        var cmakePreset = $"{context.CurrentOSPlatform}-{context.CurrentArchPlatform}-{context.BuildConfiguration.ToLowerInvariant()}";
        context.Command(
            ["cmake", "cmake.exe"],
            $". --preset={cmakePreset}",
            settingsCustomization: settings => settings.WithWorkingDirectory(context.NativeSrcRoot));
        context.Command(
            ["cmake", "cmake.exe"],
            $"--build ./out/build/{cmakePreset}",
            settingsCustomization: settings => settings.WithWorkingDirectory(context.NativeSrcRoot));

        context.CopyFile(
            context.TinyCCRoot.CombineWithFilePath("include/tccdefs.h"),
            context.TinyCCBinRoot.CombineWithFilePath("tccdefs.h"));

        context.Information("Copying Goldberg");

        var goldbergTarget = context.NativeBinRoot.Combine("goldberg");
        context.EnsureDirectoryExists(goldbergTarget);
        context.CopyFiles($"{context.GoldbergRoot.FullPath}/*", goldbergTarget);

        if (context.CurrentOSPlatform == "win")
        {
            context.Information("Copying mesa d3d12");
            var mesaTarget = context.NativeBinRoot.Combine("mesa-d3d12");
            context.EnsureDirectoryExists(mesaTarget);
            context.CopyFiles($"{context.MesaD3D12Root.FullPath}/*", mesaTarget);
        }

        context.Information("Scanning private members");

        string[] scanLibraries = context.CurrentOSPlatform switch
        {
            "win" => ["hljit.dll", "libhl.dll"],
            "linux" => ["libhl.so", "hljit.so"],
            _ => throw new PlatformNotSupportedException($"Unsupported target OS platform '{context.CurrentOSPlatform}'.")
        };

        // When cross-compiling Linux .so files from a Windows host,
        // the native member scanner needs an ELF-capable manager (not PDB).
        // The env var instructs NativeMembersManager.Create() to return
        // LinuxNativeMembersManager regardless of host platform.
        if (context.CurrentOSPlatform != "win")
        {
            System.Environment.SetEnvironmentVariable("DCCM_NATIVE_MEMBERS_PLATFORM", "linux");
        }

        try
        {
            var arguments = new ProcessArgumentBuilder()
                .Append("internal")
                .Append("scan-native-private-member")
                .AppendSwitchQuoted("-b", context.NativeBinRoot.FullPath);

            foreach (var library in scanLibraries)
            {
                arguments.AppendSwitchQuoted("-i", library);
            }

            arguments.AppendSwitchQuoted("-o", context.NativeBinRoot.CombineWithFilePath("nativemembers.json").FullPath);

            context.DotNetRun(context.DccmToolProject.FullPath, arguments, new DotNetRunSettings
            {
                Configuration = "Release"
            });
        }
        finally
        {
            System.Environment.SetEnvironmentVariable("DCCM_NATIVE_MEMBERS_PLATFORM", null);
        }
    }
}

#endregion

#region Core Build

/// <summary>
/// Builds the managed core, launchers and published launcher executable.
/// </summary>
[TaskName("BuildCore")]
[IsDependentOn(typeof(GenerateGameProxyTask))]
[IsDependentOn(typeof(BuildNativeTask))]
public sealed class BuildCoreTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        context.DotNetBuild(context.SourceRoot.Combine("DCCMShell").FullPath, new DotNetBuildSettings
        {
            Configuration = context.BuildConfiguration
        });

        context.DotNetBuild(context.SourceRoot.Combine("ModCore.ModLoader.Default").FullPath, new DotNetBuildSettings
        {
            Configuration = context.BuildConfiguration
        });

        if (context.CurrentOSPlatform == "win")
        {
            context.DotNetPublish(context.SourceRoot.Combine("SteamStartShell").FullPath, new DotNetPublishSettings
            {
                Configuration = context.BuildConfiguration
            });

            context.DotNetPublish(context.SourceRoot.Combine("GOGStartShell").FullPath, new DotNetPublishSettings
            {
                Configuration = context.BuildConfiguration
            });
        }

        context.DotNetPublish(context.SourceRoot.Combine("DeadCellsModding").FullPath, new DotNetPublishSettings
        {
            Configuration = "Release"
        });
    }
}

/// <summary>
/// Builds the asset bundle project. Requires the MDK to be installed.
/// </summary>
[TaskName("BuildAssets")]
[IsDependentOn(typeof(BuildMDKTask))]
public sealed class BuildAssetsTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        context.DotNetBuild(context.SourceRoot.Combine("ModCore.Assets").FullPath, new DotNetBuildSettings
        {
            Configuration = context.BuildConfiguration
        });
    }
}

#endregion

#region Aggregate

/// <summary>
/// Runs the complete build pipeline.
/// </summary>
[TaskName("BuildAll")]
[IsDependentOn(typeof(BuildNativeTask))]
[IsDependentOn(typeof(BuildCoreTask))]
[IsDependentOn(typeof(BuildMDKTask))]
[IsDependentOn(typeof(BuildAssetsTask))]
public sealed class BuildAllTask : FrostingTask<BuildContext>
{
}

/// <summary>
/// Default target, equivalent to <c>BuildAll</c>.
/// </summary>
[TaskName("Default")]
[IsDependentOn(typeof(BuildAllTask))]
public sealed class DefaultTask : FrostingTask<BuildContext>
{
}

#endregion

#region Workshop

/// <summary>
/// Downloads the latest Windows x64 release archive and stages it for publishing.
/// </summary>
[TaskName("DownloadWin64Bin")]
public sealed class DownloadWin64BinTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        context.EnsureDirectoryExists(context.WorkshopTemp);
        context.Information("Downloading...");

        context.DownloadFile(
            "https://github.com/dead-cells-core-modding/core/releases/latest/download/win-x64.zip",
            context.WorkshopBinWin64Zip);

        context.CleanDirectory(context.WorkshopPublishWin64Content);

        context.Information("Extracting...");
        context.Unzip(context.WorkshopBinWin64Zip, context.WorkshopPublishWin64Content, true);

        context.Information("Copying SteamStartShell");
        context.CleanDirectory(context.WorkshopDummySteamStartShell);

        context.CopyFile(
            context.WorkshopPublishWin64Content.CombineWithFilePath("ModCoreVersion.txt"),
            context.WorkshopPublishRoot.CombineWithFilePath("ModCoreVersion.txt"));

        context.CopyFile(
            context.WorkshopPublishWin64Content.CombineWithFilePath("core/host/startup/steam/deadcells.exe"),
            context.WorkshopDummySteamStartShell.CombineWithFilePath("deadcells.exe"));
    }
}

/// <summary>
/// Downloads the latest Linux x64 release archive and stages it for publishing.
/// </summary>
[TaskName("DownloadLinux64Bin")]
public sealed class DownloadLinux64BinTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        context.EnsureDirectoryExists(context.WorkshopTemp);
        context.Information("Downloading...");

        context.DownloadFile(
            "https://github.com/dead-cells-core-modding/core/releases/latest/download/linux-x64.zip",
            context.WorkshopBinLinux64Zip);

        context.CleanDirectory(context.WorkshopPublishLinux64Content);

        context.Information("Extracting...");
        context.Unzip(context.WorkshopBinLinux64Zip, context.WorkshopPublishLinux64Content, true);
    }
}

/// <summary>
/// Uploads the staged Windows x64 build to the Steam Workshop MAPI endpoint.
/// </summary>
[TaskName("PublishMAPI")]
[IsDependentOn(typeof(DownloadWin64BinTask))]
public sealed class PublishMAPITask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        var publishRoot = SysPath.GetFullPath(context.WorkshopPublishRoot.FullPath);

        var files = context.GetFiles($"{publishRoot}/**/*")
            .Select(file => SysPath.GetRelativePath(publishRoot, file.FullPath).Replace('\\', '/'))
            .ToList();

        IOFile.WriteAllLines(SysPath.Combine(publishRoot, "FileList.txt"), files);

        var arguments = new ProcessArgumentBuilder()
            .Append("internal")
            .Append("upload-mapi")
            .AppendSwitchQuoted("-i", context.WorkshopPublishRoot.FullPath)
            .AppendSwitchQuoted("-r", context.RootDirectory.CombineWithFilePath("latest-release.md").FullPath);

        context.DotNetRun(context.DccmToolProject.FullPath, arguments, new DotNetRunSettings
        {
            Configuration = "Release"
        });
    }
}

#endregion

#region Release

/// <summary>
/// Generates bilingual release notes with OpenCode.
/// </summary>
[TaskName("GenerateReleaseInfo")]
public sealed class GenerateReleaseInfoTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        foreach (var path in new[] { context.ReleaseInfoPath, context.ReleaseInfoEnglishPath, context.ReleaseInfoChinesePath })
        {
            if (context.FileExists(path))
            {
                context.DeleteFile(path);
            }
        }

        context.Command(
            ["opencode", "opencode.exe", "opencode.cmd"],
            "run --dangerously-skip-permissions -m deepseek/deepseek-flash --format json --command release-info --log-level ERROR",
            settingsCustomization: settings => settings.WithWorkingDirectory(context.RootDirectory));

        if (!context.FileExists(context.ReleaseInfoPath))
        {
            throw new CakeException($"Release info was not generated: {context.ReleaseInfoPath}");
        }
        if (!context.FileExists(context.ReleaseInfoEnglishPath))
        {
            throw new CakeException($"Release info was not generated: {context.ReleaseInfoEnglishPath}");
        }
        if (!context.FileExists(context.ReleaseInfoChinesePath))
        {
            throw new CakeException($"Release info was not generated: {context.ReleaseInfoChinesePath}");
        }
    }
}

/// <summary>
/// Commits the release info, tags the version and pushes the release.
/// </summary>
[TaskName("Release")]
public sealed class ReleaseTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        var version = IOFile.ReadAllText(context.BinRoot.CombineWithFilePath("ModCoreVersion.txt").FullPath).Trim();

        context.CopyFile(context.ReleaseInfoPath, context.RootDirectory.CombineWithFilePath("latest-release.md"));

        void Git(string arguments) => context.Command(
            ["git", "git.exe"],
            arguments,
            settingsCustomization: settings => settings.WithWorkingDirectory(context.RootDirectory));

        Git("add .");
        Git("commit -m \"chore: update release info\"");
        Git($"tag v{version}");
        Git("push origin");
        Git("push origin --tags");
        Git("push origin dev:main");
    }
}

/// <summary>
/// Posts the release announcement to Discord.
/// </summary>
[TaskName("PublishDiscordAnnouncement")]
public sealed class PublishDiscordAnnouncementTask : AsyncFrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override async Task RunAsync(BuildContext context)
    {
        var webhookUrl = System.Environment.GetEnvironmentVariable("DISCORD_WEBHOOK_URL");

        if (string.IsNullOrEmpty(webhookUrl))
        {
            context.Warning("DISCORD_WEBHOOK_URL environment variable is not set. Skipping Discord announcement.");
            return;
        }

        var latestReleasePath = context.RootDirectory.CombineWithFilePath("latest-release.md");
        if (!context.FileExists(latestReleasePath))
        {
            throw new CakeException($"Release notes were not found: {latestReleasePath}");
        }

        var content = IOFile.ReadAllText(latestReleasePath.FullPath);

        // Extract English section (between "# Release Notes" and "---")
        var match = Regex.Match(content, @"^# Release Notes.*?\n\n(.*?)\n---",
            RegexOptions.Singleline | RegexOptions.Multiline);
        var description = match.Success
            ? match.Groups[1].Value.Trim()
            : "See changelog for details.";

        // Discord embed description limit: 4096 chars
        if (description.Length > 4000)
        {
            description = description[..3990] + "\n\n... (truncated)";
        }

        // Get version from env or from release notes title
        var version = System.Environment.GetEnvironmentVariable("VERSION")
                      ?? Regex.Match(content, @"# Release Notes - (.+)").Groups[1].Value.Trim();

        // Get release URL from env or construct default
        var releaseUrl = System.Environment.GetEnvironmentVariable("RELEASE_URL")
                         ?? $"https://github.com/dead-cells-core-modding/core/releases/tag/v{version}";

        // Build Discord webhook embed payload
        var payload = JsonSerializer.Serialize(new
        {
            content = "<@&1526877075082969128> <@&1526877378675085435>",
            allowed_mentions = new
            {
                roles = new[] { "1526877075082969128", "1526877378675085435" }
            },
            embeds = new[]
            {
                new
                {
                    title = $"🚀 Dead Cells Core Modding {version} Released!",
                    url = releaseUrl,
                    description,
                    color = 5814783,
                    footer = new { text = "Dead Cells Core Modding" }
                }
            }
        });

        using var httpClient = new HttpClient();
        using var httpContent = new StringContent(payload, Encoding.UTF8, "application/json");
        var response = await httpClient.PostAsync(webhookUrl, httpContent);
        response.EnsureSuccessStatusCode();

        context.Information("Discord announcement for version {0} sent successfully.", version);
    }
}

#endregion
