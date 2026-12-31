using System.Runtime.InteropServices;

namespace ModCore.Mobile.Modules
{
    internal unsafe partial class GameCodeRuntimePatchModule
    {
        private const int ProtReadWrite = 0x1 | 0x2;

        [DllImport("libc", EntryPoint = "mprotect", SetLastError = true)]
        private static extern int MProtect( nint address, nuint length, int protection );

        private sealed class WritablePages
        {
            private readonly HashSet<nint> pages = [];

            public bool MakeWritable( nint address )
            {
                var page = address & ~(nint)(Environment.SystemPageSize - 1);
                if (pages.Contains(page))
                {
                    return true;
                }

                if (MProtect(page, (nuint)Environment.SystemPageSize, ProtReadWrite) != 0)
                {
                    Logger.Warning("Failed to make game code data page 0x{Page:X} writable", page);
                    return false;
                }

                pages.Add(page);
                return true;
            }
        }
    }
}
