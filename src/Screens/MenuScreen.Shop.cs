using System;
using System.Collections.Generic;
using EK.Shop;
using EK.UI.MenuSystem;
using GuideCat.Game;
using GuideCat.UI.Graph;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    // The shop, laid out like the leaderboards and the profile panel: the tab row is one stop, the open
    // tab's content is one or two named lists, and Back is the last stop. What the items say comes from
    // ShopView / ShopBuy (Shop.cs).
    public sealed partial class MenuScreen
    {
        private bool BuildShop(GraphBuilder b, Menu menu)
        {
            if (menu.TryCast<MenuShop>() == null) return false;

            var tabs = new List<Selectable>();
            var x = new Dictionary<IntPtr, float>();
            Selectable back = null;
            foreach (var s in menu.GetComponentsInChildren<Selectable>())
            {
                if (!s.isActiveAndEnabled || !GameUi.OnScreen(s.gameObject)) continue;
                if (GameUi.Kind(s) == ControlKind.Tab)
                {
                    var r = GameUi.ScreenRect(s.gameObject);
                    if (!r.HasValue) continue;
                    tabs.Add(s);
                    x[s.Pointer] = r.Value.center.x;
                }
                else if (back == null && GameUi.IsCloseOrBack(s)) back = s;
            }
            var pass = menu.GetComponentInChildren<SeasonPassTab>();
            var highlights = menu.GetComponentInChildren<HighlightsTab>();
            var packs = menu.GetComponentInChildren<PacksTab>();
            var bundles = menu.GetComponentInChildren<BundlesTab>();
            // Opening, the shop slides in: its tabs and the open tab's content aren't there on the first
            // frames, and focus is placed once. Wait for them (up to a second) rather than land on Back.
            // Highlights' adverts: each one's "Learn more" opens the tab that sells it. A card's own Learn
            // More button is the card (as everywhere); the carousel's cards are all there, shown or not.
            var links = new List<Selectable>();
            if (highlights != null)
                foreach (var s in highlights.GetComponentsInChildren<Selectable>())
                    if (s.isActiveAndEnabled && s.TryCast<Scrollbar>() == null && GameUi.OnScreen(s.gameObject) && !GameUi.IsCardsOwnLink(s))
                        links.Add(s);
            bool content = pass != null || packs != null || bundles != null || links.Count > 0;
            if ((tabs.Count == 0 || !content) && UnityEngine.Time.frameCount - _readySince < 60) return true;
            tabs.Sort((p, q) => x[p.Pointer].CompareTo(x[q.Pointer]));
            string open = null;
            foreach (var t in tabs) if (GameUi.IsSelectedTab(t)) { open = GameUi.Label(t); break; }

            b.BeginStop("tabs");
            b.PushContext(Loc.T("shop.tabs"), Loc.T("role.row"));
            b.StartRow();
            foreach (var t in tabs) b.AddItem(ControlIdOf(t), Vtable(t, null));
            b.EndRow();
            b.PopContext();

            ControlId start = null;
            // A line of read-only text in the current list; the first one is where the tab opens.
            void Line(string key, Func<string> text, bool canStart = true, Func<string> art = null)
            {
                string now;
                try { now = text(); } catch { now = null; }
                if (string.IsNullOrEmpty(now)) return; // nothing showing for it right now
                var id = ControlId.Structural(key);
                b.AddItem(id, new NodeVtable
                {
                    Announcements = new[] { new NodeAnnouncement(() => { try { return text(); } catch { return null; } }) },
                    Description = art,
                });
                if (canStart && start == null) start = id;
            }
            void BuyButton(OwnableStoreItem item, Func<string> what, Func<string> art)
            {
                Selectable buy = item != null ? item.m_BuyButton : null;
                if (buy == null || !buy.gameObject.activeInHierarchy) return;
                b.AddItem(ControlIdOf(buy), ShopBuy.Vtable(buy, what, art));
            }

            if (pass != null)
            {
                b.BeginStop("pass");
                b.PushContext(open ?? "", Loc.T("role.list"));
                int n = 0;
                foreach (var (line, item) in ShopView.PassLines(pass)) Line("shop:pass:" + n++, line, art: () => Localization.Art.AllPictures(item));
                BuyButton(pass.m_Button, () => open, () => Localization.Art.Of("pic.VIPPassMemeProp"));
                Selectable more = pass.m_LearnMoreButton;
                if (more != null && more.isActiveAndEnabled) b.AddItem(ControlIdOf(more), Vtable(more, null));
                b.PopContext();
            }
            else if (highlights != null)
            {
                b.BeginStop("highlights");
                b.PushContext(open ?? "", Loc.T("role.list"));
                foreach (var s in GameUi.LayoutOrder(highlights.transform, links, c => c.transform))
                {
                    var id = ControlIdOf(s);
                    b.AddItem(id, Vtable(s, null));
                    if (start == null) start = id;
                }
                var sale = highlights.m_PromoDiscountLabel;
                if (sale != null) Line("shop:sale", () => sale.isActiveAndEnabled ? ShopText.Of(sale) : null, canStart: false);
                b.PopContext();
            }
            else if (packs != null)
            {
                b.BeginStop("packs");
                b.PushContext(open ?? "", Loc.T("role.list"));
                var shown = ShopView.Shown(packs);
                if (packs.m_Thumbnails != null)
                    foreach (var thumb in packs.m_Thumbnails)
                    {
                        if (thumb == null || thumb.m_Thumbnail == null || !thumb.m_Thumbnail.isActiveAndEnabled) continue;
                        var id = ControlIdOf(thumb.m_Thumbnail);
                        b.AddItem(id, ShopView.ThumbnailVtable(packs, thumb));
                        if (shown != null && shown.m_PackIAPId == thumb.m_ProductId) start = id; // the pack on show
                        else if (start == null) start = id;
                    }
                b.PopContext();

                if (shown != null)
                {
                    b.BeginStop("pack");
                    b.PushContext(ShopView.PackName(shown) ?? "", Loc.T("role.list"));
                    // "Includes 2 Outfits, 1 Location...": the row of pictures of those, which an owned pack has no buttons for.
                    Line("shop:pack", () => ShopView.PackDetails(ShopView.Shown(packs)), canStart: false,
                         art: () => ShopView.PartPictures(ShopView.Shown(packs)));
                    void Part(EK.PackItemPartView part, string key)
                    {
                        if (part != null) BuyButton(part.m_OwnableStoreItem, () => Loc.T(key), () => Localization.Art.Picture(part));
                    }
                    Part(shown.m_OutfitOneItem, "shop.part.outfit1");
                    Part(shown.m_OutfitTwoItem, "shop.part.outfit2");
                    Part(shown.m_CardBackItem, "shop.part.cardback");
                    Part(shown.m_EmojiItem, "shop.part.emoji");
                    Part(shown.m_LocationItem, "shop.part.location");
                    if (shown.m_FullPackItem != null)
                        BuyButton(shown.m_FullPackItem.m_OwnableStoreItem, () => ShopView.PackName(ShopView.Shown(packs)), () => Localization.Art.Picture(shown.m_FullPackItem));
                    b.PopContext();
                }
            }
            else if (bundles != null && bundles.m_BundleItemView != null)
            {
                var bundle = bundles.m_BundleItemView;
                b.BeginStop("bundle");
                b.PushContext(open ?? "", Loc.T("role.list"));
                int n = 0;
                foreach (var line in ShopView.BundleLines(bundles)) Line("shop:bundle:" + n++, line);
                BuyButton(bundle.m_OwnableStoreItem, () => ShopText.Of(bundle.m_BundleName), () => Localization.Art.AllPictures(bundle));
                b.PopContext();
            }

            if (back != null)
            {
                b.BeginStop("back");
                b.AddItem(ControlIdOf(back), Vtable(back, null));
            }
            if (start != null) b.SetStart(start);
            return true;
        }

        // "Learn More" on the pass: one named list per expansion (its blurb, its cards, each of its decks),
        // then Back. The whole page, not only the part scrolled into view.
        private bool BuildShopLearnMore(GraphBuilder b, Menu menu)
        {
            if (menu.TryCast<MenuVIPLearnMore>() == null) return false;
            ControlId start = null;
            int d = 0;
            foreach (var deck in menu.GetComponentsInChildren<LearnMoreDeckContainer>())
            {
                b.BeginStop("deck:" + d);
                b.PushContext(ShopText.Of(deck.m_DeckName) ?? "", Loc.T("role.list"));
                int n = 0;
                foreach (var (line, picture) in ShopLearnMoreAdapter.DeckLines(deck))
                {
                    var text = line;
                    var shown = picture;
                    string now;
                    try { now = text(); } catch { now = null; }
                    if (string.IsNullOrEmpty(now)) continue;
                    var id = ControlId.Structural("shop:deck:" + d + ":" + n++);
                    b.AddItem(id, new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(() => { try { return text(); } catch { return null; } }) },
                        Description = () => Localization.Art.Picture(shown),
                    });
                    if (start == null) start = id;
                }
                b.PopContext();
                d++;
            }
            if (d == 0) return false; // still filling in: the plain layout until it has

            foreach (var s in menu.GetComponentsInChildren<Selectable>())
                if (s.isActiveAndEnabled && GameUi.IsCloseOrBack(s) && GameUi.OnScreen(s.gameObject))
                {
                    b.BeginStop("back");
                    b.AddItem(ControlIdOf(s), Vtable(s, null));
                    break;
                }
            if (start != null) b.SetStart(start);
            return true;
        }
    }
}
