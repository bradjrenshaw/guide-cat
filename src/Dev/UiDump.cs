#if DEBUG
using System.Text;
using EK.UI.MenuSystem;
using UnityEngine;
using UnityEngine.UI;

namespace GuideCat.DevTools
{
    /// <summary>
    /// Dev readout of the live UI for the driver: the MenuManager's stack (each menu's focus and whether it
    /// accepts input), every active interactable Selectable with its label and screen position (what a
    /// /input click would target), and app focus. Looking before acting, as text.
    /// </summary>
    internal static class UiDump
    {
        public static string Dump(bool all)
        {
            var sb = new StringBuilder();
            sb.Append("appFocused=").Append(Application.isFocused)
              .Append(" frame=").Append(Time.frameCount).Append('\n');

            var mm = MenuManager.Instance;
            if (mm != null)
            {
                var active = mm.GetActiveMenu();
                sb.Append("activeMenu=").Append(active != null ? active.GetIl2CppType().Name : "none")
                  .Append(" overlay=").Append(mm.GetCurrentOverlay() != null ? mm.GetCurrentOverlay().GetIl2CppType().Name : "none")
                  .Append(" stack=").Append(mm.m_MenuStack.Count).Append(" overlays=").Append(mm.m_Overlays.Count).Append('\n');
            }
            foreach (var m in Object.FindObjectsByType<Menu>(FindObjectsSortMode.None))
                if (m.isActiveAndEnabled)
                    sb.Append("menu ").Append(m.GetIl2CppType().Name)
                      .Append(" focused=").Append(m.m_IsFocused).Append(" accepts=").Append(m.CanAcceptInput()).Append('\n');

            var es = UnityEngine.EventSystems.EventSystem.current;
            sb.Append("selected=").Append(es != null && es.currentSelectedGameObject != null ? es.currentSelectedGameObject.name : "none").Append('\n');

            foreach (var s in Object.FindObjectsByType<Selectable>(FindObjectsSortMode.None))
            {
                if (!s.isActiveAndEnabled) continue;
                if (!all && !s.interactable) continue;
                var pos = InputInjector.ScreenCenter(s.gameObject);
                var menu = s.GetComponentInParent<Menu>();
                sb.Append("  ").Append(s.GetIl2CppType().Name).Append(' ').Append(s.gameObject.name)
                  .Append(" = \"").Append(Label(s)).Append('"')
                  .Append(s.interactable ? "" : " [disabled]")
                  .Append(" @").Append(pos.HasValue ? ((int)pos.Value.x + "," + (int)pos.Value.y) : "?")
                  .Append(" in ").Append(menu != null ? menu.GetIl2CppType().Name : "-").Append('\n');
            }
            return sb.ToString();
        }

        public static string Label(Selectable s)
        {
            string t = null;
            var m = s.TryCast<EK.UI.MGSButton>();
            if (m != null) { try { t = m.GetText(); } catch { } }
            if (string.IsNullOrWhiteSpace(t))
            {
                var tt = s.GetComponentInChildren<TMPro.TMP_Text>();
                t = tt != null ? tt.text : null;
            }
            return (t ?? "").Replace("\n", " | ").Trim();
        }

        /// <summary>Find one active interactable Selectable by GameObject name or label (exact, then
        /// case-insensitive). Null + a reason when none or several match.</summary>
        public static Selectable Find(string what, out string why)
        {
            Selectable hit = null;
            int count = 0;
            foreach (var pass in new[] { false, true })
            {
                foreach (var s in Object.FindObjectsByType<Selectable>(FindObjectsSortMode.None))
                {
                    if (!s.isActiveAndEnabled || !s.interactable) continue;
                    bool match = pass
                        ? string.Equals(s.gameObject.name, what, System.StringComparison.OrdinalIgnoreCase)
                          || string.Equals(Label(s), what, System.StringComparison.OrdinalIgnoreCase)
                        : s.gameObject.name == what || Label(s) == what;
                    if (match) { hit = s; count++; }
                }
                if (count > 0) break;
            }
            why = count == 0 ? "no active control named or labelled \"" + what + "\""
                : count > 1 ? count + " controls match \"" + what + "\"; be more specific (see /ui)" : null;
            return count == 1 ? hit : null;
        }
    }
}
#endif
