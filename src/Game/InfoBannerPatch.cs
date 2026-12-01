using HarmonyLib;

namespace GuideCat.Game
{
    /// <summary>
    /// The game's info banner (InfoBannerView) shows outcome messages on the table: "Karen has no See the
    /// Future to give you", "Karen NOPED your Skip", "Karen stole a Tacocat from you", ... already localized
    /// (GeneralGameplay/Info/*). They're shown through <c>DisplayInfoMessage</c>, called from the game's
    /// feedback when the moment plays, so a postfix there reads each banner as a sighted player sees it.
    /// Wait messages ("Waiting for Karen") are only logged.
    /// </summary>
    public static class InfoBannerPatch
    {
        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(EK.View.InfoBannerView), nameof(EK.View.InfoBannerView.DisplayInfoMessage)),
                postfix: new HarmonyMethod(typeof(InfoBannerPatch), nameof(InfoPostfix)));
            harmony.Patch(AccessTools.Method(typeof(EK.View.InfoBannerView), nameof(EK.View.InfoBannerView.DisplayWaitMessage)),
                postfix: new HarmonyMethod(typeof(InfoBannerPatch), nameof(WaitPostfix)));
        }

        private static void InfoPostfix(string message)
        {
            Main.Log?.Log("[banner] " + message);
            if (message == null) return;
            // "Karen played <combo icon>": the combo event already named the cards ("Karen played Tacocat
            // and Tacocat"), which says more.
            if (message.Contains("CardIcon_Combo")) return;
            TableEvents.SayBanner(GameUi.Clean(CardText.ReplaceCardIcons(message)));
        }

        private static void WaitPostfix(string message) => Main.Log?.Log("[banner-wait] " + message);
    }
}
