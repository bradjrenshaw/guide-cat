using System;
using System.Collections.Generic;
using EK.Data;
using EK.FTUE;
using EK.Logic;
using GuideCat.Screens;
using UnityEngine.UI;

namespace GuideCat.Game
{
    /// <summary>
    /// The game's tutorial (its "FTUE"): a rigged two-player game run by <c>FTUEGameLogic</c>, which walks a
    /// list of objectives and shows one message per step (<c>FTUESteps.m_ActiveFTUEPopups</c>: step ->
    /// <c>FTUEMsgInGame</c>). Read from the game's code and a played run:
    /// <list type="bullet">
    /// <item>Some messages wait for a button (<c>HasConfirmStep</c>: "How It Works...", "That's It!"):
    /// those become a prompt on the table, their text as lines, then their buttons.</item>
    /// <item>The rest are instructions ("CLICK to select a card") that stay up until the objective is met.
    /// They're spoken with the keyboard way of doing the same thing, and stay readable (H, and the first
    /// line of the table stop).</item>
    /// <item>Three objectives wait for INPUT events the mod doesn't otherwise send, because it plays cards
    /// through the play dispatchers: selecting a card (<c>SelectCardDispatcher</c>, a CardView), inspecting
    /// one (<c>InspectCardDispatcher</c>, after the game view enters its Inspect input state, as
    /// GameView.Update does) and dismissing the inspect view (its Close button). Here they're sent for:
    /// focus on the asked-for card, F2 on it, and Escape / F2 again. In the combo step the game's own list
    /// of selected cards is kept equal to the cards marked with Space.</item>
    /// <item>The other objectives are ordinary actions (play this card, draw, pick a card): the mod's
    /// normal keys do them, and the game itself refuses anything else during that step.</item>
    /// </list>
    /// Outside the tutorial none of this does anything.
    /// </summary>
    public static class Tutorial
    {
        public static FTUEGameLogic Logic
        {
            get { try { return Table.Context?.GameLogic?.TryCast<FTUEGameLogic>(); } catch { return null; } }
        }

        public static bool Active => Logic != null;

        // ---- the message on screen ----

        private static FTUEMsgInGame Message(out FTUESteps.EFTUESTEP step)
        {
            step = default;
            FTUEMsgInGame found = null;
            try
            {
                var popups = EK.AppController.Instance?.FTUEController?.m_FtueSteps?.m_ActiveFTUEPopups;
                if (popups == null) return null;
                foreach (var kv in popups)
                {
                    var m = kv.Value;
                    if (m == null || !m.gameObject.activeInHierarchy) continue;
                    found = m;
                    step = kv.Key;
                }
            }
            catch { }
            return found;
        }

        private static bool InControl(TMPro.TMP_Text t, UnityEngine.Transform root)
        {
            for (var p = t.transform; p != null && p != root; p = p.parent)
                if (p.GetComponent<Selectable>() != null) return true;
            return false;
        }

        /// <summary>The message's text as lines, in its own order. A text that carries on the sentence
        /// before it is joined to it ("In the deck of cards are some" + "exploding kittens"); a panel's
        /// title leads its text ("Pass: Play no cards."); and the "OR" the last panel draws between its two
        /// boxes (but keeps after both in its hierarchy) is put between them.</summary>
        private static List<string> Lines(FTUEMsgInGame msg)
        {
            var lines = new List<string>();
            string title = null;   // a panel title waiting for its text
            string between = null; // the "OR" between two panels
            int panels = 0, secondPanelAt = -1;
            foreach (var t in msg.GetComponentsInChildren<TMPro.TMP_Text>(false))
            {
                if (!t.isActiveAndEnabled || InControl(t, msg.transform)) continue;
                string name = t.gameObject.name;
                foreach (var raw in (t.text ?? "").Split('\n'))
                {
                    var s = GameUi.Clean(raw);
                    if (string.IsNullOrWhiteSpace(s)) continue;
                    s = s.Trim();
                    if (name == "TextPanelTitle")
                    {
                        title = s;
                        if (++panels == 2) secondPanelAt = lines.Count;
                        continue;
                    }
                    if (name == "Text (TMP)" && panels >= 2) { between = s; continue; }
                    if (title != null) { s = Loc.T("tutorial.titled", new { title, text = s }); title = null; }
                    // A piece that carries on the sentence before it (lower case, no stop before).
                    else if (lines.Count > 0 && char.IsLower(s[0]) && !EndsSentence(lines[lines.Count - 1]))
                    {
                        lines[lines.Count - 1] += " " + s;
                        continue;
                    }
                    lines.Add(s);
                }
            }
            if (title != null) lines.Add(title);
            if (between != null) lines.Insert(secondPanelAt >= 0 && secondPanelAt <= lines.Count ? secondPanelAt : lines.Count, between);
            // The game's instructions have no full stop; lines are spoken one after another.
            for (int i = 0; i < lines.Count; i++)
                if (!EndsSentence(lines[i])) lines[i] += ".";
            return lines;
        }

