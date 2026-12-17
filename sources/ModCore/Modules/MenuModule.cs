using dc;
using dc.h2d;
using dc.hl.types;
using dc.pr;
using dc.ui;
using dc.ui.pause;
using Hashlink.Proxy.Clousre;
using Hashlink.Proxy.Values;
using Hashlink.Reflection.Types;
using Hashlink.Virtuals;
using HaxeProxy.Runtime;
using ModCore.Events;
using ModCore.Events.Interfaces.Game;
using ModCore.Events.Interfaces.Game.Menu;
using ModCore.Menu;
using ModCore.Mods;
using ModCore.Storage;
using ModCore.Utilities;
using Steamworks;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using static dc.hxd.PixelFormat;
using static dc.hxsl.Prec;
using Hook_Options = dc.ui.Hook_Options;
using Options = dc.ui.Options;

namespace ModCore.Modules
{

    /// <summary>
    /// Manages the application's menu system, enabling integration and display of custom mod menus within the main menu
    /// interface.
    /// </summary>
    /// <remarks>MenuModule implements the IOnGameInit interface to initialize menu-related event handlers
    /// during game startup. It supports dynamic discovery and loading of mod menus, providing a structured approach for
    /// navigating between the main menu and custom mod menus. This module is intended for use in modding scenarios
    /// where additional menu sections need to be registered and displayed alongside the core menu options.</remarks>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal)]
    public class MenuModule : CoreModule<MenuModule>,
        IOnGameInit,
        IOnAfterPauseMenuBuild
    {
        private const uint MAPI_PFID = 3633185550;
        private static readonly Dictionary<IModMenu, CustomMenu> customMenus = [];
        private readonly OptionsSection?[] optionsHistory = new OptionsSection[64];
        private int optionsHistoryIndex;

        private readonly MainMenu _mainMenu = new();

        private static readonly string STEAMWORKSHOP_PATH_STR = "workshop\\content\\588650\\".Replace('\\', Path.DirectorySeparatorChar);

        private class CustomMenu : OptionsSection.S_Main
        {
            public required IModMenu MenuMod { get; init; }

            public void BuildMenu( Options options )
            {
                MenuMod.BuildMenu(options);
            }
        }

        private class MainMenu : IModMenu
        {
            private static void OpenURL( string url )
            {
                Logger.Information("Open {url}", url);

                if (GameInfo.Platform == GameInfo.PlatformKind.Steam)
                {

                    bool shouldOverlay = url.StartsWith("https://steam", StringComparison.Ordinal);

                    if (SteamUtils.IsSteamInBigPictureMode())
                    {
                        shouldOverlay = true;
                    }

                    if (shouldOverlay && SteamUtils.IsOverlayEnabled())
                    {
                        SteamFriends.ActivateGameOverlayToWebPage(url);
                        return;
                    }
                }

                System.Diagnostics.Process.Start(new ProcessStartInfo()
                {
                    UseShellExecute = true,
                    FileName = url
                });
            }
            public void BuildMenu( Options options )
            {
                options.title.set_text(GetString("CORE MODDING"));

                options.createScroller(1);

                var flow = options.scrollerFlow;

                var w = options.addSimpleWidget(GetString("About Core Modding"),
                    $"DCCM Version: {Core.Version}".AsHaxeString(), () =>
                    {
                        OpenURL("https://dead-cells-core-modding.github.io/docs/docs/");
                    }, Ref<int>.In(5), flow);

                w.set_horizontalAlign(new FlowAlign.Right());



                options.addSimpleWidget(GetString("Generate Crash Log"), "Crash!".AsHaxeString(),
                    () =>
                    {
                        Logger.Fatal("crashing...(Manual Crash!)");

                        unsafe
                        {
                            ((delegate*< void >)0x1145)();
                        }

                    }, Ref<int>.In(5), flow);

                options.addToggleWidget(GetString("Enable Mesa D3D12"),
                    GetString("Use D3D12 as the rendering backend to avoid certain issues caused by OpenGL"), () =>
                    {
                        Core.Config.Value.EnableMesaD3D12 = !Core.Config.Value.EnableMesaD3D12;
                        Core.Config.Save();
                        return Core.Config.Value.EnableMesaD3D12;
                    }, Ref<bool>.In(Core.Config.Value.EnableMesaD3D12), flow);

                options.addToggleWidget(GetString("Using legacy game audio effects"),
                    GetString("Takes effect after restarting the game"), () =>
                    {
                        Core.Config.Value.UseOldSFX = !Core.Config.Value.UseOldSFX;
                        Core.Config.Save();
                        return Core.Config.Value.UseOldSFX;
                    }, Ref<bool>.In(Core.Config.Value.UseOldSFX), flow);

                options.addToggleWidget(GetString("Skip the splash logo"),
                    GetString(""), () =>
                    {
                        Core.Config.Value.SkipLogoSplash = !Core.Config.Value.SkipLogoSplash;
                        Core.Config.Save();
                        return Core.Config.Value.SkipLogoSplash;
                    }, Ref<bool>.In(Core.Config.Value.SkipLogoSplash), flow);

                options.addToggleWidget(GetString("Enable Delayer fix"),
                    GetString("Takes effect after restarting the game"), () =>
                    {
                        Core.Config.Value.EnableDelayerFix = !Core.Config.Value.EnableDelayerFix;
                        Core.Config.Save();
                        return Core.Config.Value.EnableDelayerFix;
                    }, Ref<bool>.In(Core.Config.Value.EnableDelayerFix), flow);

                if (Environment.GetEnvironmentVariable("DCCM_STEAMWORKSHOP_ENABLED") == "true" &&
                    GameInfo.Platform == GameInfo.PlatformKind.Steam)
                {
                    options.addSimpleWidget(GetString("Get mods"),
                    GetString("Get mods from the Steam Workshop"), () =>
                    {
                        OpenURL("https://steamcommunity.com/workshop/browse/?appid=588650&searchtext=%5BDCCM%5D");
                    }, Ref<int>.In(5), flow);

                    var disabledMAPI = ((EItemState)SteamUGC.GetItemState(new(MAPI_PFID))).HasFlag(EItemState.k_EItemStateDisabledLocally);

                    options.addToggleWidget(GetString("Disable Automatic Updates for DCCM"),
                        GetString("Disable automatic updates for DCCM, but Steam will still download the latest version of DCCM"), () =>
                        {
                            var cur = ((EItemState)SteamUGC.GetItemState(new(MAPI_PFID))).HasFlag(EItemState.k_EItemStateDisabledLocally);
                            SteamUGC.SetItemsDisabledLocally([new(MAPI_PFID)], 1, !cur);
                            return !cur;
                        }, Ref<bool>.In(
                        disabledMAPI
                        ), flow);
                    options.addSimpleWidget(GetString("Update DCCM now"),
                        GetString("Update DCCM to the latest version without enabling automatic updates"),
                        () =>
                        {
                            Logger.Information("Update DCCM now!");
                            var path = FolderInfo.CoreRoot.GetFilePath("ModCoreVersion.txt");
                            if (File.Exists(path))
                            {
                                File.Delete(path);
                            }

                            SteamAPI.Shutdown();

                            System.Diagnostics.Process.Start(new ProcessStartInfo
                            {
                                FileName = "steam://rungameid/588650",
                                UseShellExecute = true
                            });
                            Environment.Exit(0);

                        }, Ref<int>.In(5), flow);
                }


                {

                    bool hasSep = false;

                    foreach (var mod in EventSystem.FindReceivers<ModBase>())
                    {
                        if (mod is not IModMenu mm)
                        {
                            if (mod is IModMenuProvider mp)
                            {
                                mm = mp.GetModMenu();
                            }
                            else
                            {
                                continue;
                            }
                        }

                        if (mm == null)
                        {
                            continue;
                        }

                        var cm = GetCustomMenu(mm);

                        var name = mm.GetName();
                        if (string.IsNullOrEmpty(name))
                        {
                            continue;
                        }

                        if (!hasSep)
                        {
                            hasSep = true;
                            options.addSeparator("".AsHaxeString(), flow);
                        }

                        options.addSimpleWidget(GetString(name), GetString(mm.GetSubText()), () =>
                        {
                            options.setSection(cm);
                        }, Ref<int>.In(5), flow);
                    }
                }

                options.addSeparator(GetString("Loaded Mods"), flow);

                {
                    foreach (var mod in EventSystem.FindReceivers<ModBase>())
                    {
                        HlAction onClick = static () => { };

                        var mi = mod.Info;

                        Uri? uri = null;

                        {
                            //Parse steam workshop
                            var p = mi.ModRoot.FullPath;
                            var idx = p.LastIndexOf(STEAMWORKSHOP_PATH_STR, StringComparison.Ordinal);
                            if (idx != -1)
                            {
                                var startIdx = idx + STEAMWORKSHOP_PATH_STR.Length;

                                var swidStr = p[startIdx..];
                                if (long.TryParse(swidStr, out var swid))
                                {
                                    uri = new($"https://steamcommunity.com/sharedfiles/filedetails/?id={swid}");
                                }
                            }
                        }

                        if (uri == null)
                        {
                            if (!string.IsNullOrEmpty(mi.RepositoryUrl))
                            {
                                uri = new(mi.RepositoryUrl);
                            }
                        }

                        if (uri != null)
                        {
                            onClick = () =>
                            {
                                OpenURL(uri.ToString());
                            };
                        }

                        options.addSimpleWidget(GetString(mod.GetDisplayName()),
                            $"Version: {mod.Info.Version}".AsHaxeString(), onClick, Ref<int>.In(5), flow);

                        continue;
                    }

                }

                //Foot

                options.addSeparator("".AsHaxeString(), flow);

                options.addSimpleWidget(GetString("Join Discord"), null, () =>
                {
                    OpenURL("https://discord.gg/JKr5h79gyc");
                }, Ref<int>.In(0), flow);

                options.addSimpleWidget(GetString("Buy Me a Coffee"), GetString("Your support helps us keep maintaining it.Thank you!"), () =>
                {
                    OpenURL("https://afdian.com/a/FrostyTwilight");
                }, Ref<int>.In(0), flow);

                options.scrollerFlow.reflow();
            }

            public string GetName()
            {
                return "";
            }
        }


        [return: NotNullIfNotNull(nameof(str))]
        private static dc.String? GetString( string? str )
        {
            return str == null ? null : GetText.Instance.GetString(str).AsHaxeString();
        }
        void IOnGameInit.OnGameInit()
        {
            Hook_Options.isOnAModSection += Hook_Options_isOnAModSection;
            Hook_Options.buildCurSection += Hook_Options_buildCurSection;
            Hook_Options.showMain += Hook_Options_showMain;
            Hook_OptionsBase.setSection += Hook_OptionsBase_setSection;
            Hook_OptionsBase.onQuit += Hook_OptionsBase_onQuit;
            Hook_TitleScreen.mainMenu += Hook_TitleScreen_mainMenu;
            Hook_TitleScreen.playMenu += Hook_TitleScreen_playMenu;
            Hook_TitleScreen.showOptions += Hook_TitleScreen_showOptions;
            Hook__DefaultPause.__constructor__ += Hook_DefaultPause__constructor__;
            Hook__RichterPause.__constructor__ += Hook__RichterPause__constructor__;
        }

        private void Hook_TitleScreen_showOptions( Hook_TitleScreen.orig_showOptions orig, TitleScreen self,
            OptionsSection defaultSection )
        {
            RecordHistory(null);
            orig(self, defaultSection);
        }

        private void Hook_TitleScreen_playMenu( Hook_TitleScreen.orig_playMenu orig, TitleScreen self )
        {
            RecordHistory(null);
            orig(self);
        }

        private void Hook_TitleScreen_mainMenu( Hook_TitleScreen.orig_mainMenu orig, TitleScreen self )
        {
            RecordHistory(null);
            orig(self);
        }

        private void Hook_OptionsBase_onQuit( Hook_OptionsBase.orig_onQuit orig, OptionsBase self )
        {
            if (self.curSection is not CustomMenu cmp)
            {
                orig(self);
                return;
            }

            if (cmp.MenuMod.OnQuit())
            {
                orig(self);
            }
        }

        private void Hook_Options_showMain( Hook_Options.orig_showMain orig, Options self )
        {
            self.addSimpleWidget(GetString("Core Modding"), null, () =>
            {
                Logger.Information("Enter core modding menu");

                SetSection(_mainMenu);
            }, Ref<int>.In(5), null);
            orig(self);
        }

        private void Hook__RichterPause__constructor__( Hook__RichterPause.orig___constructor__ orig, RichterPause arg1 )
        {
            orig(arg1);
            EventSystem.BroadcastEvent<IOnAfterPauseMenuBuild, Pause>(arg1);
        }

        private void Hook_DefaultPause__constructor__( Hook__DefaultPause.orig___constructor__ orig, DefaultPause arg1 )
        {
            orig(arg1);
            EventSystem.BroadcastEvent<IOnAfterPauseMenuBuild, Pause>(arg1);
        }

        private void OpenPauseCoreMenu( Pause pause )
        {
            pause.root.set_visible(false);
            var opt = new Options(pause, null, null);
            SetSection(_mainMenu);
            opt.killOnBack = true;
        }

        /// <summary>
        /// Insert a custom button at the bottom of the pause menu and bind a callback to it.
        /// </summary>
        /// <param name="buttonText">The text displayed on the button.</param>
        /// <param name="onClick">The callback invoked when the button is clicked.</param>
        /// <param name="pause">The pause menu to add the button to.</param>
        /// <param name="index">Insertion position index (offset relative to the existing bottom button)</param>
        public void AddCustomButtonToPause( string buttonText, Action<Pause> onClick, Pause pause, int index )
        {
            dc.ui.Text text = Assets.Class.makeText(GetString(buttonText), null, true, null);

            text.set_textAlign(new Align.Center());

            var options = (ArrayObj)((dynamic)pause).options;
            var botMenu = (Flow)((dynamic)pause).botMenu;

            Interactive? templateInteractive = null;

            foreach (virtual_cb_inter_t_? v in options)
            {
                var inter = v?.inter;
                if (inter == null)
                {
                    continue;
                }

                if (inter.onClick != null && inter.onOver != null)
                {
                    var clickCL = (HashlinkClosure)((dynamic)inter.HashlinkObj).onClick;


                    //Find native closure
                    if (clickCL?.BindingThis == null)
                    {
                        continue;
                    }

                    templateInteractive = inter;
                    break;
                }
            }

            double width = text.get_textWidth();
            double height = text.get_textHeight();

            Interactive interactive = new(width, height, text, null)
            {
                onClick = _ => { },
                onOver = _ => { }
            };

            var entry = new virtual_cb_inter_t_
            {
                t = text,
                inter = interactive,
                cb = () => onClick(pause)
            };

            if (templateInteractive != null)
            {
                interactive.onClick = templateInteractive.onClick;

                static HashlinkClosure NewArrowClosure( HashlinkClosure cl, virtual_cb_inter_t_ entry )
                {
                    Debug.Assert(cl.BindingThis != null);

                    var arrowCtx = (HashlinkEnum)cl.BindingThis;

                    var newCtx = new HashlinkEnum((HashlinkEnumType)arrowCtx.Type, 0);
                    newCtx[0] = arrowCtx[0];
                    newCtx[1] = entry;
                    return new HashlinkClosure((HashlinkFuncType)cl.Type, cl.FunctionPtr, newCtx.HashlinkPointer);
                }

                //Unsafe
                interactive.onOver = (dynamic)NewArrowClosure((HashlinkClosure)((dynamic)templateInteractive.HashlinkObj).onOver, entry);
            }



            botMenu.addChildAt(text, index + 1);
            options.insertDyn(index, entry);

            pause.onResize();
        }

        private bool Hook_Options_isOnAModSection( Hook_Options.orig_isOnAModSection orig, Options self )
        {
            if (self.curSection is CustomMenu)
            {
                return false;
            }
            return orig(self);
        }

        private static CustomMenu GetCustomMenu( IModMenu mm )
        {
            if (customMenus.TryGetValue(mm, out var cm))
            {
                return cm;
            }
            cm = new CustomMenu()
            {
                MenuMod = mm
            };
            cm.HashlinkObj.MarkStateful();
            customMenus.Add(mm, cm);
            return cm;
        }

        private void Hook_OptionsBase_setSection( Hook_OptionsBase.orig_setSection orig, OptionsBase self, OptionsSection s )
        {
            RecordHistory(s);
            orig(self, s);
        }

        private void Hook_Options_buildCurSection( Hook_Options.orig_buildCurSection orig, Options self )
        {
            if (self.curSection is CustomMenu cmp)
            {
                cmp.BuildMenu(self);
                return;
            }

            orig(self);
        }

        /// <summary>
        /// Sets the specified mod menu section as the active section.
        /// </summary>
        /// <remarks>This method scans for available menu mods before setting the section. Ensure that the
        /// provided menu is properly initialized and exists in the customMenus dictionary to avoid runtime
        /// errors.</remarks>
        /// <param name="menu">The mod menu to activate. This parameter must not be null and should correspond to a valid entry in the
        /// customMenus collection.</param>
        public void SetSection( IModMenu menu )
        {
            Options.Class.ME.setSection(GetCustomMenu(menu));
        }

        /// <summary>
        /// Records the specified options section into the history buffer and advances the history index.
        /// When the index reaches the end of the buffer, it wraps around to the beginning (ring buffer).
        /// </summary>
        /// <param name="section">The options section to record in the history.</param>
        public void RecordHistory( OptionsSection? section )
        {
            if (ReferenceEquals(section, PeekHistorySection()))
            {
                return;
            }

            optionsHistory[optionsHistoryIndex++] = section;
            if (optionsHistoryIndex >= optionsHistory.Length)
            {
                optionsHistoryIndex = 0;
            }
        }

        /// <summary>
        /// Returns the most recently recorded options section without removing it from the history.
        /// </summary>
        /// <returns>The most recently recorded options section, or <c>null</c> if that slot is empty.</returns>
        public OptionsSection? PeekHistorySection()
        {
            var idx = optionsHistoryIndex - 1;
            if (idx < 0)
            {
                idx = optionsHistory.Length - 1;
            }

            return optionsHistory[idx];
        }

        /// <summary>
        /// Pops the most recently recorded options section from the history and removes it
        /// by setting the corresponding slot to <c>null</c>.
        /// </summary>
        /// <returns>The popped options section, or <c>null</c> if the corresponding slot is empty.</returns>
        public OptionsSection? PopHistorySection()
        {
            optionsHistoryIndex--;
            if (optionsHistoryIndex < 0)
            {
                optionsHistoryIndex = optionsHistory.Length - 1;
            }

            var result = optionsHistory[optionsHistoryIndex];
            optionsHistory[optionsHistoryIndex] = null;
            return result;
        }

        /// <summary>
        /// Goes back to the previous options section by popping the most recently recorded section
        /// and applying it as the current section.
        /// </summary>
        /// <returns><c>true</c> if the operation succeeded; <c>false</c> if there is no section to go back to.</returns>
        /// <remarks>
        /// The current implementation calls <see cref="PopHistorySection"/> twice: the first call retrieves
        /// and applies the target section, and the second call discards one additional history entry
        /// (possibly to avoid going back to the same section repeatedly). Confirm whether this behavior is intended.
        /// </remarks>
        public bool Back()
        {
            PopHistorySection();
            var sec = PopHistorySection();
            if (sec is not null)
            {
                Options.Class.ME.setSection(sec);
                return true;
            }
            return false;
        }

        void IOnAfterPauseMenuBuild.OnAfterPauseMenuBuild( Pause pause )
        {
            RecordHistory(null);
        }
    }
}
