using dc.h2d;
using dc.ui;
using HaxeProxy.Runtime;
using Hashlink.Proxy.Clousre;
using HashlinkNET.Bytecode;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.Game;
using ModCore.Events.Interfaces.VM;
using ModCore.Menu;
using ModCore.Mixin;
using ModCore.Mods;
using ModCore.Modules;
using ModCore.Storage;
using ModCore.Utilities;

namespace AnyAspectRatio
{
    /// <summary>
    /// Adds support for arbitrary aspect ratios. The stage size clamps and view
    /// scale are patched inside <c>Main.onResize</c>, the display mode setter is
    /// hooked, and the game window is resized when requested.
    /// </summary>
    public sealed class AnyAspectRatioMod( ModInfo info ) : ModBase(info),
        IModMenu,
        IOnAfterLoadingAssets,
        IOnModifyingHlCode,
        IOnGameInit,
        IOnFrameUpdate
    {
        private const string LanguageNamespace = "AnyAspectRatio";

        private static readonly (int Width, int Height)[] WindowSizePresets =
        [
            (0, 0),
            (1280, 800),
            (1920, 1080),
            (2560, 1080),
            (2560, 1440),
            (3440, 1440),
            (3840, 2160),
            (1024, 768),
            (1280, 1024),
            (1920, 1200),
        ];

        private readonly Config<AnyAspectRatioConfig> config = new("AnyAspectRatio");
        private readonly GameWindowController windowController = new();
        private HashlinkHooks.HookHandle? displayModeHook;
        private bool configNormalized;

        private AnyAspectRatioConfig Settings {
            get {
                var value = config.Value;
                if (!configNormalized)
                {
                    configNormalized = true;
                    NormalizeConfig(value);
                }
                return value;
            }
        }

        private static string T( string key )
        {
            return GetText.Instance.GetString(key);
        }

        /// <inheritdoc/>
        public override void Initialize()
        {
            GetText.Instance.RegisterMod(LanguageNamespace);

            var settings = Settings;

            Logger.Information(
                "AnyAspectRatio config: Enabled={Enabled}, FillWindow={FillWindow}, Fov={Fov}, " +
                "ManageWindow={ManageWindow}, LockDisplayMode={LockDisplayMode}, " +
                "Borderless={Borderless}, Size={Width}x{Height}",
                settings.Enabled,
                settings.FillWindow,
                settings.Fov,
                settings.ManageWindow,
                settings.LockDisplayMode,
                settings.Borderless,
                settings.Width,
                settings.Height);

            UpdateDisplayModeLock();
        }

        void IOnAfterLoadingAssets.OnAfterLoadingAssets()
        {
            var res = Info.ModRoot!.GetFilePath("res.pak");
            if (!File.Exists(res))
            {
                Logger.Warning("Resource pak not found: {path}", res);
                return;
            }

            FsPak.Instance.FileSystem.loadPak(res.AsHaxeString());
            Logger.Information("Loaded mod resource pak from {path}", res);
        }

        string IModMenu.GetName()
        {
            return "Any Aspect Ratio";
        }

        string? IModMenu.GetSubText()
        {
            return "Fill the game screen with any aspect ratio";
        }

        void IModMenu.BuildMenu( Options options )
        {
            var settings = Settings;

            options.title.set_text(T("ANY ASPECT RATIO").AsHaxeString());
            options.createScroller(1);
            var flow = options.scrollerFlow;

            AddToggle(options, flow, "Enable Any Aspect Ratio", "Takes effect after restarting the game",
                settings.Enabled, () =>
                {
                    settings.Enabled = !settings.Enabled;
                    UpdateDisplayModeLock();
                    return settings.Enabled;
                });

            AddToggle(options, flow, "Remove stage size clamps",
                "Let the stage fill a window of any aspect ratio; takes effect after restarting the game",
                settings.FillWindow, () => settings.FillWindow = !settings.FillWindow);

            options.addSliderWidget(
                T("View scale (restart required)").AsHaxeString(),
                new HlAction<double>(value =>
                {
                    settings.Fov = Math.Round(value, 2);
                    config.Save();
                }),
                settings.Fov,
                Ref<double>.In(0.05),
                flow,
                Ref<bool>.In(false),
                Ref<bool>.In(true),
                Ref<double>.In(0.25),
                Ref<double>.In(4.0),
                null,
                Ref<int>.Null);

            options.addSeparator(T("Window").AsHaxeString(), flow);

            AddToggle(options, flow, "Manage game window", "Set the window border, size and position",
                settings.ManageWindow, () =>
                {
                    settings.ManageWindow = !settings.ManageWindow;
                    UpdateDisplayModeLock();
                    if (settings.Enabled && settings.ManageWindow)
                    {
                        windowController.Apply(settings, Logger);
                    }
                    return settings.ManageWindow;
                });

            AddToggle(options, flow, "Borderless window", "Remove the window border",
                settings.Borderless, () =>
                {
                    settings.Borderless = !settings.Borderless;
                    if (settings.Enabled && settings.ManageWindow)
                    {
                        windowController.Apply(settings, Logger);
                    }
                    return settings.Borderless;
                });

            var sizeText = FormatWindowSize(settings);
            var sizeDescription = GetText.Instance.GetString("Current: ::size:: (click to change)",
                new Dictionary<string, string>
                {
                    ["size"] = sizeText
                });
            options.addSimpleWidget(
                T("Window size").AsHaxeString(),
                sizeDescription.AsHaxeString(),
                () =>
                {
                    (settings.Width, settings.Height) = GetNextWindowSize(settings.Width, settings.Height);
                    config.Save();
                    if (settings.Enabled && settings.ManageWindow)
                    {
                        windowController.Apply(settings, Logger);
                    }
                    MenuModule.Instance.SetSection(this);
                },
                Ref<int>.In(5),
                flow);

            AddToggle(options, flow, "Lock display mode", "Prevent the game from changing the window mode",
                settings.LockDisplayMode, () =>
                {
                    settings.LockDisplayMode = !settings.LockDisplayMode;
                    UpdateDisplayModeLock();
                    return settings.LockDisplayMode;
                });

            options.scrollerFlow.reflow();
        }

        void IOnModifyingHlCode.OnModifyingHlCode( HlCode code )
        {
            var settings = Settings;
            if (!settings.Enabled || (!settings.FillWindow && settings.Fov == 1.0))
            {
                return;
            }

            AspectRatioPatchSettings.FillWindow = settings.FillWindow;
            AspectRatioPatchSettings.Fov = settings.Fov;
            AspectRatioPatchSettings.Logger = Logger;

            try
            {
                // Both edits live inside the large Main.onResize function, so a
                // hook would have to reimplement that whole method. Patch only
                // the affected instructions instead.
                HlMixin.Apply(code, typeof(MainOnResizeMixin));
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Unable to patch Main.onResize");
            }
        }

        void IOnGameInit.OnGameInit()
        {
            var settings = Settings;
            if (!settings.Enabled || !settings.ManageWindow)
            {
                return;
            }

            windowController.Apply(settings, Logger);
        }

        void IOnFrameUpdate.OnFrameUpdate( double dt )
        {
            var settings = Settings;
            if (!settings.Enabled || !settings.ManageWindow)
            {
                return;
            }

            windowController.Update(settings, Logger);
        }

        private void UpdateDisplayModeLock()
        {
            var settings = Settings;
            var shouldLock = settings.Enabled && settings.ManageWindow && settings.LockDisplayMode;

            if (!shouldLock)
            {
                displayModeHook?.Disable();
                return;
            }

            if (displayModeHook is null)
            {
                try
                {
                    // The setter is replaced with a hook that returns the requested
                    // mode without applying it, so the game cannot change the window
                    // mode while the mod manages the window.
                    displayModeHook = HashlinkHooks.Instance.CreateHook("sdl.Window", "set_displayMode",
                        ( HashlinkClosure orig, dc.sdl.Window self, int mode ) => mode, false);
                    Logger.Information("Locked sdl.Window.set_displayMode");
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Unable to lock sdl.Window.set_displayMode");
                    return;
                }
            }

            displayModeHook.Enable();
        }

        private void AddToggle(
            Options options,
            Flow flow,
            string titleKey,
            string descriptionKey,
            bool value,
            Func<bool> onToggle )
        {
            options.addToggleWidget(
                T(titleKey).AsHaxeString(),
                T(descriptionKey).AsHaxeString(),
                () =>
                {
                    var result = onToggle();
                    config.Save();
                    return result;
                },
                Ref<bool>.In(value),
                flow);
        }

        private string FormatWindowSize( AnyAspectRatioConfig settings )
        {
            return settings.Width == 0 || settings.Height == 0
                ? T("Full monitor")
                : $"{settings.Width} x {settings.Height}";
        }

        private static (int Width, int Height) GetNextWindowSize( int width, int height )
        {
            var index = Array.FindIndex(WindowSizePresets, size => size.Width == width && size.Height == height);
            return WindowSizePresets[(index + 1) % WindowSizePresets.Length];
        }

        private void NormalizeConfig( AnyAspectRatioConfig settings )
        {
            if (!(settings.Fov is >= 0.25 and <= 4.0))
            {
                Logger.Warning("Invalid Fov {Fov}; using 1.0", settings.Fov);
                settings.Fov = 1.0;
            }

            if (settings.Width < 0 || settings.Height < 0 ||
                settings.Width > 16384 || settings.Height > 16384 ||
                (settings.Width == 0) != (settings.Height == 0))
            {
                Logger.Warning(
                    "Invalid window size {Width}x{Height}; using 1280x800", settings.Width, settings.Height);
                settings.Width = 1280;
                settings.Height = 800;
            }
        }
    }
}
