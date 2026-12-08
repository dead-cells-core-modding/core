using dc;
using dc.hxsl;
using dc.pr;
using dc.sdl;
using dc.tool;
using dc.ui;
using Hashlink;
using Hashlink.Marshaling;
using Hashlink.Reflection.Types;
using HaxeProxy.Events;
using HaxeProxy.Runtime;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Utilities;
using System.Runtime.InteropServices;

namespace ModCore.Modules.Internals.Game
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal)]
    internal class GameMiscModule : CoreModule<GameMiscModule>,
        IOnAdvancedModuleInitializing
    {
        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            Hook__Type.createEmptyInstance += Hook__Type_createEmptyInstance;

            Hook_TitleScreen.setMiscTexts += Hook_TitleScreen_setMiscTexts;

            Hook_HUD.postUpdate += Hook_HUD_postUpdate;

            Hook_GlslOut.run += Hook_GlslOut_run;

            Hook__Sys.getPath += Hook__Sys_getPath;

            Hook__Sdl.onGlContextError += Hook__Sdl_onGlContextError;

            Hook__ErrorHandler.init += Hook__ErrorHandler_init;
        }

        private unsafe object Hook__Type_createEmptyInstance( Hook__Type.orig_createEmptyInstance orig, dc.hl.Class c )
        {
            var ct = HashlinkMarshal.GetHashlinkType((HL_type*)c.__type__);

            var result = EventSystem.BroadcastEvent<IOnHashlinkCreateEmptyInstance, HashlinkType, object>(ct);

            return result.HasValue ? result.Value : orig(c);
        }

        private void Hook_TitleScreen_setMiscTexts( Hook_TitleScreen.orig_setMiscTexts orig,
            TitleScreen self )
        {
            orig(self);
            string dccmVer = $"DCCM(v{typeof(Core).Assembly.GetName().Version})";

            self.build.set_text($"{dccmVer} - {self.build.text}".AsHaxeString());

            if (!Core.Config.Value.DCCMWarningPopup)
            {
                var popup = new ModalPopUp(Ref<bool>.In(true), null);
                popup.text(GetText.Instance.GetString("Dead Cells Core Modding enabled, achievements and rankings disabled.").AsHaxeString(), null, default);
                popup.text(GetText.Instance.GetString("This window will not reappear after closing.").AsHaxeString(), null, default);
                popup.onClose = () =>
                {
                    Core.Config.Value.DCCMWarningPopup = true;
                    Core.Config.Save();
                };
            }

            var newVersion = Environment.GetEnvironmentVariable("DCCM_STEAMWORKSHOP_REQUIRE_UPDATE");
            if (!string.IsNullOrEmpty(newVersion))
            {
                if (string.IsNullOrEmpty(Core.Config.Value.NewVersionPopup))
                {
                    Core.Config.Value.NewVersionPopup = newVersion;
                    Core.Config.Save();
                }
                if (Core.Config.Value.NewVersionPopup != newVersion)
                {
                    var popup = new ModalPopUp(Ref<bool>.In(true), null);
                    popup.text(GetText.Instance.GetString(" New version of DCCM is now available for update").AsHaxeString(), null, default);
                    popup.text($"v{newVersion}".AsHaxeString(), null, default);
                    popup.onClose = () =>
                    {
                        Core.Config.Value.NewVersionPopup = newVersion;
                        Core.Config.Save();
                    };
                }
            }

            Logger.Information(self.build.text.ToString());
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

        private dc.String Hook_GlslOut_run( Hook_GlslOut.orig_run orig, GlslOut self, Hashlink.Virtuals.virtual_funs_name_vars_ s )
        {
            self.glES = null;
            return orig(self, s);
        }

        private nint Hook__Sys_getPath( Hook__Sys.orig_getPath orig, dc.String s )
        {
            var p = s.ToString();
            if (string.IsNullOrWhiteSpace(p))
            {
                return orig(s);
            }
            var str = System.IO.Path.GetFullPath(s.ToString());
            return orig(str.AsHaxeString());
        }

        private void Hook__Sdl_onGlContextError( Hook__Sdl.orig_onGlContextError orig )
        {
            Logger.Fatal("Failed to create opengl context!");

            var devices = Sdl.Class.getDevices();

            foreach (dc.String device in devices)
            {
                Logger.Warning("Graphics Device: {name}", device.ToString());
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                if (!Core.Config.Value.EnableMesaD3D12)
                {
                    Core.Config.Value.EnableMesaD3D12 = true;
                    Core.Config.Save();

                    Logger.Warning("We are currently attempting to enable Mesa D3D12 (OpenGL over D3D12). Please restart the game to apply Mesa D3D12.");
                }
            }

            throw new InvalidOperationException("Failed to create opengl context");
        }

        private unsafe void Hook__ErrorHandler_init( Hook__ErrorHandler.orig_init orig )
        {
            dc.hxd.System.Class.reportError = err =>
            {
                nint ptr = 0;
                HashlinkMarshal.WriteData(&ptr, err, HashlinkMarshal.Module.KnownTypes.Dynamic);

                throw new HashlinkError(ptr);
            };
        }
    }
}
