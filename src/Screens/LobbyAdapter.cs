using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using EK.ExplodingKittens.Scripts.MenuSystem.Menus.MenuLobby;
using EK.UI.MenuSystem;
using GuideCat.Game;
using GuideCat.UI;
using GuideCat.UI.Graph;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    /// <summary>
    /// The game lobby (single player and online). Its meaning is in avatars and slot state, not text:
    /// <list type="bullet">
    /// <item>seats, left to right as on screen: your seat ("chaosbringer216, you"), AI seats ("Bill, AI
    /// player") with their Edit/Remove buttons named for whose they are ("Customize Bill", "Remove Bill"),
    /// and empty seats ("Add AI, empty seat"; the empty seat's dead avatar button is dropped). The seat being
    /// customized says so.</item>
    /// <item>the customization tabs (Outfit, Faces, ...) as tabs: the open one is the non-interactable one
    /// (it read as "disabled").</item>
    /// <item>customization items as radio buttons named from the game's data, with selected (equipped)
    /// and locked state.</item>
    /// </list>
    /// </summary>
    public sealed class LobbyAdapter : IMenuAdapter
    {
        public bool Handles(Menu menu) => menu.TryCast<MenuLobby>() != null;

        public void Adjust(Menu menu, List<Selectable> controls, Dictionary<IntPtr, NodeVtable> overrides)
        {
            var lobby = menu.TryCast<MenuLobby>();
            var drop = new HashSet<IntPtr>();
            _groups.Clear();
            bool Has(Selectable s) => s != null && controls.Exists(c => c.Pointer == s.Pointer);

            foreach (var slot in menu.GetComponentsInChildren<LobbyPlayerSlotView>())
            {
                var v = slot;
                var secondary = v.TryCast<LobbySecondaryPlayerSlotView>();
                var own = secondary != null ? secondary.m_OwnButton : v.GetComponent<EK.UI.MGSButton>();
                var state = v.CurrentState;
                Func<string> name = () => v.m_PlayerName != null ? GameUi.Clean(v.m_PlayerName.text) : null;

                if (state == LobbyPlayerSlotView.LobbyPlayerSlotViewState.EMPTY)
                {
                    if (own != null) drop.Add(own.Pointer);
                    if (secondary != null && Has(secondary.AddPlayerButton))
                        overrides[secondary.AddPlayerButton.Pointer] = Button(secondary.AddPlayerButton,
                            () => GameUi.Label(secondary.AddPlayerButton), () => Loc.T("lobby.empty_seat"), live: true);
                    continue;
                }

                // Each filled seat is one row named for its player ("Bill (AI)": Customize, Remove). Your seat's
                // own button IS its edit button; an AI seat's avatar button does what its Customize does, so
                // it goes. Other seats (online players) keep the plain seat readout.
                var inter = v.TryCast<LobbyPlayerSlotViewInteractable>();
                var group = new RowGroup { Key = "seat:" + v.transform.GetSiblingIndex(), Label = () => RowLabel(v, name()) };
                Selectable editBtn = inter != null && Has(inter.m_EditPlayerButton) ? inter.m_EditPlayerButton : null;
                bool ownIsEdit = own != null && editBtn != null && editBtn.Pointer == own.Pointer;
                if (state == LobbyPlayerSlotView.LobbyPlayerSlotViewState.PRIMARY && own != null && Has(own))
                {
                    overrides[own.Pointer] = Customize(own, v, lobby, name);
                    _groups[own.Pointer] = group.At(0);
                }
                else if (editBtn != null && !ownIsEdit)
                {
                    if (own != null) drop.Add(own.Pointer);
                    overrides[editBtn.Pointer] = Customize(editBtn, v, lobby, name);
                    _groups[editBtn.Pointer] = group.At(0);
                }
                else if (own != null && Has(own))
                    overrides[own.Pointer] = Seat(own, v, lobby, name);

                if (secondary != null && Has(secondary.RemovePlayerButton))
                {
                    overrides[secondary.RemovePlayerButton.Pointer] = Button(secondary.RemovePlayerButton, () => Loc.T("lobby.remove"), null);
                    if (editBtn != null) _groups[secondary.RemovePlayerButton.Pointer] = group.At(1);
                }
            }
            controls.RemoveAll(c => drop.Contains(c.Pointer));

            foreach (var c in controls)
            {
                var s = c;
                if (s.gameObject.name.StartsWith("Button_CustomizationFooterTab_")) overrides[s.Pointer] = FooterTab(s);
                else
                {
                    var item = PickerItem.From(s);
                    if (item != null) overrides[s.Pointer] = PickerVtable(s, item);
                }
            }
        }

        private readonly Dictionary<IntPtr, RowGroup> _groups = new Dictionary<IntPtr, RowGroup>();

        public RowGroup GroupOf(Selectable s) => _groups.TryGetValue(s.Pointer, out var g) ? g : null;

        // A seat's player name is its row's label ("Bill (AI)").
        public bool HidesText(TMPro.TMP_Text t)
        {
            var slot = t.GetComponentInParent<LobbyPlayerSlotView>();
            return slot != null && slot.m_PlayerName != null && slot.m_PlayerName.Pointer == t.Pointer;
        }

        private static string RowLabel(LobbyPlayerSlotView v, string name)
        {
            var kind = v.CurrentState == LobbyPlayerSlotView.LobbyPlayerSlotViewState.PRIMARY ? Loc.T("lobby.row_you")
                : v.CurrentState == LobbyPlayerSlotView.LobbyPlayerSlotViewState.SECONDARY_AI ? Loc.T("lobby.row_ai")
                : Loc.T("lobby.row_player");
            var row = Loc.T("lobby.row", new { name = name ?? Loc.T("value.unlabelled"), kind });
            var ready = Readiness(v);
            return ready != null ? row + ", " + ready : row;
        }

        // ---- ready status (online) ----
        // A player's ready mark is their seat's ready image, colored in when ready (LobbyPlayerSlotView.
        // SetStatus: status 1 tints it, 0 / 2 clear it to transparent) and a status line under it. Only
        // people have one: AI seats are always ready, and offline there's no ready step.
        private static bool Online(LobbyPlayerSlotView v)
        {
            var lobby = v.GetComponentInParent<MenuLobby>();
            if (lobby == null) return false;
            foreach (var s in lobby.GetComponentsInChildren<LobbyPlayerSlotView>())
                if (s.CurrentState == LobbyPlayerSlotView.LobbyPlayerSlotViewState.SECONDARY_HUMAN) return true;
            return false;
        }

        private static bool IsPerson(LobbyPlayerSlotView v)
            => v.CurrentState == LobbyPlayerSlotView.LobbyPlayerSlotViewState.SECONDARY_HUMAN
               || v.CurrentState == LobbyPlayerSlotView.LobbyPlayerSlotViewState.PRIMARY;

        private static bool? IsReady(LobbyPlayerSlotView v)
        {
            var img = v.m_PlayerReadyImage;
            if (img == null) return null;
            return img.isActiveAndEnabled && img.color.a > 0.05f;
        }

        // "ready" / "not ready", or the game's own status line when it says something else.
        private static string Readiness(LobbyPlayerSlotView v)
        {
            if (!IsPerson(v) || !Online(v)) return null;
            var status = v.m_TextPlayerStatus;
            var text = status != null && status.isActiveAndEnabled ? GameUi.Clean(status.text) : null;
            var ready = IsReady(v);
            if (!string.IsNullOrWhiteSpace(text)) return text;
            if (ready == null) return null;
            // Your own seat has no status line, and the host never readies up (they press Start): only
            // a tinted mark says anything there.
            if (v.CurrentState == LobbyPlayerSlotView.LobbyPlayerSlotViewState.PRIMARY) return ready.Value ? Loc.T("lobby.ready") : null;
            return Loc.T(ready.Value ? "lobby.ready" : "lobby.not_ready");
        }

        // Spoken as they happen: another player readying up or backing out, everyone being ready, and
        // the start countdown (each second, then "cancelled" if it stops without the game starting).
        private readonly Dictionary<IntPtr, bool> _wasReady = new Dictionary<IntPtr, bool>();
        // People in seats last tick (seat -> name): someone appearing joined, someone gone left.
        private Dictionary<IntPtr, string> _people;
        private bool _allReadyShown, _counting;
        private string _lastCount;

        public void Tick(Menu menu)
        {
            var lobby = menu.TryCast<MenuLobby>();
            if (lobby == null) return;

            var people = new Dictionary<IntPtr, string>();
            foreach (var slot in lobby.GetComponentsInChildren<LobbyPlayerSlotView>())
                if (slot.CurrentState == LobbyPlayerSlotView.LobbyPlayerSlotViewState.SECONDARY_HUMAN)
                    people[slot.Pointer] = slot.m_PlayerName != null ? GameUi.Clean(slot.m_PlayerName.text) : null;
            if (_people != null)
            {
                foreach (var kv in people)
                    if (!_people.TryGetValue(kv.Key, out var was) || was != kv.Value)
                        if (!string.IsNullOrWhiteSpace(kv.Value)) Tts.Speak(Loc.T("lobby.joined", new { name = kv.Value }), interrupt: false);
                foreach (var kv in _people)
                    if (!people.TryGetValue(kv.Key, out var now) || now != kv.Value)
                        if (!string.IsNullOrWhiteSpace(kv.Value)) Tts.Speak(Loc.T("lobby.left", new { name = kv.Value }), interrupt: false);
            }
            _people = people;

            foreach (var slot in lobby.GetComponentsInChildren<LobbyPlayerSlotView>())
            {
                if (slot.CurrentState != LobbyPlayerSlotView.LobbyPlayerSlotViewState.SECONDARY_HUMAN) continue;
                var r = IsReady(slot);
                if (r == null) continue;
                if (_wasReady.TryGetValue(slot.Pointer, out var was) && was != r.Value)
                {
                    var who = slot.m_PlayerName != null ? GameUi.Clean(slot.m_PlayerName.text) : null;
                    Tts.Speak(Loc.T(r.Value ? "lobby.player_ready" : "lobby.player_not_ready", new { name = who ?? Loc.T("value.unlabelled") }), interrupt: false);
                }
                _wasReady[slot.Pointer] = r.Value;
            }

            var all = lobby.m_AllPlayersReadyLbl;
            bool allShown = all != null && all.activeInHierarchy;
            if (allShown && !_allReadyShown)
            {
                var t = all.GetComponentInChildren<TMPro.TMP_Text>();
                var said = t != null ? GameUi.Clean(t.text) : null;
                Tts.Speak(string.IsNullOrWhiteSpace(said) ? Loc.T("lobby.all_ready") : said, interrupt: false);
            }
            _allReadyShown = allShown;

            bool counting = lobby.m_CountdownActive;
            if (counting)
            {
                var n = lobby.m_TextCountdown != null ? GameUi.Clean(lobby.m_TextCountdown.text) : null;
                if (!string.IsNullOrWhiteSpace(n) && n != _lastCount)
                {
                    if (!_counting) Tts.Speak(Loc.T("lobby.starting_in", new { n }), interrupt: true);
                    else Tts.Speak(n, interrupt: true);
                }
                _lastCount = n;
            }
            else
            {
                if (_counting && menu.isActiveAndEnabled) Tts.Speak(Loc.T("lobby.countdown_stopped"), interrupt: true);
                _lastCount = null;
            }
            _counting = counting;
        }

        // A seat's Customize: picks whose look the tabs below edit (nothing moves on screen for a blind
        // player, so say so), and shows which seat is being customized.
        private static NodeVtable Customize(Selectable s, LobbyPlayerSlotView v, MenuLobby lobby, Func<string> name)
        {
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(() => Loc.T("lobby.customize"), kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(() => lobby != null && lobby.m_CustomisingSlot != null && lobby.m_CustomisingSlot.Pointer == v.Pointer
                        ? Loc.T("lobby.customizing") : null, kind: AnnouncementKinds.Selected),
                },
                Description = () => Look(v, lobby),
                ControlType = ControlTypes.Button,
                HoverSound = () => GameUi.Select(s),
                OnActivate = () =>
                {
                    GameUi.Select(s);
                    GameUi.Submit(s);
                    Tts.Speak(Loc.T("lobby.now_customizing", new { name = name() }), interrupt: true);
                },
            };
        }

        public IList<Func<string>> TextLines(Menu menu) => null;
        public Selectable Start(Menu menu, List<Selectable> controls) => null;
        public bool Back(Menu menu) => false;

        // A seat is one place whatever's in it: its Add AI button (empty) and its avatar button (filled)
        // share an identity, so adding or removing a player keeps focus on that seat.
        public string Identity(Selectable s)
        {
            var slot = s.GetComponentInParent<LobbySecondaryPlayerSlotView>();
            if (slot == null) return null;
            var inter = slot.TryCast<LobbyPlayerSlotViewInteractable>();
            if ((slot.AddPlayerButton != null && slot.AddPlayerButton.Pointer == s.Pointer)
                || (slot.m_OwnButton != null && slot.m_OwnButton.Pointer == s.Pointer)
                || (inter != null && inter.m_EditPlayerButton != null && inter.m_EditPlayerButton.Pointer == s.Pointer))
                return "seat#" + slot.transform.GetSiblingIndex();
            return null;
        }

        // ---- seats ----

        private static NodeVtable Seat(Selectable own, LobbyPlayerSlotView v, MenuLobby lobby, Func<string> name)
        {
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(() => name() ?? Loc.T("value.unlabelled"), live: true, kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(() => SeatKind(v), live: true, kind: AnnouncementKinds.Value),
                    new NodeAnnouncement(() => Readiness(v), live: true, kind: AnnouncementKinds.Value),
                    new NodeAnnouncement(() => lobby != null && lobby.m_CustomisingSlot != null && lobby.m_CustomisingSlot.Pointer == v.Pointer
                        ? Loc.T("lobby.customizing") : null, kind: AnnouncementKinds.Selected), // not live: pressing a seat confirms it
                },
                Description = () => Look(v, lobby),
                ControlType = ControlTypes.Button,
                HoverSound = () => GameUi.Select(own),
                OnActivate = () =>
                {
                    GameUi.Select(own);
                    GameUi.Submit(own);
                    // Pressing a seat picks whose look the customization tabs edit (your own seat is its
                    // edit button): say so.
                    if (v.CurrentState != LobbyPlayerSlotView.LobbyPlayerSlotViewState.EMPTY)
                        Tts.Speak(Loc.T("lobby.now_customizing", new { name = name() }), interrupt: true);
                },
            };
        }

        // How the seat's player is drawn right now (outfit and face color).
        private static string Look(LobbyPlayerSlotView v, MenuLobby lobby)
        {
            var players = lobby?.m_GameContext?.GameData?.Players;
            if (players == null) return null;
            foreach (var p in players)
                if (p != null && p.PlayerId == v.m_PlayerId) return Localization.Art.Player(p.Customisation);
            return null;
        }

        private static string SeatKind(LobbyPlayerSlotView v)
        {
            switch (v.CurrentState)
            {
                case LobbyPlayerSlotView.LobbyPlayerSlotViewState.PRIMARY: return Loc.T("lobby.you");
                case LobbyPlayerSlotView.LobbyPlayerSlotViewState.SECONDARY_AI: return Loc.T("lobby.ai_player");
                case LobbyPlayerSlotView.LobbyPlayerSlotViewState.SECONDARY_HUMAN: return Loc.T("lobby.player");
                case LobbyPlayerSlotView.LobbyPlayerSlotViewState.CONNECTING: return Loc.T("lobby.connecting");
                default: return null;
            }
        }

        private static NodeVtable Button(Selectable s, Func<string> label, Func<string> description, bool live = false)
        {
            var parts = new List<NodeAnnouncement> { new NodeAnnouncement(label, live: live, kind: AnnouncementKinds.Label) };
            if (description != null) parts.Add(new NodeAnnouncement(description, live: live, kind: AnnouncementKinds.Tooltip));
            return new NodeVtable
            {
                Announcements = parts,
                ControlType = ControlTypes.Button,
                HoverSound = () => GameUi.Select(s),
                OnActivate = () => { GameUi.Select(s); GameUi.Submit(s); },
            };
        }

        // ---- customization ----

        // The open tab is the one the game made non-interactable.
        private static NodeVtable FooterTab(Selectable s)
        {
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(() => GameUi.Label(s), kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(() => s.IsInteractable() ? null : Loc.T("state.selected"), live: true, kind: AnnouncementKinds.Selected),
                },
                ControlType = ControlTypes.Tab,
                HoverSound = () => GameUi.Select(s),
                OnActivate = () => { if (s.IsInteractable()) { GameUi.Select(s); GameUi.Submit(s); } },
            };
        }

        private static NodeVtable PickerVtable(Selectable s, PickerItem item)
        {
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(item.Name, kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(() => item.Selected() ? Loc.T("state.selected") : null, live: true, kind: AnnouncementKinds.Selected),
                    new NodeAnnouncement(() => item.Locked() ? Loc.T("state.locked") : null, live: true, kind: AnnouncementKinds.Enabled),
                },
                ControlType = ControlTypes.RadioButton,
                HoverSound = () => { GameUi.EnsureVisible(s.gameObject); GameUi.Select(s); },
                OnActivate = () => { GameUi.Select(s); GameUi.Submit(s); },
                SearchText = item.Name,
                Description = item.Art,
            };
        }

        /// <summary>One customization option, whichever picker it's in. The pickers are one generic game type
        /// (CustomizationPickerItem&lt;T&gt;) over five data types, so each concrete picker is cast for its
        /// data's id and the term pattern its names use.</summary>
        private sealed class PickerItem
        {
            public Func<string> Name;
            public Func<string> Art;
            public Func<bool> Selected;
            public Func<bool> Locked;

            public static PickerItem From(Selectable s)
            {
                var outfit = s.TryCast<OutfitPickerItem>();
                if (outfit != null) return Make(() => outfit.m_SelectedValue?.UniqueId, "Outfit", () => outfit.IsSelected, () => outfit.m_IsLocked);
                var face = s.TryCast<FaceColorPicker>();
                if (face != null) return Make(() => face.m_SelectedValue?.UniqueId, "Face", () => face.IsSelected, () => face.m_IsLocked);
                var loc = s.TryCast<LocationPickerItem>();
                if (loc != null) return Make(() => loc.m_SelectedValue?.UniqueId, "Location", () => loc.IsSelected, () => loc.m_IsLocked);
                var emoji = s.TryCast<EmojisPickerItem>();
                // An emoji pack's UniqueId is its preview emoji ("cat"); its PackName is the theme that names
                // it (Customization/GameNightEmojiPack = "Game Night Emojis").
                if (emoji != null) return Make(() => emoji.m_SelectedValue?.PackName, "EmojiPack", () => emoji.IsSelected, () => emoji.m_IsLocked);
                var back = s.TryCast<CardBackPickerItem>();
                if (back != null) return Make(() => back.m_SelectedValue?.UniqueId, "CardBack", () => back.IsSelected, () => back.m_IsLocked);
                return null;
            }

            private static PickerItem Make(Func<string> id, string suffix, Func<bool> selected, Func<bool> locked)
                => new PickerItem
                {
                    Name = () => DisplayName(id(), suffix) ?? Loc.T("value.unlabelled"),
                    Art = () => suffix == "Face" ? Localization.Art.Face("facepicker", id()) : Localization.Art.Of(suffix.ToLowerInvariant() + "." + id()),
                    Selected = () => { try { return selected(); } catch { return false; } },
                    Locked = () => { try { return locked(); } catch { return false; } },
                };
        }

        /// <summary>A customization item's name: the game's term ("Customization/PizzaOutfit" = "Slice of
        /// Heaven"), else the bare id's term, else the id split into words ("ToiletPaper" -> "Toilet
        /// Paper"): game data, not invented text, for the items the game never names.</summary>
        public static string DisplayName(string id, string suffix)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return CardText.Term("Customization/" + id + suffix)
                   ?? CardText.Term("Customization/" + id)
                   ?? Regex.Replace(id, "(?<=[a-z0-9])(?=[A-Z])", " ");
        }
    }
}
