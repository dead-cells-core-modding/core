using ModCore.Mods;
using System;
using System.Collections.Generic;
using System.Text;

namespace ModCore.Events.Interfaces.Mods
{
    [Event(true)]
    public interface IOnPostprocessModInfos
    {
        void OnPostprocessModInfos( Dictionary<string, ModInfo> mods );
    }
}
