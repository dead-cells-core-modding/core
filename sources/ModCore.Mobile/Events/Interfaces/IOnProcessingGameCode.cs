using LibObjectFile.Elf;
using ModCore.Events;

namespace ModCore.Mobile.Events.Interfaces
{
    /// <summary>
    /// An event raised when the mobile game code is processed. Handlers inspect the game code
    /// and fill the <see cref="GameCodeInfo"/>; the filled info is cached for subsequent launches.
    /// </summary>
    [Event(true)]
    internal interface IOnProcessingGameCode
    {
        /// <summary>
        /// Describes the game code being processed and the info to fill.
        /// </summary>
        public struct GameCodeContext
        {
            /// <summary>
            /// The parsed ELF image of the HLC game code.
            /// </summary>
            public ElfFile Elf;
            /// <summary>
            /// The raw ELF image bytes of the HLC game code.
            /// </summary>
            public ReadOnlyMemory<byte> Raw;
            /// <summary>
            /// The game code info to fill.
            /// </summary>
            public GameCodeInfo Info;
        }

        /// <summary>
        /// Raised when the mobile game code is processed.
        /// </summary>
        /// <param name="context">The game code and the info to fill.</param>
        public void OnProcessingGameCode( GameCodeContext context );
    }
}
