using System.Collections.Generic;
using GuideCat.Input;
using GuideCat.UI;
using GuideCat.UI.Graph;


namespace GuideCat.Screens
{
    /// <summary>
    /// F1: the keys that work on the screen you're on, as one list to arrow through. It's built from what
    /// the screen itself declares when help opens: its own notes (<see cref="Screen.GetHelpMessages"/>),
    /// the actions of its input categories in its priority order (a chord a higher category took isn't
    /// listed for the lower one, exactly as <see cref="InputManager"/> resolves it), then the keys that
    /// work everywhere. So the table lists the table keys and a menu doesn't. F1 or Escape closes it.
    /// </summary>
    public sealed class HelpScreen : Screen
    {
        public static readonly HelpScreen Instance = new HelpScreen();

        public override string Key => "help";
        public override int Layer => 100; // over everything, the invite banner included
        public override string ScreenName => Loc.T("help.name");
        public override bool Exclusive => true; // the screen underneath keeps none of its keys while help is up

        private sealed class Section
        {
            public string Title;
            public readonly List<string> Lines = new List<string>();
        }

        private bool _open;
        private readonly List<Section> _sections = new List<Section>();

        // Registered, but no EK2 screen gives a control these behaviours yet.
        private static readonly HashSet<string> Unused = new HashSet<string> { "ui.secondary", "ui.delete", "ui.regionPrev", "ui.regionNext" };

        /// <summary>F1.</summary>
        public static void Toggle()
        {
            if (Instance._open) { Instance._open = false; return; }
            if (!FocusMode.Active)
            {
                // Without focus mode only the keys that work everywhere are live, and there's no list to browse.
                Tts.Speak(Loc.T("help.focus_off", new { keys = Keys("focus.toggle") }), interrupt: true);
                return;
            }
            Instance.Capture(ScreenManager.Current);
            Instance._open = true;
        }

        public override bool IsActive()
        {
            if (_open && !FocusMode.Active) _open = false;
            return _open;
        }

        public override IEnumerable<ElementAction> GetActions()
        {
            yield return new ElementAction(ActionIds.Back, Message.Localized("ui", "action.back"), _ => _open = false);
        }

        private void Capture(Screen screen)
        {
            _sections.Clear();
            var claimed = new HashSet<string>(); // chords taken by a higher-priority category
            var cats = new List<InputCategory>();
            if (screen != null)
                foreach (var c in screen.InputCategories)
                    if (!cats.Contains(c)) cats.Add(c);
            cats.Remove(InputCategory.Global);

            string name = screen?.ScreenName;
            var here = new Section { Title = string.IsNullOrEmpty(name) ? Loc.T("help.here") : Loc.T("help.here_named", new { screen = name }) };
            var nav = new Section { Title = Loc.T("help.nav") };
            var anywhere = new Section { Title = Loc.T("help.anywhere") };

            if (screen != null) here.Lines.AddRange(screen.GetHelpMessages());
            foreach (var cat in cats)
                AddCategory(cat == InputCategory.UI ? nav : here, cat, claimed);
            if (cats.Contains(InputCategory.UI) && screen != null && screen.AllowsTypeahead) nav.Lines.Add(Loc.T("help.typeahead"));
            AddCategory(anywhere, InputCategory.Global, claimed);

            foreach (var s in new[] { here, nav, anywhere })
                if (s.Lines.Count > 0) _sections.Add(s);
        }

        private static void AddCategory(Section into, InputCategory cat, HashSet<string> claimed)
        {
            var taken = new List<string>();
            foreach (var a in InputManager.Actions)
            {
                if (a.Category != cat || Unused.Contains(a.Key)) continue;
                var names = new List<string>();
                foreach (var b in a.Bindings)
                {
                    if (claimed.Contains(b.Chord)) continue; // shadowed here: a higher category owns this chord
                    taken.Add(b.Chord);
                    string n = BindingName(b);
                    if (!names.Contains(n)) names.Add(n);
                }
                if (names.Count > 0) into.Lines.Add(Loc.T("help.item", new { keys = JoinOr(names), what = a.DisplayLabel }));
            }
            foreach (var c in taken) claimed.Add(c);
        }

        public override void Build(GraphBuilder b)
        {
            b.BeginStop("help");
            int n = 0;
            foreach (var s in _sections)
            {
                b.PushContext(s.Title, Loc.T("role.list"));
                foreach (var line in s.Lines)
                {
                    string text = line;
                    b.AddItem(ControlId.Structural("help:" + n++), new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(() => text, kind: AnnouncementKinds.Label) },
                        ControlType = ControlTypes.Text,
                    });
                }
                b.PopContext();
            }
        }

        // ---- key names ----

        /// <summary>How an action's keys are spoken ("Space or F2", "Control+I"), for help lines that
        /// name a key in a sentence.</summary>
        public static string Keys(string actionKey)
        {
            foreach (var a in InputManager.Actions)
            {
                if (a.Key != actionKey) continue;
                var names = new List<string>();
                foreach (var b in a.Bindings)
                {
                    string n = BindingName(b);
                    if (!names.Contains(n)) names.Add(n);
                }
                return JoinOr(names);
            }
            return "";
        }

        /// <summary>An action's first key only ("Enter", not "Enter or Numpad Enter").</summary>
        public static string FirstKey(string actionKey)
        {
            foreach (var a in InputManager.Actions)
                if (a.Key == actionKey && a.Bindings.Count > 0) return BindingName(a.Bindings[0]);
            return "";
        }

        /// <summary>An action's key on the table: its first binding that a table key doesn't take over
        /// (Space reads details in menus, but selects for a combo on the table).</summary>
        public static string TableKey(string actionKey)
        {
            var taken = new HashSet<string>();
            foreach (var a in InputManager.Actions)
                if (a.Category == InputCategory.Game)
                    foreach (var b in a.Bindings) taken.Add(b.Chord);
            foreach (var a in InputManager.Actions)
            {
                if (a.Key != actionKey) continue;
                foreach (var b in a.Bindings)
                    if (!taken.Contains(b.Chord)) return BindingName(b);
            }
            return FirstKey(actionKey);
        }

        private static string JoinOr(List<string> names)
        {
            if (names.Count == 0) return "";
            string s = names[0];
            for (int i = 1; i < names.Count; i++) s = Loc.T("help.or", new { a = s, b = names[i] });
            return s;
        }

        private static string BindingName(GuideCat.Input.InputBinding binding)
        {
            var k = binding as KeyboardBinding;
            if (k == null) return binding.DisplayName;
            // A modifier bound as the key itself (Control alone stops speech): just the modifier's name.
            if (k.Key == UnityEngine.InputSystem.Key.LeftCtrl || k.Key == UnityEngine.InputSystem.Key.RightCtrl) return Loc.T("key.Ctrl");
            string s = "";
            if (k.Ctrl) s += Loc.T("key.Ctrl") + "+";
            if (k.Shift) s += Loc.T("key.Shift") + "+";
            if (k.Alt) s += Loc.T("key.Alt") + "+";
            string id = k.Key.ToString();
            if (k.Key == UnityEngine.InputSystem.Key.Semicolon)
            {
                // Bound by position: on other layouts that key prints something else (German: Ö).
                string shown = UnityEngine.InputSystem.Keyboard.current?[k.Key]?.displayName;
                if (!string.IsNullOrEmpty(shown) && shown != ";") return s + shown;
            }
            return s + Localization.LocalizationManager.GetOrDefault("ui", "key." + id, id);
        }
    }
}
