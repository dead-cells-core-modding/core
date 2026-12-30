using AlphaOmega.Debug;
using System.IO.Compression;
using System.Text.Json;
using Serilog;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Unpacks the Dead Cells APK supplied by the host and exposes its contents through a public cache directory.
    /// </summary>
    internal static class AndroidGameApkExtractor
    {
        private const string DefaultCachePath = "/storage/emulated/0/Dead Cells Core Modding/deadcells";
        private const string CacheMarkerName = ".dccm-apk-cache.json";
        private const string NoMediaName = ".nomedia";
        private const string NativeLibraryEntry = "lib/arm64-v8a/libnative-lib.so";

        private static readonly ILogger Logger = Log.ForContext("SourceContext", nameof(AndroidGameApkExtractor));

        private sealed class CacheMarker
        {
            public string Version { get; set; } = "";
            public List<string> Files { get; set; } = [];
        }

        /// <summary>
        /// Unpacks the APK passed in <c>DCCM_ANDROID_GAME_APK</c> when needed and returns the extracted game-code path.
        /// Returns <see langword="null"/> when no usable APK or cache can be obtained.
        /// </summary>
        public static string? Prepare()
        {
            try
            {
                var apkPath = Environment.GetEnvironmentVariable("DCCM_ANDROID_GAME_APK");
                if (string.IsNullOrEmpty(apkPath) || !File.Exists(apkPath))
                {
                    Logger.Warning("DCCM_ANDROID_GAME_APK is not set or does not point to an APK file");
                    return null;
                }

                var cacheRoot = Environment.GetEnvironmentVariable("DCCM_MOBILE_APK_CACHE_PATH");
                if (string.IsNullOrEmpty(cacheRoot))
                {
                    cacheRoot = DefaultCachePath;
                }

                var version = ReadVersionName(apkPath);
                if (string.IsNullOrEmpty(version))
                {
                    version = "unknown";
                }

                if (!ExtractIfNeeded(apkPath, version, cacheRoot))
                {
                    return null;
                }

                var gameCodePath = Path.Combine(cacheRoot, NativeLibraryEntry);
                if (!File.Exists(gameCodePath))
                {
                    Logger.Warning("The extracted APK does not contain {Entry}", NativeLibraryEntry);
                    return null;
                }

                Logger.Information(
                    "Using game code from original APK cache: {Path} (apk={Apk}, version={Version})",
                    gameCodePath,
                    apkPath,
                    version);
                return gameCodePath;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to prepare the original game APK cache");
                return null;
            }
        }

        private static bool ExtractIfNeeded( string apkPath, string version, string cacheRoot )
        {
            List<string> names;
            using (var apk = new ApkFile(apkPath))
            {
                if (!apk.IsValid)
                {
                    Logger.Warning("The original game APK is not a valid APK: {Apk}", apkPath);
                    return false;
                }

                names = apk.EnumerateFiles()
                    .Where(name => !string.IsNullOrEmpty(name) && !name.EndsWith('/'))
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToList();
            }

            var markerPath = Path.Combine(cacheRoot, CacheMarkerName);
            var gameCodePath = Path.Combine(cacheRoot, NativeLibraryEntry);
            var cached = ReadMarker(markerPath);
            if (cached != null &&
                cached.Version == version &&
                cached.Files.SequenceEqual(names, StringComparer.Ordinal) &&
                File.Exists(gameCodePath))
            {
                EnsureHidden(cacheRoot);
                Logger.Information(
                    "Original APK cache hit: {Path} (version={Version}, files={Count})",
                    cacheRoot,
                    version,
                    names.Count);
                return true;
            }

            using var archive = ZipFile.OpenRead(apkPath);
            var entriesByName = archive.Entries
                .Where(entry => !string.IsNullOrEmpty(entry.Name) && !entry.FullName.EndsWith('/'))
                .ToDictionary(entry => entry.FullName, StringComparer.Ordinal);

            Logger.Information(
                "Extracting original game APK to cache: {Apk} -> {Path} (version={Version}, files={Count})",
                apkPath,
                cacheRoot,
                version,
                names.Count);

            if (Directory.Exists(cacheRoot))
            {
                Directory.Delete(cacheRoot, true);
            }

            Directory.CreateDirectory(cacheRoot);
            EnsureHidden(cacheRoot);

            var rootWithSeparator = Path.GetFullPath(cacheRoot).TrimEnd(Path.DirectorySeparatorChar) +
                                    Path.DirectorySeparatorChar;
            var extracted = 0;
            foreach (var name in names)
            {
                if (!entriesByName.TryGetValue(name, out var entry))
                {
                    Logger.Warning("APK entry disappeared while extracting: {Entry}", name);
                    continue;
                }

                var destination = Path.GetFullPath(Path.Combine(cacheRoot, name));
                if (!destination.StartsWith(rootWithSeparator, StringComparison.Ordinal))
                {
                    Logger.Warning("Skipping APK entry outside the cache directory: {Entry}", name);
                    continue;
                }

                var directory = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                using (var input = entry.Open())
                using (var output = File.Create(destination))
                {
                    input.CopyTo(output);
                }

                extracted++;
                if (extracted % 200 == 0)
                {
                    Logger.Information("Extracting original game APK: {Extracted}/{Total} files", extracted, names.Count);
                }
            }

            var marker = new CacheMarker
            {
                Version = version,
                Files = names,
            };
            var temporaryMarker = markerPath + ".tmp";
            File.WriteAllText(
                temporaryMarker,
                JsonSerializer.Serialize(marker));
            File.Move(temporaryMarker, markerPath, true);

            Logger.Information(
                "Original game APK extraction finished: {Path} ({Extracted} files, version={Version})",
                cacheRoot,
                extracted,
                version);
            return true;
        }

        private static CacheMarker? ReadMarker( string markerPath )
        {
            if (!File.Exists(markerPath))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<CacheMarker>(File.ReadAllText(markerPath));
            }
            catch
            {
                return null;
            }
        }

        private static void EnsureHidden( string cacheRoot )
        {
            var cacheNoMedia = Path.Combine(cacheRoot, NoMediaName);
            if (!File.Exists(cacheNoMedia))
            {
                File.WriteAllBytes(cacheNoMedia, []);
            }

            var parent = Directory.GetParent(cacheRoot);
            if (parent != null)
            {
                var parentNoMedia = Path.Combine(parent.FullName, NoMediaName);
                if (!File.Exists(parentNoMedia))
                {
                    File.WriteAllBytes(parentNoMedia, []);
                }
            }
        }

        private static string? ReadVersionName( string apkPath )
        {
            try
            {
                using var apk = new ApkFile(apkPath);
                return apk.AndroidManifest?.VersionName;
            }
            catch (Exception ex)
            {
                Logger.Debug(ex, "Failed to read versionName from the APK manifest");
                return null;
            }
        }

    }
}
