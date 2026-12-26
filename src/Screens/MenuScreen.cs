using System;
using System.Collections.Generic;
using EK.UI.MenuSystem;
using GuideCat.Game;
using GuideCat.UI;
using GuideCat.UI.Graph;
using UnityEngine;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    /// <summary>
    /// The generic screen for one of the game's menus (any <see cref="Menu"/> subclass: main menu, game
    /// mode select, deck select, lobby, settings, popups). One instance per menu TYPE, created the first
    /// time that type is seen (<see cref="Sync"/>). A root menu screen is active while its type is the
    /// MenuManager's active root menu; an overlay screen (popups) while it's the current overlay, on a
    /// higher layer, so closing the popup returns focus to where you were in the menu underneath.
    ///
    /// The graph is declared fresh every render from the live menu (immediate mode): every reachable
    /// control (active, on screen, inside this menu) in reading order, rows of side-by-side controls
    /// becoming left/right rows. Nothing is declared while the menu doesn't accept input (mid-transition),
    /// so the navigator idles instead of letting the player act on a menu the game itself is ignoring.
    /// Read-only text (popup bodies, descriptions) forms a second Tab stop. Specific menus (lobby, deck
    /// select) can grow their own screens later; this is the floor every menu gets.
    /// </summary>
    public sealed partial class MenuScreen : Screen
    {
        private readonly string _type; // native class full name
        private readonly bool _overlay;
        private readonly bool _bubble; // a Bubble (social / account) view rather than a game Menu
        private Menu _menu; // the live instance while active (null for Bubble views)
        private Component _root; // what's searched for controls and text: the menu, or the Bubble view

        private MenuScreen(string type, bool overlay, bool bubble = false)
        {
            _type = type;
            _overlay = overlay;
            _bubble = bubble;
        }

        /// <summary>The game swaps menus rather than stacking them (Deck Info replaces the lobby, Back brings
        /// it back), so keep the navigation state: returning lands where you were, not on the default.</summary>
        // Popups open fresh (not back on the Close you left by). So does the shop: it always opens on its
        // Highlights tab, so the place you left (another tab's item, or Back) isn't there to return to.
        public override bool KeepStateOnPop => !_overlay && !_bubble && _type != "EK.Shop.MenuShop";

        public override string Key => (_bubble ? "bubble." : _overlay ? "overlay." : "menu.") + _type;
        public override int Layer => _bubble ? 30 : _overlay ? 20 : 0;

        // ---- registration ----

        private static readonly Dictionary<string, MenuScreen> _screens = new Dictionary<string, MenuScreen>();

        /// <summary>Make sure a screen exists for the current root menu and overlay types. Ticked before
        /// the ScreenManager polls.</summary>
        public static void Sync()
        {
            Ensure(GameUi.ActiveRoot(), overlay: false);
            Ensure(GameUi.Overlay(), overlay: true);
            EnsureBubble(BubbleView());
        }

        // ---- Bubble ----
        // Bubble (the social / account layer: sign-in, friends, invites, chat) is its own UI, outside the
        // MenuManager: HubViewManager's containers hold one view per screen (WelcomeUI, ProfileUI, ...).
        // The topmost view with visible controls is the screen; it sits above every game menu.
        private static readonly string[] BubbleContainers = { "SafeFullScreenOverlay", "FullScreenOverlay", "SafeArea" };
        private static GameObject _hub;

        public static Component BubbleView()
        {
            if (_hub == null) _hub = GameObject.Find("HubViewManager");
            if (_hub == null || !_hub.activeInHierarchy) return null;
            foreach (var name in BubbleContainers)
            {
                var c = _hub.transform.Find(name);
                if (c == null || !c.gameObject.activeInHierarchy) continue;
                for (int i = c.childCount - 1; i >= 0; i--)
                {
                    var v = c.GetChild(i);
                    if (!v.gameObject.activeInHierarchy) continue;
                    bool visible = false;
                    foreach (var sel in v.GetComponentsInChildren<Selectable>())
                        if (sel.isActiveAndEnabled && sel.IsInteractable() && GameUi.OnScreen(sel.gameObject)) { visible = true; break; }
                    if (!visible) continue;
                    // The view's own component names it (WelcomeUI, ProfileUI); else its object name.
                    foreach (var comp in v.GetComponents<Component>())
                    {
                        var n = comp.GetIl2CppType().Name;
                        if (n.EndsWith("UI") || n.EndsWith("Popup") || n.EndsWith("Panel")) return comp;
                    }
                    return v;
                }
            }
            return null;
        }

        private static string BubbleType(Component view) => view.GetIl2CppType().Name == "Transform" || view.GetIl2CppType().Name == "RectTransform"
            ? view.gameObject.name.Replace("(Clone)", "") : view.GetIl2CppType().FullName;

        private static void EnsureBubble(Component view)
        {
            if (view == null) return;
            string key = "bubble." + BubbleType(view);
            if (_screens.ContainsKey(key)) return;
            var screen = new MenuScreen(BubbleType(view), overlay: true, bubble: true);
            _screens[key] = screen;
            ScreenManager.Register(screen);
            Main.Log?.Log("[menus] new screen " + screen.Key);
        }

        public static void Reset() => _screens.Clear();

        private static void Ensure(Menu menu, bool overlay)
        {
            if (menu == null) return;
            var type = TypeName(menu);
            string key = (overlay ? "overlay." : "menu.") + type;
            if (_screens.ContainsKey(key)) return;
            var screen = new MenuScreen(type, overlay);
            _screens[key] = screen;
            ScreenManager.Register(screen);
            Main.Log?.Log("[menus] new screen " + screen.Key);
        }

        // The menu's NATIVE class (the interop proxy we get back is typed by the declared return type, Menu).
        private static string TypeName(Menu menu) => menu.GetIl2CppType().FullName;

        private Menu Live()
        {
            var menu = _overlay ? GameUi.Overlay() : GameUi.ActiveRoot();
            if (menu == null) return null;
            return TypeName(menu) == _type ? menu : null;
        }

        public override bool IsActive()
        {
            if (_bubble)
            {
                var v = BubbleView();
                _root = v != null && BubbleType(v) == _type ? v : null;
                _menu = null;
                return _root != null;
            }
            _menu = Live();
            _root = _menu;
            return _menu != null;
        }

        public override string ScreenName => _root != null ? Title(_root) : null;

        // Pictures are named by the game's own names: "screen.<menu class>", "<menu class>.<control's object>".
        public override string Description
        {
            get
            {
                if (_bubble) return Localization.Art.Of("screen.bubble." + _type.Substring(_type.LastIndexOf('.') + 1));
                if (_menu == null) return null;
                var name = "screen." + _menu.GetIl2CppType().Name;
                var art = Localization.Art.Of(name);
                // The open page of the shop and the leaderboards, by the game's name for it.
                foreach (var path in new[] { "Tabs", "Tabs/TabContent" })
                {
                    var pages = art != null ? _menu.transform.Find(path) : null;
                    for (int i = 0; pages != null && i < pages.childCount; i++)
                    {
                        var page = pages.GetChild(i);
                        var text = page.gameObject.activeInHierarchy ? Localization.Art.Of(name + "." + page.gameObject.name) : null;
                        if (text != null) art += " " + text;
                    }
                }
                // The lobby stands in front of the table you'll play on, whichever that is.
                var lobby = _menu.TryCast<MenuLobby>();
                var table = lobby?.m_GameContext?.GameData?.LocationId;
                if (art != null && table != null) return art + Localization.Art.Of("location." + table);
                // The rules are told in pictures, a few on each page; a popup without a text of its own has
                // at most the picture it shows.
                if (art != null && _menu.TryCast<MenuSettings>() == null) return art;
                var pictures = Localization.Art.PicturesIn(_menu, i => i.GetComponentInParent<Selectable>() == null && GameUi.OnScreen(i.gameObject, scrollReachable: false));
                if (art != null) pictures.Insert(0, art);
                return pictures.Count > 0 ? string.Join(" ", pictures) : null;
            }
        }

        private Func<string> ControlArt(Selectable s)
        {
            var menu = _menu;
            return () =>
            {
                var own = menu == null ? null : Localization.Art.Of(menu.GetIl2CppType().Name + "." + s.gameObject.name);
                if (own != null) return own;
                // A shop advert's button stands for its whole card.
                var advert = s.GetComponentInParent<EK.Shop.ShopHyperlink>();
                if (advert != null) return Localization.Art.Of("highlight." + advert.m_ProductId) ?? Localization.Art.Picture(advert);
                return Localization.Art.Picture(s);
            };
        }

        public override List<string> GetHelpMessages()
        {
            var lines = new List<string>();
            if (IsChat(_root)) lines.Add(Loc.T("help.chat"));
            return lines;
        }

        // The announcement waits for the menu to be ready: on focus the game is usually still fading it in
        // (its title isn't visible yet). OnUpdate runs before the navigator lands focus each frame, so the
        // name is spoken just ahead of the first control, on the frame the controls appear.
        private bool _announced;

        private string _settingsTab; // Settings: the tab open at the last build
        private IntPtr _defaultStart; // the game's default-selected object for this showing

        public override void OnFocus()
        {
            _announced = false;
            _defaultStart = IntPtr.Zero;
            _settingsTab = null;
            _readySince = -1;
            _hubPage = _hubParentPage = IntPtr.Zero; // Bubble's panel is shown again, not re-created
            _hubReturnStop = null;
        }

        // A menu is READY a few frames after it starts accepting input: popups fade/slide in and their
        // controls appear over several frames, so declaring on the first accepting frame landed focus on
        // whatever existed first (Close) and then jumped. Waiting lets the game's default control exist.
        private const int SettleFrames = 8;
        private int _readySince = -1;

        private bool Ready()
        {
            if (_root == null) return false;
            // The season-end popup shows (and takes clicks) without the game ever marking it focused.
            bool accepting = _bubble || _menu.CanAcceptInput() || _menu.TryCast<MenuTitleScreen>() != null
                             || _menu.TryCast<EK.SeasonEndPopup>() != null;
            if (!accepting) { _readySince = -1; return false; }
            if (_readySince < 0) _readySince = Time.frameCount;
            return Time.frameCount - _readySince >= SettleFrames;
        }

        private ControlId _lastFocused;

        public override void OnUpdate()
        {
            if (ScreenManager.Current == this && _announced)
            {
                var id = GuideCat.UI.Navigation.FocusedNodeId;
                if (id != null) _lastFocused = id;
            }
            if (_menu != null && _announced) { try { MenuAdapters.For(_menu)?.Tick(_menu); } catch { } }
            TrackEditing();
            TrackNotices();
            TrackChat();
            AutoEditChat();
            TrackDropdown();
            HoldCard();
            if (_announced || !Ready()) return;
            _announced = true;
            try
            {
                var def = _menu != null ? _menu._GetDefaultSelectedGameObject() : null;
                _defaultStart = def != null ? def.Pointer : IntPtr.Zero;
                // Some popups default to their Close button (main-menu settings): landing there makes a
                // reflexive Enter close the popup. Prefer the first real control then.
                var defSel = def != null ? def.GetComponent<Selectable>() : null;
                if (defSel != null && GameUi.IsCloseOrBack(defSel)) _defaultStart = IntPtr.Zero;
            }
            catch { _defaultStart = IntPtr.Zero; }
            // Bubble's tabbed panel: its landing (named list, control) says it all; no title or text dump.
            if (_bubble && _root.GetIl2CppType().Name == "HubMainMenuUI") return;
            var title = Title(_root);
            if (string.IsNullOrEmpty(title) && Time.frameCount - _lastActivatedFrame < 600) title = _lastActivated;
            if (!string.IsNullOrEmpty(title)) Tts.Speak(title);
            // Popups: read the message too (the tutorial prompt asks its question in body text). Only
            // popups: the settings overlay is a page of controls, not a message.
            // (A friend request's preview reads its name and message as its first items instead.)
            if ((_type.Contains("Popup") || _bubble) && !HasActive(_root, "PreviewFriendRequestPopup") && !IsChat(_root) && _root.gameObject.name != "FriendInfoUI.Panel" && (_menu == null || _menu.TryCast<EK.SeasonEndPopup>() == null))
            {
                var lines = _menu != null ? MenuAdapters.For(_menu)?.TextLines(_menu) : null;
                string body;
                if (lines != null)
                {
                    var parts = new List<string>();
                    foreach (var l in lines)
                    {
                        string v;
                        try { v = l(); } catch { v = null; }
                        if (!string.IsNullOrEmpty(v) && v != title) parts.Add(v);
                    }
                    body = string.Join(". ", parts);
                }
                else body = BodyText(_root, title);
                if (!string.IsNullOrEmpty(body)) Tts.Speak(body);
            }
        }

        public override IEnumerable<ElementAction> GetActions()
        {
            yield return new ElementAction(ActionIds.Back, Message.Localized("ui", "action.back"), _ => Back());
        }

        // Escape = the game's own back handling for this menu (popups close, menus pop), gated like input.
        private void Back()
        {
            if (_plainOpen != null) { ClosePlainDropdown(); return; }
            if (_bubble)
            {
                // Bubble views have no back handler of ours to call: press their own Back / Close button.
                if (_root == null) return;
                foreach (var sel in _root.GetComponentsInChildren<Selectable>())
                {
                    if (!sel.isActiveAndEnabled || !sel.IsInteractable()) continue;
                    var n = sel.gameObject.name.ToLowerInvariant();
                    if (n.Contains("back") || n.Contains("close")) { GameUi.Submit(sel); return; }
                }
                // No back of its own (privacy consent): Bubble's global Back on its main panel.
                var hubBack = _hub != null ? _hub.transform.Find("SafeArea/HubMainMenu(Clone)/Panel/Safezone/BackButton") : null;
                var hb = hubBack != null ? hubBack.GetComponent<Selectable>() : null;
                if (hb != null && hb.isActiveAndEnabled && hb.IsInteractable()) GameUi.Submit(hb);
                return;
            }
            if (_menu == null || !_menu.CanAcceptInput()) return;
            var open = OpenDropdown(_menu);
            if (open != null) { open.Hide(); return; } // close the list, keep the value
            if (MenuAdapters.For(_menu)?.Back(_menu) == true) return;
            _menu.OnBackPressed();
        }

        // ---- graph ----

        public override void Build(GraphBuilder b)
        {
            var menu = _menu;
            var root = _root;
            // Menu.CanAcceptInput = no global input block && this is the active entry && m_IsFocused
            // (decompiled). The title screen never takes menu focus (its full-screen start button isn't
            // gated on it), so it's exempt; every other menu idles while the game ignores it, and for a
            // few frames after (Ready) while it settles.
            if (!Ready()) return;

            var open = OpenDropdown(root);
            if (open != null) { BuildDropdown(b, open); return; }
            if (_plainOpen != null)
            {
                if (_plainOpen.isActiveAndEnabled) { BuildPlainDropdown(b, _plainOpen); return; }
                _plainOpen = null;
            }
            if (_bubble && BuildHub(b, root)) return;
            if (menu != null && BuildLeaderboards(b, menu)) return;
            if (menu != null && BuildSeasonEnd(b, menu)) return;
            if (menu != null && BuildMainMenu(b, menu)) return;
            if (menu != null && BuildShop(b, menu)) return;
            if (menu != null && BuildShopLearnMore(b, menu)) return;
            if (_bubble && BuildRequestPopup(b, root)) return;
            if (_bubble && BuildChat(b, root)) return;
            if (_bubble && BuildFriendInfo(b, root)) return;

            var controls = new List<Selectable>();
            var rects = new Dictionary<IntPtr, Rect>();
            foreach (var s in root.GetComponentsInChildren<Selectable>())
            {
                if (!s.isActiveAndEnabled || s.TryCast<Scrollbar>() != null) continue;
                if (!GameUi.OnScreen(s.gameObject)) continue;
                var r = GameUi.ScreenRect(s.gameObject);
                if (!r.HasValue) continue;
                controls.Add(s);
                rects[s.Pointer] = r.Value;
            }

            // Nested controls. A card's own shop-link "Learn More" goes where the card goes: drop it, the card
            // represents both. Any other control inside a control (an "i" on a deck card) is named with its
            // container's label ("Info, Exploding Kittens"), so it never reads as a bare generic caption.
            controls.RemoveAll(c => GameUi.IsCardsOwnLink(c));
            // An inner control that only lends its name to the button around it (a pack thumbnail's
            // picture): the outer button is the item.
            controls.RemoveAll(c =>
            {
                var outer = GameUi.Container(c);
                if (outer == null || !controls.Exists(o => o.Pointer == outer.Pointer)) return false;
                string lo = GameUi.Label(outer), li = GameUi.Label(c);
                // Same name, or the outer's name already says it (the avatar's pencil inside "Edit avatar").
                return lo == li || (lo != null && li != null && lo.ToLowerInvariant().Contains(li.ToLowerInvariant()));
            });

            // Menu-specific knowledge (card names, composed details): see IMenuAdapter.
            var adapter = menu != null ? MenuAdapters.For(menu) : null;
            _adapter = adapter;
            var overrides = new Dictionary<IntPtr, NodeVtable>();
            if (adapter != null)
            {
                adapter.Adjust(menu, controls, overrides);
                foreach (var c in controls)
                    if (!rects.ContainsKey(c.Pointer))
                    {
                        var r = GameUi.ScreenRect(c.gameObject);
                        rects[c.Pointer] = r ?? new Rect(0, 0, 0, 0);
                    }
            }

            // List selectors (Language: English, with previous/next arrows) are ONE control: anchor it on
            // the previous button (for order and identity) and drop the next button.
            var selectors = new Dictionary<IntPtr, EK.UI.MGSListSelector>();
            var nextButtons = new HashSet<IntPtr>();
            foreach (var sel in root.GetComponentsInChildren<EK.UI.MGSListSelector>())
            {
                if (sel.buttonSelectPrevious == null || sel.buttonSelectNext == null) continue;
                selectors[sel.buttonSelectPrevious.Pointer] = sel;
                nextButtons.Add(sel.buttonSelectNext.Pointer);
            }
            controls.RemoveAll(c => nextButtons.Contains(c.Pointer));

            // Paged views (the rulebook): the page dots and arrows are ONE control, anchored on the first
            // reachable piece of it; the rest are dropped.
            var pagers = new Dictionary<IntPtr, EK.UI.EZPaging>();
            var pagerParts = new HashSet<IntPtr>();
            foreach (var paging in root.GetComponentsInChildren<EK.UI.EZPaging>())
            {
                var parts = new List<Selectable>();
                if (paging.m_Toggles != null)
                    foreach (var t in paging.m_Toggles) if (t != null) parts.Add(t.TryCast<Selectable>());
                if (paging.m_PageLeftButton != null) parts.Add(paging.m_PageLeftButton);
                if (paging.m_PageRightButton != null) parts.Add(paging.m_PageRightButton);
                Selectable anchor = null;
                foreach (var c in controls)
                    foreach (var part in parts)
                        if (part != null && part.Pointer == c.Pointer)
                        {
                            if (anchor == null) anchor = c;
                            pagerParts.Add(c.Pointer);
                        }
                if (anchor == null) continue;
                pagerParts.Remove(anchor.Pointer);
                pagers[anchor.Pointer] = paging;
            }
            controls.RemoveAll(c => pagerParts.Contains(c.Pointer));
            var context = new Dictionary<IntPtr, Selectable>();
            foreach (var c in controls)
            {
                var outer = GameUi.Container(c);
                if (outer != null) context[c.Pointer] = outer;
            }

            // Settings (main menu and in game): the tab row is the first stop and Close the last, as in the
            // shop. Close leaves the list before focus is placed, so reopening never lands on it.
            bool settings = menu != null && menu.TryCast<MenuSettings>() != null;
            Selectable settingsClose = settings ? controls.Find(c => GameUi.IsCloseOrBack(c)) : null;
            if (settingsClose != null) controls.RemoveAll(c => c.Pointer == settingsClose.Pointer);

            // Land where the game's own controller navigation starts on this menu (asked once per
            // showing, in OnUpdate; some menus throw from it, which just means "no preference").
            var adapterStart = adapter?.Start(menu, controls);
            // Back from something this menu opened (Bubble from Profile): return to the control you left on.
            Selectable resume = null;
            if (_lastFocused != null)
                foreach (var c in controls) if (ControlIdOf(c).Equals(_lastFocused)) { resume = c; break; }
            if (adapterStart != null) b.SetStart(ControlId.Referenced(adapterStart, IdOf(adapterStart)));
            else if (resume != null) b.SetStart(ControlIdOf(resume));
            else if (settings)
            {
                // The game's own default here is Close on one showing and a slider on the next.
                var tab = controls.Find(c => GameUi.IsSelectedTab(c));
                if (tab != null) b.SetStart(ControlIdOf(tab));
            }
            else if (_defaultStart != IntPtr.Zero)
            {
                foreach (var c in controls)
                    if (c.gameObject.Pointer == _defaultStart) { b.SetStart(ControlId.Referenced(c, IdOf(c))); break; }
            }
            else if (_bubble)
            {
                // Bubble has no default selection we can ask for: the first control that isn't Back / Close.
                foreach (var first in GameUi.LayoutOrder(root.transform, controls, x => x.transform))
                    if (!GameUi.IsCloseOrBack(first)) { b.SetStart(ControlId.Referenced(first, IdOf(first))); break; }
            }

            float band = UnityEngine.Screen.height * 0.03f;
            string settingsPage = null; // the open tab's name, which labels its list of settings
            var legal = new List<Selectable>(); // Terms of Use and Privacy Policy (General, from the main menu)
            if (settings)
            {
                var tabs = controls.FindAll(c => GameUi.Kind(c) == ControlKind.Tab);
                tabs.Sort((p, q) => rects[p.Pointer].center.x.CompareTo(rects[q.Pointer].center.x));
                controls.RemoveAll(c => GameUi.Kind(c) == ControlKind.Tab);
                if (tabs.Count > 0)
                {
                    b.BeginStop("tabs");
                    b.PushContext(Loc.T("shop.tabs"), Loc.T("role.row"));
                    b.StartRow();
                    foreach (var t in tabs) b.AddItem(ControlIdOf(t), Vtable(t, null));
                    b.EndRow();
                    b.PopContext();
                }
                var openTab = tabs.Find(t => GameUi.IsSelectedTab(t));
                if (openTab != null)
                {
                    settingsPage = GameUi.Label(openTab);
                    // Another tab was opened: its lists start at the top, wherever you were in them before.
                    var name = openTab.gameObject.name;
                    if (_settingsTab != null && _settingsTab != name) GuideCat.UI.Navigation.ForgetStops("tabs");
                    _settingsTab = name;
                }
                legal = controls.FindAll(c => c.gameObject.name == "BtnTOS" || c.gameObject.name == "BtnPP");
                legal.Sort((p, q) => rects[p.Pointer].center.x.CompareTo(rects[q.Pointer].center.x));
                controls.RemoveAll(c => legal.Exists(l => l.Pointer == c.Pointer));
            }
            b.BeginStop("controls");
            // "Graphics, list": closed before the next stop, which on the Rules tab is after the page's text.
            bool inPage = !string.IsNullOrEmpty(settingsPage);
            if (inPage) b.PushContext(settingsPage, Loc.T("role.list"));
            void ClosePage() { if (inPage) { b.PopContext(); inPage = false; } }
            var layoutRows = new List<List<Selectable>>(GameUi.HierarchyRows(GameUi.LayoutOrder(root.transform, controls, s => s.transform), s => rects[s.Pointer], s => s.transform, band));
            bool vertical = false;
            try { vertical = adapter != null && adapter.Vertical(menu); } catch { }
            if (vertical)
            {
                var flat = new List<List<Selectable>>();
                foreach (var r in layoutRows) foreach (var s in r) flat.Add(new List<Selectable> { s });
                layoutRows = flat;
            }
            bool backLast = false;
            try { backLast = adapter != null && adapter.BackLast(menu); } catch { }
            if (backLast && !_bubble)
            {
                var backRows = layoutRows.FindAll(r => r.TrueForAll(GameUi.IsCloseOrBack));
                layoutRows.RemoveAll(r => r.TrueForAll(GameUi.IsCloseOrBack));
                layoutRows.AddRange(backRows);
            }
            if (_bubble)
            {
                // Bubble: the message, then its actions, with Back / Close at the end of the list.
                var backRows = layoutRows.FindAll(r => r.TrueForAll(GameUi.IsCloseOrBack));
                layoutRows.RemoveAll(r => r.TrueForAll(GameUi.IsCloseOrBack));
                layoutRows.AddRange(backRows);
                EmitTexts(sameStop: true);
                EmitLinks(b, root);
            }
            // Adapter-named rows ("Bill (AI)": Customize, Remove): gathered from wherever layout put them,
            // emitted together where the first of them falls.
            var groups = new Dictionary<string, List<Selectable>>();
            var groupLabels = new Dictionary<string, Func<string>>();
            var groupOf = new Dictionary<IntPtr, string>();
            if (adapter != null)
                foreach (var row in layoutRows)
                    foreach (var s in row)
                    {
                        RowGroup g = null;
                        try { g = adapter.GroupOf(s); } catch { }
                        if (g == null) continue;
                        if (!groups.TryGetValue(g.Key, out var members)) { groups[g.Key] = members = new List<Selectable>(); groupLabels[g.Key] = g.Label; }
                        members.Add(s);
                        groupOf[s.Pointer] = g.Key;
                    }
            var orderOf = new Dictionary<IntPtr, int>();
            if (adapter != null)
                foreach (var kv in groups)
                {
                    foreach (var s in kv.Value) { try { orderOf[s.Pointer] = adapter.GroupOf(s)?.Order ?? 0; } catch { orderOf[s.Pointer] = 0; } }
                    var stable = new List<Selectable>(kv.Value);
                    kv.Value.Sort((x, y) => { int c = orderOf[x.Pointer].CompareTo(orderOf[y.Pointer]); return c != 0 ? c : stable.IndexOf(x).CompareTo(stable.IndexOf(y)); });
                }
            var emittedGroups = new HashSet<string>();
            foreach (var layoutRow in layoutRows)
            {
                var row = new List<Selectable>();
                foreach (var s in layoutRow)
                {
                    if (!groupOf.TryGetValue(s.Pointer, out var key)) { row.Add(s); continue; }
                    if (!emittedGroups.Add(key)) continue;
                    // Flush what precedes it, then the named row.
                    EmitRow(b, row, selectors, pagers, overrides, context);
                    row.Clear();
                    string label;
                    try { label = groupLabels[key]?.Invoke(); } catch { label = null; }
                    b.PushContext(label ?? "", Loc.T("role.row"));
                    EmitRow(b, groups[key], selectors, pagers, overrides, context, forceRow: true);
                    b.PopContext();
                }
                EmitRow(b, row, selectors, pagers, overrides, context);
            }

            // Read-only text (see below). Bubble views read as one list: their message first, then the
            // controls (Back / Close last); everywhere else the text is its own Tab stop after the controls.
            void EmitTexts(bool sameStop)
            {
                var composed = adapter?.TextLines(menu);
                if (composed != null)
                {
                    b.BeginStop("text");
                    int n = 0;
                    foreach (var line in composed)
                    {
                        string now;
                        try { now = line(); } catch { now = null; }
                        if (string.IsNullOrEmpty(now)) continue; // a hidden variant, a missing value
                        var get = line;
                        b.AddItem(ControlId.Structural("line:" + n++), new NodeVtable
                        {
                            Announcements = new[] { new NodeAnnouncement(() => { try { return get(); } catch { return null; } }, kind: AnnouncementKinds.Label) },
                            ControlType = ControlTypes.Text,
                        });
                    }
                    return;
                }

                // Read-only text: popup bodies, descriptions, headings. Text that's a control's own caption or
                // a control's label (a slider's "SFX" title) is already spoken with the control.
                var texts = new List<TMPro.TMP_Text>();
                var trects = new Dictionary<IntPtr, Rect>();
                var labels = new HashSet<string>();
                foreach (var s in controls) { var l = GameUi.Label(s); if (l != null) labels.Add(l); }
                // Names the adapter gave its controls (a seat's player name) are spoken with them too.
                foreach (var kv in overrides)
                {
                    try { var l = kv.Value.Announcements[0].Text?.Invoke(); if (!string.IsNullOrEmpty(l)) labels.Add(l); } catch { }
                }
                // The heading's pieces ("Play with Yourself", "Exploding Kittens") are spoken as the screen name.
                var screenTitle = Title(root) ?? "";
                foreach (var t in root.GetComponentsInChildren<TMPro.TMP_Text>())
                {
                    if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(GameUi.Clean(t.text))) continue;
                    if (GameUi.OwnerOf(t.transform) != null) continue;
                    if (labels.Contains(GameUi.Clean(t.text))) continue;
                    if (adapter != null && adapter.HidesText(t)) continue;
                    if (screenTitle.Length > 0 && screenTitle.Contains(GameUi.Clean(t.text))) continue;
                    if (LabelsAControl(t) || t.GetComponentInParent<EK.UI.MGSListSelector>() != null) continue; // spoken with its control
                    if (t.GetComponent<EK.NavBarSection>() != null) continue; // a section tab, its own node
                    if (settings && IsBuildNumber(t)) continue; // in the list after the tab's own
                    if (!GameUi.OnScreen(t.gameObject, scrollReachable: false)) continue;
                    var r = GameUi.ScreenRect(t.gameObject);
                    if (!r.HasValue) continue;
                    texts.Add(t);
                    trects[t.Pointer] = r.Value;
                }
                if (texts.Count > 0)
                {
                    string lastText = null;
                    // A paged menu (the rulebook): the page's text belongs right under its tabs and page
                    // selector, in the same stop, not a Tab away.
                    // Grouped as "Page", so its lines count within the page ("1 of 4") rather than the column.
                    bool paged = pagers.Count > 0;
                    if (paged) b.PushContext(Loc.T("menu.page_text"));
                    else if (!sameStop) { ClosePage(); b.BeginStop("text"); }
                    var ordered = new List<TMPro.TMP_Text>();
                    foreach (var row in GameUi.HierarchyRows(GameUi.LayoutOrder(root.transform, texts, t => t.transform), t => trects[t.Pointer], t => t.transform, band))
                        ordered.AddRange(row);
                    for (int i = 0; i < ordered.Count; i++)
                    {
                        var text = ordered[i];
                        var clean = GameUi.Clean(text.text);
                        if (clean == lastText) continue; // two text objects showing one heading
                        lastText = clean;
                        // "Players:" + "2-5" is one line: "Players: 2-5". So is a sentence the game typesets across
                        // pieces (the rulebook's "In the deck of cards are some" + big "exploding kittens"): a
                        // piece without closing punctuation runs on into a following piece that starts lowercase.
                        // And a table row (a leaderboard entry: "1", "Karen", "6548") is one line.
                        var parts = new List<TMPro.TMP_Text> { text };
                        bool row = false;
                        var rowOf = RowContainer(text);
                        if (rowOf != null)
                        {
                            row = true;
                            while (i + 1 < ordered.Count && RowContainer(ordered[i + 1]) == rowOf) parts.Add(ordered[++i]);
                        }
                        else if (clean.EndsWith(":") && i + 1 < ordered.Count) parts.Add(ordered[++i]);
                        else
                            while (i + 1 < ordered.Count && RunsOn(GameUi.Clean(parts[parts.Count - 1].text), GameUi.Clean(ordered[i + 1].text)))
                                parts.Add(ordered[++i]);
                        var pieces = parts;
                        var sep = row ? ", " : " ";
                        b.AddItem(ControlId.Referenced(text, "text:" + PathOf(text.transform)), new NodeVtable
                        {
                            Announcements = new[] { new NodeAnnouncement(() => JoinPieces(pieces, sep), kind: AnnouncementKinds.Label) },
                            ControlType = ControlTypes.Text,
                        });
                    }
                    if (paged) b.PopContext();
                }
            }

            if (!_bubble) EmitTexts(sameStop: false);
            ClosePage();
            if (settings)
            {
                // The foot of the popup, the same on every tab: the legal buttons where they show, then the
                // build number.
                TMPro.TMP_Text build = null;
                foreach (var t in root.GetComponentsInChildren<TMPro.TMP_Text>())
                    if (t.isActiveAndEnabled && IsBuildNumber(t) && GameUi.OnScreen(t.gameObject, scrollReachable: false)) { build = t; break; }
                if (legal.Count > 0 || build != null)
                {
                    b.BeginStop("info");
                    b.PushContext("", Loc.T("role.list"));
                    foreach (var s in legal) b.AddItem(ControlIdOf(s), Vtable(s, null));
                    if (build != null)
                        b.AddLabel(ControlId.Referenced(build, "text:" + PathOf(build.transform)), () => GameUi.Clean(build.text));
                    b.PopContext();
                }
            }
            if (settingsClose != null)
            {
                b.BeginStop("close");
                b.AddItem(ControlIdOf(settingsClose), Vtable(settingsClose, null));
            }
        }

        private static bool IsBuildNumber(TMPro.TMP_Text t) => t.gameObject.name == "Changelist"; // Settings, bottom right

        // One layout row of controls (a row node when it holds several, or always for a named row).
        private void EmitRow(GraphBuilder b, List<Selectable> row, Dictionary<IntPtr, EK.UI.MGSListSelector> selectors,
            Dictionary<IntPtr, EK.UI.EZPaging> pagers, Dictionary<IntPtr, NodeVtable> overrides, Dictionary<IntPtr, Selectable> context,
            bool forceRow = false)
        {
            if (row.Count == 0) return;
            bool asRow = row.Count > 1 || forceRow;
            if (asRow) b.StartRow();
            foreach (var s in row)
            {
                if (selectors.TryGetValue(s.Pointer, out var sel))
                    b.AddItem(ControlId.Referenced(sel, "sel:" + IdOf(s)), SelectorVtable(sel));
                else if (pagers.TryGetValue(s.Pointer, out var pager))
                {
                    var sections = GameUi.Sections(pager);
                    if (sections.Count > 1)
                    {
                        b.StartRow();
                        foreach (var nb in sections)
                            b.AddItem(ControlId.Referenced(nb, "section:" + nb.m_Index + ":" + IdOf(s)), SectionVtable(nb));
                        b.EndRow();
                    }
                    b.AddItem(ControlId.Referenced(pager, "pages:" + IdOf(s)), PagerVtable(pager, s));
                }
                else if (overrides.TryGetValue(s.Pointer, out var custom))
                {
                    custom.Description ??= ControlArt(s);
                    b.AddItem(ControlId.Referenced(s, IdOf(s)), custom);
                }
                else
                {
                    var vt = Vtable(s, context.TryGetValue(s.Pointer, out var card) ? card : null);
                    b.AddItem(ControlId.Referenced(s, IdOf(s)), vt);
                }
            }
            if (asRow) b.EndRow();
        }

        // Links inside text ("I have read the <link=Privacy Policy>Privacy Policy</link>"): Bubble's texts
        // carry a TMProURLHandler whose callback takes the link id; each link becomes a button calling it,
        // as a click on the link does.
        private void EmitLinks(GraphBuilder b, Component root)
        {
            foreach (var h in root.GetComponentsInChildren<MGS.Hub.Utils.TMProURLHandler>())
            {
                var t = h.m_Text != null ? h.m_Text : h.GetComponent<TMPro.TMP_Text>();
                if (t == null || !t.isActiveAndEnabled || h.m_OnURLClicked == null) continue;
                t.ForceMeshUpdate();
                var info = t.textInfo;
                if (info == null) continue;
                for (int i = 0; i < info.linkCount; i++)
                {
                    var link = info.linkInfo[i];
                    string id = link.GetLinkID(), label = GameUi.Clean(link.GetLinkText());
                    if (string.IsNullOrEmpty(id)) continue;
                    var handler = h;
                    b.AddItem(ControlId.Structural("link:" + PathOf(t.transform) + ":" + id), new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(() => string.IsNullOrEmpty(label) ? id : label, kind: AnnouncementKinds.Label) },
                        ControlType = ControlTypes.Button,
                        OnActivate = () =>
                        {
                            try { handler.m_OnURLClicked?.Invoke(id); }
                            catch (Exception e) { Main.Log?.Warning("[menus] link: " + e.Message); }
                        },
                    });
                }
            }
        }

        private static bool RunsOn(string a, string next)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(next)) return false;
            char last = a[a.Length - 1];
            if (".!?:;)…\"'”".IndexOf(last) >= 0) return false;
            return char.IsLower(next[0]);
        }

        // The table row a text is a cell of, or null: the parent or grandparent (a rank sits in its own
        // little container) that lays several texts out side by side: a HorizontalLayoutGroup, a
        // "...Entry"/"...Row"/"...Item" component, or a header row of plain labels.
        private static UnityEngine.Transform RowContainer(TMPro.TMP_Text t)
        {
            var c = t.transform.parent;
            for (int up = 0; up < 2 && c != null; up++, c = c.parent)
            {
                int texts = 0;
                foreach (var x in c.GetComponentsInChildren<TMPro.TMP_Text>(false))
                    if (x.isActiveAndEnabled && !string.IsNullOrWhiteSpace(x.text)) texts++;
                if (texts < 2 || texts > 8) continue;
                if (c.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>() != null && up == 0) return c;
                if (c.name.Contains("Header") && up == 0 && c.GetComponent<TMPro.TMP_Text>() == null) return c;
                foreach (var comp in c.GetComponents<UnityEngine.Component>())
                {
                    var n = comp.GetIl2CppType().Name;
                    if (n.EndsWith("Entry") || n.EndsWith("Row") || n.EndsWith("Item")) return c;
                }
            }
            return null;
        }

        private static string JoinPieces(List<TMPro.TMP_Text> parts, string sep = " ")
        {
            var sb = new System.Text.StringBuilder();
            foreach (var p in parts)
            {
                var c = GameUi.Clean(p.text);
                if (string.IsNullOrEmpty(c)) continue;
                if (sb.Length > 0) sb.Append(sb[sb.Length - 1] == ':' ? " " : sep); // "Players: 2-5", not "Players:, 2-5"
                sb.Append(c);
            }
            return sb.ToString();
        }

        // Structural identity: the control's path inside the menu (stable across rebuilds of the same menu).
        private string IdOf(Selectable s)
        {
            var custom = _adapter?.Identity(s);
            return custom != null ? "id:" + custom : "ctl:" + PathOf(s.transform);
        }

        private IMenuAdapter _adapter; // this build's adapter (IdOf consults it)

        // Names alone aren't unique (the lobby's player slots are identically named siblings), so each
        // level carries its sibling index too.
        private string PathOf(Transform t)
        {
            var stop = _root != null ? _root.transform : null;
            var path = t.name + "#" + t.GetSiblingIndex();
            for (var p = t.parent; p != null && (stop == null || p.Pointer != stop.Pointer); p = p.parent)
                path = p.name + "#" + p.GetSiblingIndex() + "/" + path;
            return path;
        }

        private static NodeVtable SelectorVtable(EK.UI.MGSListSelector sel)
        {
            var prev = sel.buttonSelectPrevious;
            Func<string> value = () => GameUi.Clean(sel.textSelectedDisplay != null ? sel.textSelectedDisplay.text : null);
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(() => GameUi.SelectorTitle(sel) ?? Loc.T("value.unlabelled"), kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(value, live: true, kind: AnnouncementKinds.Value),
                },
                ControlType = ControlTypes.Selector,
                HoverSound = () => { GameUi.EnsureVisible(prev.gameObject); GameUi.Select(prev); },
                SearchText = () => GameUi.SelectorTitle(sel),
                // Left/right press the game's own arrows (through the submit path, like a controller).
                OnAdjust = (sign, large) => GameUi.Submit(sign < 0 ? sel.buttonSelectPrevious : sel.buttonSelectNext),
                // Changing it, the position is the value's ("Italian, 4 of 5"); landing on it, its place in the list.
                StateText = () =>
                {
                    var v = value();
                    var pos = GameUi.SelectorPosition(sel);
                    return pos == null ? v : (v == null ? pos : v + ", " + pos);
                },
            };
        }

        // A rulebook section heading: a tab that jumps to its section through the game's own click callback.
        private static NodeVtable SectionVtable(EK.NavBarSection nb)
        {
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(() => nb.m_Label != null ? GameUi.Clean(nb.m_Label.text) : null, kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(() => nb.m_Interactable ? null : Loc.T("state.selected"), live: true, kind: AnnouncementKinds.Selected),
                },
                ControlType = ControlTypes.Tab,
                OnActivate = () =>
                {
                    if (nb.m_Interactable && nb.m_OnClickCallback != null) nb.m_OnClickCallback.Invoke(nb.m_Index);
                },
            };
        }

        private static NodeVtable PagerVtable(EK.UI.EZPaging paging, Selectable anchor)
        {
            Func<string> value = () => GameUi.PageTitle(paging);
            Func<string> position = () =>
            {
                int count = paging.m_Pages != null ? paging.m_Pages.Count : 0;
                return count > 1 ? Loc.T("nav.position", new { index = paging.CurrentPageIndex + 1, count }) : null;
            };
            // Turning the page speaks one live line (page + position) and there is no StateText: the game updates the section heading a frame
            // after the arrow is pressed, so a synchronous readout would name the old section. The live watch
            // speaks the settled value once instead.
            Func<string> both = () =>
            {
                var v = value();
                var pos = position();
                return pos == null ? v : (v == null ? pos : v + ", " + pos);
            };
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(() => Loc.T("label.pages"), kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(value, live: true, kind: AnnouncementKinds.Value) { ChangeText = both },
                },
                ControlType = ControlTypes.Selector,
                HoverSound = () => GameUi.Select(anchor),
                // The game's own arrows (hidden at the ends, where there's nothing to press).
                OnAdjust = (sign, large) =>
                {
                    var btn = sign < 0 ? paging.m_PageLeftButton : paging.m_PageRightButton;
                    if (btn != null && btn.gameObject.activeInHierarchy) GameUi.Submit(btn);
                },
            };
        }

        // The label of the last control activated in any menu, and when: a menu that has no heading of its
        // own (the settings popup) is announced by what opened it ("Settings").
        private static string _lastActivated;
        private static int _lastActivatedFrame = -10000;

        private static void Activated(Selectable s)
        {
            _lastActivated = GameUi.Label(s);
            _lastActivatedFrame = Time.frameCount;
        }

        private NodeVtable Vtable(Selectable s, Selectable card)
        {
            var kind = GameUi.Kind(s);
            var parts = new List<NodeAnnouncement>
            {
                new NodeAnnouncement(() => WithContext(GameUi.Label(s) ?? Loc.T("value.unlabelled"), card), kind: AnnouncementKinds.Label),
            };
            var vt = new NodeVtable
            {
                Announcements = parts,
                HoverSound = () => { GameUi.EnsureVisible(s.gameObject); if (GameUi.Kind(s) != ControlKind.InputField) GameUi.Select(s); }, // scroll into view + mirror focus into the game (a text field would start editing)
                SearchText = () => GameUi.Label(s),
            };
            switch (kind)
            {
                case ControlKind.Tab:
                    vt.ControlType = ControlTypes.Tab;
                    parts.Add(new NodeAnnouncement(() => GameUi.IsSelectedTab(s) ? Loc.T("state.selected") : null, live: true, kind: AnnouncementKinds.Selected));
                    vt.OnActivate = () => { GameUi.Select(s); Activated(s); GameUi.Submit(s); };
                    break;
                case ControlKind.Toggle:
                    vt.ControlType = ControlTypes.Toggle;
                    parts.Add(new NodeAnnouncement(() => Loc.T(GameUi.IsOn(s) ? "value.on" : "value.off"), live: true, kind: AnnouncementKinds.Value));
                    vt.OnActivate = () => { GameUi.Select(s); Activated(s); GameUi.Submit(s); };
                    break;
                case ControlKind.Slider:
                    vt.ControlType = ControlTypes.Slider;
                    parts.Add(new NodeAnnouncement(() => Loc.T("value.percent", new { value = GameUi.Percent(s) }), live: true, kind: AnnouncementKinds.Value));
                    vt.OnAdjust = (sign, large) => GameUi.AdjustSlider(s, sign, large);
                    vt.StateText = () => Loc.T("value.percent", new { value = GameUi.Percent(s) });
                    break;
                case ControlKind.Dropdown:
                    vt.ControlType = ControlTypes.ComboBox;
                    parts.Add(new NodeAnnouncement(() => GameUi.DropdownValue(s), live: true, kind: AnnouncementKinds.Value));
                    var plain = GameUi.PlainDropdown(s);
                    if (plain != null) vt.OnActivate = () => OpenPlainDropdown(plain);
                    else vt.OnActivate = () => { GameUi.Select(s); Activated(s); GameUi.Submit(s); };
                    break;
                case ControlKind.InputField:
                    vt.ControlType = ControlTypes.Edit;
                    parts.Add(new NodeAnnouncement(() => { var t = GameUi.InputText(s); return string.IsNullOrEmpty(t) ? Loc.T("value.blank") : t; }, kind: AnnouncementKinds.Value));
                    vt.OnActivate = () => StartEditing(s);
                    break;
                default:
                    vt.ControlType = ControlTypes.Button;
                    // A buy button anywhere (a locked outfit, a deck you don't own): see ShopBuy.
                    if (ShopBuy.ItemOf(s) != null) vt.OnActivate = () => ShopBuy.Press(s);
                    else vt.OnActivate = () => { GameUi.Select(s); Activated(s); GameUi.Submit(s); };
                    break;
            }
            // Not live: the game disables a button for the moment it's pressed, which isn't news.
            // The open tab is non-interactable by design: it's "selected", not "disabled".
            parts.Add(new NodeAnnouncement(() => s.IsInteractable() || GameUi.IsSelectedTab(s) ? null : Loc.T("state.disabled"), kind: AnnouncementKinds.Enabled));
            // Extra text on the control itself (a mode card's blurb); a kind of its own so it can become a
            // user setting. Spoken after the role/state, before the position.
            parts.Add(new NodeAnnouncement(() => GameUi.Description(s), kind: AnnouncementKinds.Tooltip));
            vt.Description = ControlArt(s);
            return vt;
        }

        // The card's own descriptive text (pack name, pass name), appended to its inner control's caption.
        private static string WithContext(string label, Selectable card)
        {
            if (card == null) return label;
            var about = GameUi.Label(card);
            return string.IsNullOrWhiteSpace(about) || about == label ? label : label + ", " + about;
        }

        // ---- Bubble's main panel: tabs, page, info ----
        // HubMainMenuUI holds every page as a sibling (sign-in, age gate, create profile, Profile, Social)
        // under a Profile / Social tab bar. While the tabs show, it reads like a tabbed window: the tabs
        // are one stop, the open page (its text and controls in reading order, then Back) the next, and
        // the version info the last.
        private bool BuildHub(GraphBuilder b, Component root)
        {
            if (root.GetIl2CppType().Name != "HubMainMenuUI") return false;
            var tabs = new List<Selectable>();
            bool growing = false;
            foreach (var s in root.GetComponentsInChildren<Selectable>())
            {
                if (!s.isActiveAndEnabled || !s.gameObject.name.EndsWith("TabButton")) continue;
                if (GameUi.OnScreen(s.gameObject)) tabs.Add(s); else growing = true;
            }
            // Opening, the tab bar grows in from zero height: wait for it (up to a second), so the panel
            // isn't first read as a flat page and then rebuilt under the cursor.
            if (tabs.Count == 0 && growing && Time.frameCount - _readySince < 60) return true;
            if (tabs.Count == 0) return false;

            // The open page: a "...UI" view under the panel with something visible in it.
            Transform page = null;
            foreach (var c in root.GetComponentsInChildren<Component>())
            {
                if (c.transform == root.transform || !c.gameObject.activeInHierarchy) continue;
                var n = c.GetIl2CppType().Name;
                if (!n.EndsWith("UI")) continue;
                bool visible = false;
                foreach (var sel in c.GetComponentsInChildren<Selectable>())
                    if (sel.isActiveAndEnabled && GameUi.OnScreen(sel.gameObject)) { visible = true; break; }
                if (visible) { page = c.transform; break; }
            }
            FollowHubPage(page);

            b.BeginStop("tabs");
            b.PushContext(Loc.T("bubble.tabs"), Loc.T("role.row"));
            b.StartRow();
            foreach (var t in tabs)
            {
                var tab = t;
                string prefix = tab.gameObject.name.Replace("TabButton", "");
                // The tabs are icons: name them by their object ("SocialTabButton" -> "Social"). Social's
                // unread badge ("1") is a count, not its name.
                string name = Loc.T("bubble.tab_" + prefix.ToLowerInvariant());
                if (name.StartsWith("bubble.")) name = prefix;
                TMPro.TMP_Text badge = null;
                foreach (var bt in tab.GetComponentsInChildren<TMPro.TMP_Text>())
                    if (bt.gameObject.name.StartsWith("ActivityCount")) { badge = bt; break; }
                string pageTab = page != null ? TabOf(page.name) : null;
                b.AddItem(ControlId.Referenced(tab, IdOf(tab)), new NodeVtable
                {
                    Announcements = new[]
                    {
                        new NodeAnnouncement(() => name, kind: AnnouncementKinds.Label),
                        new NodeAnnouncement(() => pageTab == prefix ? Loc.T("state.selected") : null, kind: AnnouncementKinds.Selected),
                        new NodeAnnouncement(() => badge != null && badge.isActiveAndEnabled && !string.IsNullOrWhiteSpace(badge.text)
                            ? Loc.T("bubble.unread", new { count = GameUi.Clean(badge.text) }) : null, live: true, kind: AnnouncementKinds.Value),
                    },
                    ControlType = ControlTypes.Tab,
                    HoverSound = () => GameUi.Select(tab),
                    OnActivate = () => { GameUi.Select(tab); GameUi.Submit(tab); },
                });
            }
            b.EndRow();
            b.PopContext();

            // The open page, in named vertical lists (one Tab stop each), then Back on its own.
            _hubStart = null;
            if (page != null)
            {
                if (page.name.StartsWith("Profile")) BuildProfilePage(b, page);
                else if (page.name.StartsWith("Social")) BuildSocialPage(b, page);
                else if (page.name.StartsWith("AddFriend")) BuildAddFriendPage(b, page);
                else if (page.name.StartsWith("FriendRequests")) BuildFriendRequestsPage(b, page);
                else { b.BeginStop("page"); BuildMixed(b, page, null, null, vertical: false); EmitLinks(b, page); }
            }
            if (_hubStart != null) b.SetStart(_hubStart); // opening: the page's first item
            var back = HubBack(root);
            if (back != null)
            {
                b.BeginStop("back");
                b.AddItem(ControlId.Referenced(back, IdOf(back)), Vtable(back, null));
            }
            return true;
        }

        // The tab a page belongs to: Add Friend (and other pages opened from Social) are under Social.
        private static string TabOf(string pageName)
        {
            if (pageName.StartsWith("Profile")) return "Profile";
            return "Social";
        }

        private static string FirstStopOf(Transform page)
        {
            if (page == null) return "back";
            if (page.name.StartsWith("Profile")) return "profile";
            if (page.name.StartsWith("Social")) return "friends";
            if (page.name.StartsWith("AddFriend")) return "find";
            if (page.name.StartsWith("FriendRequests")) return "requests";
            return "page";
        }

        // A page opened from a page (Add Friend from Social) takes focus, as a window would; Back to the
        // page it came from returns to where you were. Switching tabs leaves focus on the tabs.
        private IntPtr _hubPage, _hubParentPage;
        private ControlId _hubStart; // first item of the open page (BuildMixed)

        private string _hubReturnStop;

        private void FollowHubPage(Transform page)
        {
            var ptr = page != null ? page.Pointer : IntPtr.Zero;
            if (ptr == _hubPage) return;
            bool first = _hubPage == IntPtr.Zero;
            var focused = GuideCat.UI.Navigation.FocusedStopKey?.ToString();
            if (first) { _hubPage = ptr; return; } // the start node (BuildHub) lands it
            if (!first && focused != "tabs")
            {
                string target;
                if (ptr == _hubParentPage && _hubReturnStop != null) target = _hubReturnStop;
                else target = FirstStopOf(page);
                if (ptr == _hubParentPage) { _hubParentPage = IntPtr.Zero; _hubReturnStop = null; }
                else { _hubParentPage = _hubPage; _hubReturnStop = focused; }
                GuideCat.UI.Navigation.FocusStop(target);
            }
            else { _hubParentPage = IntPtr.Zero; _hubReturnStop = null; }
            _hubPage = ptr;
        }

        // Add Friend: the search (how-to text, the code field, its Search and Clear buttons, then whatever
        // the search found), then your own code to share.
        private void BuildAddFriendPage(GraphBuilder b, Transform page)
        {
            var share = GroupOf(page, "PlayerFriendCodeText", "CopyButton");
            string title = null;
            foreach (var t in page.GetComponentsInChildren<TMPro.TMP_Text>())
                if (t.gameObject.name == "Title" && t.isActiveAndEnabled) { title = GameUi.Clean(t.text); break; }
            b.BeginStop("find");
            b.PushContext(string.IsNullOrEmpty(title) ? Loc.T("bubble.add_friend") : title, Loc.T("role.list"));
            BuildMixed(b, page, t => t.gameObject.name == "Title", c => !Under(c, share), vertical: true, keepFieldParts: true);
            b.PopContext();
            if (share != null)
            {
                b.BeginStop("share");
                b.PushContext(Loc.T("bubble.your_code"), Loc.T("role.list"));
                BuildMixed(b, page, null, c => Under(c, share), vertical: true);
                b.PopContext();
            }
        }

        // Friend Requests: a list with one row per request: the name (the request's preview button: Enter
        // opens it), then Accept, then Ignore.
        private void BuildFriendRequestsPage(GraphBuilder b, Transform page)
        {
            string title = null;
            foreach (var t in page.GetComponentsInChildren<TMPro.TMP_Text>())
                if (t.gameObject.name == "Title" && t.isActiveAndEnabled) { title = GameUi.Clean(t.text); break; }
            b.BeginStop("requests");
            b.PushContext(string.IsNullOrEmpty(title) ? Loc.T("bubble.friend_requests") : title, Loc.T("role.list"));
            foreach (var g in page.GetComponentsInChildren<Transform>())
            {
                if (!g.name.StartsWith("FriendRequestGroup") || !g.gameObject.activeInHierarchy) continue;
                var group = g;
                Selectable preview = null, accept = null, ignore = null;
                foreach (var sel in group.GetComponentsInChildren<Selectable>())
                {
                    if (!sel.isActiveAndEnabled) continue;
                    var n = sel.gameObject.name;
                    if (n.StartsWith("Preview")) preview = sel;
                    else if (n.StartsWith("Accept")) accept = sel;
                    else if (n.StartsWith("Ignore")) ignore = sel;
                }
                // Name, then the request's message and status line when there are any.
                Func<string> name = () =>
                {
                    var parts = new List<string>();
                    foreach (var t in group.GetComponentsInChildren<TMPro.TMP_Text>())
                    {
                        if (!t.isActiveAndEnabled || t.GetComponentInParent<Button>() != null && t.GetComponentInParent<Button>() != preview) continue;
                        var n = t.gameObject.name;
                        if (n != "PlayerNameText" && n != "RequestPreviewText" && n != "RequestStatus") continue;
                        var c = GameUi.Clean(t.text);
                        if (!string.IsNullOrWhiteSpace(c)) parts.Add(c);
                    }
                    return parts.Count > 0 ? string.Join(", ", parts) : Loc.T("value.unlabelled");
                };
                b.StartRow();
                if (preview != null)
                {
                    var vt = Vtable(preview, null);
                    var anns = new List<NodeAnnouncement>(vt.Announcements);
                    anns[0] = new NodeAnnouncement(name, kind: AnnouncementKinds.Label);
                    vt.Announcements = anns;
                    vt.SearchText = name;
                    b.AddItem(ControlId.Referenced(preview, IdOf(preview)), vt);
                }
                else
                    b.AddItem(ControlId.Referenced(group, "text:" + PathOf(group)), new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(name, kind: AnnouncementKinds.Label) },
                        ControlType = ControlTypes.Text,
                    });
                if (accept != null) b.AddItem(ControlId.Referenced(accept, IdOf(accept)), Vtable(accept, null));
                if (ignore != null) b.AddItem(ControlId.Referenced(ignore, IdOf(ignore)), Vtable(ignore, null));
                b.EndRow();
            }
            b.PopContext();
        }

        // A friend request's preview: who sent it, their message, then Add Friend and Ignore as a row, then
        // Close. Focus starts on the name, never on a button.
        private bool BuildRequestPopup(GraphBuilder b, Component root)
        {
            Transform popup = null;
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name.StartsWith("PreviewFriendRequestPopup") && t.gameObject.activeInHierarchy) { popup = t; break; }
            if (popup == null) return false;
            Selectable accept = null, ignore = null, close = null;
            foreach (var sel in popup.GetComponentsInChildren<Selectable>())
            {
                if (!sel.isActiveAndEnabled) continue;
                var n = sel.gameObject.name;
                if (n.StartsWith("Accept")) accept = sel;
                else if (n.StartsWith("Ignore")) ignore = sel;
                else if (n.StartsWith("Close")) close = sel;
            }
            b.BeginStop("request");
            ControlId start = null;
            foreach (var t in popup.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || t.GetComponentInParent<Button>() != null) continue;
                var n = t.gameObject.name;
                if (!n.StartsWith("FriendName") && !n.StartsWith("Message")) continue;
                var text = t;
                bool message = n.StartsWith("Message");
                var id = ControlId.Referenced(text, "text:" + PathOf(text.transform));
                if (start == null) start = id;
                b.AddItem(id, new NodeVtable
                {
                    Announcements = new[]
                    {
                        new NodeAnnouncement(() =>
                        {
                            var c = GameUi.Clean(text.text);
                            if (!message) return c;
                            return Loc.T("bubble.request_message", new { text = string.IsNullOrWhiteSpace(c) ? Loc.T("bubble.no_message") : c });
                        }, kind: AnnouncementKinds.Label),
                    },
                    ControlType = ControlTypes.Text,
                });
            }
            if (accept != null || ignore != null)
            {
                b.StartRow();
                if (accept != null) b.AddItem(ControlIdOf(accept), Vtable(accept, null));
                if (ignore != null) b.AddItem(ControlIdOf(ignore), Vtable(ignore, null));
                b.EndRow();
            }
            if (close != null) b.AddItem(ControlIdOf(close), Vtable(close, null));
            if (start != null) b.SetStart(start);
            return true;
        }

        private static bool HasActive(Component root, string prefix)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name.StartsWith(prefix)) return true;
            return false;
        }

        // ---- Leaderboards ----
        // The Leaderboard / Hall of Fame tabs: the page tabs, the board tabs (With Others / With Yourself),
        // the season (time left, Learn more about Treats), the top players, then the rows around you (with
        // the game's notes: not on the board yet, top 10, sign in), then Back. Each ranking row is one
        // item: "1st, Karen, 6548 Treats, Diamond rank". Statistics keeps the plain layout.
        private bool BuildLeaderboards(GraphBuilder b, Menu menu)
        {
            var lb = menu.TryCast<EK.UI.MenuSystem.MenuLeaderboards>();
            if (lb == null) return false;
            bool loading = (lb.m_TopLoading != null && lb.m_TopLoading.activeInHierarchy) || (lb.m_BottomLoading != null && lb.m_BottomLoading.activeInHierarchy);
            var top = Entries(lb.m_TopRankings);
            var around = Entries(lb.m_BottomRankings);
            if (top.Count == 0 && around.Count == 0 && !loading) return BuildStatistics(b, menu, lb);

            ControlId start = null;
            void Tabs(string key, string label, params EK.UI.MGSTab[] tabs)
            {
                // While the screen fades in or out its tabs may not be there: an empty row is an error.
                if (!System.Array.Exists(tabs, TabShows)) return;
                b.BeginStop(key);
                b.PushContext(label, Loc.T("role.row"));
                b.StartRow();
                foreach (var t in tabs)
                {
                    var sel = t != null ? t.GetComponent<Selectable>() : null;
                    if (sel == null || !sel.gameObject.activeInHierarchy) continue;
                    b.AddItem(ControlIdOf(sel), Vtable(sel, null));
                }
                b.EndRow();
                b.PopContext();
            }
            Tabs("pages", Loc.T("leaderboard.pages"), lb.m_TabLeaderboard, lb.m_TabHallOfFame, lb.m_TabStatistics);
            Tabs("boards", Loc.T("leaderboard.boards"), lb.m_OnlineTab, lb.m_LocalTab);

            // Season: "This Season ends in: 3h 34m", and the Treats explainer.
            b.BeginStop("season");
            b.PushContext(Loc.T("leaderboard.season"), Loc.T("role.list"));
            if (lb.m_SeasonEnd != null && lb.m_SeasonEnd.gameObject.activeInHierarchy)
            {
                var timer = lb.m_SeasonEnd;
                b.AddItem(ControlId.Structural("lb:season"), new NodeVtable
                {
                    Announcements = new[] { new NodeAnnouncement(() =>
                    {
                        var a = timer.m_CurrentSeason != null && timer.m_CurrentSeason.isActiveAndEnabled ? GameUi.Clean(timer.m_CurrentSeason.text) : null;
                        var e = timer.m_SeasonEnd != null && timer.m_SeasonEnd.isActiveAndEnabled ? GameUi.Clean(timer.m_SeasonEnd.text) : null;
                        return string.IsNullOrWhiteSpace(a) ? e : string.IsNullOrWhiteSpace(e) ? a : a + " " + e;
                    }, kind: AnnouncementKinds.Label) },
                    ControlType = ControlTypes.Text,
                });
            }
            var info = lb.m_TreatsInfoBtn != null ? lb.m_TreatsInfoBtn.GetComponent<Selectable>() : null;
            if (info != null && info.isActiveAndEnabled) b.AddItem(ControlIdOf(info), Vtable(info, null));
            b.PopContext();

            b.BeginStop("top");
            b.PushContext(Loc.T("leaderboard.top"), Loc.T("role.list"));
            if (lb.m_TopLoading != null && lb.m_TopLoading.activeInHierarchy)
                b.AddLabel(ControlId.Structural("lb:toploading"), () => Loc.T("leaderboard.loading"));
            foreach (var e in top) { var id = RankRow(b, e, lb); if (start == null) start = id; }
            b.PopContext();

            b.BeginStop("around");
            b.PushContext(Loc.T("leaderboard.around"), Loc.T("role.list"));
            if (lb.m_BottomLoading != null && lb.m_BottomLoading.activeInHierarchy)
                b.AddLabel(ControlId.Structural("lb:botloading"), () => Loc.T("leaderboard.loading"));
            // The game's notes under the board, and their buttons (Bubble sign-in).
            if (lb.m_BottomTitlesParent != null && lb.m_BottomTitlesParent.activeInHierarchy)
            {
                foreach (var t in lb.m_BottomTitlesParent.GetComponentsInChildren<TMPro.TMP_Text>())
                {
                    if (!t.isActiveAndEnabled || t.GetComponentInParent<Selectable>() != null) continue;
                    var text = t;
                    if (string.IsNullOrWhiteSpace(GameUi.Clean(text.text))) continue;
                    b.AddLabel(ControlId.Referenced(text, "text:" + PathOf(text.transform)), () => GameUi.Clean(text.text));
                }
                foreach (var sel in lb.m_BottomTitlesParent.GetComponentsInChildren<Selectable>())
                    if (sel.isActiveAndEnabled) b.AddItem(ControlIdOf(sel), Vtable(sel, null));
            }
            foreach (var e in around) RankRow(b, e, lb);
            b.PopContext();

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

        private static bool TabShows(EK.UI.MGSTab tab)
        {
            var sel = tab != null ? tab.GetComponent<Selectable>() : null;
            return sel != null && sel.gameObject.activeInHierarchy;
        }

        // Statistics: one item per stat. The first ones have a column each for With Others / With Yourself
        // ("Highest Rank: With Others, Bronze; With Yourself, Bronze"); the rest one value ("Total Nopes
        // Used: 4"). All of them, including those scrolled out of view.
        private bool BuildStatistics(GraphBuilder b, Menu menu, EK.UI.MenuSystem.MenuLeaderboards lb)
        {
            var stats = lb.m_TopStats;
            if (stats == null || !stats.gameObject.activeInHierarchy) return false;
            var names = new List<TMPro.TMP_Text>();
            foreach (var t in stats.GetComponentsInChildren<TMPro.TMP_Text>())
                if (t.isActiveAndEnabled && t.gameObject.name == "StatName") names.Add(t);
            if (names.Count == 0) return false;
            string online = null, single = null;
            foreach (var t in stats.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || t.transform.parent == null || t.transform.parent.name != "HeadersStats") continue;
                if (t.gameObject.name == "Multiplayer") online = GameUi.Clean(t.text);
                else if (t.gameObject.name == "Singleplayer") single = GameUi.Clean(t.text);
            }

            var pages = new[] { lb.m_TabLeaderboard, lb.m_TabHallOfFame, lb.m_TabStatistics };
            if (System.Array.Exists(pages, TabShows))
            {
                b.BeginStop("pages");
                b.PushContext(Loc.T("leaderboard.pages"), Loc.T("role.row"));
                b.StartRow();
                foreach (var tab in pages)
                    if (TabShows(tab)) { var sel = tab.GetComponent<Selectable>(); b.AddItem(ControlIdOf(sel), Vtable(sel, null)); }
                b.EndRow();
                b.PopContext();
            }

            b.BeginStop("stats");
            b.PushContext(Loc.T("leaderboard.stats"), Loc.T("role.list"));
            ControlId start = null;
            foreach (var n in names)
            {
                var stat = n.transform.parent;
                var name = n;
                string Val(string child)
                {
                    var c = stat.Find(child);
                    var tmp = c != null ? c.GetComponent<TMPro.TMP_Text>() : null;
                    return tmp != null && tmp.isActiveAndEnabled ? GameUi.Clean(tmp.text) : null;
                }
                var id = ControlId.Referenced(name, "stat:" + PathOf(stat));
                if (start == null) start = id;
                b.AddItem(id, new NodeVtable
                {
                    Announcements = new[] { new NodeAnnouncement(() =>
                    {
                        var label = GameUi.Clean(name.text);
                        string o = Val("Online/Text"), sp = Val("Singleplayer/Text"), one = Val("Text");
                        if (o != null && sp != null)
                            return Loc.T("leaderboard.stat_two", new { name = label, a = online ?? "", av = o, b = single ?? "", bv = sp });
                        var v = one ?? o ?? sp;
                        return v != null ? Loc.T("leaderboard.stat", new { name = label, value = v }) : label;
                    }, kind: AnnouncementKinds.Label) },
                    ControlType = ControlTypes.Text,
                    HoverSound = () => GameUi.EnsureVisible(stat.gameObject),
                    Description = () =>
                    {
                        // Your most used outfit is a live character; the others are pictures (a rank has a badge in each column).
                        var avatar = stat.GetComponentInChildren<EK.UI.AvatarLoader>();
                        var outfit = avatar != null ? avatar.m_CurrentAvatarData : null;
                        return outfit != null ? Localization.Art.Of("outfit." + outfit.UniqueId) : Localization.Art.AllPictures(stat);
                    },
                });
            }
            b.PopContext();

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

        // The season-end popup marks your row with its own sprite.
        private static Sprite LocalRowSprite(EK.UI.PlayerRankEntry e)
        {
            var pop = e.GetComponentInParent<EK.SeasonEndPopup>();
            return pop != null ? pop.m_LocalPlayer : null;
        }

        // Season end (EK.SeasonEndPopup): three pages of results (last season's final boards, the Treats
        // carried into the Hall of Fame, the Hall of Fame update). The open page's text in reading order with
        // each ranking row as one item, then its buttons (Continue, Previous, Hall of Fame, Close).
        private bool BuildSeasonEnd(GraphBuilder b, Menu menu)
        {
            var pop = menu.TryCast<EK.SeasonEndPopup>();
            if (pop == null) return false;
            ControlId start = null;
            if (pop.m_TopLoading != null && pop.m_TopLoading.activeInHierarchy)
            {
                b.BeginStop("loading");
                b.AddLabel(ControlId.Structural("season:loading"), () => Loc.T("leaderboard.loading"));
            }

            // Each board ("Online", "Singleplayer") is its own list: its rows around you, then your final
            // rank and Treats ("Final rank: Bronze, 0 Treats"). Boards are the sections with a
            // LeaderboardType heading.
            var sections = new List<Transform>();
            foreach (var t in menu.GetComponentsInChildren<Transform>())
                if (t.name == "LeaderboardType" && t.gameObject.activeInHierarchy && t.parent != null && GameUi.OnScreen(t.gameObject, scrollReachable: false))
                    sections.Add(t.parent);
            // The page's own text outside the boards ("At the end of each season, ...") comes first.
            Func<Component, bool> inSection = c => { foreach (var sec in sections) if (c.transform.IsChildOf(sec)) return true; return false; };
            if (sections.Count > 0)
            {
                b.BeginStop("intro");
                b.PushContext(Title(menu) ?? Loc.T("leaderboard.season_end"), Loc.T("role.list"));
                _hubStart = null;
                BuildMixed(b, menu.transform, t => t.gameObject.name.ToLowerInvariant().Contains("title"),
                    c => c.TryCast<Selectable>() == null && !InPager(c) && !inSection(c), vertical: true);
                start = _hubStart;
                b.PopContext();
            }
            int n = 0;
            foreach (var sec in sections)
            {
                var section = sec;
                string heading = TextAt(section, "LeaderboardType/Text") ?? Loc.T("leaderboard.season_end");
                b.BeginStop("board" + (n++));
                b.PushContext(heading, Loc.T("role.list"));
                foreach (var e in section.GetComponentsInChildren<EK.UI.PlayerRankEntry>())
                {
                    if (!e.gameObject.activeInHierarchy || e.m_PlayerName == null || string.IsNullOrWhiteSpace(e.m_PlayerName.text)) continue;
                    var entry = e;
                    var id = ControlId.Referenced(entry, "rank:" + PathOf(entry.transform));
                    if (start == null) start = id;
                    b.AddItem(id, new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(() => RankRowText(entry, null, pop.m_LocalPlayer), kind: AnnouncementKinds.Label) },
                        ControlType = ControlTypes.Text,
                    });
                }
                // Hall of Fame figures: "Deductions: 0 Treats", "Earned this Season: 0 Treats", ...
                foreach (var t in section.GetComponentsInChildren<Transform>())
                {
                    if (t.Find("Title") == null || t.Find("Image/TreatCount") == null || !t.gameObject.activeInHierarchy) continue;
                    var stat = t;
                    var sid = ControlId.Structural("season:stat:" + PathOf(stat));
                    if (start == null) start = sid;
                    b.AddLabel(sid, () => Loc.T("leaderboard.stat_treats", new { name = TextAt(stat, "Title") ?? "", count = TextAt(stat, "Image/TreatCount") ?? "0" }));
                }
                // The board's note when you're not on it ("You're not on the leaderboard yet...").
                if (TextAt(section, "EmptyText") != null)
                    b.AddLabel(ControlId.Structural("season:empty:" + PathOf(section)), () => TextAt(section, "EmptyText") ?? "");
                // Its summary: your final rank and Treats, or a titled Treat count ("Earned this season: 0").
                if (TextAt(section, "Image/Rank/Text") != null)
                    b.AddLabel(ControlId.Structural("season:final:" + PathOf(section)), () =>
                        Loc.T("leaderboard.final", new { rank = TextAt(section, "Image/Rank/Text") ?? "", count = TextAt(section, "Image/Treats/Text") ?? "0" }));
                else if (TextAt(section, "Image/Title") != null && TextAt(section, "Image/Treats/Text") != null)
                    b.AddLabel(ControlId.Structural("season:final:" + PathOf(section)), () =>
                        Loc.T("leaderboard.stat_treats", new { name = (TextAt(section, "Image/Title") ?? "").TrimEnd(':', ' '), count = TextAt(section, "Image/Treats/Text") ?? "0" }));
                b.PopContext();
            }

            // Pages without boards (the Treats carried over, the Hall of Fame update): their text in
            // reading order, ranking rows as one item each.
            if (sections.Count == 0)
            {
                b.BeginStop("results");
                b.PushContext(Title(menu) ?? Loc.T("leaderboard.season_end"), Loc.T("role.list"));
                _hubStart = null;
                BuildMixed(b, menu.transform, t => t.gameObject.name.ToLowerInvariant().Contains("title"), c => c.TryCast<Selectable>() == null && !InPager(c), vertical: true, rankRows: true);
                start = start ?? _hubStart;
                b.PopContext();
            }

            // The page's buttons (Next, Previous, Hall of Fame...), then Close, then which page this is
            // (the pager's dots: the current one is the one that can't be pressed): each its own Tab stop.
            Selectable close = null;
            int pages = 0, page = 0;
            foreach (var sel in menu.GetComponentsInChildren<Selectable>())
            {
                if (!sel.isActiveAndEnabled || !GameUi.OnScreen(sel.gameObject)) continue;
                if (InPager(sel)) { pages++; if (!sel.interactable) page = pages; continue; }
                if (sel.gameObject.name == "PopupCloseButton") { close = sel; continue; }
                if (sel.gameObject.name == "BtnLeftArrow" || sel.gameObject.name == "BtnRightArrow") continue; // what Previous / Next do
                b.BeginStop("btn:" + sel.gameObject.name);
                b.AddItem(ControlIdOf(sel), Vtable(sel, null));
            }
            if (close != null)
            {
                var vt = Vtable(close, null);
                var anns = new List<NodeAnnouncement>(vt.Announcements);
                anns[0] = new NodeAnnouncement(() => Loc.T("label.close"), kind: AnnouncementKinds.Label);
                vt.Announcements = anns;
                b.BeginStop("btn:close");
                b.AddItem(ControlIdOf(close), vt);
            }
            if (pages > 1 && page > 0)
            {
                b.BeginStop("page");
                int p = page, total = pages;
                b.AddLabel(ControlId.Structural("season:page"), () => Loc.T("leaderboard.page", new { page = p, total }));
            }
            if (start != null) b.SetStart(start);
            return true;
        }

        private static bool InPager(Component c)
        {
            for (var t = c.transform; t != null; t = t.parent) if (t.name == "PageCounters") return true;
            return false;
        }

        private static string TextAt(Transform root, string path)
        {
            var t = root.Find(path);
            var tmp = t != null ? t.GetComponent<TMPro.TMP_Text>() : null;
            if (tmp == null || !tmp.isActiveAndEnabled) return null;
            var c = GameUi.Clean(tmp.text);
            return string.IsNullOrWhiteSpace(c) ? null : c;
        }

        private static List<EK.UI.PlayerRankEntry> Entries(RectTransform parent)
        {
            var list = new List<EK.UI.PlayerRankEntry>();
            if (parent == null || !parent.gameObject.activeInHierarchy) return list;
            foreach (var e in parent.GetComponentsInChildren<EK.UI.PlayerRankEntry>())
                if (e.gameObject.activeInHierarchy && e.m_PlayerName != null && !string.IsNullOrWhiteSpace(e.m_PlayerName.text)) list.Add(e);
            return list;
        }

        private ControlId RankRow(GraphBuilder b, EK.UI.PlayerRankEntry e, EK.UI.MenuSystem.MenuLeaderboards lb)
        {
            var entry = e;
            var id = ControlId.Referenced(entry, "rank:" + PathOf(entry.transform));
            b.AddItem(id, new NodeVtable
            {
                Announcements = new[] { new NodeAnnouncement(() => RankRowText(entry, lb), kind: AnnouncementKinds.Label) },
                ControlType = ControlTypes.Text,
                HoverSound = () => GameUi.EnsureVisible(entry.gameObject),
                Description = () => Localization.Art.Picture(entry.m_PlayerRankSymbol),
                SearchText = () => entry.m_PlayerName != null ? GameUi.Clean(entry.m_PlayerName.text) : null,
            });
            return id;
        }

        // "1st, Karen, 6548 Treats, Diamond rank"; your own row adds "you" (the game marks it with
        // its own background).
        public static string RankRowText(EK.UI.PlayerRankEntry e, EK.UI.MenuSystem.MenuLeaderboards lb, Sprite local = null)
        {
            string T(TMPro.TMP_Text t) => t != null && t.isActiveAndEnabled ? GameUi.Clean(t.text) : null;
            var pos = T(e.m_RankLiteral);
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(pos)) parts.Add(int.TryParse(pos, out var n) ? Loc.Ordinal(n) : pos);
            parts.Add(T(e.m_PlayerName) ?? Loc.T("value.unlabelled"));
            var count = T(e.m_TreatCount);
            if (!string.IsNullOrWhiteSpace(count)) parts.Add(Loc.T("leaderboard.treats", new { count }));
            var sym = e.m_PlayerRankSymbol;
            if (sym != null && sym.isActiveAndEnabled && sym.sprite != null)
            {
                var m = System.Text.RegularExpressions.Regex.Match(sym.sprite.name, "^(?:Icon)?([A-Z][a-z]+)");
                if (m.Success) parts.Add(Loc.T("leaderboard.rank", new { rank = m.Groups[1].Value }));
            }
            local = local ?? lb?.m_LocalPlayer;
            if (local != null && e.m_Background != null && e.m_Background.sprite != null && e.m_Background.sprite.Pointer == local.Pointer)
                parts.Add(Loc.T("leaderboard.you"));
            return string.Join(", ", parts);
        }

        // ---- Bubble chat ----
        // Messages (one item each, oldest first; focus starts on the newest), the message field with Send,
        // Actions (Create Game, chat info), Back. New messages are spoken as they arrive (TrackChat).
        private static bool IsChat(Component root) => root != null && root.gameObject.name == "ChatroomUIBase.m_Panel";

        private static Transform Find(Component root, string path)
        {
            var t = root.transform.Find(path);
            return t != null && t.gameObject.activeInHierarchy ? t : null;
        }

        private static string ChatName(Component root)
        {
            var info = Find(root, "Panel/TopBar/InfoButton");
            if (info == null) return null;
            foreach (var t in info.GetComponentsInChildren<TMPro.TMP_Text>())
                if (t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text)) return GameUi.Clean(t.text);
            return null;
        }

        private static Transform ChatMessages(Component root) => Find(root, "Panel/Chat/MessageScrollView/Viewport/VerticalLayout");

        // A message's words: its visible texts (not a button's caption), in order.
        private static string MessageText(Transform m, string chatName = null)
        {
            // The "Unread messages" divider is a marker, not a message (new ones are spoken as they come).
            if (m.name.StartsWith("UnreadMessageStatusPanel")) return null;
            // The words first, the time last ("You: test, Yesterday, 22:54"); your own messages say "You".
            var parts = new List<string>();
            var times = new List<string>();
            foreach (var t in m.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                // A game invite is itself selectable: only a working button's caption (Join) is left to
                // the button; a dead one ("Game Ended") is part of what the message says.
                if (!t.isActiveAndEnabled) continue;
                var owner = t.GetComponentInParent<Selectable>();
                if (owner != null && owner.transform != m && owner.interactable) continue;
                var c = GameUi.Clean(t.text);
                if (string.IsNullOrWhiteSpace(c)) continue;
                var n = t.gameObject.name;
                if (n == "NameText") continue;
                if (n.Contains("Date") || n.Contains("Time")) times.Add(c); else parts.Add(c);
            }
            if (parts.Count == 0) return null;
            var text = string.Join(", ", parts);
            if (m.name.StartsWith("ChatMessageSent")) text = Loc.T("bubble.you_said", new { text });
            else if (m.name.StartsWith("ChatMessageReceived") || m.name.StartsWith("GameInviteReceived"))
            {
                // Group chats name the sender above the bubble; a one-to-one chat leaves it blank.
                string from = null;
                foreach (var t in m.GetComponentsInChildren<TMPro.TMP_Text>())
                    if (t.isActiveAndEnabled && t.gameObject.name == "NameText" && !string.IsNullOrWhiteSpace(t.text)) { from = GameUi.Clean(t.text); break; }
                from = from ?? chatName;
                if (from != null) text = Loc.T("bubble.someone_said", new { name = from, text });
            }
            if (times.Count > 0) text += ", " + string.Join(", ", times);
            return text;
        }

        private bool BuildChat(GraphBuilder b, Component root)
        {
            if (!IsChat(root)) return false;

            b.BeginStop("messages");
            b.PushContext(Loc.T("bubble.messages"), Loc.T("role.list"));
            ControlId newest = null;
            var list = ChatMessages(root);
            if (list != null)
                for (int i = 0; i < list.childCount; i++)
                {
                    var m = list.GetChild(i);
                    if (!m.gameObject.activeInHierarchy) continue;
                    var msg = m;
                    if (MessageText(msg, ChatName(root)) == null) continue;
                    var id = ControlId.Referenced(msg, "msg:" + PathOf(msg));
                    newest = id;
                    b.AddItem(id, new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(() => MessageText(msg, ChatName(root)) ?? "", kind: AnnouncementKinds.Label) },
                        ControlType = ControlTypes.Text,
                        HoverSound = () => GameUi.EnsureVisible(msg.gameObject),
                    });
                    // Buttons inside a message (a game invite's Join) follow it.
                    foreach (var sel in msg.GetComponentsInChildren<Selectable>())
                        if (sel.isActiveAndEnabled && sel.interactable && sel.transform != msg) b.AddItem(ControlIdOf(sel), Vtable(sel, null));
                }
            b.PopContext();

            b.BeginStop("compose");
            var restricted = Find(root, "Panel/BtmBar/ChatRestricted");
            var field = Find(root, "Panel/BtmBar/ChatMessageInputText");
            if (restricted != null)
            {
                var r = restricted;
                b.AddItem(ControlId.Referenced(r, "text:" + PathOf(r)), new NodeVtable
                {
                    Announcements = new[] { new NodeAnnouncement(() => MessageText(r) ?? "", kind: AnnouncementKinds.Label) },
                    ControlType = ControlTypes.Text,
                });
            }
            else if (field != null)
            {
                b.StartRow();
                var f = field.GetComponent<Selectable>();
                if (f != null) b.AddItem(ControlIdOf(f), Vtable(f, null));
                var send = Find(root, "Panel/BtmBar/ChatMessageInputText/SendButton");
                var sendSel = send != null ? send.GetComponent<Selectable>() : null;
                if (sendSel != null)
                {
                    var vt = Vtable(sendSel, null);
                    var anns = new List<NodeAnnouncement>(vt.Announcements);
                    anns[0] = new NodeAnnouncement(() => Loc.T("bubble.send"), kind: AnnouncementKinds.Label);
                    vt.Announcements = anns;
                    b.AddItem(ControlIdOf(sendSel), vt);
                }
                b.EndRow();
            }

            b.BeginStop("chatactions");
            b.PushContext(Loc.T("bubble.actions"), Loc.T("role.list"));
            var create = Find(root, "Panel/BtmBar/CreateGameButton");
            var createSel = create != null ? create.GetComponent<Selectable>() : null;
            if (createSel != null) b.AddItem(ControlIdOf(createSel), Vtable(createSel, null));
            var info = Find(root, "Panel/TopBar/InfoButton");
            var infoSel = info != null ? info.GetComponent<Selectable>() : null;
            if (infoSel != null)
            {
                var vt = Vtable(infoSel, null);
                var anns = new List<NodeAnnouncement>(vt.Announcements);
                anns[0] = new NodeAnnouncement(() => Loc.T("bubble.chat_info"), kind: AnnouncementKinds.Label);
                vt.Announcements = anns;
                b.AddItem(ControlIdOf(infoSel), vt);
            }
            b.PopContext();

            var back = Find(root, "Panel/TopBar/BackButton");
            var backSel = back != null ? back.GetComponent<Selectable>() : null;
            if (backSel != null)
            {
                b.BeginStop("back");
                b.AddItem(ControlIdOf(backSel), Vtable(backSel, null));
            }
            if (newest != null) b.SetStart(newest);
            return true;
        }

        // Friend's Info: an Info list (name, "Friend since ..."), Actions (Unfriend, and Block / Report when
        // shown) in their own stop so arrowing the info never lands on them, then Back.
        private bool BuildFriendInfo(GraphBuilder b, Component root)
        {
            if (root.gameObject.name != "FriendInfoUI.Panel") return false;
            b.BeginStop("info");
            b.PushContext(Loc.T("bubble.info"), Loc.T("role.list"));
            ControlId start = null;
            foreach (var n in new[] { "Contents/NameText", "Contents/DescText" })
            {
                var t = Find(root, n);
                var tmp = t != null ? t.GetComponent<TMPro.TMP_Text>() : null;
                if (tmp == null || string.IsNullOrWhiteSpace(tmp.text)) continue;
                var text = tmp;
                var id = ControlId.Referenced(text, "text:" + PathOf(text.transform));
                if (start == null) start = id;
                b.AddItem(id, new NodeVtable
                {
                    Announcements = new[] { new NodeAnnouncement(() => GameUi.Clean(text.text), kind: AnnouncementKinds.Label) },
                    ControlType = ControlTypes.Text,
                });
            }
            b.PopContext();

            var row = Find(root, "Contents/HorizontalLayoutGroup");
            if (row != null)
            {
                b.BeginStop("actions");
                b.PushContext(Loc.T("bubble.actions"), Loc.T("role.list"));
                foreach (var sel in row.GetComponentsInChildren<Selectable>())
                    if (sel.isActiveAndEnabled) b.AddItem(ControlIdOf(sel), Vtable(sel, null));
                b.PopContext();
            }

            var back = Find(root, "TopContent/BackButton");
            var backSel = back != null ? back.GetComponent<Selectable>() : null;
            if (backSel != null)
            {
                b.BeginStop("back");
                b.AddItem(ControlIdOf(backSel), Vtable(backSel, null));
            }
            if (start != null) b.SetStart(start);
            return true;
        }

        // New messages while the chat is open are spoken (the ones there on opening aren't).
        private readonly HashSet<IntPtr> _chatSeen = new HashSet<IntPtr>();
        private bool _chatPrimed;

        private void TrackChat()
        {
            if (!_bubble || !IsChat(_root)) { _chatPrimed = false; _chatSeen.Clear(); return; }
            if (Time.frameCount % 10 != 0) return;
            var list = ChatMessages(_root);
            if (list == null) return;
            for (int i = 0; i < list.childCount; i++)
            {
                var m = list.GetChild(i);
                if (!m.gameObject.activeInHierarchy || _chatSeen.Contains(m.Pointer)) continue;
                var text = MessageText(m, ChatName(_root));
                if (text == null) continue;
                _chatSeen.Add(m.Pointer);
                if (_chatPrimed) Tts.Speak(text, interrupt: false);
            }
            _chatPrimed = true;
        }

        // ---- Bubble notices ----
        // Things that appear on their own after an action: the "copied to clipboard" bar, a friend
        // search's result or "No result". Spoken once as they show.
        private static readonly string[] NoticeNames = { "Background", "NoResult", "SearchFeedback", "SearchResult", "NotSupportedPanel" };
        private readonly HashSet<IntPtr> _noticesShown = new HashSet<IntPtr>();
        private int _noticeFrame;

        private void TrackNotices()
        {
            if (!_bubble || _root == null || Time.frameCount - _noticeFrame < 10) return;
            _noticeFrame = Time.frameCount;
            var live = new HashSet<IntPtr>();
            foreach (var t in _root.GetComponentsInChildren<Transform>())
            {
                int k = Array.IndexOf(NoticeNames, t.name);
                if (k < 0) continue;
                if (k == 0 && (t.parent == null || t.parent.name != "CopiedBar")) continue;
                if (k > 0 && k < 4 && (t.parent == null || t.parent.name != "Content")) continue;
                live.Add(t.Pointer);
                if (_noticesShown.Contains(t.Pointer)) continue;
                var parts = new List<string>();
                foreach (var x in t.GetComponentsInChildren<TMPro.TMP_Text>())
                {
                    if (!x.isActiveAndEnabled || x.GetComponentInParent<Selectable>() != null) continue;
                    var c = GameUi.Clean(x.text);
                    if (!string.IsNullOrWhiteSpace(c)) parts.Add(c);
                }
                if (parts.Count == 0) continue;
                _noticesShown.Add(t.Pointer);
                Tts.Speak(string.Join(", ", parts), interrupt: false);
            }
            // Hidden again: spoken again next time it shows.
            _noticesShown.RemoveWhere(p => !live.Contains(p));
        }

        // A page's controls and text interleaved in reading order (rows of side-by-side items stay rows).
        // excludeText: texts to leave out (and possibly collect elsewhere).
        // keepFieldParts: buttons inside a text field (Search, Clear) are items, and a text beside a control
        // (instructions) is read rather than taken as its caption.
        private void BuildMixed(GraphBuilder b, Transform page, Func<TMPro.TMP_Text, bool> excludeText,
            Func<Component, bool> include, bool vertical, bool keepFieldParts = false, bool rankRows = false)
        {
            var items = new List<Component>();
            var rects = new Dictionary<IntPtr, Rect>();
            // Leaderboard rows (PlayerRankEntry) are one item each: "1st, Karen, 40 Treats, Silver rank".
            if (rankRows)
                foreach (var e in page.GetComponentsInChildren<EK.UI.PlayerRankEntry>())
                {
                    if (!e.gameObject.activeInHierarchy || e.m_PlayerName == null || string.IsNullOrWhiteSpace(e.m_PlayerName.text)) continue;
                    if (include != null && !include(e)) continue;
                    if (!GameUi.OnScreen(e.gameObject, scrollReachable: false)) continue;
                    var r = GameUi.ScreenRect(e.gameObject);
                    if (!r.HasValue) continue;
                    items.Add(e);
                    rects[e.Pointer] = r.Value;
                }
            var controls = new List<Selectable>();
            foreach (var s in page.GetComponentsInChildren<Selectable>())
            {
                if (!s.isActiveAndEnabled || s.TryCast<Scrollbar>() != null || !GameUi.OnScreen(s.gameObject)) continue;
                // A button inside a text field (its pencil) does what Enter on the field does.
                var outer = GameUi.Container(s);
                if (!keepFieldParts && outer != null && GameUi.Kind(outer) == ControlKind.InputField) continue;
                if (s.gameObject.name == "BackButton") continue; // its own stop
                if (include != null && !include(s)) continue;
                var r = GameUi.ScreenRect(s.gameObject);
                if (!r.HasValue) continue;
                controls.Add(s);
                rects[s.Pointer] = r.Value;
            }
            controls.RemoveAll(c =>
            {
                var outer = GameUi.Container(c);
                if (outer == null || !controls.Exists(o => o.Pointer == outer.Pointer)) return false;
                string lo = GameUi.Label(outer), li = GameUi.Label(c);
                return lo == li || (lo != null && li != null && lo.ToLowerInvariant().Contains(li.ToLowerInvariant()));
            });
            foreach (var c in controls) items.Add(c);
            var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // "Manage Account" heading = the button
            foreach (var s in controls) { var l = GameUi.Label(s); if (l != null) labels.Add(l); }
            foreach (var t in page.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled) continue;
                if (rankRows && t.GetComponentInParent<EK.UI.PlayerRankEntry>() != null) continue; // read by its row
                var clean = GameUi.Clean(t.text);
                if (string.IsNullOrWhiteSpace(clean) || GameUi.OwnerOf(t.transform) != null || labels.Contains(clean)) continue;
                if (excludeText != null && excludeText(t)) continue;
                if (include != null && !include(t)) continue;
                if (!keepFieldParts && LabelsAControl(t)) continue; // the page's heading stays: switching tabs reads it here
                if (!GameUi.OnScreen(t.gameObject, scrollReachable: false)) continue;
                var r = GameUi.ScreenRect(t.gameObject);
                if (!r.HasValue) continue;
                items.Add(t);
                rects[t.Pointer] = r.Value;
            }
            float band = UnityEngine.Screen.height * 0.03f;
            foreach (var row in GameUi.HierarchyRows(GameUi.LayoutOrder(page, items, x => x.transform), x => rects[x.Pointer], x => x.transform, band))
            {
                bool asRow = row.Count > 1 && !vertical;
                if (asRow) b.StartRow();
                foreach (var item in row)
                {
                    var sel = item.TryCast<Selectable>();
                    if (sel != null)
                    {
                        var sid = ControlId.Referenced(sel, IdOf(sel));
                        if (_hubStart == null) _hubStart = sid;
                        b.AddItem(sid, Vtable(sel, null));
                        continue;
                    }
                    var entry = item.TryCast<EK.UI.PlayerRankEntry>();
                    if (entry != null)
                    {
                        var row0 = entry;
                        var rid = ControlId.Referenced(row0, "rank:" + PathOf(row0.transform));
                        if (_hubStart == null) _hubStart = rid;
                        b.AddItem(rid, new NodeVtable
                        {
                            Announcements = new[] { new NodeAnnouncement(() => RankRowText(row0, null, LocalRowSprite(row0)), kind: AnnouncementKinds.Label) },
                            ControlType = ControlTypes.Text,
                        });
                        continue;
                    }
                    var text = item.TryCast<TMPro.TMP_Text>();
                    var tid = ControlId.Referenced(text, "text:" + PathOf(text.transform));
                    if (_hubStart == null) _hubStart = tid;
                    b.AddItem(tid, new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(() => GameUi.Clean(text.text), kind: AnnouncementKinds.Label) },
                        ControlType = ControlTypes.Text,
                    });
                }
                if (asRow) b.EndRow();
            }
        }

        private static Selectable HubBack(Component root)
        {
            foreach (var s in root.GetComponentsInChildren<Selectable>())
                if (s.isActiveAndEnabled && s.gameObject.name == "BackButton" && GameUi.OnScreen(s.gameObject)) return s;
            return null;
        }

        private static bool Under(Component c, Transform group) => group != null && c.transform.IsChildOf(group);

        // The smallest ancestor of a named object that also holds another named object (a group's extent).
        private static Transform GroupOf(Transform page, string member, string alsoHolds)
        {
            Transform a = null;
            foreach (var t in page.GetComponentsInChildren<Transform>()) if (t.name == member) { a = t; break; }
            for (var g = a; g != null && g != page.parent; g = g.parent)
                foreach (var t in g.GetComponentsInChildren<Transform>()) if (t.name == alsoHolds) return g;
            return null;
        }

        // Profile: "Profile" list (manage account, avatar, name, friend code, copy), "Community" list (follow
        // us, the social links), "Version" list.
        private void BuildProfilePage(GraphBuilder b, Transform page)
        {
            var community = GroupOf(page, "CommunityTitle", "FacebookButton");
            Func<TMPro.TMP_Text, bool> isVersion = t => t.gameObject.name.Contains("Version");

            b.BeginStop("profile");
            b.PushContext(Loc.T("bubble.profile"), Loc.T("role.list"));
            BuildMixed(b, page, isVersion, c => !Under(c, community), vertical: true);
            b.PopContext();

            if (community != null)
            {
                b.BeginStop("community");
                b.PushContext(Loc.T("bubble.community"), Loc.T("role.list"));
                // The "Community" heading is the list's name.
                BuildMixed(b, page, t => isVersion(t) || t.gameObject.name == "CommunityTitle", c => Under(c, community), vertical: true);
                b.PopContext();
            }

            var versions = new List<TMPro.TMP_Text>();
            foreach (var t in page.GetComponentsInChildren<TMPro.TMP_Text>())
                if (t.isActiveAndEnabled && isVersion(t) && !string.IsNullOrWhiteSpace(t.text)) versions.Add(t);
            if (versions.Count > 0)
            {
                b.BeginStop("version");
                b.PushContext(Loc.T("bubble.version"), Loc.T("role.list"));
                foreach (var t in versions)
                {
                    var text = t;
                    b.AddItem(ControlId.Referenced(text, "text:" + PathOf(text.transform)), new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(() => GameUi.Clean(text.text), kind: AnnouncementKinds.Label) },
                        ControlType = ControlTypes.Text,
                    });
                }
                b.PopContext();
            }
        }

        // Social: "Friends" list (the heading line, then friends), then Add Friend (with Friend Requests).
        private void BuildSocialPage(GraphBuilder b, Transform page)
        {
            // The top bar (Add Friend, Friend Requests, New Group) is the Actions list; each chat card is
            // one item: "Karen, You: You are now friends!, Yesterday, 22:47". Enter opens the chat.
            Transform top = null;
            foreach (var t in page.GetComponentsInChildren<Transform>()) if (t.name == "TopBar") { top = t; break; }
            Func<Component, bool> inCard = c => CardOf(c.transform) != null;

            b.BeginStop("friends");
            b.PushContext(Loc.T("bubble.friends"), Loc.T("role.list"));
            BuildMixed(b, page, null, c => !Under(c, top) && !inCard(c), vertical: true); // the empty-list text
            foreach (var g in page.GetComponentsInChildren<Transform>())
            {
                if (!g.name.StartsWith("ChatListGroup") || !g.gameObject.activeInHierarchy) continue;
                var card = g;
                Selectable click = null;
                foreach (var sel in card.GetComponentsInChildren<Selectable>()) if (sel.isActiveAndEnabled) { click = sel; break; }
                if (click == null) continue;
                Func<string> label = () =>
                {
                    var parts = new List<string>();
                    foreach (var name in new[] { "ChatroomName", "ChatpreviewText", "TimeText" })
                        foreach (var t in card.GetComponentsInChildren<TMPro.TMP_Text>())
                            if (t.isActiveAndEnabled && t.gameObject.name.StartsWith(name))
                            {
                                var c = GameUi.Clean(t.text);
                                if (!string.IsNullOrWhiteSpace(c)) parts.Add(c);
                                break;
                            }
                    return parts.Count > 0 ? string.Join(", ", parts) : Loc.T("value.unlabelled");
                };
                var vt = Vtable(click, null);
                var anns = new List<NodeAnnouncement>(vt.Announcements);
                anns[0] = new NodeAnnouncement(label, kind: AnnouncementKinds.Label);
                vt.Announcements = anns;
                vt.SearchText = label;
                var id = ControlIdOf(click);
                if (_hubStart == null) _hubStart = id;
                b.AddItem(id, vt);
            }
            b.PopContext();

            if (top != null)
            {
                b.BeginStop("addfriend");
                b.PushContext(Loc.T("bubble.actions"), Loc.T("role.list"));
                BuildMixed(b, page, null, c => c.TryCast<Selectable>() != null && Under(c, top), vertical: true);
                b.PopContext();
            }
        }

        private static Transform CardOf(Transform t)
        {
            for (var p = t; p != null; p = p.parent) if (p.name.StartsWith("ChatListGroup")) return p;
            return null;
        }

        // ---- text fields ----
        // Enter starts editing: the field takes the keyboard (CapturesRawInput: the mod dispatches nothing,
        // so arrows, Backspace and typing reach the field). Each typed / deleted character is echoed. The
        // field's own Enter (submit) and Escape (cancel) end editing; then the value is spoken.
        private Selectable _editing;
        private string _editText;

        public override bool CapturesRawInput => _editing != null;

        private string _editOriginal;

        private void StartEditing(Selectable s) => StartEditing(s, interrupt: true);

        private void StartEditing(Selectable s, bool interrupt)
        {
            GameUi.Select(s);
            var f = s.TryCast<TMPro.TMP_InputField>();
            if (f != null) f.ActivateInputField();
            _editing = s;
            _editText = GameUi.InputText(s) ?? "";
            _editOriginal = f != null ? f.text : null;
            Tts.Speak(Loc.T("edit.start", new { name = GameUi.Label(s) ?? "" }), interrupt: interrupt);
        }

        // ---- the chat's message field ----
        // Like a chat window: landing on it (Tab, arrows) starts typing; Enter sends; Tab / Shift+Tab leave
        // it for the next / previous stop with the draft kept; Escape stops typing, draft kept.
        private bool IsChatField(Selectable s) => s != null && IsChat(_root) && s.gameObject.name == "ChatMessageInputText";

        private ControlId _prevFocus;

        private void AutoEditChat()
        {
            var id = GuideCat.UI.Navigation.FocusedNodeId;
            bool arrived = id != null && !id.Equals(_prevFocus);
            _prevFocus = id;
            if (!arrived || _editing != null || !IsChat(_root) || ScreenManager.Current != this) return;
            var field = Find(_root, "Panel/BtmBar/ChatMessageInputText");
            var sel = field != null ? field.GetComponent<Selectable>() : null;
            if (sel != null && id.Equals(ControlIdOf(sel))) StartEditing(sel, interrupt: false);
        }

        // True when it handled the frame (editing ended or a message went).
        private bool ChatKeys(TMPro.TMP_InputField f)
        {
            bool tab = GuideCat.Input.Kb.Pressed(UnityEngine.InputSystem.Key.Tab);
            bool enter = GuideCat.Input.Kb.Pressed(UnityEngine.InputSystem.Key.Enter) || GuideCat.Input.Kb.Pressed(UnityEngine.InputSystem.Key.NumpadEnter);
            bool escape = GuideCat.Input.Kb.Pressed(UnityEngine.InputSystem.Key.Escape);
            if (!tab && !enter && !escape) return false;
            // The multi-line field may already have taken the key as a character.
            var clean = f.text.Replace("\t", "").TrimEnd('\n', '\r');
            if (clean != f.text) f.text = clean;
            if (enter)
            {
                var send = Find(_root, "Panel/BtmBar/ChatMessageInputText/SendButton");
                var sendSel = send != null ? send.GetComponent<Selectable>() : null;
                if (sendSel != null && !string.IsNullOrWhiteSpace(GameUi.InputText(_editing))) GameUi.Submit(sendSel);
                _editText = GameUi.InputText(_editing) ?? "";
                f.ActivateInputField(); // keep typing
                return true;
            }
            f.DeactivateInputField();
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
            _editing = null;
            if (tab)
            {
                bool back = GuideCat.Input.Kb.Down(UnityEngine.InputSystem.Key.LeftShift) || GuideCat.Input.Kb.Down(UnityEngine.InputSystem.Key.RightShift);
                GuideCat.UI.Navigation.FocusStop(back ? "messages" : "chatactions");
            }
            else Tts.Speak(Loc.T("edit.stopped"), interrupt: true);
            return true;
        }

        private void TrackEditing()
        {
            if (_editing == null)
            {
                // A field that took the keyboard some other way (the game focused it, a click): the mod's
                // keys are off while it has focus (InputManager), so treat it as an edit in progress.
                var sel = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
                var focused = sel != null ? sel.GetComponent<TMPro.TMP_InputField>() : null;
                if (focused == null || !focused.isFocused || _root == null || !focused.transform.IsChildOf(_root.transform)) return;
                _editing = focused;
                _editText = GameUi.InputText(focused) ?? "";
                _editOriginal = focused.text;
                Tts.Speak(Loc.T("edit.start", new { name = GameUi.Label(focused) ?? "" }), interrupt: true);
            }
            var f = _editing.TryCast<TMPro.TMP_InputField>();
            if (f != null && IsChatField(_editing) && ChatKeys(f)) return;
            // Enter keeps the text, Escape restores it; either ends editing. Deselecting stops the field
            // re-activating while it's still the selected object.
            bool enter = GuideCat.Input.Kb.Pressed(UnityEngine.InputSystem.Key.Enter) || GuideCat.Input.Kb.Pressed(UnityEngine.InputSystem.Key.NumpadEnter);
            bool escape = GuideCat.Input.Kb.Pressed(UnityEngine.InputSystem.Key.Escape);
            if (f != null && (enter || escape))
            {
                if (escape && _editOriginal != null) f.text = _editOriginal;
                f.DeactivateInputField();
                UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
                if (enter) f.onSubmit?.Invoke(f.text);
                f.onEndEdit?.Invoke(f.text);
            }
            var now = GameUi.InputText(_editing) ?? "";
            if (f == null || !f.isActiveAndEnabled || !f.isFocused)
            {
                var s = _editing;
                _editing = null;
                Tts.Speak(Loc.T("edit.done", new { value = string.IsNullOrEmpty(now) ? Loc.T("value.blank") : now }), interrupt: true);
                return;
            }
            if (now == _editText) return;
            // Echo the change: what was typed, or what was deleted.
            string said;
            if (now.Length > _editText.Length && now.StartsWith(_editText)) said = now.Substring(_editText.Length);
            else if (now.Length < _editText.Length && _editText.StartsWith(now)) said = _editText.Substring(now.Length);
            else said = now;
            _editText = now;
            Tts.Speak(said.Length == 1 && said == " " ? Loc.T("edit.space") : said, interrupt: true);
        }

        // ---- plain TMP dropdowns (Bubble) ----
        // Their pop-up list isn't the game's MGSDropdown list, so the list is ours: Enter opens it on the
        // current option, Enter on an option sets the dropdown's value (firing its onValueChanged, as a
        // click does), Escape closes it unchanged.
        private TMPro.TMP_Dropdown _plainOpen;

        private void OpenPlainDropdown(TMPro.TMP_Dropdown d)
        {
            _plainOpen = d;
            int cur = d.value >= 0 && d.value < d.options.Count ? d.value : 0;
            GuideCat.UI.Navigation.FocusNode(ControlId.Structural("plainopt:" + PathOf(d.transform) + ":" + cur));
        }

        private void ClosePlainDropdown()
        {
            var d = _plainOpen;
            _plainOpen = null;
            if (d != null) GuideCat.UI.Navigation.FocusNode(ControlIdOf(d));
        }

        private void BuildPlainDropdown(GraphBuilder b, TMPro.TMP_Dropdown d)
        {
            b.BeginStop("dropdown");
            b.PushContext(GameUi.Label(d) ?? Loc.T("value.unlabelled"), Loc.T("role.list"));
            for (int i = 0; i < d.options.Count; i++)
            {
                int index = i;
                var text = GameUi.Clean(d.options[i].text);
                b.AddItem(ControlId.Structural("plainopt:" + PathOf(d.transform) + ":" + i), new NodeVtable
                {
                    Announcements = new[]
                    {
                        new NodeAnnouncement(() => text, kind: AnnouncementKinds.Label),
                        new NodeAnnouncement(() => d.value == index ? Loc.T("state.selected") : null, kind: AnnouncementKinds.Selected),
                    },
                    ControlType = ControlTypes.RadioButton,
                    SearchText = () => text,
                    OnActivate = () =>
                    {
                        d.value = index;
                        d.RefreshShownValue();
                        ClosePlainDropdown();
                    },
                });
            }
            b.PopContext();
        }

        // ---- dropdowns ----

        private static EK.UI.MGSDropdown OpenDropdown(Component root)
        {
            foreach (var d in root.GetComponentsInChildren<EK.UI.MGSDropdown>())
                if (d.isActiveAndEnabled && d.IsExpanded) return d;
            return null;
        }

        // The option toggles of an open dropdown's list (the game builds them as children of m_Dropdown).
        private static List<Toggle> DropdownOptions(EK.UI.MGSDropdown d)
        {
            var list = new List<Toggle>();
            var root = d.m_Dropdown;
            if (root == null) return list;
            foreach (var t in root.GetComponentsInChildren<Toggle>())
                if (t.isActiveAndEnabled) list.Add(t);
            return list;
        }

        private ControlId OptionId(Toggle t) => ControlId.Referenced(t, "opt:" + PathOf(t.transform));
        private ControlId ControlIdOf(Selectable s) => ControlId.Referenced(s, IdOf(s));

        private void BuildDropdown(GraphBuilder b, EK.UI.MGSDropdown d)
        {
            b.BeginStop("dropdown");
            b.PushContext(GameUi.Label(d) ?? Loc.T("value.unlabelled"), Loc.T("role.list"));
            foreach (var opt in DropdownOptions(d))
            {
                var t = opt;
                b.AddItem(OptionId(t), new NodeVtable
                {
                    Announcements = new[]
                    {
                        new NodeAnnouncement(() => GameUi.Clean(t.GetComponentInChildren<TMPro.TMP_Text>()?.text), kind: AnnouncementKinds.Label),
                        new NodeAnnouncement(() => t.isOn ? Loc.T("state.selected") : null, live: true, kind: AnnouncementKinds.Selected),
                    },
                    ControlType = ControlTypes.RadioButton,
                    HoverSound = () => { GameUi.EnsureVisible(t.gameObject); GameUi.Select(t); },
                    OnActivate = () => { GameUi.Select(t); GameUi.Submit(t); },
                });
            }
            b.PopContext();
        }

        // Land on the current option when a dropdown opens; back on the dropdown when it closes.
        private IntPtr _openDropdown;
        private void TrackDropdown()
        {
            if (_root == null) return;
            var open = OpenDropdown(_root);
            IntPtr now = open != null ? open.Pointer : IntPtr.Zero;
            if (now == _openDropdown) return;
            if (open != null)
            {
                foreach (var opt in DropdownOptions(open))
                    if (opt.isOn) { GuideCat.UI.Navigation.FocusNode(OptionId(opt)); break; }
            }
            else
            {
                foreach (var d in _root.GetComponentsInChildren<EK.UI.MGSDropdown>())
                    if (d.Pointer == _openDropdown) { GuideCat.UI.Navigation.FocusNode(ControlIdOf(d)); break; }
            }
            _openDropdown = now;
        }

        // ---- text helpers ----

        /// <summary>The menu's heading: a visible text named like a title/header that isn't a control's
        /// caption, topmost on screen. Null when the menu has none (it then stays silent on entry).</summary>
        public static string Title(Component menu)
        {
            if (IsChat(menu))
            {
                var name = ChatName(menu);
                return name != null ? Loc.T("bubble.chat_title", new { name }) : null;
            }
            var asMenu = menu.TryCast<Menu>();
            if (asMenu != null)
            {
                string named = null;
                try { named = MenuAdapters.For(asMenu)?.Name(asMenu); } catch { }
                if (!string.IsNullOrEmpty(named)) return named;
            }
            TMPro.TMP_Text best = null;
            float bestY = float.MinValue;
            foreach (var t in menu.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text)) continue;
                var n = t.gameObject.name.ToLowerInvariant();
                if (!(n.Contains("title") || n.Contains("header") || n.Contains("heading"))) continue;
                if (GameUi.OwnerOf(t.transform) != null) continue;
                if (LabelsAControl(t)) continue; // a slider's "SFX" title, not the menu's heading
                var r = GameUi.ScreenRect(t.gameObject);
                if (!r.HasValue || !GameUi.OnScreen(t.gameObject, scrollReachable: false)) continue;
                // Several title texts can share the header ("Play with Yourself", "Select a Deck" and the
                // combined "Play with Yourself: Select a Deck"): the topmost band wins, then the longest.
                float y = r.Value.center.y;
                bool higher = y > bestY + UnityEngine.Screen.height * 0.05f;
                bool sameBand = Mathf.Abs(y - bestY) <= UnityEngine.Screen.height * 0.05f;
                if (higher || (sameBand && best != null && GameUi.Clean(t.text).Length > GameUi.Clean(best.text).Length))
                { bestY = Mathf.Max(bestY, y); best = t; }
            }
            if (best != null) return GameUi.Clean(best.text);
            // Settings has no heading text of its own (its tabs say where you are).
            if (menu.TryCast<MenuSettings>() != null) return Loc.T("label.settings");
            return null;
        }

        // A text beside a VALUE control (slider, toggle, dropdown, field) is that control's label, the same
        // rule GameUi.Label uses. Beside a button it's just a neighbour (the header's title next to Back).
        private static bool LabelsAControl(TMPro.TMP_Text t)
        {
            var parent = t.transform.parent;
            if (parent == null) return false;
            // A selector's title is right beside it. One deeper down is something else's: Settings' build
            // number sits next to whole tabs, and two of them hold selectors.
            for (int i = 0; i < parent.childCount; i++)
                if (parent.GetChild(i).GetComponent<EK.UI.MGSListSelector>() is var beside && beside != null && beside.isActiveAndEnabled) return true;
            // Only a control BESIDE the text (a sibling, or directly inside one): a heading whose panel holds
            // a toggle somewhere deeper (Bubble's privacy consent) isn't that toggle's label.
            for (int i = 0; i < parent.childCount; i++)
            {
                var sib = parent.GetChild(i);
                if (sib.Pointer == t.transform.Pointer) continue;
                if (IsValueControl(sib)) return true;
                // A bare wrapper around the control (no text of its own: that text would be ITS label).
                if (sib.GetComponentInChildren<TMPro.TMP_Text>() != null) continue;
                for (int j = 0; j < sib.childCount; j++) if (IsValueControl(sib.GetChild(j))) return true;
            }
            return false;
        }

        private static bool IsValueControl(Transform x)
        {
            var s = x.GetComponent<Selectable>();
            if (s == null || !s.isActiveAndEnabled) return false;
            var k = GameUi.Kind(s);
            return k == ControlKind.Slider || k == ControlKind.Toggle || k == ControlKind.Dropdown || k == ControlKind.InputField;
        }

        /// <summary>All visible non-control text of a popup, in reading order, minus its title.</summary>
        private static string BodyText(Component menu, string title)
        {
            var parts = new List<TMPro.TMP_Text>();
            var rects = new Dictionary<IntPtr, Rect>();
            foreach (var t in menu.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || GameUi.OwnerOf(t.transform) != null) continue;
                // Same exclusions as the text stop: labels and parts of controls are spoken with them.
                if (LabelsAControl(t) || t.GetComponentInParent<EK.UI.MGSListSelector>() != null || t.GetComponent<EK.NavBarSection>() != null) continue;
                var clean = GameUi.Clean(t.text);
                if (string.IsNullOrWhiteSpace(clean) || clean == title || !GameUi.OnScreen(t.gameObject, scrollReachable: false)) continue;
                var r = GameUi.ScreenRect(t.gameObject);
                if (!r.HasValue) continue;
                parts.Add(t);
                rects[t.Pointer] = r.Value;
            }
            var sb = new System.Text.StringBuilder();
            foreach (var row in GameUi.HierarchyRows(GameUi.LayoutOrder(menu.transform, parts, t => t.transform), t => rects[t.Pointer], t => t.transform, UnityEngine.Screen.height * 0.03f))
                foreach (var t in row)
                {
                    if (sb.Length > 0) sb.Append(".!?".IndexOf(sb[sb.Length - 1]) >= 0 ? " " : ". ");
                    sb.Append(GameUi.Clean(t.text));
                }
            return sb.ToString();
        }
    }
}
