using ModCore.Mods;
using System;
using System.Collections.Generic;
using System.Text;

namespace ModCore.Events.Interfaces.Mods
{
    /// <summary>
    /// An event raised after the mod loader has collected all mod metadata.
    /// </summary>
    [Event(true)]
    public interface IOnPostprocessModInfos
    {
        /// <summary>
        /// Raised to allow receivers to postprocess the collected mod metadata before loading.
        /// </summary>
        /// <param name="mods">The collected mod metadata, keyed by mod identifier.</param>
        void OnPostprocessModInfos( Dictionary<string, ModInfo> mods );
    }
}
