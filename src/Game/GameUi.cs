using System;
using System.Collections.Generic;
using EK.UI;
using EK.UI.MenuSystem;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GuideCat.Game
{
    /// <summary>The kinds of game control the mod understands (classified from the game's own classes).</summary>
    public enum ControlKind { Button, Tab, Toggle, Slider, Dropdown, InputField, Other }

    /// <summary>
    /// Reading and operating the game's uGUI controls (the MGS* family). Everything here acts through the
    /// game's own entry points: activation is the control's <see cref="ISubmitHandler.OnSubmit"/> (what a
    /// controller/keyboard submit calls; for MGSButton that's Press + the pressed visual, checked in
    /// Ghidra), sliders move through their value setter (which fires onValueChanged like a drag), and focus
    /// is mirrored into the EventSystem selection so the game's highlight and hover feedback follow ours.
    /// </summary>
    public static class GameUi
    {
        public static ControlKind Kind(Selectable s)
        {
            if (s.TryCast<MGSTab>() != null) return ControlKind.Tab;
            if (s.TryCast<MGSToggle>() != null || s.TryCast<Toggle>() != null) return ControlKind.Toggle;
            if (s.TryCast<MGSSlider>() != null || s.TryCast<Slider>() != null) return ControlKind.Slider;
            if (s.TryCast<MGSDropdown>() != null || s.TryCast<TMPro.TMP_Dropdown>() != null) return ControlKind.Dropdown;
            if (s.TryCast<MGSInputField>() != null || s.TryCast<TMPro.TMP_InputField>() != null) return ControlKind.InputField;
            if (s.TryCast<MGSButton>() != null || s.TryCast<Button>() != null) return ControlKind.Button;
            return ControlKind.Other;
        }

        // ---- labels ----

        /// <summary>The control's spoken name: its own text (MGSButton/MGSTab label, else the first text
        /// inside it), else the title text of the container it sits in (sliders and toggles carry no text;
        /// "SFX" is a sibling "title" next to the slider), else null.</summary>
        public static string Label(Selectable s)
        {
            // A dropdown's own text is its caption, i.e. its current VALUE; its name is the title beside it.
            // A text field's own text is its VALUE; its placeholder ("Change Name") says what it's for.
            if (Kind(s) == ControlKind.InputField)
            {
                var f = s.TryCast<TMPro.TMP_InputField>();
                var ph = f != null && f.placeholder != null ? f.placeholder.TryCast<TMPro.TMP_Text>() : null;
                // A placeholder that's just the current value (Bubble's name field) isn't a name for it.
                if (ph != null && !string.IsNullOrWhiteSpace(ph.text) && StripInvisible(Clean(ph.text)) != StripInvisible(Clean(f.text))) return Clean(ph.text);
                var fieldName = HumanizeName(s.gameObject.name.Replace("InputText", "").Replace("InputField", "").Replace("Input", ""));
                if (fieldName != null) return fieldName;
            }
            string own = Kind(s) == ControlKind.Dropdown || Kind(s) == ControlKind.InputField ? null : OwnText(s);
            if (!string.IsNullOrWhiteSpace(own)) return Clean(own);
            // A button whose texts all belong to a control nested inside it (a shop pack thumbnail wrapping
            // its picture button): it's named by that inner control.
            foreach (var inner in s.GetComponentsInChildren<Selectable>())
            {
                if (inner.Pointer == s.Pointer || !inner.isActiveAndEnabled) continue;
                if (Container(inner)?.Pointer != s.Pointer) continue;
                var innerOwn = OwnText(inner);
                if (!string.IsNullOrWhiteSpace(innerOwn)) return Clean(innerOwn);
            }
            string icon = IconLabel(s.gameObject.name);
            if (icon != null)
            {
                // More than the keyword in the name says what it acts on ("EditAvatarButton").
                var human = HumanizeName(s.gameObject.name);
                if (human != null && human.Contains(" ") && human.ToLowerInvariant().Contains(icon.ToLowerInvariant())) return human;
                return icon; // inside a card it gets the card's name from MenuScreen's context rule
            }
            // An icon-only button named for something else ("TreatsBtn"): its icon sprite says what it is.
            // An "i" beside a text is that text's info button ("Learn more about Treats").
            string spriteIcon = null;
            var k0 = Kind(s);
            bool buttonLike = k0 == ControlKind.Button || k0 == ControlKind.Tab || k0 == ControlKind.Other; // not a dropdown's arrow
            if (buttonLike)
            foreach (var img in s.GetComponentsInChildren<UnityEngine.UI.Image>())
            {
                if (img.sprite == null || !img.sprite.name.StartsWith("Icon")) continue;
                spriteIcon = IconLabel(img.sprite.name.Substring(4));
                if (spriteIcon != null) break;
            }
            if (spriteIcon != null)
            {
                if (spriteIcon == Loc.T("label.info") && s.transform.parent != null)
                    foreach (var t in s.transform.parent.GetComponentsInChildren<TMPro.TMP_Text>())
                    {
                        if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || OwnerOf(t.transform) != null) continue;
                        return Clean(t.text);
                    }
                return spriteIcon;
            }
            // Only VALUE controls are labelled by a neighbouring title (the game puts "SFX" beside its
            // slider); a text-less button's neighbours are other things (the header's menu title).
            var kind = Kind(s);
            // Last resort for a text-less button: its object name ("ProfileTabButton" -> "Profile tab",
            // "FacebookButton" -> "Facebook") beats "unlabelled".
            if (kind == ControlKind.Button || kind == ControlKind.Tab || kind == ControlKind.Other)
                return HandlerName(s) ?? HumanizeName(s.gameObject.name);
            var parent = s.transform.parent;
            if (parent != null)
            {
                foreach (var t in parent.GetComponentsInChildren<TMPro.TMP_Text>())
                {
                    if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text)) continue;
                    // Not text that belongs to some other control (a neighbouring button's caption), nor the
                    // control's own caption (a dropdown's shows its value).
                    var owner = OwnerOf(t.transform);
                    if (owner != null && owner.Pointer != s.Pointer) continue;
                    if (t.transform.IsChildOf(s.transform)) continue;
                    return Clean(t.text);
                }
            }
            // A dropdown with no title beside it is named by its object ("DayDropdown" -> "Day").
            if (kind == ControlKind.Dropdown)
            {
                var n = s.gameObject.name.Replace("Dropdown", "").Replace("(Clone)", "").Trim();
                n = System.Text.RegularExpressions.Regex.Replace(n, "(?<=[a-z0-9])(?=[A-Z])", " ");
                if (n.Length > 0) return n;
            }
            return null;
        }

        // Icon-only buttons (an X, a gear, an "i") have no text: name them from the GameObject name by
        // keyword, through the locale table. Order matters ("SettingsButton" before generic matches).
        private static readonly string[][] IconKeywords =
        {
            new[] { "close", "label.close" }, new[] { "back", "label.back" }, new[] { "settings", "label.settings" },
            new[] { "info", "label.info" }, new[] { "emoji", "label.emoji" }, new[] { "selectnext", "label.next" },
            new[] { "selectprev", "label.previous" }, new[] { "next", "label.next" }, new[] { "prev", "label.previous" },
            new[] { "remove", "label.remove" }, new[] { "edit", "label.edit" }, new[] { "delete", "label.delete" },
            new[] { "help", "label.help" }, new[] { "add", "label.add" }, new[] { "bubble", "label.bubble" },
        };

        // A text-less button's click handler names what it does: "ProfileUI.OnManageAccountButtonPressedCB"
        // -> "Manage account", "OnAvatarClickedCB" -> "Avatar".
        private static string HandlerName(Selectable s)
        {
            var b = s.TryCast<Button>();
            if (b == null) return null;
            int n;
            try { n = b.onClick.GetPersistentEventCount(); } catch { return null; }
            for (int i = 0; i < n; i++)
            {
                var m = b.onClick.GetPersistentMethodName(i);
                if (string.IsNullOrEmpty(m)) continue;
                var core = System.Text.RegularExpressions.Regex.Replace(m, "^(On|_On|_)|(Button)?(Pressed|Clicked|Click|Tapped)?(CB|Callback)?$", "");
                var human = HumanizeName(core);
                if (!string.IsNullOrEmpty(human)) return human;
            }
            return null;
        }

        // "EditAvatarButton" -> "Edit avatar": words of the object name minus UI filler words.
        private static readonly HashSet<string> NameFiller = new HashSet<string> { "button", "btn", "img", "icon", "clone", "tmp", "ui", "popup", "small" };
        private static string HumanizeName(string objectName)
        {
            var spaced = System.Text.RegularExpressions.Regex.Replace(objectName, "(?<=[a-z0-9])(?=[A-Z])|[_\\-()]+", " ");
            var words = new List<string>();
            foreach (var w in spaced.Split(' '))
                if (w.Length > 0 && !NameFiller.Contains(w.ToLowerInvariant())) words.Add(words.Count == 0 ? w : w.ToLowerInvariant());
            return words.Count > 0 ? string.Join(" ", words) : null;
        }

        private static string IconLabel(string objectName)
        {
            var n = objectName.ToLowerInvariant();
            // "PreviewFriendRequestButton" isn't a Previous arrow.
            n = n.Replace("preview", "");
            foreach (var kv in IconKeywords)
                if (n.Contains(kv[0])) return Loc.T(kv[1]);
            return null;
        }

        /// <summary>Does this text belong to <paramref name="s"/> itself, rather than to a control nested
        /// inside it (a promo card's "Learn More" button)?</summary>
        public static bool Owns(Selectable s, TMPro.TMP_Text t)
        {
            var owner = OwnerOf(t.transform);
            return owner != null && owner.Pointer == s.Pointer;
        }

        /// <summary>The control a UI element belongs to: the nearest enclosing Selectable that's a real
        /// control (enabled and interactable). Decorative nested buttons (the Deck Info button's own
        /// "Icon_DeckInfo" child button, which holds its caption) don't count, or the caption would belong
        /// to nothing reachable.</summary>
        public static Selectable OwnerOf(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                var sel = p.GetComponent<Selectable>();
                if (sel == null || !sel.isActiveAndEnabled) continue;
                if (sel.interactable) return sel;
                // Non-interactable: decorative if it sits inside another button (the Deck Info icon
                // button), but itself otherwise (an open tab is non-interactable by design).
                bool nested = false;
                for (var q = p.parent; q != null && !nested; q = q.parent)
                {
                    var outer = q.GetComponent<Selectable>();
                    nested = outer != null && outer.isActiveAndEnabled;
                }
                if (!nested) return sel;
            }
            return null;
        }

        private static string OwnText(Selectable s)
        {
            // A bundle card shows each pack's name: "Beach Day and Kitchen Chaos bundle".
            var bundle = s.GetComponent<EK.BundleHighlightView>();
            if (bundle != null)
            {
                var names = new List<string>();
                foreach (var t in s.GetComponentsInChildren<TMPro.TMP_Text>())
                    if (t.isActiveAndEnabled && Owns(s, t) && t.gameObject.name.Contains("Name") && !string.IsNullOrWhiteSpace(t.text))
                        names.Add(Clean(t.text));
                if (names.Count > 0) return Loc.T("label.bundle", new { names = JoinAnd(names) });
            }
            // A shop item's "Learn More" (the item itself isn't a control): "Learn more: Beach Day Pack".
            var item = ShopItemOf(s);
            if (item != null) return Loc.T("label.learn_more_about", new { item });
            // Image-only promo cards (a featured outfit): name the card by what it advertises.
            if (s.GetComponent<EK.Shop.OutfitHighlightView>() != null) return Loc.T("label.featured_outfit");
            // The button's designated label, but only if it's really this button's: a card's MGSButton can
            // point at its inner "Learn More" caption.
            var b = s.TryCast<MGSButton>();
            if (b != null && b.m_Label != null && b.m_Label.isActiveAndEnabled && Owns(s, b.m_Label)
                && !string.IsNullOrWhiteSpace(b.m_Label.text)) return b.m_Label.text;
            var tab = s.TryCast<MGSTab>();
            if (tab != null && tab.m_Label != null && !string.IsNullOrWhiteSpace(tab.m_Label.text)) return tab.m_Label.text;
            var toggle = s.TryCast<MGSToggle>();
            foreach (var t in s.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || !Owns(s, t)) continue;
                // The toggle's own "On"/"Off" state text isn't its name.
                if (toggle != null && toggle.m_State != null && t.Pointer == toggle.m_State.Pointer) continue;
                return t.text;
            }
            return null;
        }

        /// <summary>A list selector's title: the text beside it in its container ("Language"), not its own
        /// value display. Null when it has none.</summary>
        public static string SelectorTitle(EK.UI.MGSListSelector sel)
        {
            var parent = sel.transform.parent;
            if (parent == null) return null;
            // Only a text NAMED as a title: the difficulty picker shares its container with "Play Time:",
            // "10", "Players:", and the first of those is not its name.
            foreach (var t in parent.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled || t.transform.IsChildOf(sel.transform)) continue;
                if (OwnerOf(t.transform) != null) continue;
                if (!t.gameObject.name.ToLowerInvariant().Contains("title")) continue;
                var c = Clean(t.text);
                if (!string.IsNullOrWhiteSpace(c)) return c;
            }
            // No title beside it (the lobby's difficulty picker): name it by what it picks.
            if (sel.gameObject.name.ToLowerInvariant().Contains("difficulty")) return Loc.T("label.difficulty");
            return null;
        }

        /// <summary>The heading of a paged view's current page (the rulebook's "Player Turn"), or null.</summary>
        public static string PageTitle(EK.UI.EZPaging paging)
        {
            // The rulebook groups its pages into sections (How to Play / Player Turn / Special Combos), shown
            // as clickable headings. The section is the one whose content holds the current page: derived
            // from the page index, it's right the moment the page changes (the heading's own highlight
            // trails by several frames of animation).
            string section = null;
            var pages = paging.m_Pages;
            int i = paging.CurrentPageIndex;
            var root = paging.transform.parent != null ? paging.transform.parent : paging.transform;
            if (pages != null && i >= 0 && i < pages.Count && pages[i] != null)
                foreach (var nb in root.GetComponentsInChildren<EK.NavBarSection>())
                {
                    var content = nb.Content;
                    if (content == null || nb.m_Label == null) continue;
                    if (pages[i].transform.IsChildOf(content.transform)) { section = Clean(nb.m_Label.text); break; }
                }

            // The page's own heading, when it has one ("Two of a Kind"). Never the first body line.
            string header = null;
            if (pages != null && i >= 0 && i < pages.Count && pages[i] != null)
                foreach (var t in pages[i].GetComponentsInChildren<TMPro.TMP_Text>())
                {
                    if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text)) continue;
                    var n = t.gameObject.name.ToLowerInvariant();
                    if (n.Contains("header") || n.Contains("title")) { header = Clean(t.text); break; }
                }

            if (section != null && header != null) return Loc.T("value.section_page", new { section, page = header });
            return section ?? header;
        }

        /// <summary>The rulebook's section headings beside a paged view (clickable text, not controls).</summary>
        public static List<EK.NavBarSection> Sections(EK.UI.EZPaging paging)
        {
            var list = new List<EK.NavBarSection>();
            var root = paging.transform.parent != null ? paging.transform.parent : paging.transform;
            foreach (var nb in root.GetComponentsInChildren<EK.NavBarSection>())
                if (nb.isActiveAndEnabled) list.Add(nb);
            list.Sort((a, b) => a.m_Index.CompareTo(b.m_Index));
            return list;
        }

        /// <summary>"3 of 12" for a list selector, or null when it has no item list.</summary>
        public static string SelectorPosition(EK.UI.MGSListSelector sel)
        {
            var items = sel.m_SelectorItems;
            if (items == null || items.Length < 2) return null;
            return Loc.T("nav.position", new { index = sel.GetSelectedItemIndex() + 1, count = items.Length });
        }

        /// <summary>"A", "A and B", "A, B and C", through the locale's list templates.</summary>
        public static string JoinAnd(IList<string> items)
        {
            if (items.Count == 0) return "";
            string acc = items[items.Count - 1];
            if (items.Count == 1) return acc;
            acc = Loc.T("list.and", new { a = items[items.Count - 2], b = acc });
            for (int i = items.Count - 3; i >= 0; i--) acc = Loc.T("list.comma", new { a = items[i], b = acc });
            return acc;
        }

        /// <summary>An icon button that closes or backs out of the menu (named Close/Back).</summary>
        public static bool IsCloseOrBack(Selectable s)
        {
            var n = s.gameObject.name.ToLowerInvariant();
            return n.Contains("close") || n.Contains("back");
        }

        /// <summary>The control that <paramref name="s"/> is nested inside (a card around its button), or null.</summary>
        public static Selectable Container(Selectable s)
        {
            var p = s.transform.parent;
            return p != null ? OwnerOf(p) : null;
        }

        /// <summary>When <paramref name="s"/> is the Learn More of a shop item that isn't itself a control
        /// (the shop's pack/bundle/pass highlights), the item's name ("Beach Day Pack"), else null.</summary>
        private static string ShopItemOf(Selectable s)
        {
            var t = s.transform.parent;
            for (int up = 0; up < 5 && t != null; up++, t = t.parent)
            {
                var link = t.GetComponent<EK.Shop.ShopHyperlink>();
                if (link == null) continue;
                if (link.m_LearnMoreButton == null || link.m_LearnMoreButton.Pointer != s.Pointer) return null;
                if (t.GetComponent<Selectable>() != null) return null; // the card is the control (main menu)
                var names = new List<string>();
                string title = null;
                foreach (var x in t.GetComponentsInChildren<TMPro.TMP_Text>())
                {
                    if (!x.isActiveAndEnabled || string.IsNullOrWhiteSpace(x.text) || OwnerOf(x.transform) != null) continue;
                    var n = x.gameObject.name;
                    var c = Clean(x.text);
                    if (n.Contains("Title") && title == null) title = c; // a bundle's own name, over its packs'
                    if ((n.Contains("Name") || n.Contains("Lbl") || n.Contains("Title")) && !names.Contains(c)) names.Add(c);
                }
                if (title != null) return title;
                if (names.Count == 0)
                    foreach (var x in t.GetComponentsInChildren<TMPro.TMP_Text>())
                        if (x.isActiveAndEnabled && !string.IsNullOrWhiteSpace(x.text) && OwnerOf(x.transform) == null) { names.Add(Clean(x.text)); break; }
                return names.Count > 0 ? string.Join(" ", names) : null;
            }
            return null;
        }

        /// <summary>A card's own shop-link "Learn More" button: the same destination as the card, so the
        /// card alone represents both.</summary>
        public static bool IsCardsOwnLink(Selectable s)
        {
            var card = Container(s);
            if (card == null) return false;
            var link = card.GetComponent<EK.Shop.ShopHyperlink>();
            return link != null && link.m_LearnMoreButton != null && link.m_LearnMoreButton.Pointer == s.Pointer;
        }

        /// <summary>The control's other visible texts besides its label (a game-mode card's blurb), joined,
        /// or null. Texts belonging to controls nested inside it are theirs, not its.</summary>
        public static string Description(Selectable s)
        {
            string label = Label(s);
            if (ShopItemOf(s) != null) return null; // its only text is the "Learn More" its label already says
            if (Kind(s) == ControlKind.InputField) return null; // its text is its value
            var sb = new System.Text.StringBuilder();
            foreach (var t in s.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                if (!t.isActiveAndEnabled) continue;
                var owner = OwnerOf(t.transform);
                if (owner != null && owner.Pointer != s.Pointer) continue;
                var toggle = s.TryCast<MGSToggle>();
                if (toggle != null && toggle.m_State != null && t.Pointer == toggle.m_State.Pointer) continue;
                var dd = s.TryCast<MGSDropdown>();
                if (dd != null && dd.captionText != null && t.Pointer == dd.captionText.Pointer) continue; // its value
                var td = s.TryCast<TMPro.TMP_Dropdown>(); // a separate type, not MGSDropdown's base
                if (td != null && td.captionText != null && t.Pointer == td.captionText.Pointer) continue;
                var c = Clean(t.text);
                if (string.IsNullOrWhiteSpace(c) || (label != null && label.Contains(c))) continue; // already in the name
                // "Players:" + "2-5" reads as one phrase.
                if (sb.Length > 0) sb.Append(sb[sb.Length - 1] == ':' ? " " : ", ");
                sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        public static string Clean(string text) => string.IsNullOrEmpty(text) ? text : TextUtil.StripRichText(text.Replace('\n', ' '));

        // ---- state ----

        public static bool IsOn(Selectable s)
        {
            var mt = s.TryCast<MGSToggle>();
            if (mt != null) return mt.isOn;
            var t = s.TryCast<Toggle>();
            return t != null && t.isOn;
        }

        public static bool IsSelectedTab(Selectable s)
        {
            var tab = s.TryCast<MGSTab>();
            return tab != null && tab.m_SelectedBackground != null && tab.m_SelectedBackground.enabled;
        }

        /// <summary>Slider position as a whole percent of its range.</summary>
        public static int Percent(Selectable s)
        {
            var ms = s.TryCast<MGSSlider>();
            if (ms != null) return Mathf.RoundToInt(ms.normalizedValue * 100f);
            var us = s.TryCast<Slider>();
            return us != null ? Mathf.RoundToInt(us.normalizedValue * 100f) : 0;
        }

        public static string DropdownValue(Selectable s)
        {
            var d = s.TryCast<MGSDropdown>();
            if (d != null) return d.captionText == null ? null : Clean(d.captionText.text);
            // A plain TMP_Dropdown (Bubble's date of birth): value -1 is "nothing chosen yet".
            var t = s.TryCast<TMPro.TMP_Dropdown>();
            if (t == null) return null;
            if (t.value < 0 || t.value >= t.options.Count) return Loc.T("value.not_set");
            return Clean(t.options[t.value].text);
        }

        /// <summary>A plain TMP_Dropdown (not the game's MGSDropdown): its list is ours to show.</summary>
        public static TMPro.TMP_Dropdown PlainDropdown(Selectable s)
            => s.TryCast<MGSDropdown>() == null ? s.TryCast<TMPro.TMP_Dropdown>() : null;

        public static string InputText(Selectable s)
        {
            var f = s.TryCast<TMPro.TMP_InputField>();
            if (f != null) return StripInvisible(f.text);
            var m = s.TryCast<MGSInputField>();
            return m != null ? StripInvisible(m.text) : null;
        }

        // Bubble pads text with zero-width spaces.
        public static string StripInvisible(string t)
            => t == null ? null : t.Replace("\u200B", "").Replace("\u200C", "").Replace("\u200D", "").Replace("\uFEFF", "");

        // ---- acting ----

        /// <summary>Activate as a controller/keyboard submit would. False when the control can't be
        /// operated right now (not interactable) or has no submit handler.</summary>
        public static bool Submit(Selectable s)
        {
            if (s == null || !s.IsInteractable()) return false;
            var es = EventSystem.current;
            var handler = s.TryCast<ISubmitHandler>();
            if (handler == null || es == null) return false;
            handler.OnSubmit(new BaseEventData(es));
            return true;
        }

        /// <summary>Step a slider by its own step size (or a tenth of its range), as one notch.</summary>
        public static bool AdjustSlider(Selectable s, int sign, bool large)
        {
            if (!s.IsInteractable()) return false;
            var ms = s.TryCast<MGSSlider>();
            if (ms != null)
            {
                float step = ms.stepSize > 0 ? ms.stepSize : (ms.maxValue - ms.minValue) / 10f;
                if (large) step *= 4;
                ms.value = Mathf.Clamp(ms.value + sign * step, ms.minValue, ms.maxValue);
                return true;
            }
            var us = s.TryCast<Slider>();
            if (us == null) return false;
            float ustep = us.wholeNumbers ? 1 : (us.maxValue - us.minValue) / 10f;
            if (large) ustep *= 4;
            us.value = Mathf.Clamp(us.value + sign * ustep, us.minValue, us.maxValue);
            return true;
        }

        /// <summary>Mirror the mod's focus into the game's EventSystem, so its selected highlight and hover
        /// feedback (what controller navigation shows) follow the control we're on.</summary>
        public static void Select(Selectable s)
        {
            var es = EventSystem.current;
            if (es == null || s == null) return;
            if (es.currentSelectedGameObject != null && es.currentSelectedGameObject.Pointer == s.gameObject.Pointer) return;
            es.SetSelectedGameObject(s.gameObject);
        }

        // ---- reachability / layout ----

        /// <summary>Screen-space rect of a UI element (pixels, origin bottom-left), or null.</summary>
        public static Rect? ScreenRect(GameObject go)
        {
            var rt = go.GetComponent<RectTransform>();
            if (rt == null) return null;
            var canvas = go.GetComponentInParent<Canvas>();
            Camera cam = null;
            if (canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) cam = canvas.rootCanvas.worldCamera;
            var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
            rt.GetWorldCorners(corners);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                var p = RectTransformUtility.WorldToScreenPoint(cam, corners[i]);
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
            }
            return new Rect(minX, minY, maxX - minX, maxY - minY);
        }

        /// <summary>Visible to a sighted player: active, at least half of it inside the screen and inside
        /// every masking viewport above it (a carousel shows one card; the rest sit on screen but clipped
        /// by its RectMask2D/Mask), and not faded out by a CanvasGroup.</summary>
        public static bool OnScreen(GameObject go, bool scrollReachable = true)
        {
            if (!go.activeInHierarchy) return false;
            var r = ScreenRect(go);
            if (!r.HasValue) return false;
            var rect = r.Value;
            float area = Mathf.Max(1f, rect.width * rect.height);
            // Scroll-view content is reachable wherever it currently sits (scrolled off, or a carousel's
            // cards beyond the screen edge): focus scrolls it in. Only fading still hides it.
            // Text passes scrollReachable=false: it's read where it's actually visible (the rulebook's
            // current page, not every page in its scroll content).
            if (scrollReachable && InScrollContent(go.transform)) return !FadedOut(go.transform);
            var visible = Intersect(rect, new Rect(0, 0, Screen.width, Screen.height));
            bool groupsDone = false;
            for (var t = go.transform; t != null; t = t.parent)
            {
                if (!groupsDone)
                {
                    var cg = t.GetComponent<CanvasGroup>();
                    if (cg != null && cg.alpha <= 0.01f) return false;
                    if (cg != null && cg.ignoreParentGroups) groupsDone = true;
                }
                if (t.Pointer == go.transform.Pointer) continue;
                if (t.GetComponent<RectMask2D>() != null || t.GetComponent<Mask>() != null)
                {
                    // A scroll view's viewport clips content the player can scroll to: reachable.
                    // (Focus scrolls it into view: EnsureVisible.)
                    if (scrollReachable && ScrollRectFor(t) != null) continue;
                    var mr = ScreenRect(t.gameObject);
                    if (mr.HasValue) visible = Intersect(visible, mr.Value);
                }
                if (visible.width <= 0 || visible.height <= 0) return false;
            }
            return visible.width * visible.height >= 0.5f * area;
        }

        private static bool InScrollContent(Transform t)
        {
            for (var p = t.parent; p != null; p = p.parent)
            {
                var sr = p.GetComponent<ScrollRect>();
                if (sr != null && sr.content != null && t.IsChildOf(sr.content)) return true;
            }
            return false;
        }

        private static bool FadedOut(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                var cg = t.GetComponent<CanvasGroup>();
                if (cg != null && cg.alpha <= 0.01f) return true;
                if (cg != null && cg.ignoreParentGroups) break;
            }
            return false;
        }

        // The ScrollRect whose viewport is (or is the masking parent at) t.
        private static ScrollRect ScrollRectFor(Transform maskTransform)
        {
            for (var p = maskTransform; p != null; p = p.parent)
            {
                var sr = p.GetComponent<ScrollRect>();
                if (sr == null) continue;
                var vp = sr.viewport != null ? sr.viewport.transform : sr.transform;
                return vp.Pointer == maskTransform.Pointer ? sr : null;
            }
            return null;
        }

        /// <summary>Scroll every scroll view above <paramref name="go"/> so it's inside the viewport, as the
        /// game's controller navigation would; no-op when already visible.</summary>
        public static void EnsureVisible(GameObject go)
        {
            var rt = go.GetComponent<RectTransform>();
            if (rt == null) return;
            for (var p = go.transform.parent; p != null; p = p.parent)
            {
                var sr = p.GetComponent<ScrollRect>();
                if (sr == null || sr.content == null) continue;
                var vp = sr.viewport != null ? sr.viewport : sr.GetComponent<RectTransform>();
                var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
                rt.GetWorldCorners(corners);
                Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 l = vp.InverseTransformPoint(corners[i]);
                    min = Vector2.Min(min, l); max = Vector2.Max(max, l);
                }
                var view = vp.rect;
                float dx = 0, dy = 0;
                if (sr.vertical)
                {
                    if (max.y > view.yMax) dy = view.yMax - max.y;
                    else if (min.y < view.yMin) dy = view.yMin - min.y;
                }
                if (sr.horizontal)
                {
                    if (min.x < view.xMin) dx = view.xMin - min.x;
                    else if (max.x > view.xMax) dx = view.xMax - max.x;
                }
                if (dx != 0 || dy != 0)
                {
                    sr.StopMovement();
                    sr.content.anchoredPosition += new Vector2(dx, dy);
                }
            }
        }

        private static Rect Intersect(Rect a, Rect b)
        {
            float xMin = Mathf.Max(a.xMin, b.xMin), yMin = Mathf.Max(a.yMin, b.yMin);
            float xMax = Mathf.Min(a.xMax, b.xMax), yMax = Mathf.Min(a.yMax, b.yMax);
            return xMax <= xMin || yMax <= yMin ? new Rect(0, 0, 0, 0) : Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        /// <summary>
        /// Order elements under <paramref name="root"/> the way the screen is laid out, using the hierarchy
        /// for grouping and geometry for order: walk the tree, and at each level order the child containers
        /// that hold elements by their on-screen rects. Two containers that overlap substantially in
        /// vertical span are side-by-side columns (left before right, a whole column at a time); otherwise
        /// the higher one comes first. Container rects (the panel), not their contents, decide, which is
        /// what keeps a two-column settings page column-by-column.
        /// </summary>
        public static List<T> LayoutOrder<T>(Transform root, IList<T> items, Func<T, Transform> transformOf)
        {
            var itemAt = new Dictionary<IntPtr, T>();
            var holds = new HashSet<IntPtr>(); // transforms on the path from root to some element
            foreach (var it in items)
            {
                var t = transformOf(it);
                itemAt[t.Pointer] = it;
                for (var p = t; p != null; p = p.parent)
                {
                    if (!holds.Add(p.Pointer)) break;
                    if (p.Pointer == root.Pointer) break;
                }
            }
            var result = new List<T>(items.Count);
            Walk(root, itemAt, holds, result);
            return result;
        }

        private static void Walk<T>(Transform t, Dictionary<IntPtr, T> itemAt, HashSet<IntPtr> holds, List<T> result)
        {
            if (itemAt.TryGetValue(t.Pointer, out var item)) result.Add(item);
            var candidates = new List<Transform>();
            var panels = new List<Rect>();
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i);
                if (!holds.Contains(c.Pointer)) continue;
                candidates.Add(c);
                panels.Add(ScreenRect(c.gameObject) ?? new Rect(0, 0, 0, 0));
            }
            var held = new List<Rect>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++) held.Add(HeldBounds(candidates[i], itemAt, holds) ?? panels[i]);

            var order = new List<int>();
            for (int i = 0; i < candidates.Count; i++)
            {
                // Insertion by the layout rule (pairwise, so a stable insertion beats a comparator sort).
                int at = order.Count;
                while (at > 0 && Before(panels[i], held[i], panels[order[at - 1]], held[order[at - 1]])) at--;
                order.Insert(at, i);
            }
            foreach (var i in order) Walk(candidates[i], itemAt, holds, result);
        }

        // Does block a come before block b? Side by side (columns) when the PANELS sit beside each other:
        // horizontally disjoint and mostly sharing a vertical span; then left first. Otherwise stacked,
        // ordered by the top of what each actually holds (a panel stretched over the whole window would
        // otherwise claim the top of the screen).
        private static bool Before(Rect aPanel, Rect aHeld, Rect bPanel, Rect bHeld)
        {
            bool disjointX = aPanel.xMax <= bPanel.xMin + 1 || bPanel.xMax <= aPanel.xMin + 1;
            float overlap = Mathf.Min(aPanel.yMax, bPanel.yMax) - Mathf.Max(aPanel.yMin, bPanel.yMin);
            float minH = Mathf.Min(aPanel.height, bPanel.height);
            if (disjointX && minH > 0 && overlap > 0.5f * minH) return aPanel.xMin < bPanel.xMin;
            return aHeld.yMax > bHeld.yMax + 1f;
        }

        // Union of the screen rects of the elements under t.
        private static Rect? HeldBounds<T>(Transform t, Dictionary<IntPtr, T> itemAt, HashSet<IntPtr> holds)
        {
            Rect? acc = null;
            void Visit(Transform x)
            {
                if (itemAt.ContainsKey(x.Pointer))
                {
                    var r = ScreenRect(x.gameObject);
                    if (r.HasValue)
                        acc = acc.HasValue ? Rect.MinMaxRect(Mathf.Min(acc.Value.xMin, r.Value.xMin), Mathf.Min(acc.Value.yMin, r.Value.yMin),
                                                             Mathf.Max(acc.Value.xMax, r.Value.xMax), Mathf.Max(acc.Value.yMax, r.Value.yMax))
                                           : r;
                }
                for (int i = 0; i < x.childCount; i++)
                {
                    var c = x.GetChild(i);
                    if (holds.Contains(c.Pointer)) Visit(c);
                }
            }
            Visit(t);
            return acc;
        }


        /// <summary>Group elements already in HIERARCHY order (GetComponentsInChildren is depth-first, which
        /// follows the designer's grouping: a two-column settings page lists its left column before its
        /// right) into rows: consecutive siblings of one parent whose vertical centres are within
        /// <paramref name="rowBand"/> sit side by side, so they become a left/right row. Within a row,
        /// left to right.</summary>
        public static List<List<T>> HierarchyRows<T>(IList<T> items, Func<T, Rect> rectOf, Func<T, Transform> transformOf, float rowBand)
        {
            var rows = new List<List<T>>();
            foreach (var it in items)
            {
                var last = rows.Count > 0 ? rows[rows.Count - 1] : null;
                if (last != null
                    && transformOf(last[0]).parent != null && transformOf(it).parent != null
                    && transformOf(last[0]).parent.Pointer == transformOf(it).parent.Pointer
                    && Mathf.Abs(rectOf(last[0]).center.y - rectOf(it).center.y) <= rowBand)
                    last.Add(it);
                else rows.Add(new List<T> { it });
            }
            foreach (var row in rows) row.Sort((a, b) => rectOf(a).center.x.CompareTo(rectOf(b).center.x));
            return rows;
        }

        /// <summary>Order elements the way a sighted player reads them: top to bottom (by row band), then
        /// left to right. Elements whose vertical centres are within <paramref name="rowBand"/> of the
        /// row's first element share a row.</summary>
        public static List<List<T>> ReadingRows<T>(IList<T> items, Func<T, Rect> rectOf, float rowBand)
        {
            var sorted = new List<T>(items);
            sorted.Sort((a, b) => rectOf(b).center.y.CompareTo(rectOf(a).center.y));
            var rows = new List<List<T>>();
            foreach (var it in sorted)
            {
                var last = rows.Count > 0 ? rows[rows.Count - 1] : null;
                if (last != null && Mathf.Abs(rectOf(last[0]).center.y - rectOf(it).center.y) <= rowBand) last.Add(it);
                else rows.Add(new List<T> { it });
            }
            foreach (var row in rows) row.Sort((a, b) => rectOf(a).center.x.CompareTo(rectOf(b).center.x));
            return rows;
        }

        // ---- menus ----

        public static MenuManager Manager => MenuManager.Instance;

        public static Menu ActiveRoot()
        {
            var mm = Manager;
            return mm != null ? mm.GetActiveRootMenu() : null;
        }

        public static Menu Overlay()
        {
            var mm = Manager;
            return mm != null ? mm.GetCurrentOverlay() : null;
        }
    }
}
