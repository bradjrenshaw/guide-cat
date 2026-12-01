using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GuideCat.Game
{
    /// <summary>
    /// While focus mode owns the keyboard, stop the GAME from also reacting to it: its UI navigates on
    /// arrows/WASD and submits/cancels on Enter/Escape (through <c>*/{Submit}</c>-style wildcard bindings),
    /// which would fight the mod's own navigation. Every binding in every InputActionAsset that the keyboard
    /// can satisfy gets a binding override: <c>&lt;Keyboard&gt;/…</c> paths are blanked, wildcard-device paths
    /// are narrowed to <c>&lt;Gamepad&gt;</c>. Mouse and controller bindings are untouched, the keyboard device
    /// stays enabled (the mod reads it directly), and only the overrides we applied are removed again.
    ///
    /// (InputActionAsset.devices would be the one-line version, but its nullable getter throws through
    /// the IL2CPP interop.) Re-applied on a slow cadence so assets the game creates later are covered.
    /// </summary>
    public static class GameKeyboardMute
    {
        private struct Applied { public InputAction Action; public int Index; }

        private static readonly List<Applied> _applied = new List<Applied>();
        private static readonly HashSet<string> _seen = new HashSet<string>(); // asset-id:action-id:index
        private static bool _on;
        private static int _nextScan;

        public static void Set(bool on)
        {
            if (on == _on) return;
            _on = on;
            if (on) Scan();
            else Restore();
        }

        public static void Tick()
        {
            if (!_on || Time.frameCount < _nextScan) return;
            _nextScan = Time.frameCount + 60;
            Scan();
        }

        private static void Scan()
        {
            int added = 0;
            foreach (var asset in Resources.FindObjectsOfTypeAll<InputActionAsset>())
            {
                foreach (var map in asset.actionMaps)
                    foreach (var action in map.actions)
                    {
                        var bindings = action.bindings;
                        for (int i = 0; i < bindings.Count; i++)
                        {
                            var b = bindings[i];
                            if (b.isComposite) continue;
                            string key = asset.GetInstanceID() + ":" + action.id + ":" + i;
                            if (_seen.Contains(key)) continue;
                            string path = b.path ?? "";
                            string replacement;
                            if (path.StartsWith("<Keyboard>", StringComparison.OrdinalIgnoreCase)) replacement = "";
                            else if (path.StartsWith("*/", StringComparison.Ordinal)) replacement = "<Gamepad>/" + path.Substring(2);
                            else continue;
                            InputActionRebindingExtensions.ApplyBindingOverride(action, i, replacement);
                            _applied.Add(new Applied { Action = action, Index = i });
                            _seen.Add(key);
                            added++;
                        }
                    }
            }
            if (added > 0) Main.Log?.Log("[keyboard-mute] " + added + " game keyboard bindings muted");
        }

        private static void Restore()
        {
            foreach (var a in _applied)
            {
                try { InputActionRebindingExtensions.RemoveBindingOverride(a.Action, a.Index); }
                catch (Exception e) { Main.Log?.Warning("[keyboard-mute] restore: " + e.Message); }
            }
            Main.Log?.Log("[keyboard-mute] restored " + _applied.Count + " bindings");
            _applied.Clear();
            _seen.Clear();
        }
    }
}
