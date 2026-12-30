using System.Runtime.InteropServices;

namespace ModCore.Events.Interfaces.VM
{
    /// <summary>
    /// An event raised while the Hashlink GC collects managed roots.
    /// </summary>
    [Event]
    public unsafe interface IOnGCSearchRoot
    {
        /// <summary>
        /// A buffer of managed roots for the Hashlink GC to scan.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct GCRoots
        {
            /// <summary>
            /// Pointer to the root buffer.
            /// </summary>
            public void** roots;
            /// <summary>
            /// Number of roots in <see cref="roots"/>.
            /// </summary>
            public int nroots;
        }

        /// <summary>
        /// Raised while the Hashlink GC collects managed roots.
        /// </summary>
        /// <param name="roots">The root buffer to fill.</param>
        void OnGCSearchRoot( ref GCRoots roots );
    }
}
