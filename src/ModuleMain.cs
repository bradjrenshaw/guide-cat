using System;
using GuideCat.Events;
using GuideCat.Input;
using GuideCat.Modularity;
using GuideCat.Screens;
using GuideCat.Speech;
using HarmonyLib;
using UnityEngine.InputSystem;
using InputManager = GuideCat.Input.InputManager;

namespace GuideCat
{
    /// <summary>
    /// The module entry the host's <see cref="ModuleLoader"/> instantiates. Load is the boot sequence, Tick
    /// the frame loop, Dispose the teardown that makes hot reload safe (it must undo every hook Load made).
    /// </summary>
    public sealed class ModuleMain : IModModule
    {
        private Harmony _harmony;

        public void Load()
        {
            SpeechManager.InstallNativeResolver(typeof(ModuleMain).Assembly);
            Localization.LocalizationManager.Initialize();
            SpeechManager.Initialize();
#if DEBUG
            DevTools.DevModuleRoutes.Register();
#endif

            // Per-generation Harmony id, so Dispose unpatches exactly this generation's patches.
            _harmony = new Harmony(Plugin.Guid + ".gen" + ModuleLoader.Generation);
            try { ActionLog.Patch(_harmony); }
            catch (Exception e) { Main.Log?.Error("[module] action log patch failed: " + e); }
            try { Game.MenuEscapePatch.Patch(_harmony); }
            catch (Exception e) { Main.Log?.Error("[module] menu escape patch failed: " + e); }
            try { Game.TimerPatch.Patch(_harmony); }
            catch (Exception e) { Main.Log?.Error("[module] timer patch failed: " + e); }
            try { Game.InfoBannerPatch.Patch(_harmony); }
            catch (Exception e) { Main.Log?.Error("[module] info banner patch failed: " + e); }
            try { Game.ScreenModeGuard.Patch(_harmony); }
            catch (Exception e) { Main.Log?.Error("[module] screen mode guard failed: " + e); }

            // The graph core is game- and language-agnostic: it asks us for its few words.
            UI.Graph.GraphAnnouncer.PositionText = (index, count) => Loc.T("nav.position", new { index, count });
            UI.Graph.GraphAnnouncer.ExpandedStateText = expanded => Loc.T(expanded ? "value.expanded" : "value.collapsed");

            RegisterInputs();
            ScreenManager.Initialize();
            ScreenManager.Register(TableScreen.Instance);
            ScreenManager.Register(EndGameScreen.Instance);
            ScreenManager.Register(InviteScreen.Instance);
            ScreenManager.Register(HelpScreen.Instance);
            FocusMode.Set(true);

            Main.Log?.Log("[module] loaded");
            Tts.Speak(Loc.T("mod.loaded", new { version = Plugin.Version }));
            Updates.UpdateChecker.Run();
        }

        public void Tick()
        {
            Localization.LocalizationManager.Tick();
            Updates.UpdateChecker.Tick();
#if DEBUG
            DevTools.InputInjector.Tick();
            DevTools.BackgroundQuiet.Tick();
#endif
            Kb.Tick(); // this frame's keyboard snapshot, before anything reads keys
            FocusMode.Tick();
            InputManager.Tick();
            MenuScreen.Sync();
            Game.TableEvents.Tick();
            InviteScreen.Tick();
            ScreenManager.Tick();
            UI.Navigation.TickTypeahead();
        }

        public void Dispose()
        {
            try { _harmony?.UnpatchSelf(); } catch (Exception e) { Main.Log?.Error("[module] unpatch: " + e.Message); }
#if DEBUG
            DevTools.DevModuleRoutes.Unregister();
#endif
            Game.TableEvents.Clear(); // unsubscribe from the game's feedback events
            FocusMode.Set(false); // restores the game's keyboard bindings
            ScreenManager.Reset();
            MenuScreen.Reset();
            InputManager.Clear();
            SpeechManager.Shutdown();
        }

