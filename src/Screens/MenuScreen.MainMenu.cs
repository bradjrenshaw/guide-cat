using System;
using System.Collections.Generic;
using EK.Shop;
using EK.UI.MenuSystem;
using GuideCat.Game;
using GuideCat.Localization;
using GuideCat.UI;
using GuideCat.UI.Graph;
using UnityEngine;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    // The main menu, by the groups it is drawn in: the buttons on the left, Profile in the top right corner,
    // the shop's highlights on the right (the card on show, its Learn More, Shop), and Close.
    //
    // The highlights are a carousel: one card shows at a time, the mouse drags to the others, and it turns by
    // itself every few seconds. So they are one item here, and Left/Right change the card as a drag does.
    public sealed partial class MenuScreen
    {
        private const string HighlightsStop = "highlights";

        private bool BuildMainMenu(GraphBuilder b, Menu menu)
        {
            var main = menu.TryCast<MenuMainMenu>();
            if (main == null) return false;

            var carousel = main.m_ShopCarousel;
            var known = new HashSet<IntPtr>();
            bool Shown(Selectable s) => s != null && s.isActiveAndEnabled && GameUi.OnScreen(s.gameObject);
            void Button(Selectable s, string art = null)
            {
                if (!Shown(s) || !known.Add(s.Pointer)) return;
                var vt = Vtable(s, null);
                if (art != null) vt.Description = () => Art.Of(art);
                b.AddItem(ControlIdOf(s), vt);
            }

            // Anything the menu shows that isn't placed below (a button a game update adds) still gets read.
            var others = new List<Selectable>();
            Selectable profile = null;
            foreach (var s in menu.GetComponentsInChildren<Selectable>())
            {
                if (carousel != null && s.transform.IsChildOf(carousel.transform)) continue;
                if (Is(s, main.m_ButtonPlay) || Is(s, main.m_Leaderboards) || Is(s, main.m_ButtonSettings) || Is(s, main.m_ButtonShop) || Is(s, main.m_ButtonQuit)) continue;
                if (s.TryCast<Scrollbar>() != null) continue;
                if (profile == null && s.gameObject.name == "Button_Bubble") profile = s;
                else others.Add(s);
            }

            b.BeginStop("menu");
            b.PushContext("", Loc.T("role.list"));
            Button(main.m_ButtonPlay, "main.play");
            Button(main.m_Leaderboards, "main.leaderboards");
            Button(main.m_ButtonSettings, "main.settings");
            foreach (var s in others) Button(s);
            b.PopContext();

            b.BeginStop("profile");
            Button(profile, "main.profile");

            b.BeginStop(HighlightsStop);
            b.PushContext(HighlightsName(), Loc.T("role.list"));
            var card = ShownCard(carousel);
            if (card != null)
            {
                b.AddItem(ControlId.Structural("highlights:card"), new NodeVtable
                {
                    Announcements = new[] { new NodeAnnouncement(() => CardName(carousel), kind: AnnouncementKinds.Label) },
                    ControlType = ControlTypes.Carousel,
                    Description = () => CardArt(carousel),
                    HoverSound = () => { var c = ShownCard(carousel); if (c != null) GameUi.Select(c); },
                    // No press of its own: a click on the picture only selects that card. Learn More opens it.
                    OnAdjust = (sign, large) => TurnCard(carousel, sign),
                });
                var more = CardLink(card);
                if (more != null)
                    b.AddItem(ControlId.Structural("highlights:more"), new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(() => LinkText(CardLink(ShownCard(carousel))), kind: AnnouncementKinds.Label) },
                        ControlType = ControlTypes.Button,
                        Description = () => Art.Of("main.learn_more"),
                        HoverSound = () => { var l = CardLink(ShownCard(carousel)); if (l != null) GameUi.Select(l); },
                        OnActivate = () =>
                        {
                            var c = ShownCard(carousel);
                            var l = CardLink(c);
                            if (l == null) return;
                            Activated(c);
                            GameUi.Submit(l);
                        },
                    });
            }
            Button(main.m_ButtonShop, "main.shop");
            b.PopContext();

            b.BeginStop("close");
            Button(main.m_ButtonQuit, "main.close");

            if (Shown(main.m_ButtonPlay)) b.SetStart(ControlIdOf(main.m_ButtonPlay));
            return true;
        }

        private static bool Is(Selectable a, Selectable b) => a != null && b != null && a.Pointer == b.Pointer;

        // While you're in the highlights the card stays put, as it does while the mouse holds it: what Enter
        // opens is what was read. The menu turns the carousel when this timer runs out, and restarts it
        // itself whenever the card changes.
        private void HoldCard()
        {
            var main = _menu != null ? _menu.TryCast<MenuMainMenu>() : null;
            if (main == null || !_announced || ScreenManager.Current != this) return;
            if (Equals(GuideCat.UI.Navigation.FocusedStopKey, HighlightsStop)) main.m_CarouselTimer = main.m_CarouselRotateInterval;
        }

        private static void TurnCard(HighlightsCarousel carousel, int sign)
        {
            int count = CardCount(carousel);
            int index = carousel.m_CurrentIndex + sign;
            if (index >= 0 && index < count) carousel.SelectIndex(index, false, false);
            var name = CardName(carousel);
            Tts.Speak(count > 1 ? name + ", " + Loc.T("nav.position", new { index = carousel.m_CurrentIndex + 1, count }) : name, interrupt: true);
        }

        private static int CardCount(HighlightsCarousel carousel) =>
            carousel != null && carousel.m_OptionsParent != null ? carousel.m_OptionsParent.childCount : 0;

        private static Selectable ShownCard(HighlightsCarousel carousel)
        {
            if (carousel == null || !carousel.isActiveAndEnabled) return null;
            int i = carousel.m_CurrentIndex;
            return i >= 0 && i < CardCount(carousel) ? carousel.m_OptionsParent.GetChild(i).GetComponentInChildren<Selectable>() : null;
        }

        private static string CardName(HighlightsCarousel carousel)
        {
            var card = ShownCard(carousel);
            return card != null ? GameUi.Label(card) : null;
        }

        // By product, so a card the shop puts on later has no description rather than another card's.
        private static string CardArt(HighlightsCarousel carousel)
        {
            var link = ShownCard(carousel)?.GetComponentInParent<ShopHyperlink>();
            return link != null ? Art.Of("highlight." + link.m_ProductId) : null;
        }

        private static Selectable CardLink(Selectable card)
        {
            var link = card != null ? card.GetComponentInParent<ShopHyperlink>() : null;
            Selectable s = link != null ? link.m_LearnMoreButton : null;
            return s != null && s.isActiveAndEnabled && !Is(s, card) ? s : null;
        }

        private static string LinkText(Selectable link)
        {
            var t = link != null ? link.GetComponentInChildren<TMPro.TMP_Text>() : null;
            return t != null ? GameUi.Clean(t.text) : null;
        }

        // The game's own name for these cards: the shop's Highlights tab.
        private static string HighlightsName()
        {
            try { return GameUi.Clean(I2.Loc.LocalizationManager.GetTranslation("Shop/Tab/Highlights")) ?? ""; }
            catch { return ""; }
        }
    }
}
