using UnityEngine.InputSystem;

namespace GuideCat.Input
{
    /// <summary>
    /// A keyboard combo polled through <see cref="Kb"/> (Unity Input System keys). Phase-agnostic: it
    /// reports JustPressed/Held/Released so the dispatcher can route each phase into the navigator.
    /// </summary>
    public class KeyboardBinding : InputBinding
    {
        public Key Key { get; }
        public bool Ctrl { get; }
        public bool Shift { get; }
        public bool Alt { get; }

        public KeyboardBinding(Key key, bool ctrl = false, bool shift = false, bool alt = false)
        {
            Key = key;
            Ctrl = ctrl;
            Shift = shift;
            Alt = alt;
        }

        // Modifiers must match exactly so Ctrl+A doesn't also fire a bare-A binding.
        private bool ModifiersMatch() => Ctrl == Kb.Ctrl && Shift == Kb.Shift && Alt == Kb.Alt;

        public override bool JustPressed() => ModifiersMatch() && Kb.Pressed(Key);
        public override bool Held() => ModifiersMatch() && Kb.Down(Key);
        public override bool Released() => ModifiersMatch() && Kb.Released(Key);

        public override string DisplayName
        {
            get
            {
                var s = "";
                if (Ctrl) s += "Ctrl+";
                if (Shift) s += "Shift+";
                if (Alt) s += "Alt+";
                return s + Key;
            }
        }

        public override string Type => "keyboard";

        // "A|ctrl,shift": the Key name, then a comma-list of held modifiers (omitted if none).
        public override string Serialize()
        {
            var mods = new System.Collections.Generic.List<string>();
            if (Ctrl) mods.Add("ctrl");
            if (Shift) mods.Add("shift");
            if (Alt) mods.Add("alt");
            return mods.Count == 0 ? Key.ToString() : Key + "|" + string.Join(",", mods);
        }

        public static KeyboardBinding Deserialize(string data)
        {
            if (string.IsNullOrEmpty(data)) return null;
            var parts = data.Split('|');
            if (!System.Enum.TryParse(parts[0], out Key key)) return null;
            bool ctrl = false, shift = false, alt = false;
            if (parts.Length > 1)
                foreach (var m in parts[1].Split(','))
                    switch (m) { case "ctrl": ctrl = true; break; case "shift": shift = true; break; case "alt": alt = true; break; }
            return new KeyboardBinding(key, ctrl, shift, alt);
        }
    }
}
