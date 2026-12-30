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
using Cake.Common.Tools.DotNet.MSBuild;
using Cake.Common.Tools.DotNet.Publish;
using Cake.Core;
using Cake.Core.IO;
using Cake.Core.Tooling;
using Cake.Frosting;
using IOFile = System.IO.File;
using SysPath = System.IO.Path;

namespace DCCM.Build;

#region Common

/// <summary>
/// Generates the desktop and mobile game proxy assemblies from the hlboots using DCCMTool.
/// </summary>
[TaskName("GenerateGameProxy")]
public sealed class GenerateGameProxyTask : FrostingTask<BuildContext>
{
    private static List<FilePath> GenerateProxies(BuildContext context, IEnumerable<FilePath> dats, DirectoryPath outputDir)
    {
        var proxies = new List<FilePath>();
        foreach (var dat in dats.OrderBy(x => x.FullPath, StringComparer.Ordinal))
        {
            var name = $"GameProxy_{dat.GetFilenameWithoutExtension().FullPath}";
            var proxyPath = outputDir.CombineWithFilePath(name + ".dll");

            context.RunDccmTool(
                "generate-game-persudo",
                "-i", dat.FullPath,
                "-o", outputDir.FullPath,
                "-n", name,
                "-r");

            proxies.Add(proxyPath);
        }
        return proxies;
    }

    private static void MergeProxies(BuildContext context, IEnumerable<FilePath> proxies, FilePath template, FilePath output)
    {
        var arguments = new List<string>
        {
            "internal",
            "generate-sub-assembly",
            "-i", template.FullPath
        };

        foreach (var proxy in proxies)
        {
            if (string.Equals(proxy.FullPath, template.FullPath, StringComparison.Ordinal))
            {
                continue;
            }

            arguments.Add("-i");
            arguments.Add(proxy.FullPath);
        }

        arguments.Add("-o");
        arguments.Add(output.FullPath);
        context.RunDccmTool(arguments.ToArray());
    }

    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        var tempDir = new DirectoryPath(SysPath.GetTempFileName() + ".dir");
        context.CleanDirectory(tempDir);
        var desktopProxyPath = context.DesktopProxyBinRoot.CombineWithFilePath("GameProxy.dll");
        var mobileProxyPath = context.MobileProxyBinRoot.CombineWithFilePath("GameProxy.dll");
        var desktopGenerated = false;
        var mobileGenerated = false;

        // Desktop: merge every hlboot under hlboots/desktop/ (the steam boot is the template).
        var desktopDats = context.GetFiles($"{context.DesktopHlbootPath.FullPath}/*.dat")
            .OrderBy(x => x.FullPath, StringComparer.Ordinal)
            .ToList();
        if (desktopDats.Count == 0)
        {
            context.Warning("No desktop hlboots found in {0}; skipping desktop GameProxy generation.", context.DesktopHlbootPath.FullPath);
        }
        else
        {
            context.EnsureDirectoryExists(context.ProxyBinRoot);
            var desktopTempDir = tempDir.Combine("desktop");
            var desktopProxies = GenerateProxies(context, desktopDats, desktopTempDir);
            var desktopTemplate = desktopTempDir.CombineWithFilePath("GameProxy_hlboot-opengl-steam.dll");
            if (!IOFile.Exists(desktopTemplate.FullPath))
            {
                throw new CakeException($"Desktop GameProxy template '{desktopTemplate.FullPath}' was not generated. Is hlboot-opengl-steam.dat present in {context.DesktopHlbootPath.FullPath}?");
            }

            MergeProxies(context, desktopProxies, desktopTemplate, desktopProxyPath);
            desktopGenerated = true;
        }