        private static bool EndsSentence(string s)
        {
            char end = s[s.Length - 1];
            return end == '.' || end == '!' || end == '?' || end == ':';
        }

        private static List<Selectable> Buttons(FTUEMsgInGame msg)
        {
            var list = new List<Selectable>();
            foreach (var s in msg.GetComponentsInChildren<Selectable>(false))
                if (s.isActiveAndEnabled && s.TryCast<Scrollbar>() == null) list.Add(s);
            return list;
        }

        // ---- messages that wait for a button: a prompt ----

        /// <summary>Changes whenever a different button-message is up (0 = none): the table screen moves
        /// focus to the prompt when it does.</summary>
        public static long PromptToken
        {
            get
            {
                if (!Active) return 0;
                var msg = Message(out _);
                if (msg == null || !msg.HasConfirmStep()) return 0;
                // A panel with pages ("That's It!") is a new prompt on each page.
                return msg.Pointer.ToInt64() ^ ((long)PageOf(Lines(msg)) << 40);
            }
        }

        private static int PageOf(List<string> lines) => string.Join("|", lines).GetHashCode() & 0xFFFF;

        internal static TablePrompts.Prompt Prompt()
        {
            if (!Active) return null;
            var msg = Message(out _);
            if (msg == null || !msg.HasConfirmStep()) return null;
            var p = new TablePrompts.Prompt { Title = Loc.T("tutorial.name") };
            var lines = Lines(msg);
            int page = PageOf(lines); // in the keys: another page is other items, so it's read from the top
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                p.Options.Add(new TablePrompts.Option { Key = "tut:" + page + ":line:" + i, Label = () => line, Text = true });
            }
            foreach (var b in Buttons(msg))
            {
                var button = b;
                string name = button.gameObject.name;
                string label = name == "BtnRightArrow" ? Loc.T("tutorial.next_page")
                    : name == "BtnLeftArrow" ? Loc.T("tutorial.prev_page")
                    : GameUi.Label(button);
                if (string.IsNullOrWhiteSpace(label)) continue;
                p.Options.Add(new TablePrompts.Option
                {
                    Key = "tut:" + page + ":btn:" + name,
                    Label = () => label,
                    Choose = () =>
                    {
                        // Not pressable while the panel is still sliding in.
                        if (!GameUi.Submit(button)) Tts.Speak(Loc.T("tutorial.not_ready"), interrupt: true);
                    },
                });
            }
            return p;
        }

        // ---- instructions ----

        /// <summary>The instruction on screen with the keyboard way to do it, or null (no tutorial, no
        /// message, or a message that's a prompt).</summary>
        public static string Instruction()
        {
            if (!Active) return null;
            var msg = Message(out var step);
            if (msg == null || msg.HasConfirmStep()) return null;
            var lines = Lines(msg);
            if (lines.Count == 0) return null;
            string text = string.Join(" ", lines);
            string hint = Hint(step);
            return string.IsNullOrEmpty(hint) ? text : Loc.T("tutorial.with_hint", new { text, hint });
        }

        private static string Hint(FTUESteps.EFTUESTEP step)
        {
            string key = "tutorial.hint." + step;
            if (Localization.LocalizationManager.GetOrDefault("ui", key, null) == null) return null;
            return Loc.T(key, new
            {
                card = ExpectedCardName() ?? Loc.T("tutorial.the_card"),
                play = HelpScreen.FirstKey("ui.activate"),
                mark = HelpScreen.FirstKey("game.mark"),
                inspect = HelpScreen.TableKey("ui.tooltip"),
                back = HelpScreen.FirstKey("ui.back"),
                draw = HelpScreen.FirstKey("game.draw"),
                nope = HelpScreen.FirstKey("game.nope"),
            });
        }

