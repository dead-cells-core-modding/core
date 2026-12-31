using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ModCore.Mobile.Utils
{
    /// <summary>
    /// Managed implementations of the Android asset functions used by the mobile game.
    /// Assets are read from the APK cache prepared by <see cref="AndroidGameApkExtractor"/>.
    /// </summary>
    internal static unsafe class MobileAndroidHdll
    {
        private const int MaxFds = 1024;
        private static readonly object TableLock = new();
        private static readonly FileStream?[] Streams = new FileStream?[MaxFds];
        private static readonly long[] Lengths = new long[MaxFds];

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "fs_assets_get_length")]
        public static int GetLength( nint path )
        {
            var fullPath = ResolveAssetPath(path);
            if (fullPath == null)
            {
                return -1;
            }

            var length = new FileInfo(fullPath).Length;
            return length > int.MaxValue ? -1 : (int)length;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "fs_assets_read_bytes")]
        public static int ReadBytes( nint path, nint buffer )
        {
            var fullPath = ResolveAssetPath(path);
            if (fullPath == null || buffer == 0)
            {
                return 0;
            }

            try
            {
                using var stream = File.OpenRead(fullPath);
                return ReadIntoBuffer(stream, buffer, (int)Math.Min(stream.Length, int.MaxValue));
            }
            catch
            {
                return 0;
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "fs_assets_read")]
        public static int Read( nint path, int flag )
        {
            var fullPath = ResolveAssetPath(path);
            if (fullPath == null)
            {
                return -3;
            }

            try
            {
                lock (TableLock)
                {
                    var slot = Array.FindIndex(Streams, stream => stream == null);
                    if (slot < 0)
                    {
                        return -6;
                    }

                    var stream = File.Open(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    Streams[slot] = stream;
                    Lengths[slot] = stream.Length;
                    return slot;
                }
            }
            catch
            {
                return -3;
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "fs_assets_exists")]
        public static int Exists( nint path )
        {
            var fullPath = ResolveAssetPath(path);
            return fullPath != null && File.Exists(fullPath) ? 1 : 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "fs_assets_fd_get_length")]
        public static int FdGetLength( int fd )
        {
            lock (TableLock)
            {
                if (fd < 0 || fd >= MaxFds || Streams[fd] == null)
                {
                    return 0;
                }

                return (int)Math.Min(Lengths[fd], int.MaxValue);
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "fs_assets_fd_seek")]
        public static int FdSeek( int fd, int offset, int whence )
        {
            lock (TableLock)
            {
                var stream = GetStream(fd);
                if (stream == null)
                {
                    return -1;
                }

                long origin = whence switch
                {
                    0 => 0,
                    1 => stream.Position,
                    2 => stream.Length,
                    _ => -1,
                };
                var target = origin + offset;
                if (origin < 0 || target < 0)
                {
                    return -1;
                }

                try
                {
                    stream.Seek(target, SeekOrigin.Begin);
                    return 0;
                }
                catch
                {
                    return -1;
                }
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "fs_assets_fd_close")]
        public static void FdClose( int fd )
        {
            lock (TableLock)
            {
                if (fd < 0 || fd >= MaxFds)
                {
                    return;
                }

                Streams[fd]?.Dispose();
                Streams[fd] = null;
                Lengths[fd] = 0;
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "fs_assets_fd_read_byte")]
        public static int FdReadByte( int fd )
        {
            lock (TableLock)
            {
                var stream = GetStream(fd);
                if (stream == null)
                {
                    return 0;
                }

                try
                {
                    var value = stream.ReadByte();
                    return value < 0 ? 0 : value;
                }
                catch
                {
                    return 0;
                }
            }
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)], EntryPoint = "fs_assets_fd_read_bytes")]
        public static int FdReadBytes( int fd, nint buffer, int offset, int length )
        {
            if (buffer == 0 || offset < 0 || length <= 0)
            {
                return 0;
            }

            lock (TableLock)
            {
                var stream = GetStream(fd);
                if (stream == null)
                {
                    return 0;
                }

                try
                {
                    return ReadIntoBuffer(stream, buffer + offset, length);
                }
                catch
                {
                    return 0;
                }
            }
        }

        private static FileStream? GetStream( int fd )
        {
            return fd >= 0 && fd < MaxFds ? Streams[fd] : null;
        }

        private static int ReadIntoBuffer( Stream stream, nint buffer, int length )
        {
            var destination = new Span<byte>((void*)buffer, length);
            destination.Clear();
            var total = 0;
            while (total < length)
            {
                var read = stream.Read(destination[total..]);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return total;
        }

        private static string? ResolveAssetPath( nint path )
        {
            if (path == 0)
            {
                return null;
            }

            var relative = Marshal.PtrToStringUTF8(path);
            if (string.IsNullOrEmpty(relative))
            {
                return null;
            }

            var normalized = relative.Replace('\\', '/');
            if (Path.IsPathRooted(normalized))
            {
                return Path.GetFullPath(normalized);
            }

            relative = normalized.TrimStart('/');
            if (relative.StartsWith("assets/", StringComparison.Ordinal))
            {
                relative = relative["assets/".Length..];
            }

            var cacheRoot = MobileGameCache.ResolveRoot();
            var assetsRoot = Path.GetFullPath(Path.Combine(cacheRoot, "assets"));
            var fullPath = Path.GetFullPath(Path.Combine(assetsRoot, relative));
            var rootWithSeparator = assetsRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return fullPath.StartsWith(rootWithSeparator, StringComparison.Ordinal) ? fullPath : null;
        }
    }
}
