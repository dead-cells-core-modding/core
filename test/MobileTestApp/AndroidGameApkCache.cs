using System.IO.Compression;
using System.Text.Json;
using AlphaOmega.Debug;
using Android.Util;

namespace DccmMobileTestApp
{
    internal static class AndroidGameApkCache
    {
        public const string Tag = "DccmMobileTest";
        public const string DefaultRoot = "/storage/emulated/0/Dead Cells Core Modding/deadcells";
        private const string CacheMarkerName = ".dccm-apk-cache.json";
        private const string NoMediaName = ".nomedia";
        private const string NativeLibraryEntry = "lib/arm64-v8a/libnative-lib.so";

        private sealed class CacheMarker
        {
            public string Version { get; set; } = "";
            public List<string> Files { get; set; } = [];
        }

        private static void Info(string message)
        {
            Log.Info(Tag, "apkcache." + message);
        }

        public static bool Prepare(
            string apkPath,
            string? packageVersion,
            out string cacheRoot,
            out string gameCodePath,
            out string version )
        {
            cacheRoot = DefaultRoot;
            gameCodePath = "";
            version = "";

            try
            {
                version = ReadVersionName(apkPath) ?? packageVersion ?? "unknown";

                List<string> names;
                using (var apk = new ApkFile(apkPath))
                {
                    if (!apk.IsValid)
                    {
                        Info("error=invalid-apk");
                        return false;
                    }

                    names = apk.EnumerateFiles()
                        .Where(name => !string.IsNullOrEmpty(name) && !name.EndsWith('/'))
                        .OrderBy(name => name, StringComparer.Ordinal)
                        .ToList();
                }

                var markerPath = Path.Combine(cacheRoot, CacheMarkerName);
                var cached = ReadMarker(markerPath);
                gameCodePath = Path.Combine(cacheRoot, NativeLibraryEntry);
                if (cached != null &&
                    cached.Version == version &&
                    cached.Files.SequenceEqual(names, StringComparer.Ordinal) &&
                    File.Exists(gameCodePath))
                {
                    EnsureHidden(cacheRoot);
                    Info($"hit root={cacheRoot} version={version} files={names.Count}");
                    return true;
                }

                Info($"extract-start apk={apkPath} root={cacheRoot} version={version} files={names.Count}");
                if (Directory.Exists(cacheRoot))
                {
                    Directory.Delete(cacheRoot, true);
                }

                Directory.CreateDirectory(cacheRoot);
                EnsureHidden(cacheRoot);

                using var archive = ZipFile.OpenRead(apkPath);
                var entriesByName = archive.Entries
                    .Where(entry => !string.IsNullOrEmpty(entry.Name) && !entry.FullName.EndsWith('/'))
                    .ToDictionary(entry => entry.FullName, StringComparer.Ordinal);
                var rootWithSeparator = Path.GetFullPath(cacheRoot).TrimEnd(Path.DirectorySeparatorChar) +
                                        Path.DirectorySeparatorChar;
                var extracted = 0;
                foreach (var name in names)
                {
                    if (!entriesByName.TryGetValue(name, out var entry))
                    {
                        Info($"warning=missing-entry entry={name}");
                        continue;
                    }

                    var destination = Path.GetFullPath(Path.Combine(cacheRoot, name));
                    if (!destination.StartsWith(rootWithSeparator, StringComparison.Ordinal))
                    {
                        Info($"warning=outside-cache entry={name}");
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
                        Info($"extract-progress {extracted}/{names.Count}");
                    }
                }

                var marker = new CacheMarker
                {
                    Version = version,
                    Files = names,
                };
                var temporaryMarker = markerPath + ".tmp";
                File.WriteAllText(temporaryMarker, JsonSerializer.Serialize(marker));
                File.Move(temporaryMarker, markerPath, true);

                Info($"extract-done root={cacheRoot} version={version} files={extracted}");
                return File.Exists(gameCodePath);
            }
            catch (Exception ex)
            {
                Info("error=" + ex);
                return false;
            }
        }

        private static string? ReadVersionName( string apkPath )
        {
            try
            {
                using var apk = new ApkFile(apkPath);
                return apk.AndroidManifest?.VersionName;
            }
            catch
            {
                return null;
            }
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
    }
}
