using ModCore.Mobile.Events.Interfaces;
using ModCore.Mobile.Utils;
using ModCore.Modules;
using System;
using System.Collections.Generic;
using System.Text;

namespace ModCore.Mobile.Modules
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important,
        SupportOSKind.Android)]
    internal class GameCodeStaticPatchModule : CoreModule<GameCodeStaticPatchModule>,
        IOnPatchingGameCode
    {
        void IOnPatchingGameCode.OnPatchingGameCode( IOnPatchingGameCode.GameCodeContext context )
        {
            AndroidHlcPatchHelper.PatchSystemOnly(context.Elf);
        }
    }
}
