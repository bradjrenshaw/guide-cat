using System;
using HarmonyLib;

namespace GuideCat.Game
{
    /// <summary>
    /// Online play's clocks, which a sighted player watches on screen:
    /// <list type="bullet">
    /// <item>the action timer (ActionTimerOverlay): shown when you must act within a time limit, then a
    /// "running out" phase. Spoken when it starts ("15 seconds to act") and as it runs out.</item>
    /// <item>the inactivity overlay: the "are you still there?" countdown before an idle player is replaced
    /// by an AI (its hint text, then the count at 10, 5, 3, 2, 1), and the hints that a player was
    /// replaced by an AI or rejoined (their localized text, as shown).</item>
    /// </list>
    /// Single player never shows these, so this is written from the decompiled view API, not yet heard in a
    /// real online game.
    /// </summary>
    public static class TimerPatch
    {
        public static void Patch(Harmony h)
        {
            var timer = typeof(EK.View.ActionTimerOverlay);
            h.Patch(AccessTools.Method(timer, nameof(EK.View.ActionTimerOverlay.StartActionTimerCountdownUI)),
                postfix: new HarmonyMethod(typeof(TimerPatch), nameof(TimerStarted)));
            h.Patch(AccessTools.Method(timer, nameof(EK.View.ActionTimerOverlay.SetTimeRunningOutCountdownUI)),
                postfix: new HarmonyMethod(typeof(TimerPatch), nameof(TimerRunningOut)));

            // The Nope window's fill (NopeButtonView._UpdateNopeTimer passes its progress, 0..1, each frame):
            // two samples give its speed, so the seconds left.
            h.Patch(AccessTools.Method(typeof(EK.View.NopeButtonView), "_UpdateNopeFill"),
                postfix: new HarmonyMethod(typeof(TimerPatch), nameof(NopeFill)));

            var idle = typeof(EK.View.InactivityOverlay);
            h.Patch(AccessTools.Method(idle, nameof(EK.View.InactivityOverlay.StartInactivityCountdownUI)),
                postfix: new HarmonyMethod(typeof(TimerPatch), nameof(IdleStarted)));
            h.Patch(AccessTools.Method(idle, nameof(EK.View.InactivityOverlay.UpdateInactivityCountdownVisual)),
                postfix: new HarmonyMethod(typeof(TimerPatch), nameof(IdleTick)));
            h.Patch(AccessTools.Method(idle, nameof(EK.View.InactivityOverlay._InactivityShowReplacedByAIHint)),
                postfix: new HarmonyMethod(typeof(TimerPatch), nameof(ReplacedByAI)));
            h.Patch(AccessTools.Method(idle, nameof(EK.View.InactivityOverlay._InactivityShowRejoinedHint)),
                postfix: new HarmonyMethod(typeof(TimerPatch), nameof(Rejoined)));
        }

        // ---- the Nope window ----
        // NopeButtonView._UpdateNopeTimer passes the share of the window still left (1 down to 0) each frame;
        // two samples give its speed, so the seconds left.
        private static float _nopeFrac = -1, _nopeAt, _nopeRate;
        private static float _anchorFrac = -1, _anchorAt; // an earlier sample to time against

        private static void NopeFill(float __0)
        {
            // Idle fills report 0 (another, hidden Nope button): only a running window counts.
            if (__0 <= 0f || __0 >= 1f) return;
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (__0 > _nopeFrac + 0.01f) { _nopeRate = 0; _anchorFrac = __0; _anchorAt = now; } // a new window
            else if (_anchorFrac > 0 && __0 > 0 && now - _anchorAt >= 0.2f && __0 < _anchorFrac)
            {
                _nopeRate = (_anchorFrac - __0) / (now - _anchorAt);
                _anchorFrac = __0; _anchorAt = now;
            }
            _nopeFrac = __0;
            _nopeAt = now;
        }

        /// <summary>Seconds left in the Nope window, -1 when it's open but not yet timed, null when none.</summary>
        public static float? NopeSecondsLeft()
        {
            var v = UnityEngine.Object.FindObjectOfType<EK.View.NopeButtonView>();
            if (v == null || !v.IsShowing) return null;
            if (UnityEngine.Time.realtimeSinceStartup - _nopeAt > 0.5f) return null; // showing, but no window counting down (your own turn)
            if (_nopeFrac <= 0) return null;
            if (_nopeRate <= 0) return -1;
            return _nopeFrac / _nopeRate - (UnityEngine.Time.realtimeSinceStartup - _nopeAt);
        }

        private static void Say(string text)
        {
            if (!string.IsNullOrEmpty(text)) TableEvents.SayBanner(text);
        }

        private static string Text(TMPro.TMP_Text t) => t != null ? GameUi.Clean(t.text) : null;

        // ---- action timer ----

        private static void TimerStarted(float __0)
        {
            Main.Log?.Log("[timer] start " + __0);
            Safe(() => Say(Loc.T("timer.start", new { seconds = Mathf(__0) })));
        }

        private static void TimerRunningOut(float __0)
        {
            Main.Log?.Log("[timer] running out " + __0);
            Safe(() => Say(Loc.T("timer.running_out", new { seconds = Mathf(__0) })));
        }

        // ---- inactivity ----

        private static int _lastIdleSecond = -1;

        private static void IdleStarted(EK.View.InactivityOverlay __instance)
        {
            _lastIdleSecond = -1;
            Safe(() =>
            {
                var hint = Text(__instance.m_HintText);
                Main.Log?.Log("[timer] inactivity: " + hint);
                Say(hint ?? Loc.T("timer.inactive"));
            });
        }

        private static void IdleTick(float __0)
        {
            int s = (int)Math.Ceiling(__0);
            if (s == _lastIdleSecond) return;
            _lastIdleSecond = s;
            if (s == 10 || s == 5 || (s >= 1 && s <= 3)) Safe(() => Say(s.ToString()));
        }

        private static void ReplacedByAI(EK.View.InactivityOverlay __instance, string __0)
        {
            Safe(() =>
            {
                var t = Text(__instance.m_ReplacedByAIHintText);
                Main.Log?.Log("[timer] replaced by AI: " + __0 + " / " + t);
                Say(t ?? Loc.You("timer.replaced_by_ai", Table.IsMe(__0), new { name = Table.NameOf(__0) }));
            });
        }

        private static void Rejoined(EK.View.InactivityOverlay __instance, string __0)
        {
            Safe(() =>
            {
                var t = Text(__instance.m_ReplacedByAIHintText);
                Main.Log?.Log("[timer] rejoined: " + __0 + " / " + t);
                Say(Loc.You("timer.rejoined", Table.IsMe(__0), new { name = Table.NameOf(__0) }));
            });
        }

        private static int Mathf(float seconds) => (int)Math.Round(seconds);

        private static void Safe(Action a)
        {
            try { a(); } catch (Exception e) { Main.Log?.Warning("[timer] " + e.Message); }
        }
    }
}
