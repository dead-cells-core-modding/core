using dc.h2d;
using dc.pr;
using dc.ui;
using HaxeProxy.Runtime;
using ModCore.Events.Interfaces;
using ModCore.Modules;

namespace ModCore.Desktop.Modules
{
    /// <summary>
    /// Keeps the desktop mod bitmap in the game HUD visible.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal, CoreModuleAttribute.SupportOSKind.Desktop)]
    internal class DesktopHudModule : CoreModule<DesktopHudModule>, IOnAdvancedModuleInitializing
    {
        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            Hook_HUD.postUpdate += Hook_HUD_postUpdate;
        }

        private void Hook_HUD_postUpdate( Hook_HUD.orig_postUpdate orig, HUD self )
        {
            orig(self);

            var bmp = self.bmpMod;
            if (bmp != null)
            {
                var gm = dc.pr.Game.Class.ME;
                if (gm.user != null)
                {
                    bmp.set_visible(true);
                }
            }
        }
    }
}
