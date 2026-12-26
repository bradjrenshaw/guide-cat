using System;
using System.Collections.Generic;
using EK.UI;
using EK.UI.MenuSystem;
using GuideCat.Game;
using GuideCat.UI;
using GuideCat.UI.Graph;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    /// <summary>
    /// The deck info popup (from deck select, the lobby, or in game). On screen it's card art and icons with
    /// loose numbers beside them; read raw it was "Info, Info, Info…" and "10. Play Time. 2-5 Players. Each
    /// Starts With. 7. +1." This reads it the way it looks:
    /// <list type="bullet">
    /// <item>one control per card, named from the game's card data, its one-line rule as description; Enter
    /// or F2 reads the full rules (what the game's inspect panel shows) and the flavour text. The card's own
    /// "i" button is dropped: it opens that same information.</item>
    /// <item>the deck details as sentences: name and blurb, play time, each player-count variant's starting
    /// hand, and the expansions used (icons, named through the game's deck names).</item>
    /// </list>
    /// </summary>
    public sealed class DeckInfoAdapter : IMenuAdapter
    {
        public bool Handles(Menu menu) => menu.TryCast<PopupDeckInfoBase>() != null;

        // The card's own MGSButton is disabled; its "i" button is the card's one real control. That button
        // becomes the card: named and described from the card's data.
        public void Adjust(Menu menu, List<Selectable> controls, Dictionary<IntPtr, NodeVtable> overrides)
        {
            foreach (var card in menu.GetComponentsInChildren<DeckInfoCard>())
            {
                var info = card.m_InfoButton;
                if (info == null || !controls.Exists(c => c.Pointer == info.Pointer)) continue;
                overrides[info.Pointer] = CardVtable(card, info);
            }
        }

        private static NodeVtable CardVtable(DeckInfoCard card, Selectable sel)
        {
            string id = card.m_CardContentId;
            Action readFull = () =>
            {
                var full = CardText.ExtendedRules(id);
                var flavour = CardText.Flavour(id);
                var text = full == null ? flavour : flavour == null ? full : full + " " + flavour;
                Tts.Speak(text ?? Loc.T("nav.no_details"), interrupt: true);
            };
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(() => CardText.Name(id) ?? Loc.T("value.unlabelled"), kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(() => Count(card), kind: AnnouncementKinds.Value),
                    new NodeAnnouncement(() => CardText.Rules(id), kind: AnnouncementKinds.Tooltip),
                },
                ControlType = ControlTypes.Card,
                HoverSound = () => { GameUi.EnsureVisible(sel.gameObject); GameUi.Select(sel); },
                SearchText = () => CardText.Name(id),
                Description = () => Localization.Art.Card(id),
                OnActivate = readFull,
                OnTooltip = readFull,
            };
        }

        // "3 copies", when the game shows a count on the card.
        private static string Count(DeckInfoCard card)
        {
            if (card.m_NumberContainer == null || !card.m_NumberContainer.gameObject.activeInHierarchy || card.m_NumberLabel == null) return null;
            var n = GameUi.Clean(card.m_NumberLabel.text);
            return string.IsNullOrEmpty(n) ? null : (int.TryParse(n, out var k) ? Loc.N("deckinfo.copies", k, new { count = n }) : Loc.T("deckinfo.copies", new { count = n }));
        }

        public IList<Func<string>> TextLines(Menu menu)
        {
            var info = menu.GetComponentInChildren<DeckInfoGameTypeInfo>();
            if (info == null) return null;
            var lines = new List<Func<string>>
            {
                () => Join(Text(info.m_GameTypeLabel), Text(info.m_GameTypeInfoLabel)),
                () => PlayTime(info),
            };
            if (info.m_GameTypeConfigInfo_Frontend != null)
                foreach (var cfg in info.m_GameTypeConfigInfo_Frontend)
                {
                    var c = cfg;
                    if (c != null) lines.Add(() => Config(c));
                }
            if (info.m_GameTypeConfigInfo_Ingame != null)
            {
                var c = info.m_GameTypeConfigInfo_Ingame;
                lines.Add(() => Config(c));
            }
            lines.Add(() => Expansions(info));
            return lines;
        }

        // The game's back closes the whole popup even with a card's inspect panel open over it; close the
        // panel first, as its own X would.
        public bool Back(Menu menu)
        {
            var popup = menu.TryCast<PopupDeckInfoBase>();
            var inspect = menu.GetComponentInChildren<EK.View.InspectView>();
            if (inspect == null || !inspect.InspectingCard) return false;
            inspect.CloseInspectView();
            return true;
        }

        public string Identity(Selectable s) => null;

        public Selectable Start(Menu menu, List<Selectable> controls)
        {
            // The first card, not Close.
            foreach (var c in controls)
                if (c.GetComponentInParent<DeckInfoCard>() != null) return c;
            return null;
        }

        // ---- the details panel ----

        private static string Text(TMPro.TMP_Text t)
            => t != null && t.isActiveAndEnabled ? GameUi.Clean(t.text) : null;

        private static string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b;
            if (string.IsNullOrEmpty(b)) return a;
            return a + ". " + b;
        }

        private static string PlayTime(DeckInfoGameTypeInfo info)
        {
            if (info.m_PlayTimeLabelInfo == null) return null;
            foreach (var t in info.m_PlayTimeLabelInfo)
            {
                var v = Text(t);
                if (!string.IsNullOrEmpty(v)) return Loc.T("deckinfo.play_time", new { minutes = v });
            }
            return null;
        }

        // "2-5 Players: each starts with 7 cards plus 1 Defuse." Only the variant(s) the game shows.
        private static string Config(DeckInfoGameTypeConfigInfo c)
        {
            if (c == null || !c.gameObject.activeInHierarchy) return null;
            var players = Text(c.m_NumPlayersInfoLabel);
            var cards = Text(c.m_NumCardsLabel);
            var defuses = Text(c.m_NumDefusesLabel)?.TrimStart('+');
            bool showDefuses = !string.IsNullOrEmpty(defuses) && c.m_DefuseIcon != null && c.m_DefuseIcon.isActiveAndEnabled;
            if (string.IsNullOrEmpty(cards)) return players;
            var hand = showDefuses
                ? Loc.T("deckinfo.hand_with_defuse", new { cards, defuses, defuse = CardText.Readable(CardText.Term("CardsRules/DefuseTitle")) ?? Loc.T("card.defuse") })
                : Loc.T("deckinfo.hand", new { cards });
            // The game's label may already end in a colon ("2 Players:").
            return string.IsNullOrEmpty(players) ? hand : Loc.T("deckinfo.config", new { players = players.TrimEnd(':', ' '), hand });
        }

        // The expansion icons are named IconGameType<GameType>; the deck name is the term Decks/Deck/<GameType>.
        private static string Expansions(DeckInfoGameTypeInfo info)
        {
            if (info.m_ExpansionInfo == null) return null;
            var names = new List<string>();
            foreach (var img in info.m_ExpansionInfo.GetComponentsInChildren<Image>())
            {
                if (!img.isActiveAndEnabled || img.sprite == null) continue;
                var s = img.sprite.name;
                const string Prefix = "IconGameType";
                if (!s.StartsWith(Prefix)) continue;
                var name = CardText.Term("Decks/Deck/" + s.Substring(Prefix.Length));
                if (name != null && !names.Contains(name)) names.Add(name);
            }
            return names.Count == 0 ? null : Loc.T("deckinfo.expansions", new { names = GameUi.JoinAnd(names) });
        }
    }
}
