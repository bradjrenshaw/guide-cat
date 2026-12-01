using System;
using System.Collections.Generic;
using EK.UI.MenuSystem;
using GuideCat.Game;
using GuideCat.UI;
using GuideCat.UI.Graph;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    /// <summary>
    /// The lobby's Invite Friend popup: a platform share button and a Bubble button. The share button says
    /// only "Invite Friend" (its icon says which platform: Steam); the Bubble button's text is the logo's
    /// "bubble".
    /// </summary>
    public sealed class InviteSelectTypeAdapter : IMenuAdapter
    {
        public bool Handles(Menu menu) => menu.TryCast<InviteFriendsSelectTypePopup>() != null;

        public void Adjust(Menu menu, List<Selectable> controls, Dictionary<IntPtr, NodeVtable> overrides)
        {
            var popup = menu.TryCast<InviteFriendsSelectTypePopup>();
            if (popup == null) return;
            Name(overrides, popup.m_ShareButtonSteam, s => Loc.T("invite.via_steam", new { text = GameUi.Label(s) ?? "" }));
            Name(overrides, popup.m_ShareButtoniOS, s => GameUi.Label(s));
            Name(overrides, popup.m_ShareButtonAndroid, s => GameUi.Label(s));
            Name(overrides, popup.m_BubbleButton, s => Loc.T("invite.via_bubble"));
        }

        private static void Name(Dictionary<IntPtr, NodeVtable> overrides, Selectable s, Func<Selectable, string> label)
        {
            if (s == null) return;
            overrides[s.Pointer] = new NodeVtable
            {
                Announcements = new[] { new NodeAnnouncement(() => label(s), kind: AnnouncementKinds.Label) },
                ControlType = ControlTypes.Button,
                HoverSound = () => GameUi.Select(s),
                OnActivate = () => { GameUi.Select(s); GameUi.Submit(s); },
            };
        }

        public IList<Func<string>> TextLines(Menu menu) => null;
        public Selectable Start(Menu menu, List<Selectable> controls) => null;
        public bool Back(Menu menu) => false;
        public string Identity(Selectable s) => null;
    }

    /// <summary>
    /// "Invite your Bubble Friends!": each friend is one row, "Karen, online": Invite Friend (which says
    /// "invited" once sent; the game then disables it: FriendEntryView.m_InviteState). The entry's own
    /// background button does what Invite does, so it goes.
    /// </summary>
    public sealed class InviteFriendsAdapter : IMenuAdapter
    {
        public bool Handles(Menu menu) => menu.TryCast<InviteFriendsPopup>() != null;

        private readonly Dictionary<IntPtr, RowGroup> _groups = new Dictionary<IntPtr, RowGroup>();
        public RowGroup GroupOf(Selectable s) => _groups.TryGetValue(s.Pointer, out var g) ? g : null;

        public void Adjust(Menu menu, List<Selectable> controls, Dictionary<IntPtr, NodeVtable> overrides)
        {
            _groups.Clear();
            var drop = new HashSet<IntPtr>();
            foreach (var entry in menu.GetComponentsInChildren<FriendEntryView>())
            {
                var e = entry;
                var own = e.GetComponent<Selectable>();
                if (own != null) drop.Add(own.Pointer);
                var invite = e.m_InviteFriendButton;
                if (invite == null) continue;
                Func<string> who = () =>
                {
                    var name = e.m_PlayerName != null ? GameUi.Clean(e.m_PlayerName.text) : null;
                    var status = e.m_PlayerStatus != null && e.m_PlayerStatus.isActiveAndEnabled ? GameUi.Clean(e.m_PlayerStatus.text) : null;
                    name = name ?? Loc.T("value.unlabelled");
                    return string.IsNullOrWhiteSpace(status) ? name : name + ", " + status.ToLowerInvariant();
                };
                _groups[invite.Pointer] = new RowGroup { Key = "friend:" + e.transform.GetSiblingIndex(), Label = who };
                var s = (Selectable)invite;
                overrides[s.Pointer] = new NodeVtable
                {
                    Announcements = new[]
                    {
                        new NodeAnnouncement(() => GameUi.Label(s) ?? Loc.T("invite.invite"), kind: AnnouncementKinds.Label),
                        new NodeAnnouncement(() => e.m_InviteState == FriendEntryView.EInviteState.Invited ? Loc.T("invite.invited") : null, live: true, kind: AnnouncementKinds.Value),
                    },
                    ControlType = ControlTypes.Button,
                    HoverSound = () => GameUi.Select(s),
                    OnActivate = () => { if (s.IsInteractable()) { GameUi.Select(s); GameUi.Submit(s); } },
                };
            }
            controls.RemoveAll(c => drop.Contains(c.Pointer));
        }

        // Names are the rows' labels.
        public bool HidesText(TMPro.TMP_Text t) => t.GetComponentInParent<FriendEntryView>() != null;

        public IList<Func<string>> TextLines(Menu menu) => null;

        // The game's default is the first entry's own button (dropped): start on its Invite instead.
        public Selectable Start(Menu menu, List<Selectable> controls)
        {
            foreach (var c in controls) if (_groups.ContainsKey(c.Pointer)) return c;
            return null;
        }
        public bool Back(Menu menu) => false;
        public string Identity(Selectable s) => null;
    }
}
