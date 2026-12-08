using dc;
using dc.tool;
using HaxeProxy.Runtime;
using ModCore.Events.Interfaces;

namespace ModCore.Modules.Internals.Game
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal)]
    internal class GameAchievementsModule : CoreModule<GameAchievementsModule>,
        IOnAdvancedModuleInitializing
    {
        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            Hook__Achievements.setAchievement += Hook__Achievements_setAchievement;
            Hook__Achievements.hasAchievement += Hook__Achievements_hasAchievement;

            Hook__ServerApi.canSaveScore += Hook__ServerApi_canSaveScore;
        }

        private bool Hook__ServerApi_canSaveScore( Hook__ServerApi.orig_canSaveScore orig )
        {
            return false;
        }

        private bool Hook__Achievements_hasAchievement( Hook__Achievements.orig_hasAchievement orig, dc.achievements.EAchievement id )
        {
            return false;
        }

        private void Hook__Achievements_setAchievement( Hook__Achievements.orig_setAchievement orig,
            dc.achievements.EAchievement id, Ref<bool> showLog )
        {

        }
    }
}
