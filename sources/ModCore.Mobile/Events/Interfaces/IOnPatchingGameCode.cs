using LibObjectFile.Elf;
using ModCore.Events;

namespace ModCore.Mobile.Events.Interfaces
{
    /// <summary>
    /// Raised before the mobile metadata hlboot is generated. Handlers modify the parsed
    /// ELF image; the modified image is serialized, cached, and used to generate both the
    /// metadata hlboot and the game code information.
    /// </summary>
    [Event(true)]
    internal interface IOnPatchingGameCode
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
        }

        /// <summary>
        /// Raised when the mobile game code is about to be patched.
        /// </summary>
        /// <param name="context">The game code to patch.</param>
        public void OnPatchingGameCode( GameCodeContext context );
    }
}
