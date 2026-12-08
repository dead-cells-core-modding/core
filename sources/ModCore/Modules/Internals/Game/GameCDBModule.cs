using dc;
using HaxeProxy.Runtime;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.Game;

namespace ModCore.Modules.Internals.Game
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal)]
    internal class GameCDBModule : CoreModule<GameCDBModule>,
        IOnAdvancedModuleInitializing
    {
        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            Hook__Data.loadFrom += Hook__Data_loadFrom;

            try
            {
                HashlinkHooks.Instance.CreateHook("$Data", "loadJson", Hook__Data_loadJson, true);
            }
            catch (Exception)
            {
            }
        }

        private unsafe void Hook__Data_loadJson( Action<dc.String, nint> orig, dc.String json, nint allowReload )
        {
            orig(json, allowReload);
            EventSystem.BroadcastEvent<IOnAfterLoadingCDB, _Data_>(Data.Class);
        }

        private unsafe void Hook__Data_loadFrom( Hook__Data.orig_loadFrom orig, dc.String path, Ref<bool> allowReload )
        {
            orig(path, allowReload);
            EventSystem.BroadcastEvent<IOnAfterLoadingCDB, _Data_>(Data.Class);
        }
    }
}
