#if DEBUG
using System.Text;
using GuideCat.Screens;
using GuideCat.UI;
using GuideCat.UI.Graph;

namespace GuideCat.DevTools
{
    /// <summary>Dev readout of the MOD's side: the screen stack, the focused screen's graph (each node's
    /// composed readout, stop and row wiring) and which node has focus. Compare with /ui (the game's side).</summary>
    internal static class NavDump
    {
        public static string Dump()
        {
            var sb = new StringBuilder();
            sb.Append("focusMode=").Append(FocusMode.Active)
              .Append(" actions=").Append(Input.InputManager.Actions.Count)
              .Append(" lastFired=").Append(Input.InputManager.LastFired ?? "none")
              .Append(" frame=").Append(UnityEngine.Time.frameCount)
              .Append(" kbDown=").Append(Input.Kb.Down(UnityEngine.InputSystem.Key.DownArrow)).Append('\n');
            sb.Append("stack:");
            foreach (var s in ScreenManager.Stack) sb.Append(' ').Append(s.Key).Append("(L").Append(s.Layer).Append(')');
            sb.Append("\ncurrent=").Append(ScreenManager.Current?.Key ?? "none")
              .Append(" name=\"").Append(ScreenManager.Current?.ScreenName).Append("\"\n");

            var nav = Navigation.Active as GraphNavigator;
            var render = nav?.CurrentRender;
            if (render == null) return sb.Append("(no render)\n").ToString();
            var focused = nav.FocusedNodeId;
            foreach (var n in render.Order)
            {
                bool isFocus = focused != null && focused.Equals(n.Id);
                sb.Append(isFocus ? "> " : "  ")
                  .Append('[').Append(n.StopKey).Append("] ")
                  .Append(GraphAnnouncer.LeafText(n));
                if (n.RowCount > 1 && n.PositionCount > 1) sb.Append(" (in row: ").Append(n.RowIndex).Append(" of ").Append(n.RowCount).Append(')');
                if (n.Transitions.TryGetValue(GraphDir.Right, out var r)) sb.Append("  ->").Append(render.NodeAt(r.Destination) != null ? GraphAnnouncer.FirstPartText(render.NodeAt(r.Destination)) : "?");
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
#endif
