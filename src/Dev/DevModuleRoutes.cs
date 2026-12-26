#if DEBUG
using System;
using System.IO;
using GuideCat.Dev;
using GuideCat.Events;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GuideCat.DevTools
{
    /// <summary>
    /// The MODULE's routes on the host's dev server (they call module types), registered from the module's
    /// Load and removed on Dispose so a reload never leaves a route pointing into a dead generation.
    ///   GET  /ui[?all=1]       menus (focus/accepts-input), selected object, and every active control with
    ///                          its label and screen position. all=1 includes disabled controls.
    ///   GET  /nav              the mod side: screen stack, the focused screen's graph, the focused node.
    ///   GET  /shot             screenshot of the game window (works in the background); returns the path.
    ///   POST /input            inject REAL input through the Input System, one command per line:
    ///                            key Enter | key ctrl+shift+A | click X Y | click "label or object name"
    ///                            | rclick ... | background | reset (release stuck keys)
    ///   GET  /actions?since=N  game actions recorded since cursor N (see <see cref="ActionLog"/>).
    ///   POST /actions/clear    forget the recorded actions.
    ///   POST /say              speak the body through the mod's speech path.
    ///   POST /assets           re-read the locale tables from disk.
    ///   POST /quiet            on | off: mute game audio and mod speech while the window is unfocused (default on).
    /// </summary>
    internal static class DevModuleRoutes
    {
        private static string Activate(string body, string query)
        {
            string screen = null, stop = null; int nth = 1;
            foreach (string kv in query.Split('&'))
            {
                if (kv.StartsWith("screen=")) screen = Uri.UnescapeDataString(kv.Substring(7));
                else if (kv.StartsWith("stop=")) stop = Uri.UnescapeDataString(kv.Substring(5));
                else if (kv.StartsWith("nth=")) int.TryParse(kv.Substring(4), out nth);
            }
            var cur = Screens.ScreenManager.Current;
            string key = cur?.Key ?? "none";
            if (screen != null && key.IndexOf(screen, StringComparison.OrdinalIgnoreCase) < 0)
                return "[wrong screen] on " + key + ", wanted " + screen + "\n";
            var nav = UI.Navigation.Active as UI.GraphNavigator;
            if (nav == null) return "[no navigator]\n";
            return nav.ActivateByLabel((body ?? "").Trim(), stop, nth) + " @ " + key + "\n";
        }

        private static readonly string[] Routes = { "/ui", "/nav", "/shot", "/input", "/activate", "/describe", "/wait", "/methodmap", "/actions", "/actions/clear", "/say", "/assets", "/quiet" };

        public static void Register()
        {
            var s = DevServer.Instance;
            if (!s.Enabled) return;

            // The developer is usually in another window: keep input devices live in the background.
            Main.Log?.Log("[dev] " + InputInjector.EnsureBackgroundInput());

            s.RegisterRoute("/ui", (method, body, query) => s.OnMain(() => UiDump.Dump(query.Contains("all=1"))));
            s.RegisterRoute("/nav", (method, body, query) => s.OnMain(NavDump.Dump));
            // GET /shot?w=4000 (widest picture wanted). A minimized game is shown for the picture, then put back.
            s.RegisterRoute("/shot", (method, body, query) =>
            {
                int width = 1600;
                foreach (string kv in query.Split('&'))
                    if (kv.StartsWith("w=")) int.TryParse(kv.Substring(2), out width);
                bool restored = s.OnMain(() => WindowShot.RestoreQuietly() ? "1" : "") == "1";
                if (restored) System.Threading.Thread.Sleep(600); // a few drawn frames
                try { return s.OnMain(() => WindowShot.Capture(width)); }
                finally { if (restored) s.OnMain(() => { WindowShot.Minimize(); return ""; }); }
            });
            s.RegisterRoute("/input", (method, body, query) => s.OnMain(() => RunInput(body)));
            // POST /activate?screen=Lobby&stop=prompt&nth=2  body: the control's label ("*" = first).
            // Activates a control of the CURRENT mod screen by name, as Enter on it would; refuses when the
            // screen (a substring of its key) or the control isn't what the caller expects.
            // It waits up to 6 seconds for the screen and the control to be there (menus take a moment to open).
            s.RegisterRoute("/activate", (method, body, query) =>
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (true)
                {
                    string result = s.OnMain(() => Activate(body, query));
                    if (!result.StartsWith("[") || timer.Elapsed.TotalSeconds > 6) return result;
                    System.Threading.Thread.Sleep(100);
                }
            });
            // Every control on the current mod screen with its picture's description (semicolon's text), after
            // the screen's own (Shift+semicolon's): checks a whole screen without a key press per control.
            s.RegisterRoute("/describe", (method, body, query) => s.OnMain(() =>
                (UI.Navigation.Active as UI.GraphNavigator)?.DescribeAll() ?? "[no navigator]\n"));
            s.RegisterRoute("/actions", (method, body, query) =>
            {
                long since = 0;
                foreach (string kv in query.Split('&'))
                    if (kv.StartsWith("since=")) long.TryParse(kv.Substring(6), out since);
                string lines = ActionLog.Render(since, out long next);
                return "cursor: " + next + "\n" + lines;
            });
            // Block (on the HTTP thread) until N more frames have run: lets the driver wait for an injected
            // press to land and a menu transition to settle, without sleeping a guessed wall-clock time.
            s.RegisterRoute("/wait", (method, body, query) =>
            {
                int n = 30;
                foreach (string kv in query.Split('&'))
                    if (kv.StartsWith("frames=")) int.TryParse(kv.Substring(7), out n);
                int start = int.Parse(s.OnMain(() => Time.frameCount.ToString()));
                var timer = System.Diagnostics.Stopwatch.StartNew();
                int now = start;
                while (now - start < n && timer.Elapsed.TotalSeconds < 60)
                {
                    System.Threading.Thread.Sleep(15);
                    int.TryParse(s.OnMain(() => Time.frameCount.ToString()), out now);
                }
                return "waited " + (now - start) + " frames\n";
            });
            s.RegisterRoute("/methodmap", (method, body, query) => s.OnMain(() =>
                MethodMap.Write(string.IsNullOrWhiteSpace(body) ? Path.Combine(Path.GetTempPath(), "ek2_methodmap.tsv") : body.Trim())));
            s.RegisterRoute("/actions/clear", (method, body, query) => { ActionLog.Clear(); return "cleared\n"; });
            s.RegisterRoute("/say", (method, body, query) => s.OnMain(() => { Tts.Speak(body); return "ok\n"; }));
            s.RegisterRoute("/assets", (method, body, query) => s.OnMain(() =>
            {
                Localization.LocalizationManager.Reload();
                return "locale reloaded\n";
            }));
            // POST /quiet  body: on | off (empty = report). Mute game audio and speech while the window is unfocused.
            s.RegisterRoute("/quiet", (method, body, query) => s.OnMain(() => BackgroundQuiet.Set(body)));
            Speech.SpeechManager.Observer = s.TapSpeech;
        }

        public static void Unregister()
        {
            var s = DevServer.Instance;
            foreach (var r in Routes) s.UnregisterRoute(r);
            InputInjector.Clear();
            BackgroundQuiet.Restore();
        }

        private static string RunInput(string body)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var raw in (body ?? "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                try { sb.Append(RunOne(line)).Append('\n'); }
                catch (Exception e) { sb.Append("[error] ").Append(line).Append(": ").Append(e.Message).Append('\n'); }
            }
            return sb.Length == 0 ? "[empty] e.g. key Enter | click 100 200 | click \"Play\"\n" : sb.ToString();
        }

        private static string RunOne(string line)
        {
            int sp = line.IndexOf(' ');
            string verb = (sp < 0 ? line : line.Substring(0, sp)).ToLowerInvariant();
            string arg = sp < 0 ? "" : line.Substring(sp + 1).Trim();
            switch (verb)
            {
                case "background":
                    return InputInjector.EnsureBackgroundInput();
                case "reset":
                    return InputInjector.ResetKeyboard();
                case "key":
                {
                    bool ctrl = false, shift = false, alt = false;
                    var parts = arg.Split('+');
                    for (int i = 0; i < parts.Length - 1; i++)
                        switch (parts[i].Trim().ToLowerInvariant())
                        {
                            case "ctrl": ctrl = true; break;
                            case "shift": shift = true; break;
                            case "alt": alt = true; break;
                            default: return "[error] unknown modifier " + parts[i];
                        }
                    if (!Enum.TryParse(parts[parts.Length - 1].Trim(), true, out Key key))
                        return "[error] unknown key " + parts[parts.Length - 1] + " (Input System Key names: Enter, Escape, Tab, UpArrow, A...)";
                    return InputInjector.Key(key, ctrl, shift, alt);
                }
                case "click":
                case "rclick":
                {
                    int button = verb == "rclick" ? 1 : 0;
                    var xy = arg.Split(' ');
                    if (xy.Length == 2 && float.TryParse(xy[0], out float x) && float.TryParse(xy[1], out float y))
                        return InputInjector.Click(new Vector2(x, y), button);
                    var target = UiDump.Find(arg.Trim('"'), out string why);
                    if (target == null) return "[error] " + why;
                    var pos = InputInjector.ScreenCenter(target.gameObject);
                    if (!pos.HasValue) return "[error] no screen position for " + target.gameObject.name;
                    return InputInjector.Click(pos.Value, button) + " on " + target.gameObject.name;
                }
                default:
                    return "[error] unknown command " + verb;
            }
        }
    }
}
#endif
