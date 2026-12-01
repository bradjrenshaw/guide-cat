#if DEBUG
using UnityEngine;

namespace GuideCat.DevTools
{
    /// <summary>
    /// Dev-only: while the game window isn't the focused one, mute the game's audio and keep the mod's
    /// speech from reaching the synthesizer / screen reader, so a test driver working the game in the
    /// background is silent for whoever is using the computer. Spoken lines still reach the /speech log.
    /// Everything comes back the moment the window is focused again. POST /quiet (on | off) switches it;
    /// it is on by default whenever the dev server is.
    /// </summary>
    internal static class BackgroundQuiet
    {
        public static bool Enabled = true;

        private static bool _quiet;
        private static float _volume = 1f;

        public static void Tick()
        {
            bool want = Enabled && !Application.isFocused;
            if (want == _quiet)
            {
                // Something (a scene load, the game's settings) may set the volume back while we're quiet.
                if (_quiet && AudioListener.volume != 0f) { _volume = AudioListener.volume; AudioListener.volume = 0f; }
                return;
            }
            _quiet = want;
            if (want)
            {
                _volume = AudioListener.volume;
                AudioListener.volume = 0f;
                Speech.SpeechManager.SilenceAll();
                Speech.SpeechManager.Muted = true;
            }
            else
            {
                AudioListener.volume = _volume;
                Speech.SpeechManager.Muted = false;
            }
        }

        /// <summary>Undo the muting (module unload: the next generation starts from the game's own state).</summary>
        public static void Restore()
        {
            if (!_quiet) return;
            _quiet = false;
            AudioListener.volume = _volume;
            Speech.SpeechManager.Muted = false;
        }

        public static string Set(string arg)
        {
            arg = (arg ?? "").Trim().ToLowerInvariant();
            if (arg == "on") Enabled = true;
            else if (arg == "off") Enabled = false;
            Tick();
            return "background quiet " + (Enabled ? "on" : "off") + (_quiet ? " (muted now: window not focused)" : " (audible now)") + "\n";
        }
    }
}
#endif
