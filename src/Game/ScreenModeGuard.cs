using HarmonyLib;
using UnityEngine;

namespace GuideCat.Game
{
    /// <summary>
    /// Opening Settings re-applies the SAVED display mode every time (its Graphics tab setup fires the
    /// Display Mode handler; logged: "fullScreenMode = ExclusiveFullScreen (current Windowed)" on open). A
    /// game in the background has dropped out of exclusive fullscreen, so that call switches it back and
    /// Windows pulls the window to the foreground: the game seized the screen whenever settings opened
    /// while it wasn't focused. Only two game paths change the screen mode (xref scan):
    /// <c>MenuSettingsGraphicsTab._OnDisplayChanged</c> (fullScreenMode) and ResolutionSelectionDropdown
    /// (<c>SetResolution(w, h, fullscreen)</c>). This logs each call and drops it when it changes nothing or
    /// the game isn't focused; with the game focused, a real change goes through as the game intends.
    /// </summary>
    public static class ScreenModeGuard
    {
        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.PropertySetter(typeof(Screen), nameof(Screen.fullScreenMode)),
                prefix: new HarmonyMethod(typeof(ScreenModeGuard), nameof(FullScreenModePrefix)));
            harmony.Patch(AccessTools.Method(typeof(Screen), nameof(Screen.SetResolution), new[] { typeof(int), typeof(int), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(ScreenModeGuard), nameof(SetResolutionPrefix)));
        }

        private static string Where()
        {
            var m = GameUi.ActiveRoot();
            var o = GameUi.Overlay();
            return (m != null ? m.GetIl2CppType().Name : "-") + (o != null ? " / " + o.GetIl2CppType().Name : "")
                   + " focused=" + Application.isFocused + " frame=" + Time.frameCount;
        }

        private static bool FullScreenModePrefix(FullScreenMode value)
        {
            bool same = value == Screen.fullScreenMode;
            bool background = !Application.isFocused;
            Main.Log?.Log("[screen] fullScreenMode = " + value + " (current " + Screen.fullScreenMode + ")"
                          + (same ? " skipped, no change" : background ? " skipped, game in background" : "") + " during " + Where());
            return !same && !background;
        }

        private static bool SetResolutionPrefix(int width, int height, bool fullscreen)
        {
            bool same = width == Screen.width && height == Screen.height && fullscreen == Screen.fullScreen;
            bool background = !Application.isFocused;
            Main.Log?.Log("[screen] SetResolution " + width + "x" + height + " fullscreen=" + fullscreen
                          + " (current " + Screen.width + "x" + Screen.height + " fullscreen=" + Screen.fullScreen + ")"
                          + (same ? " skipped, no change" : background ? " skipped, game in background" : "") + " during " + Where());
            return !same && !background;
        }
    }
}
