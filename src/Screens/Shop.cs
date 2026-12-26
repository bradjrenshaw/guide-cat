using System;
using System.Collections.Generic;
using EK.Shop;
using EK.UI.MenuSystem;
using GuideCat.Game;
using GuideCat.UI;
using GuideCat.UI.Graph;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    /// <summary>
    /// The game's buy buttons (<see cref="OwnableStoreItem.m_BuyButton"/>): the shop's packs, pack parts,
    /// bundle and expansion pass. The game doesn't sell anything itself: a press opens the Steam overlay
    /// on the item's store page (decompiled: ShopHelper.BuyItem / SteamPurchaseHandler.Purchase call
    /// SteamFriends.ActivateGameOverlayToStore or ...ToWebPage), which a screen reader can't read. So a
    /// press says that instead of opening it. An owned item's button reads "Owned" and is disabled, as in
    /// the game.
    /// </summary>
    public static class ShopBuy
    {
        /// <summary>The store item whose buy button this control is, or null.</summary>
        public static OwnableStoreItem ItemOf(Selectable s)
        {
            if (s == null) return null;
            var item = s.GetComponentInParent<OwnableStoreItem>();
            return item != null && item.m_BuyButton != null && item.m_BuyButton.Pointer == s.Pointer ? item : null;
        }

        /// <summary>What Enter on a buy button does: never the game's purchase.</summary>
        public static void Press(Selectable s)
        {
            if (s == null || !s.IsInteractable()) return; // owned (the game disables it), or mid-refresh
            Tts.Speak(Loc.T("shop.buy_inaccessible"), interrupt: true);
        }

        /// <summary>A buy button named with what it buys ("Buy, Kitchen Chaos"; "Owned, first outfit").</summary>
        public static NodeVtable Vtable(Selectable s, Func<string> what, Func<string> art = null)
        {
            Func<string> label = () =>
            {
                string l = GameUi.Label(s) ?? Loc.T("shop.buy");
                string w = null;
                try { w = what?.Invoke(); } catch { }
                return string.IsNullOrEmpty(w) ? l : l + ", " + w;
            };
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(label, kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(() => s.IsInteractable() ? null : Loc.T("state.disabled"), kind: AnnouncementKinds.Enabled),
                },
                ControlType = ControlTypes.Button,
                HoverSound = () => { GameUi.EnsureVisible(s.gameObject); GameUi.Select(s); },
                SearchText = label,
                Description = art,
                OnActivate = () => Press(s),
            };
        }
    }

    /// <summary>
    /// What the shop's views say, for <see cref="MenuScreen"/>'s shop layout (MenuScreen.Shop.cs): the
    /// parts the layout alone doesn't give.
    /// <list type="bullet">
    /// <item><b>Packs</b>: each pack in the list is two nested buttons, and only the inner one
    /// (<see cref="PackThumbnailView.m_Thumbnail"/>) carries the click that shows the pack. That one is the
    /// item, with "selected" for the pack on show, "owned" for the tick on it and "new" for its banner;
    /// choosing a pack reads its details. The pack's parts (two outfits, card back, emoji pack, location)
    /// are pictures with a bare "Buy" each when not owned: each button is named with its part.</item>
    /// <item><b>Explosive Expansions Pass</b>: one line per expansion (name, deck count, availability, the
    /// decks) instead of every label loose.</item>
    /// <item><b>Bundles</b>: the bundle's packs as one line.</item>
    /// </list>
    /// </summary>
    public static class ShopView
    {
        // ---- Packs ----

        /// <summary>The pack whose details are on show (PacksTab._OnTabSelected shows one, hides the rest).</summary>
        public static EK.PackDetailsView Shown(PacksTab packs)
        {
            if (packs == null || packs.m_Packs == null) return null;
            foreach (var p in packs.m_Packs)
                if (p != null && p.gameObject.activeSelf) return p;
            return null;
        }

        public static string PackName(EK.PackDetailsView p)
            => p != null && p.m_FullPackItem != null ? ShopText.Of(p.m_FullPackItem.m_PackName) : null;

        /// <summary>"Kitchen Chaos: Includes 2 Outfits, 1 Location, 1 Emoji Pack and 1 Card Back", plus any
        /// banner showing on it ("Best Offer", "Time Limited Offer").</summary>
        public static string PackLine(EK.PackDetailsView p)
        {
            string name = PackName(p), details = PackDetails(p);
            return string.IsNullOrEmpty(name) ? details : string.IsNullOrEmpty(details) ? name : name + ": " + details;
        }

        /// <summary>The details without the pack's name (the list they sit in is named with it).</summary>
        public static string PackDetails(EK.PackDetailsView p)
        {
            if (p == null) return null;
            string name = PackName(p);
            var rest = new List<string>();
            foreach (var t in p.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || GameUi.OwnerOf(t.transform) != null) continue; // a button's own caption
                var text = GameUi.Clean(t.text);
                if (string.IsNullOrWhiteSpace(text) || text.Trim() == name) continue;
                rest.Add(text.Trim());
            }
            return rest.Count == 0 ? null : string.Join(". ", rest);
        }

        public static NodeVtable ThumbnailVtable(PacksTab packs, PackThumbnailView thumb)
        {
            Selectable button = thumb.m_Thumbnail;
            Func<string> name = () => GameUi.Label(button) ?? ShopText.Of(thumb.m_PackLabel) ?? Loc.T("value.unlabelled");
            Func<bool> selected = () =>
            {
                var p = Shown(packs);
                return p != null && p.m_PackIAPId == thumb.m_ProductId;
            };
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(name, kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(() => selected() ? Loc.T("state.selected") : null, live: true, kind: AnnouncementKinds.Selected),
                    new NodeAnnouncement(() =>
                    {
                        bool isNew = thumb.m_NewBanner != null && thumb.m_NewBanner.activeSelf;
                        bool owned = thumb.m_OwnedSymbol != null && thumb.m_OwnedSymbol.activeSelf;
                        return isNew && owned ? Loc.T("shop.new") + ", " + Loc.T("shop.owned") : isNew ? Loc.T("shop.new") : owned ? Loc.T("shop.owned") : null;
                    }, kind: AnnouncementKinds.Value),
                },
                ControlType = ControlTypes.Button,
                HoverSound = () => { GameUi.EnsureVisible(button.gameObject); GameUi.Select(button); },
                SearchText = name,
                Description = () => Localization.Art.Picture(thumb),
                OnActivate = () =>
                {
                    GameUi.Select(button);
                    if (!GameUi.Submit(button)) return;
                    // The details pane switches at once (PacksTab._OnTabSelected): read what it now shows.
                    var line = PackLine(Shown(packs));
                    if (!string.IsNullOrEmpty(line)) Tts.Speak(line);
                },
            };
        }

        // ---- text ----

        /// <summary>The bundle's text in the order it is laid out, with each pack's name and its "Pack"
        /// caption as one item and the packs as one line ("Beach Day Pack, Kitchen Chaos Pack").</summary>
        public static IList<Func<string>> BundleLines(BundlesTab tab)
        {
            var lines = new List<Func<string>>();
            // Each pack in the bundle is a name (PackBundleDetailsView.PackName) with a "Pack" caption under it.
            var packs = tab.m_BundleItemView.m_Packs;
            var holders = new List<UnityEngine.Transform>();
            if (packs != null)
                foreach (var pack in packs)
                    if (pack != null && pack.PackName != null) holders.Add(pack.PackName.transform);
            bool packsPlaced = false;
            foreach (var t in tab.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(GameUi.Clean(t.text)) || GameUi.OwnerOf(t.transform) != null) continue;
                if (holders.Exists(h => t.transform.IsChildOf(h)))
                {
                    if (packsPlaced) continue;
                    packsPlaced = true;
                    lines.Add(() =>
                    {
                        var names = new List<string>();
                        foreach (var holder in holders)
                        {
                            if (holder == null) continue;
                            var words = new List<string>();
                            foreach (var x in holder.GetComponentsInChildren<TMPro.TMP_Text>())
                            {
                                var w = x.isActiveAndEnabled ? ShopText.Of(x) : null;
                                if (w != null) words.Add(w);
                            }
                            if (words.Count > 0) names.Add(string.Join(" ", words));
                        }
                        return names.Count > 0 ? string.Join(", ", names) : null;
                    });
                    continue;
                }
                var text = t;
                lines.Add(() => text != null && text.isActiveAndEnabled ? ShopText.Of(text) : null);
            }
            return lines;
        }

        /// <summary>What an owned or offered pack holds, as drawn: outfits, card back, emojis, location.</summary>
        public static string PartPictures(EK.PackDetailsView p)
        {
            if (p == null) return null;
            var texts = new List<string>();
            foreach (var part in new[] { p.m_OutfitOneItem, p.m_OutfitTwoItem, p.m_CardBackItem, p.m_EmojiItem, p.m_LocationItem })
            {
                var text = Localization.Art.Picture(part);
                if (text != null) texts.Add(text);
            }
            return texts.Count > 0 ? string.Join(" ", texts) : null;
        }

        /// <summary>The pass's lines, each with the part of the screen its pictures are in (null: none).</summary>
        public static IList<(Func<string>, UnityEngine.Component)> PassLines(SeasonPassTab pass)
        {
            var lines = new List<(Func<string>, UnityEngine.Component)>();
            // The tab's own text (its heading, a sale badge when one shows): not a button's caption, not
            // part of an expansion's panel. The heading is drawn twice (two text objects): once is enough.
            var said = new HashSet<string>();
            foreach (var t in pass.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(GameUi.Clean(t.text))) continue;
                if (GameUi.OwnerOf(t.transform) != null || t.GetComponentInParent<VIPShopItem>() != null) continue;
                if (!said.Add(GameUi.Clean(t.text).Trim())) continue;
                var text = t;
                lines.Add((() => text != null && text.isActiveAndEnabled ? GameUi.Clean(text.text) : null, null));
            }
            foreach (var item in pass.GetComponentsInChildren<VIPShopItem>())
            {
                var it = item;
                lines.Add((() => PassItemLine(it), it));
            }
            return lines;
        }

        /// <summary>"Imploding Kittens, Includes 2 decks, ALREADY OUT. Decks Included: Imploding Kittens,
        /// Lightning Kittens".</summary>
        private static string PassItemLine(VIPShopItem item)
        {
            if (item == null) return null;
            var known = new HashSet<IntPtr>();
            Func<TMPro.TMP_Text, string> take = t =>
            {
                if (t == null) return null;
                known.Add(t.Pointer);
                if (!t.isActiveAndEnabled) return null;
                var s = GameUi.Clean(t.text);
                return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            };
            var head = new List<string>();
            foreach (var s in new[] { take(item.m_DeckNameLabel), take(item.m_RecipeCountLabel), take(item.m_AvailabilityText) ?? take(item.m_NoAvailabilityText) })
                if (s != null) head.Add(s);
            take(item.m_NoAvailabilityText);

            var decks = new List<string>();
            foreach (var r in item.GetComponentsInChildren<ShopRecipeInfo>())
            {
                var s = take(r.m_RecipeName);
                if (s != null) decks.Add(s);
            }
            // What is left is the list's own caption ("Decks Included:").
            string caption = null;
            foreach (var t in item.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (known.Contains(t.Pointer) || !t.isActiveAndEnabled || t.GetComponentInParent<ShopRecipeInfo>() != null) continue;
                var s = GameUi.Clean(t.text);
                if (!string.IsNullOrWhiteSpace(s)) { caption = s.Trim(); break; }
            }
            string line = string.Join(", ", head);
            if (decks.Count == 0) return line.Length > 0 ? line : null;
            string list = (caption != null ? caption + " " : "") + string.Join(", ", decks);
            if (line.Length == 0) return list;
            // "FINALLY HERE!" closes its own sentence.
            char end = line[line.Length - 1];
            return line + (end == '!' || end == '.' || end == '?' ? " " : ". ") + list;
        }
    }

    /// <summary>
    /// "Learn More" on the Explosive Expansions Pass: a long scrolling page of every expansion, its cards
    /// (pictures with names) and its decks. Read by layout it gave the two lines that fit on screen; the
    /// shop layout reads the whole page from its parts. This adapter only names the page: its heading
    /// ("What's Included:") sits under the first expansion's title in the generic title search.
    /// </summary>
    public sealed class ShopLearnMoreAdapter : IMenuAdapter
    {
        public bool Handles(Menu menu) => menu.TryCast<MenuVIPLearnMore>() != null;

        public void Adjust(Menu menu, List<Selectable> controls, Dictionary<IntPtr, NodeVtable> overrides) { }

        public string Name(Menu menu)
        {
            foreach (var t in menu.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || t.GetComponentInParent<LearnMoreDeckContainer>() != null || GameUi.OwnerOf(t.transform) != null) continue;
                var s = GameUi.Clean(t.text);
                if (!string.IsNullOrWhiteSpace(s)) return s.Trim().TrimEnd(':');
            }
            return null;
        }

        public IList<Func<string>> TextLines(Menu menu) => null;
        public Selectable Start(Menu menu, List<Selectable> controls) => null;
        public bool Back(Menu menu) => false;
        public string Identity(Selectable s) => null;

        /// <summary>One expansion's lines under its name: its blurb, "Cards Included: ..." as one line, and
        /// each deck with its description.</summary>
        public static IList<(Func<string>, UnityEngine.Component)> DeckLines(LearnMoreDeckContainer deck)
        {
            var lines = new List<(Func<string>, UnityEngine.Component)> { (() => ShopText.Of(deck.m_DeckDescription), deck), (() => CardsLine(deck), null) };
            if (deck.m_RecipesInfoContainer != null)
                foreach (var r in deck.m_RecipesInfoContainer.GetComponentsInChildren<VIPRecipeInfo>())
                {
                    var recipe = r;
                    lines.Add((() => ShopText.Join(": ", ShopText.Of(recipe.m_RecipeName), ShopText.Of(recipe.m_RecipeDescription)), recipe));
                }
            return lines;
        }

        /// <summary>"Cards Included: Imploding Kitten, Feral Cat, ..." (the caption is the game's).</summary>
        private static string CardsLine(LearnMoreDeckContainer deck)
        {
            if (deck == null || deck.m_CardsGrid == null) return null;
            var names = new List<string>();
            foreach (var c in deck.m_CardsGrid.GetComponentsInChildren<VIPDeckCardInfo>())
            {
                var s = ShopText.Of(c.m_CardName);
                if (s != null) names.Add(s);
            }
            if (names.Count == 0) return null;
            // The caption sits beside the grid: the deck's remaining direct text.
            string caption = null;
            foreach (var t in deck.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || t.transform.parent != deck.transform) continue;
                if ((deck.m_DeckName != null && t.Pointer == deck.m_DeckName.Pointer) || (deck.m_DeckDescription != null && t.Pointer == deck.m_DeckDescription.Pointer)) continue;
                var s = GameUi.Clean(t.text);
                if (!string.IsNullOrWhiteSpace(s)) { caption = s.Trim(); break; }
            }
            return (caption != null ? caption + " " : "") + string.Join(", ", names);
        }
    }

    public static class ShopText
    {
        public static string Of(TMPro.TMP_Text t)
        {
            if (t == null) return null;
            var s = GameUi.Clean(t.text);
            return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        }

        /// <summary>The text a localized label currently shows.</summary>
        public static string Of(I2.Loc.Localize l) => l == null ? null : Of(l.GetComponent<TMPro.TMP_Text>());

        public static string Join(string sep, string a, string b)
            => string.IsNullOrEmpty(a) ? b : string.IsNullOrEmpty(b) ? a : a + sep + b;
    }
}