        // The card the current objective is about, as named in the hand.
        private static string ExpectedCardName()
        {
            var obj = Logic?.m_CurrentFTUEObjective;
            if (obj == null) return null;
            EK.DataStore.ECardType type;
            var ci = obj.TryCast<CardInputFTUEObjective>();
            var sc = obj.TryCast<SelectComboInputFTUEObjective>();
            var pc = obj.TryCast<ActionPlayCardsFTUEObjective>();
            if (ci != null) type = ci.m_ExpectedCardType;
            else if (sc != null) type = sc.m_ExpectedCardType;
            else if (pc != null && pc.m_ExpectedCardTypes != null && pc.m_ExpectedCardTypes.Count > 0) type = pc.m_ExpectedCardTypes[0];
            else return null;
            foreach (var c in Table.Hand(Table.Me))
                if (c.CardType == type) return Table.CardName(c);
            return null;
        }

        /// <summary>A refusal ("You can't play Favor now") with what the tutorial is waiting for, when it is.</summary>
        public static string WithReminder(string line)
        {
            var text = Instruction();
            if (text == null) return line;
            if (!EndsSentence(line)) line += ".";
            return line + " " + Loc.T("tutorial.instruction", new { text });
        }

        // ---- per-frame: announce, and send the select input ----

        private static IntPtr _announced;
        private static IntPtr _selectObjective;
        private static string _selectCard;

        public static void Tick()
        {
            if (!Active) { _announced = IntPtr.Zero; _selectObjective = IntPtr.Zero; return; }
            var msg = Message(out _);
            if (msg != null && msg.Pointer != _announced)
            {
                if (msg.HasConfirmStep()) _announced = msg.Pointer; // the prompt speaks for itself
                else
                {
                    var text = Instruction();
                    if (text != null)
                    {
                        _announced = msg.Pointer;
                        TableEvents.SayBanner(Loc.T("tutorial.instruction", new { text }));
                    }
                }
            }
            SendSelect();
            SyncComboSelection();
        }

        // "Select a card": the game waits for its select-card input for the asked-for card. In the mod,
        // being on a card IS having it selected, so focus on that card sends it (once per card).
        private static void SendSelect()
        {
            var obj = Logic?.m_CurrentFTUEObjective;
            var ci = obj != null && obj.IsActive ? obj.TryCast<CardInputFTUEObjective>() : null;
            var select = Table.Input?.SelectCardDispatcher;
            if (ci == null || select == null || ci.m_InputEventDispatcher == null || ci.m_InputEventDispatcher.Pointer != select.Pointer) return;
            var card = FocusedHandCard();
            if (card == null) return;
            if (obj.Pointer == _selectObjective && card.UniqueId == _selectCard) return;
            _selectObjective = obj.Pointer;
            _selectCard = card.UniqueId;
            var view = ViewOf(card);
            if (view != null) select.Dispatch(view);
        }

        private static GameCard FocusedHandCard()
        {
            var id = UI.Navigation.FocusedNodeId?.StructuralKey as string;
            if (id == null || !id.StartsWith("card:")) return null;
            var uid = id.Substring("card:".Length);
            foreach (var c in Table.Hand(Table.Me))
                if (c.UniqueId == uid) return c;
            return null;
        }

        private static EK.View.CardView ViewOf(GameCard card)
        {
            var hand = UnityEngine.Object.FindObjectOfType<EK.View.HandView>();
            if (hand == null || card == null) return null;
            foreach (var cv in hand.GetComponentsInChildren<EK.View.CardView>())
                if (cv.GameCard != null && cv.GameCard.UniqueId == card.UniqueId) return cv;
            return null;
        }

        // ---- inspect ----

        private static EK.View.InspectView OpenInspectView()
        {
            var iv = UnityEngine.Object.FindObjectOfType<EK.View.InspectView>();
            return iv != null && iv.gameObject.activeInHierarchy ? iv : null;
        }

