using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Serilog;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Managed wrapper for the Hashlink regexp constructor. Some Haxe string options arrive with
    /// invalid UTF-16 contents in the HLC bridge; invalid options are treated as an empty option string.
    /// </summary>
    internal static unsafe class MobileRegexpHdll
    {
        private static readonly ILogger Logger = Log.ForContext("SourceContext", nameof(MobileRegexpHdll));

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "regexp_new_options")]
        public static nint NewOptions( nint pattern, nint options )
        {
            var optionsText = options == 0 ? "" : Marshal.PtrToStringUni(options) ?? "";
            var sanitizedOptions = optionsText.All(ch => "ismug".Contains(ch)) ? optionsText : "";
            var sanitizedPointer = sanitizedOptions == optionsText
                ? options
                : Marshal.StringToHGlobalUni(sanitizedOptions);
            if (sanitizedOptions != optionsText)
            {
                Logger.Debug(
                    "Sanitized malformed regexp options for {Pattern}",
                    pattern == 0 ? "<null>" : Marshal.PtrToStringUni(pattern));
            }

            var export = NativeLibrary.GetExport(ModCore.Modules.HashlinkVM.Instance.LibhlHandle, "hl_regexp_new_options");
            try
            {
                return ((delegate* unmanaged[Cdecl]<nint, nint, nint>)export)(pattern, sanitizedPointer);
            }
            finally
            {
                if (sanitizedPointer != options)
                {
                    Marshal.FreeHGlobal(sanitizedPointer);
                }
            }
        }
    }
}
