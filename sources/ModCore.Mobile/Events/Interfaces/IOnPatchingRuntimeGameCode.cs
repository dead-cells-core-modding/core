using LibObjectFile.Elf;
using ModCore.Events;

namespace ModCore.Mobile.Events.Interfaces
{
    /// <summary>
    /// Raised after the patched mobile game code has been loaded into the process.
    /// Handlers may patch the loaded native code in place.
    /// </summary>
    [Event(true)]
    internal interface IOnPatchingRuntimeGameCode
    {
        /// <summary>
        /// Describes the loaded game code available for runtime patching.
        /// </summary>
        public struct GameCodeContext
        {
            /// <summary>
            /// The parsed ELF image of the loaded game code. Changes to this object do not
            /// affect the already loaded module.
            /// </summary>
            public ElfFile Elf;
            /// <summary>
            /// The raw ELF image bytes of the loaded, patched game code.
            /// </summary>
            public ReadOnlyMemory<byte> Raw;
            /// <summary>
            /// The native module handle returned when the game code was loaded.
            /// </summary>
            public nint Handle;
            /// <summary>
            /// The load base address of the native module.
            /// </summary>
            public nint BaseAddress;
            /// <summary>
            /// Cached information about the game code.
            /// </summary>
            public GameCodeInfo Info;
        }

        /// <summary>
        /// Raised after the mobile game code has been loaded into the process.
        /// </summary>
        /// <param name="context">The loaded game code and its native module addresses.</param>
        public void OnPatchingRuntimeGameCode( GameCodeContext context );
    }
}
