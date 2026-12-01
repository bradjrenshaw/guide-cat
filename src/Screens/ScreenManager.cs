using System;
using System.Collections.Generic;
using System.Linq;

namespace GuideCat.Screens
{
    /// <summary>
    /// Resolves the active screen stack from the registered screens each frame (poll-and-diff) and dispatches lifecycle events. The
    /// stack is ordered bottom→top by Layer; Current is the top (the focused screen).
    /// Ticked from ModuleMain.Tick.
    /// </summary>
    public static class ScreenManager
    {
        private static readonly List<Screen> _registered = new List<Screen>();
        private static List<Screen> _stack = new List<Screen>();
        private static Screen _focused; // the deepest screen the navigator is currently attached to

        /// <summary>The screen focus just moved AWAY from (set before the new screen's OnFocus) — lets a
        /// screen react to what it's returning from.</summary>
        public static Screen PreviousFocused { get; private set; }

        /// <summary>A window the player opens from play (the service windows incl. the map, and the
        /// mod log) — leaving one returns to game mode, not to the HUD.</summary>
        public static bool IsPlayerWindow(Screen s)
            => s != null && s.Key != null && (s.Key.StartsWith("service.") || s.Key == "overlay.modlog");

        // The focused screen = the deepest active child of the top outer screen (== the top when no
        // child sub-screens are pushed).
        public static Screen Current => _stack.Count > 0 ? _stack[_stack.Count - 1].DeepestActiveScreen() : null;
        public static IReadOnlyList<Screen> Stack => _stack;

        /// <summary>Active screens in focus-priority order — the focused screen first (top outer screen's
        /// deepest child), then outward/down to the base context. This is the order the input claim-chain
        /// walks: a deeper screen's categories take precedence (shadow) over a shallower one's.</summary>
        public static IEnumerable<Screen> FocusedFirst()
        {
            for (int i = _stack.Count - 1; i >= 0; i--)
            {
                var chain = new List<Screen>();
                for (var s = _stack[i]; s != null; s = s.ActiveChild) chain.Add(s); // outer → deepest
                for (int j = chain.Count - 1; j >= 0; j--) yield return chain[j];    // deepest → outer
            }
        }

        public static void Register(Screen screen) => _registered.Add(screen);

        public static void Tick()
        {
            ApplyDiff(Resolve()); // poll the outer (game-driven) screens → push/pop on the persistent stack
            SyncFocus();          // focus the deepest screen (outer changes; before OnUpdate, as before)
            Current?.OnUpdate();  // may push/remove child sub-screens
            SyncFocus();          // re-sync if OnUpdate (or this frame's input) changed the child tree
            // Standardized first-focus: once the focused screen has built its content (some build lazily in
            // OnUpdate), make sure something is focused. No-op when focus already exists or the screen is
            // intentionally unfocused (exploration).
            GuideCat.UI.Navigation.EnsureFocus();
            // After focus has settled, let the focused element observe its own live state and announce any
            // in-place change (async toggle settle, enabled/disabled flip) — the per-element OnUpdate hook.
        }

        /// <summary>Active screens, ordered bottom (low layer) → top (high layer).</summary>
        private static List<Screen> Resolve()
        {
            var active = new List<Screen>();
            for (int i = 0; i < _registered.Count; i++)
                if (SafeIsActive(_registered[i])) active.Add(_registered[i]);
            return active.OrderBy(s => s.Layer).ToList();
        }

        private static bool SafeIsActive(Screen s)
        {
            try { return s.IsActive(); }
            catch (Exception e)
            {
                Main.Log?.Error("Screen.IsActive threw for '" + s.Key + "': " + e.Message);
                return false;
            }
        }

        // Diff the polled active set against the persistent stack: pop outer screens that went inactive
        // (each with its whole child subtree, top→bottom) and push newly-active ones (bottom→top). Focus
        // is handled separately by SyncFocus so child-tree changes and outer changes go through one path.
        private static void ApplyDiff(List<Screen> desired)
        {
            for (int i = _stack.Count - 1; i >= 0; i--)
                if (!desired.Contains(_stack[i])) PopTree(_stack[i]);
            for (int i = 0; i < desired.Count; i++)
                if (!_stack.Contains(desired[i])) { var s = desired[i]; Safe(() => s.OnPush(), s, "OnPush"); }
            _stack = desired;
        }

        // An outer screen leaving the stack disposes its child subtree (deepest-first), then OnPops itself.
        private static void PopTree(Screen s)
        {
            if (s.ActiveChild != null) s.RemoveChild(s.ActiveChild);
            Safe(() => s.OnPop(), s, "OnPop");
            // Closing a screen clears its nav state (reopening starts fresh) — except screens that opt
            // out because popping isn't really closing (dialogue hiding during a cutscene gap / under
            // the pause menu) or resuming your place is the point (the log).
            if (!s.KeepStateOnPop) GuideCat.UI.Navigation.ScreenClosed(s);
        }

        // Re-attach the navigator whenever the deepest (focused) screen changes — from an outer push/pop
        // OR a child-tree push/remove. No screen overrides OnUnfocus, so firing it after a pop is harmless.
        // Idempotent (no-op when the focused screen is unchanged).
        private static void SyncFocus()
        {
            var cur = Current;
            if (ReferenceEquals(cur, _focused)) return;
            _focused?.OnUnfocus();
            PreviousFocused = _focused;
            _focused = cur;
            Safe(() => cur?.OnFocus(), cur, "OnFocus"); // speaks the screen name
            // Bind the navigator; the initial-focus landing is announced by EnsureFocus once the screen's
            // content exists (handles lazy builds + build-time silent Attach uniformly).
            GuideCat.UI.Navigation.Attach(cur);
            // Closing a window the player opened (inventory, character sheet, map, log…) back onto an
            // unfocused-capable screen (the in-game HUD) lands in game mode, not on the HUD control
            // that opened it (tester feedback: Escape out of the inventory, then Tab around to get the
            // arrows back). Right after Attach restores the HUD state, before EnsureFocus announces it.
            if (cur != null && cur.StartUnfocused && IsPlayerWindow(PreviousFocused))
                GuideCat.UI.Navigation.Blur();
        }

        private static void Safe(Action a, Screen s, string hook)
        {
            try { a(); }
            catch (Exception e) { Main.Log?.Error("Screen." + hook + " threw for '" + (s?.Key ?? "?") + "': " + e); }
        }

        /// <summary>Register the mod's screens. Each one polls the game in <see cref="Screen.IsActive"/>;
        /// the stack is the active set ordered by <see cref="Screen.Layer"/>. Empty until the first EK2
        /// screens land (main menu, lobby, the table).</summary>
        public static void Initialize()
        {
            if (_registered.Count > 0) return;
            Main.Log?.Log("ScreenManager: " + _registered.Count + " screens registered.");
        }

        /// <summary>Forget every screen and the stack (module dispose, so a reload starts clean).</summary>
        public static void Reset()
        {
            for (int i = _stack.Count - 1; i >= 0; i--) PopTree(_stack[i]);
            _stack = new List<Screen>();
            _registered.Clear();
            _focused = null;
            PreviousFocused = null;
        }
    }
}