        // Mobile: merge only hlboots/mobile/*.dat and write a separate proxy assembly.
        var mobileDats = context.GetFiles($"{context.MobileHlbootPath.FullPath}/*.dat")
            .OrderBy(x => x.FullPath, StringComparer.Ordinal)
            .ToList();
        if (mobileDats.Count == 0)
        {
            context.Warning("No mobile hlboots found in {0}; skipping mobile GameProxy generation.", context.MobileHlbootPath.FullPath);
        }
        else
        {
            context.EnsureDirectoryExists(context.MobileProxyBinRoot);
            var mobileTempDir = tempDir.Combine("mobile");
            var mobileProxies = GenerateProxies(context, mobileDats, mobileTempDir);
            MergeProxies(context, mobileProxies, mobileProxies[0], mobileProxyPath);
            mobileGenerated = true;
        }

        // All: merge the already-merged desktop and mobile proxies so the result exposes
        // only the API that exists on both platforms.
        if (desktopGenerated && mobileGenerated)
        {
            context.EnsureDirectoryExists(context.AllProxyBinRoot);
            MergeProxies(
                context,
                new[] { desktopProxyPath, mobileProxyPath },
                desktopProxyPath,
                context.AllProxyBinRoot.CombineWithFilePath("GameProxy.dll"));
        }
        else
        {
            context.Warning("Desktop and mobile hlboots are both required to generate the 'all' GameProxy; skipping.");
        }
    }
}