        // The navigation key set (wotr's, unchanged): arrows move, Tab/Shift+Tab cycle stops, Enter
        // activates, Backspace is the secondary action, Escape backs out, Space/F2 read the tooltip. F1 is help.
        private static void RegisterInputs()
        {
            InputManager.Register("focus.toggle", "Toggle focus mode", InputCategory.Global, () =>
            {
                FocusMode.Toggle();
                Tts.Speak(Loc.T(FocusMode.Active ? "focus.on" : "focus.off"), interrupt: true);
            }).AddBinding(Key.A, ctrl: true, shift: true);
            InputManager.Register("bubble.invite", "Answer a game invite", InputCategory.Global, InviteScreen.Open)
                .AddBinding(Key.I, ctrl: true);
            InputManager.Register("speech.silence", "Stop speech", InputCategory.Global, Tts.Stop)
                .AddBinding(Key.LeftCtrl, ctrl: true).AddBinding(Key.RightCtrl, ctrl: true); // the key IS the modifier

            InputManager.Register("help", "Help", InputCategory.Global, HelpScreen.Toggle).AddBinding(Key.F1);

            // The table (Game category: live only while the table screen is up, ahead of UI keys).
            InputManager.Register("game.draw", "Draw a card", InputCategory.Game, TableScreen.Draw).AddBinding(Key.D);
            InputManager.Register("game.nope", "Nope", InputCategory.Game, TableScreen.Nope).AddBinding(Key.N);
            InputManager.Register("game.status", "Table status", InputCategory.Game, TableScreen.SpeakStatus).AddBinding(Key.S);
            InputManager.Register("game.players", "Players", InputCategory.Game, TableScreen.SpeakPlayers).AddBinding(Key.P);
            InputManager.Register("game.deckinfo", "Deck info", InputCategory.Game, TableScreen.DeckInfo).AddBinding(Key.I);
            InputManager.Register("game.hint", "Read hint", InputCategory.Game, TableScreen.SpeakHint).AddBinding(Key.H);
            InputManager.Register("game.timers", "Read timers", InputCategory.Game, TableScreen.SpeakTimers).AddBinding(Key.T);
            InputManager.Register("game.reactions", "Reactions", InputCategory.Game, () => TableScreen.Instance.ToggleReactions()).AddBinding(Key.E);
            InputManager.Register("game.mark", "Select card for a combo", InputCategory.Game, () => TableScreen.Instance.ToggleMark()).AddBinding(Key.Space);

            InputManager.Register("ui.up", "Navigate up", InputCategory.UI).AddBinding(Key.UpArrow).Repeating();
            InputManager.Register("ui.down", "Navigate down", InputCategory.UI).AddBinding(Key.DownArrow).Repeating();
            InputManager.Register("ui.left", "Navigate left", InputCategory.UI).AddBinding(Key.LeftArrow).Repeating();
            InputManager.Register("ui.right", "Navigate right", InputCategory.UI).AddBinding(Key.RightArrow).Repeating();
            InputManager.Register("ui.next", "Next stop (Tab)", InputCategory.UI).AddBinding(Key.Tab).Repeating();
            InputManager.Register("ui.prev", "Previous stop (Shift+Tab)", InputCategory.UI).AddBinding(Key.Tab, shift: true).Repeating();
            InputManager.Register("ui.activate", "Activate control", InputCategory.UI)
                .AddBinding(Key.Enter).AddBinding(Key.NumpadEnter);
            InputManager.Register("ui.secondary", "Secondary action", InputCategory.UI).AddBinding(Key.Backspace);
            InputManager.Register("ui.back", "Back / close", InputCategory.UI).AddBinding(Key.Escape);
            InputManager.Register("ui.tooltip", "Read tooltip", InputCategory.UI)
                .AddBinding(Key.Space).AddBinding(Key.F2);
            InputManager.Register("ui.describe", "Describe control", InputCategory.UI).AddBinding(Key.Semicolon);
            InputManager.Register("ui.describeScreen", "Describe screen", InputCategory.UI).AddBinding(Key.Semicolon, shift: true);
            InputManager.Register("ui.delete", "Remove", InputCategory.UI).AddBinding(Key.Delete);
            InputManager.Register("ui.home", "Jump to first item", InputCategory.UI).AddBinding(Key.Home);
            InputManager.Register("ui.end", "Jump to last item", InputCategory.UI).AddBinding(Key.End);
            InputManager.Register("ui.regionPrev", "Previous region", InputCategory.UI)
                .AddBinding(Key.UpArrow, ctrl: true).Repeating();
            InputManager.Register("ui.regionNext", "Next region", InputCategory.UI)
                .AddBinding(Key.DownArrow, ctrl: true).Repeating();
        }
    }
}