        /// <summary>Close the game's inspect view if it's open (the tutorial's "dismiss" step). True when
        /// it was open.</summary>
        public static bool CloseInspect()
        {
            if (!Active) return false;
            var iv = OpenInspectView();
            if (iv == null) return false;
            // Closing sends the game's inspect event with no card, and an objective waiting for a
            // particular card throws on that (seen once: the state below was then left set for good).
            try
            {
                bool pressed = false;
                foreach (var s in iv.GetComponentsInChildren<Selectable>(false))
                    if (s.gameObject.name == "CloseButton" && GameUi.Submit(s)) { pressed = true; break; }
                if (!pressed) iv.CloseInspectView();
            }
            catch (Exception e) { Main.Log?.Error("[tutorial] closing the inspect view: " + e.Message); }
            ReleaseInspectState();
            return true;
        }

        // GameView keeps ONE active "global input view" (m_ActiveGlobalInputViews: Inspect, EmojiPicker,
        // Settings, DeckInfo), and _SetActiveGlobalInputViewState refuses while any is set. With the mouse,
        // Inspect is set while the button is HELD and cleared when it's let go (_OnStopInspectInputAction);
        // the inspect view itself stays up until clicked away. A key press has no "let go", so the state
        // is cleared by hand: left set, nothing could be inspected again and the tutorial's inspect step
        // could never be completed (seen: F2 on another card first, then F2 on the asked-for card did nothing).
        private static void ReleaseInspectState()
        {
            var game = UnityEngine.Object.FindObjectOfType<EK.View.GameView>();
            if (game != null && (game.m_ActiveGlobalInputViews & EK.View.GameView.EGlobalInputView.Inspect) != 0)
                game._UnsetActiveGlobalInputViewState(EK.View.GameView.EGlobalInputView.Inspect);
        }

        /// <summary>F2 on a hand card. During the "inspect a card" step, on the card that step asks for,
        /// this opens the game's own inspect view for it (the card's rules are spoken as always); with the
        /// view open it closes it instead (returns true: nothing more to say). Any other card is just read.</summary>
        public static bool OnInspectKey(GameCard card)
        {
            if (!Active) return false;
            if (CloseInspect()) return true;
            var obj = Logic?.m_CurrentFTUEObjective;
            var ci = obj != null && obj.IsActive ? obj.TryCast<CardInputFTUEObjective>() : null;
            var inspect = Table.Input?.InspectCardDispatcher;
            if (ci == null || inspect == null || ci.m_InputEventDispatcher == null || ci.m_InputEventDispatcher.Pointer != inspect.Pointer) return false;
            if (card == null || card.CardType != ci.m_ExpectedCardType) return false; // the step is about one card
            var view = ViewOf(card);
            var game = UnityEngine.Object.FindObjectOfType<EK.View.GameView>();
            if (view == null || game == null) return false;
            // As GameView.Update does for a held click: enter the Inspect input state, send the event; then
            // "let go" (see ReleaseInspectState).
            if (game._SetActiveGlobalInputViewState(EK.View.GameView.EGlobalInputView.Inspect))
            {
                inspect.Dispatch(view);
                ReleaseInspectState();
            }
            return false;
        }

        // ---- combos ----

        // "Select two cards with the same name": SelectComboInputFTUEObjective counts select inputs for
        // cards of its type, TOGGLING each card it's given in m_SelectedCards, and is done at its count.
        // The mod's marks (Space) are the truth here: every frame of that step, a card whose mark and
        // whose place in the game's list disagree gets one select input. Sending the input only when
        // Space is pressed went wrong as soon as the two differed (a refused Enter clears the marks but
        // not the game's list: the next Space then UNselected the card for the game).
        private static void SyncComboSelection()
        {
            var obj = Logic?.m_CurrentFTUEObjective;
            var sc = obj != null && obj.IsActive ? obj.TryCast<SelectComboInputFTUEObjective>() : null;
            var select = Table.Input?.SelectCardDispatcher;
            if (sc == null || select == null) return;
            var marked = TableScreen.Instance.Marked;
            var chosen = sc.m_SelectedCards;
            foreach (var card in Table.Hand(Table.Me))
            {
                if (card.CardType != sc.m_ExpectedCardType) continue;
                var view = ViewOf(card);
                if (view == null) continue;
                bool want = false;
                for (int i = 0; i < marked.Count; i++) if (marked[i] == card.UniqueId) { want = true; break; }
                bool has = false;
                if (chosen != null)
                    for (int i = 0; i < chosen.Count; i++) if (chosen[i] != null && chosen[i].Pointer == view.Pointer) { has = true; break; }
                if (want == has) continue;
                select.Dispatch(view);
                return; // one a frame: the objective may complete (and stop being current) on this one
            }
        }
    }
}