/// <summary>
/// Converts the HL/C compiled mobile native libraries under <c>mobile_native</c> into
/// metadata-only hlboots under <c>hlboots/mobile</c> using DCCMTool. Anonymous
/// arrow-function context enums are normalized so the output can be consumed by the
/// metadata-only GameProxy compiler.
/// </summary>
[TaskName("GenerateMobileHlboot")]
public sealed class GenerateMobileHlbootTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        context.EnsureDirectoryExists(context.MobileHlbootPath);

        var inputs = context.GetFiles($"{context.MobileNativePath.FullPath}/*.so");
        if (!inputs.Any())
        {
            context.Warning("No .so files found in {0}.", context.MobileNativePath.FullPath);
            return;
        }

        foreach (var input in inputs)
        {
            var output = context.MobileHlbootPath.CombineWithFilePath(
                input.GetFilenameWithoutExtension().FullPath + ".dat");

            context.Information("Generating mobile metadata hlboot: {0} -> {1}", input.GetFilename(), output.FullPath);
            context.RunDccmTool(
                "dehlc",
                "extract",
                "-i", input.FullPath,
                "-o", output.FullPath,
                "--normalize-enums");
        }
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

        if (context.TargetPlatform == "win" && context.TargetArchPlatform == "arm64")
        {
            throw new PlatformNotSupportedException(
                "Windows ARM64 native builds are not supported yet: the Windows build currently uses x64-only third-party binaries (OpenAL, SDL, TurboJPEG, Discord).");
        }

        var cmakePreset = $"{context.TargetPlatform}-{context.TargetArchPlatform}-{context.BuildConfiguration.ToLowerInvariant()}";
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

        if (context.TargetPlatform == "android")
        {
            var ndkHome = System.Environment.GetEnvironmentVariable("ANDROID_NDK_HOME");
            if (string.IsNullOrEmpty(ndkHome))
            {
                throw new InvalidOperationException("ANDROID_NDK_HOME must be set when building for Android.");
            }

            var hostTag = OperatingSystem.IsWindows() ? "windows-x86_64" :
                          OperatingSystem.IsMacOS() ? "darwin-x86_64" :
                          "linux-x86_64";
            var libCxx = new FilePath(SysPath.Combine(
                ndkHome,
                "toolchains", "llvm", "prebuilt", hostTag,
                "sysroot", "usr", "lib", "aarch64-linux-android",
                "libc++_shared.so"));
            if (!context.FileExists(libCxx))
            {
                throw new FileNotFoundException($"Android C++ runtime was not found: {libCxx}", libCxx.FullPath);
            }

            context.CopyFile(libCxx, context.NativeBinRoot.CombineWithFilePath("libc++_shared.so"));
        }

        if (context.DirectoryExists(context.GoldbergRoot))
        {
            context.Information("Copying Goldberg");

            var goldbergTarget = context.NativeBinRoot.Combine("goldberg");
            context.EnsureDirectoryExists(goldbergTarget);
            context.CopyFiles($"{context.GoldbergRoot.FullPath}/*", goldbergTarget);
        }
        else
        {
            context.Warning("Goldberg binaries not found at {0}; skipping.", context.GoldbergRoot.FullPath);
        }

        context.Information("Scanning private members");

        string[] scanLibraries = context.TargetPlatform switch
        {
            "win" => ["hljit.dll", "libhl.dll"],
            "linux" or "android" => ["libhl.so", "hljit.so"],
            _ => throw new PlatformNotSupportedException($"Unsupported target OS platform '{context.TargetPlatform}'.")
        };

        // The native member scanner must use the target platform's toolchain:
        // ELF tooling for Linux/Android and PDB for Windows. The env var
        // bypasses host-platform dispatch in NativeMembersManager.Create().
        if (context.TargetPlatform != "win")
        {
            System.Environment.SetEnvironmentVariable("DCCM_NATIVE_MEMBERS_PLATFORM", context.TargetPlatform);
        }

        try
        {
            var scanArguments = new List<string>
            {
                "internal",
                "scan-native-private-member",
                "-b", context.NativeBinRoot.FullPath
            };

            foreach (var library in scanLibraries)
            {
                scanArguments.Add("-i");
                scanArguments.Add(library);
            }

            scanArguments.Add("-o");
            scanArguments.Add(context.NativeBinRoot.CombineWithFilePath("nativemembers.json").FullPath);

            context.RunDccmTool(scanArguments.ToArray());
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
/// Builds the managed core.
/// </summary>
[TaskName("BuildCore")]
[IsDependentOn(typeof(GenerateGameProxyTask))]
[IsDependentOn(typeof(BuildNativeTask))]
[IsDependentOn(typeof(BuildMDKTask))]
public sealed class BuildCoreTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        var settings = new DotNetBuildSettings
        {
            Configuration = context.BuildConfiguration,
            MSBuildSettings = new DotNetMSBuildSettings()
                .WithProperty("DCCMTargetPlatform", context.TargetPlatform)
                .WithProperty("DCCMTargetArch", context.TargetArchPlatform)
        };

        context.DotNetBuild(context.SourceRoot.Combine("ModCore.Desktop").FullPath, settings);
        context.DotNetBuild(context.SourceRoot.Combine("ModCore.Mobile").FullPath, settings);
        context.DotNetBuild(context.SourceRoot.Combine("DCCMShell").FullPath, settings);

        // The desktop host does not reference ModCore.Mobile; copy it next to the host so
        // DCCM_FORCE_PLATFORM=Android can load the mobile platform modules on a desktop host.
        var mobileBin = context.SourceRoot.Combine($"ModCore.Mobile/bin/{context.BuildConfiguration}/net11.0");
        context.EnsureDirectoryExists(context.HostBinRoot);
        context.CopyFile(mobileBin.CombineWithFilePath("ModCore.Mobile.dll").FullPath,
            context.HostBinRoot.CombineWithFilePath("ModCore.Mobile.dll").FullPath);
    }
}

/// <summary>
/// Publishes the desktop launcher shells and the published launcher executable.
/// </summary>
[TaskName("BuildShell")]
[IsDependentOn(typeof(BuildCoreTask))]
public sealed class BuildShellTask : FrostingTask<BuildContext>
{
    /// <inheritdoc/>
    public override void Run(BuildContext context)
    {
        if (context.TargetPlatform == "android")
        {
            context.Information("Android target: skipping desktop shells.");
            return;
        }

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
[IsDependentOn(typeof(BuildShellTask))]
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

        context.RunDccmTool(
            "internal", "upload-mapi",
            "-i", context.WorkshopPublishRoot.FullPath,
            "-r", context.RootDirectory.CombineWithFilePath("latest-release.md").FullPath);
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
