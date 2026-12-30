using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Managed implementations of the mobile device helpers used by the Android game code.
    /// </summary>
    internal static class MobileHdll
    {
        private static readonly ConcurrentDictionary<string, nint> Utf8Strings = new();
        private static nint networkListener;

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "fs_get_app_persistent_files_path")]
        public static nint GetPersistentPath()
        {
            var path = Environment.GetEnvironmentVariable("DCCM_MOBILE_PERSISTENT_PATH");
            if (string.IsNullOrEmpty(path))
            {
                path = AppContext.BaseDirectory;
            }

            return AllocUtf8(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "measurement_getTotalGigaRam")]
        public static double GetTotalGigaRam()
        {
            try
            {
                foreach (var line in File.ReadLines("/proc/meminfo"))
                {
                    if (!line.StartsWith("MemTotal:", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && long.TryParse(parts[1], out var kilobytes))
                    {
                        return kilobytes / 1024.0 / 1024.0;
                    }
                }
            }
            catch
            {
            }

            return 8.0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "utils_getOSVersion")]
        public static int GetOsVersion()
        {
            return 31;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "utils_getBuildNumber")]
        public static nint GetBuildNumber()
        {
            return AllocUtf8("0");
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "utils_getVersion")]
        public static nint GetVersion()
        {
            return AllocUtf8(MobileGameCache.GameVersion ?? "unknown");
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "utils_getLocaleWithRegion")]
        public static nint GetLocaleWithRegion()
        {
            return AllocUtf8(CultureInfo.CurrentCulture.Name.Replace('-', '_'));
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "utils_getSafeAreaInsets")]
        public static int GetSafeAreaInsets( int horizontal )
        {
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "utils_getSafeAreaInsetsPixels")]
        public static int GetSafeAreaInsetsPixels( int horizontal )
        {
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "network_isConnected")]
        public static int IsNetworkConnected()
        {
            return 1;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "network_addNetworkStatusListener")]
        public static void AddNetworkListener( nint callback )
        {
            networkListener = callback;
            _ = Task.Run(async () =>
            {
                await Task.Delay(100);
                HaxeClosureInvoker.InvokeNetworkStatus(callback, true);
            });
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "network_removeNetworkStatusListener")]
        public static void RemoveNetworkListener( nint callback )
        {
            if (networkListener == callback)
            {
                networkListener = 0;
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "utils_openURL")]
        public static void OpenUrl( nint url )
        {
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "utils_isChromebook")]
        public static int IsChromebook()
        {
            return 0;
        }

        private static nint AllocUtf8( string value )
        {
            return Utf8Strings.GetOrAdd(value, static text => Marshal.StringToCoTaskMemUTF8(text));
        }
    }

    /// <summary>
    /// Managed implementations of the mobile utility helpers used by the Android game code.
    /// </summary>
    internal static class MobileUtilHdll
    {
        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "post_processing_enabled")]
        public static int PostProcessingEnabled()
        {
            return 1;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "android_SDK_number")]
        public static int AndroidSdkNumber()
        {
            return 31;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "is_on_pause")]
        public static int IsOnPause()
        {
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "renderer_name")]
        public static nint RendererName()
        {
            return Marshal.StringToCoTaskMemUTF8("Adreno (TM) 640");
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "is_powervr")]
        public static int IsPowerVr()
        {
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "is_adreno3XX")]
        public static int IsAdreno3XX()
        {
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "is_chromebook")]
        public static int IsChromebook()
        {
            return 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "copy_text_to_clipboard")]
        public static void CopyTextToClipboard( nint text )
        {
        }
    }

    /// <summary>
    /// Managed implementations of the Android user preference helpers.
    /// </summary>
    internal static class MobileUserPrefsHdll
    {
        private static readonly ConcurrentDictionary<string, int> Values = new(StringComparer.Ordinal);

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "save_bool")]
        public static void SaveBool( nint key, int value )
        {
            var name = ReadKey(key);
            if (name != null)
            {
                Values[name] = value != 0 ? 1 : 0;
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "save_int")]
        public static void SaveInt( nint key, int value )
        {
            var name = ReadKey(key);
            if (name != null)
            {
                Values[name] = value;
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "get_bool")]
        public static int GetBool( nint key, int defaultValue )
        {
            var name = ReadKey(key);
            return name != null && Values.TryGetValue(name, out var value) ? value : defaultValue;
        }

        private static string? ReadKey( nint key )
        {
            return key == 0 ? null : Marshal.PtrToStringUTF8(key);
        }
    }
}
