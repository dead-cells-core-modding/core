using LibObjectFile.Elf;
using ModCore.Events;

namespace ModCore.Mobile.Events.Interfaces
{
    /// <summary>
    /// Raised when the patched mobile game code is generated. Handlers modify the parsed
    /// ELF image; the modified image is serialized, cached and loaded.
    /// </summary>
    [Event(true)]
    public interface IOnPatchingGameCode
    {
        /// <summary>
        /// Describes the game code being patched.
        /// </summary>
        public struct GameCodeContext
        {
            /// <summary>
            /// The parsed ELF image of the HLC game code. Handlers modify this instance in
            /// place; the modified image is serialized after the event.
            /// </summary>
            public ElfFile Elf;
            /// <summary>
            /// The raw ELF image bytes before patching.
            /// </summary>
            public ReadOnlyMemory<byte> Raw;
            /// <summary>
            /// Cached information about the game code.
            /// </summary>
            public GameCodeInfo Info;
        }

        /// <summary>
        /// Raised when the mobile game code is about to be patched.
        /// </summary>
        /// <param name="context">The game code to patch.</param>
        public void OnPatchingGameCode( GameCodeContext context );
    }
}
