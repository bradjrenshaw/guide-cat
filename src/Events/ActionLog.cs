using System;
using System.Collections.Generic;
using System.Text;
using EK.Action;
using HarmonyLib;
using Il2CppInterop.Runtime;
using IlBinding = Il2CppSystem.Reflection.BindingFlags;

namespace GuideCat.Events
{
    /// <summary>
    /// Records every game action as it enters the game's <c>EK.ActionHistory</c>. The game's logic is an
    /// action log (Redux-style): every state change, local or replicated from another client, is a
    /// <see cref="BaseAction"/> subclass registered through the single non-virtual
    /// <c>ActionHistory.RegisterAction</c>, so one postfix sees all of them. This is the event stream the
    /// announcements will be built on; for now it's a research tap: each action's NATIVE class plus every
    /// field value, via IL2CPP reflection (the managed proxy only knows the declared BaseAction type).
    ///
    /// Read it from the dev server (<c>GET /actions?since=N</c>) or LogOutput.log. Consequences hang off
    /// an action and fill in as it resolves, so each line also notes how many it had at registration.
    /// </summary>
    public static class ActionLog
    {
        private const int Capacity = 2000;
        private static readonly object _lock = new object();
        private static readonly List<string> _lines = new List<string>();
        private static long _base;

        /// <summary>Also write each action to LogOutput.log (on by default while we map the game).</summary>
        public static bool LogToFile = true;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(typeof(EK.ActionHistory), nameof(EK.ActionHistory.RegisterAction)),
                postfix: new HarmonyMethod(typeof(ActionLog), nameof(RegisterActionPostfix)));
            // (Checked live: GameLogic.RegisterAction only sees lobby actions; in-game draws, human and AI,
            // arrive here and not there. Card fields like m_DrawnCard are still null at registration; they
            // fill in when the action executes, so announcements must read actions after they run.)
        }

        // Harmony binds `action` by the interop method's parameter name.
        private static void RegisterActionPostfix(BaseAction action)
        {
            try
            {
                if (action == null) return;
                Add(Describe(action));
            }
            catch (Exception e) { Main.Log?.Error("[actions] describe failed: " + e.Message); }
        }

        private static void Add(string line)
        {
            lock (_lock)
            {
                _lines.Add(line);
                if (_lines.Count > Capacity) { _lines.RemoveAt(0); _base++; }
            }
            if (LogToFile) Main.Log?.Log("[action] " + line);
        }

        public static string Render(long since, out long next)
        {
            lock (_lock)
            {
                long end = _base + _lines.Count;
                if (since < _base) since = _base;
                var sb = new StringBuilder();
                for (long i = since; i < end; i++)
                    sb.Append(i).Append(": ").Append(_lines[(int)(i - _base)]).Append('\n');
                next = end;
                return sb.ToString();
            }
        }

        public static void Clear()
        {
            lock (_lock) { _base += _lines.Count; _lines.Clear(); }
        }

        private const IlBinding FieldFlags =
            IlBinding.Instance | IlBinding.Public | IlBinding.NonPublic | IlBinding.DeclaredOnly;

        /// <summary>"ActionPlayCard #123 [3 consequences] m_PlayerId=p1 m_CardId=57 ...": the native
        /// class and its own fields, then each base class's fields up to (not including) BaseAction.</summary>
        public static string Describe(BaseAction action)
        {
            var type = action.GetIl2CppType();
            var sb = new StringBuilder();
            sb.Append(type.Name).Append(" #").Append(action.ActionId);
            var cons = action.Consequences;
            if (cons != null && cons.Count > 0) sb.Append(" [").Append(cons.Count).Append(" consequences]");

            var baseType = Il2CppType.Of<BaseAction>();
            for (var t = type; t != null && !t.Equals(baseType); t = t.BaseType)
            {
                foreach (var f in t.GetFields(FieldFlags))
                {
                    if (f.IsStatic) continue;
                    sb.Append(' ').Append(f.Name).Append('=').Append(ValueText(f.GetValue(action)));
                }
            }
            return sb.ToString();
        }

        private static string ValueText(Il2CppSystem.Object value)
        {
            if (value == null) return "null";
            try
            {
                var s = value.ToString();
                return s != null && s.Length > 80 ? s.Substring(0, 80) + "..." : s;
            }
            catch { return "?"; }
        }
    }
}
