using System.Collections.Generic;
using GuideCat.Game;
using GuideCat.UI;
using GuideCat.UI.Graph;
using UnityEngine;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    /// <summary>
    /// Bubble's game-invite banner (NotificationBar / BubbleInviteOverlayUI): it slides in over any screen
    /// ("Karen has invited you to play Exploding Kittens 2!") with Accept, Decline and Ignore. It's spoken
    /// when it shows; focus stays where it was until Ctrl+I opens it (the banner's text, then its buttons
    /// in a row). Escape, or the banner leaving, returns focus to where it was.
    /// </summary>
    public sealed class InviteScreen : Screen
    {
        public static readonly InviteScreen Instance = new InviteScreen();

        public override string Key => "invite";
        public override int Layer => 40; // over Bubble's panels
        public override string ScreenName => Loc.T("invite.name");

        private bool _open;
        private bool _shown; // the banner was visible last tick (spoken once per showing)

        private static Transform Panel()
        {
            var bar = GameObject.Find("NotificationBar");
            if (bar == null) return null;
            var panel = bar.transform.Find("Panel");
            if (panel == null || !panel.gameObject.activeInHierarchy) return null;
            var content = panel.Find("Content");
            return content != null && GameUi.OnScreen(content.gameObject) ? panel : null;
        }

        private static string TextOf(Transform panel)
        {
            var t = panel.Find("Content/HubInfoText");
            var tmp = t != null ? t.GetComponent<TMPro.TMP_Text>() : null;
            return tmp != null ? GameUi.Clean(tmp.text) : null;
        }

        /// <summary>Speaks a new banner. Ticked by ModuleMain.</summary>
        public static void Tick()
        {
            var panel = Panel();
            bool shown = panel != null && !string.IsNullOrWhiteSpace(TextOf(panel));
            if (shown && !Instance._shown)
                Tts.Speak(Loc.T("invite.arrived", new { text = TextOf(panel) }), interrupt: false);
            if (!shown) Instance._open = false;
            Instance._shown = shown;
        }

        /// <summary>Ctrl+I: answer the banner showing now.</summary>
        public static void Open()
        {
            if (!Instance._shown) { Tts.Speak(Loc.T("invite.none"), interrupt: true); return; }
            Instance._open = true;
        }

        public override bool IsActive() => _open && Panel() != null;

        public override IEnumerable<ElementAction> GetActions()
        {
            yield return new ElementAction(ActionIds.Back, Message.Localized("ui", "action.back"), _ => _open = false);
        }

        public override void Build(GraphBuilder b)
        {
            var panel = Panel();
            if (panel == null) return;
            b.BeginStop("invite");
            var msg = panel.Find("Content/HubInfoText");
            if (msg != null) b.AddLabel(ControlId.Structural("invite:text"), () => { var p = Panel(); return p != null ? TextOf(p) : ""; });
            b.StartRow();
            foreach (var path in new[] { "Content/AcceptButton", "Content/DeclineButton", "IgnoreAll" })
            {
                var t = panel.Find(path);
                var sel = t != null ? t.GetComponent<Selectable>() : null;
                if (sel == null || !sel.isActiveAndEnabled) continue;
                var s = sel;
                string label = GameUi.Label(s);
                b.AddItem(ControlId.Referenced(s, "invite:" + path), new NodeVtable
                {
                    Announcements = new[] { new NodeAnnouncement(() => label, kind: AnnouncementKinds.Label) },
                    ControlType = ControlTypes.Button,
                    // The banner hides itself when answered, which closes this screen (IsActive); if the
                    // press didn't take, you're still on the buttons.
                    OnActivate = () =>
                    {
                        GameUi.Select(s);
                        bool ok = GameUi.Submit(s);
                        if (!ok)
                        {
                            var btn = s.TryCast<Button>();
                            if (btn != null) { btn.onClick.Invoke(); ok = true; }
                        }
                        Main.Log?.Log("[invite] " + path + " pressed: submit=" + ok + " interactable=" + s.IsInteractable());
                    },
                });
            }
            b.EndRow();
        }
    }
}
