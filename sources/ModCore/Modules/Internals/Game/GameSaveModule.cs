using dc;
using dc.tool;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.Game.Save;

namespace ModCore.Modules.Internals.Game
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal)]
    internal class GameSaveModule : CoreModule<GameSaveModule>,
        IOnAdvancedModuleInitializing
    {
        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            Hook__Save.save += Hook__Save_save;
            Hook__Save.tryLoad += Hook__Save_tryLoad;
            Hook__Save.copy += Hook__Save_copy;
            Hook__Save.delete += Hook__Save_delete;
        }

        private void Hook__Save_save( Hook__Save.orig_save orig, User u, bool onlyGameData )
        {
            EventSystem.BroadcastEvent<IOnSaveConfig>();
            EventSystem.BroadcastEvent<IOnBeforeSavingSave, IOnBeforeSavingSave.EventData>(new(u, onlyGameData));
            orig(u, onlyGameData);
            EventSystem.BroadcastEvent<IOnAfterSavingSave>();
        }

        private User Hook__Save_tryLoad( Hook__Save.orig_tryLoad orig )
        {
            EventSystem.BroadcastEvent<IOnSaveConfig>();
            EventSystem.BroadcastEvent<IOnBeforeLoadingSave>();
            var data = orig();
            EventSystem.BroadcastEvent<IOnAfterLoadingSave, User>(data);
            return data;
        }

        private void Hook__Save_copy( Hook__Save.orig_copy orig, int slotFrom, int slotTo )
        {
            EventSystem.BroadcastEvent<IOnCopySave, IOnCopySave.EventData>(new(slotFrom, slotTo));
            orig(slotFrom, slotTo);
        }

        private void Hook__Save_delete( Hook__Save.orig_delete orig, int? slot )
        {
            EventSystem.BroadcastEvent<IOnDeleteSave, int?>(slot);
            orig(slot);
        }
    }
}
