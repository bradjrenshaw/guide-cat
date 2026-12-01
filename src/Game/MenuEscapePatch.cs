using HarmonyLib;

namespace GuideCat.Game
{
    /// <summary>
    /// The game's <c>Menu.Update</c> does exactly one thing (decompiled): if a keyboard button read straight
    /// off the device (Escape) was pressed this frame and the menu accepts input, call the menu's back
    /// handler. That bypasses the input bindings <see cref="GameKeyboardMute"/> overrides, so with focus
    /// mode on, Escape reached the game AND the mod: the mod closed an open dropdown while the game closed
    /// the whole settings popup. While focus mode owns the keyboard, the mod's own Escape (which calls the
    /// same <c>OnBackPressed</c>, or closes an open dropdown first) is the only one.
    ///
    /// The table does the same in <c>GameView.Update</c> (decompiled): Escape read off the device calls
    /// <c>_ShowSettings</c>. So one Escape on the in-game settings closed them (the mod) and opened them
    /// again (the game), and Escape on anything the mod shows over the table (help) also opened them.
    /// That Update does much more than this, so the call is what's stopped: <c>_ShowSettings</c> is skipped
    /// on a frame Escape went down unless the mod itself is asking (<see cref="ShowSettingsFromMod"/>).
    /// The settings button, clicked or pressed any other way, is untouched.
    /// </summary>
    public static class MenuEscapePatch
    {
        public static void Patch(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(typeof(EK.UI.MenuSystem.Menu), nameof(EK.UI.MenuSystem.Menu.Update)),
                prefix: new HarmonyMethod(typeof(MenuEscapePatch), nameof(Prefix)));
            harmony.Patch(
                AccessTools.Method(typeof(EK.View.GameView), nameof(EK.View.GameView._ShowSettings)),
                prefix: new HarmonyMethod(typeof(MenuEscapePatch), nameof(ShowSettingsPrefix)));
        }

        /// <summary>Set by the table screen while it opens the in-game settings for its own Escape.</summary>
        public static bool ShowSettingsFromMod;

        private static bool ShowSettingsPrefix()
        {
            if (!FocusMode.Active || ShowSettingsFromMod) return true;
            // The game's own test (Keyboard.current.escapeKey.wasPressedThisFrame), and the mod's edge for
            // the same key, which can land a frame apart from it.
            var kb = UnityEngine.InputSystem.Keyboard.current;
            bool escape = (kb != null && kb.escapeKey.wasPressedThisFrame) || Input.Kb.Pressed(UnityEngine.InputSystem.Key.Escape);
            return !escape;
        }

        private static bool Prefix() => !FocusMode.Active;
    }
}
