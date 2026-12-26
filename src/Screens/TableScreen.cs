using System;
using System.Collections.Generic;
using EK.Data;
using EK.Logic.Player;
using GuideCat.Game;
using GuideCat.Input;
using GuideCat.UI;
using GuideCat.UI.Graph;

namespace GuideCat.Screens
{
    /// <summary>
    /// The game table. Three Tab stops:
    /// <list type="bullet">
    /// <item><b>Hand</b>: your cards ("Defuse, card, rule"). Enter plays the card; Space marks cards for a
    /// combo, and Enter then plays the marked pair/triple. F2 reads a card's full rules. F1 lists the keys.</item>
    /// <item><b>Table</b>: whose turn, the draw pile (size, explode chance as the explode-o-meter shows it),
    /// the discard pile, and every player's hand size.</item>
    /// <item><b>Actions</b>: Draw a card; Nope while you can react with one.</item>
    /// </list>
    /// Hotkeys (Game category, live only here): D draw, N nope, S status, P players, Space mark.
    /// Every action is one of the game's own input events (<see cref="Table.Input"/>), the same ones its UI
    /// fires, so the game validates, animates and resolves it normally (a play it refuses is announced by
    /// the event layer).
    /// </summary>
    public sealed class TableScreen : Screen
    {
        public static readonly TableScreen Instance = new TableScreen();

        public override string Key => "table";
        public override int Layer => -10; // under every menu: in-game settings and deck info stack on top
        public override bool IsActive() => Table.InGame;
        public override string ScreenName => Loc.T("table.name");

        // The table is wherever the game takes place, then what's on it.
        public override string Description
        {
            get
            {
                var place = Localization.Art.Of("location." + Table.Data?.LocationId);
                var table = Localization.Art.Of("screen.table");
                return place == null ? table : place + " " + table;
            }
        }

        private static readonly InputCategory[] Categories = { InputCategory.Game, InputCategory.UI };
        public override IReadOnlyList<InputCategory> InputCategories => Categories;

        // Cards marked for a combo, by GameCard.UniqueId. Pruned to the hand every build.
        private readonly List<string> _marked = new List<string>();

        /// <summary>The cards marked for a combo (GameCard.UniqueId).</summary>
        public IReadOnlyList<string> Marked => _marked;
        private readonly Dictionary<string, GameCard> _hand = new Dictionary<string, GameCard>();

        // ---- graph ----

        public override void Build(GraphBuilder b)
        {
            var me = Table.Me;
            if (me == null) return;

            _hand.Clear();
            var cards = Table.Hand(me);
            foreach (var c in cards) _hand[c.UniqueId] = c;
            _marked.RemoveAll(id => !_hand.ContainsKey(id));

            // A decision the game is waiting on comes first (and takes focus when it starts: OnUpdate).
            var prompt = TablePrompts.For(Table.MyState);
            if (prompt != null)
            {
                b.BeginStop("prompt");
                b.PushContext(prompt.Title, Loc.T("role.list"));
                foreach (var o in prompt.Options)
                {
                    var opt = o;
                    var parts = new List<NodeAnnouncement> { new NodeAnnouncement(opt.Label, kind: AnnouncementKinds.Label) };
                    if (opt.Detail != null) parts.Add(new NodeAnnouncement(opt.Detail, kind: AnnouncementKinds.Tooltip));
                    b.AddItem(ControlId.Structural("prompt:" + opt.Key), new NodeVtable
                    {
                        Announcements = parts,
                        ControlType = opt.Text ? ControlTypes.Text : ControlTypes.Button,
                        Description = opt.Card == null ? null : () => Localization.Art.Card(opt.Card.CardContentId),
                        OnActivate = opt.Choose,
                    });
                }
                b.PopContext();
            }

            // E: the game's emoji picker as a list (sends through the picker's own callback).
            if (_reactionsOpen)
            {
                b.BeginStop("reactions");
                b.PushContext(Loc.T("table.reactions"), Loc.T("role.list"));
                for (int i = 0; i < EmojiNames.Length; i++)
                {
                    int index = i;
                    b.AddItem(ControlId.Structural("emoji:" + i), new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(() => Loc.T("emoji." + EmojiNames[index]), kind: AnnouncementKinds.Label) },
                        ControlType = ControlTypes.Button,
                        Description = () => Localization.Art.Of("emoji." + Table.Me?.Customisation?.EmojiPackId + "." + EmojiNames[index]),
                        OnActivate = () => SendEmoji(index),
                    });
                }
                b.PopContext();
            }

            b.BeginStop("hand");
            b.PushContext(Loc.N("table.hand", cards.Count, new { count = cards.Count }));
            foreach (var c in cards)
            {
                var card = c;
                b.AddItem(ControlId.Structural("card:" + card.UniqueId), CardVtable(card));
            }
            if (cards.Count == 0)
                b.AddLabel(ControlId.Structural("hand:empty"), () => Loc.T("table.hand_empty"));
            b.PopContext();

            b.BeginStop("table");
            // The tutorial's standing instruction ("CLICK to select a card", with the keyboard way).
            if (Tutorial.Instruction() != null)
                b.AddLabel(ControlId.Structural("t:tutorial"), () => { var t = Tutorial.Instruction(); return t != null ? Loc.T("tutorial.instruction", new { text = t }) : ""; });
            b.AddLabel(ControlId.Structural("t:turn"), TurnLine);
            b.AddItem(ControlId.Structural("t:draw"), new NodeVtable
            {
                Announcements = new[] { new NodeAnnouncement(DrawLine) },
                Description = () => Localization.Art.Of("cardback." + Table.Me?.Customisation?.CardBackId),
            });
            // The discard pile is public: Right (or Enter) opens it, top card first.
            var discards = Table.Discards;
            if (discards.Count == 0) b.AddLabel(ControlId.Structural("t:discard"), DiscardLine);
            else
            {
            b.BeginGroup(ControlId.Structural("t:discard"), new NodeVtable
            {
                Announcements = new[] { new NodeAnnouncement(DiscardLine, kind: AnnouncementKinds.Label) },
                ControlType = ControlTypes.Text,
                Description = () => Localization.Art.Card(Table.TopDiscard?.CardContentId), // the card lying face up on it
            });
            for (int i = 0; i < discards.Count; i++)
            {
                var card = discards[i];
                var content = card.CardContentId;
                b.AddItem(ControlId.Structural("t:discard:" + card.UniqueId), new NodeVtable
                {
                    Announcements = new[]
                    {
                        new NodeAnnouncement(() => Table.CardName(card), kind: AnnouncementKinds.Label),
                        new NodeAnnouncement(() => CardText.Rules(content), kind: AnnouncementKinds.Tooltip),
                    },
                    ControlType = ControlTypes.Card,
                    Description = () => Localization.Art.Card(content),
                    OnTooltip = () => Tts.Speak(CardText.ExtendedRules(content) ?? Loc.T("nav.no_details"), interrupt: true),
                });
            }
            b.EndGroup();
            }
            foreach (var p in Table.Players)
            {
                var id = p.PlayerId;
                b.AddItem(ControlId.Structural("t:player:" + id), new NodeVtable
                {
                    Announcements = new[] { new NodeAnnouncement(() => PlayerLine(Table.Player(id))) },
                    Description = () => Localization.Art.Player(Table.Player(id)?.Customisation),
                });
            }

            b.AddLabel(ControlId.Structural("t:next"), NextLine);

            b.BeginStop("actions");
            b.AddItem(ControlId.Structural("a:draw"), new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(() => Loc.T("table.draw_card"), kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(() => CanDraw() ? null : Loc.T("state.disabled"), live: true, kind: AnnouncementKinds.Enabled),
                },
                ControlType = ControlTypes.Button,
                OnActivate = Draw,
            });
            if (HasNope())
                b.AddItem(ControlId.Structural("a:nope"), new NodeVtable
                {
                    Announcements = new[]
                    {
                        new NodeAnnouncement(() => Loc.T("table.nope"), kind: AnnouncementKinds.Label),
                        new NodeAnnouncement(() => CanNope() ? null : Loc.T("state.disabled"), live: true, kind: AnnouncementKinds.Enabled),
                    },
                    ControlType = ControlTypes.Button,
                    OnActivate = Nope,
                });
            b.AddItem(ControlId.Structural("a:deckinfo"), new NodeVtable
            {
                Announcements = new[] { new NodeAnnouncement(() => Loc.T("table.deck_info"), kind: AnnouncementKinds.Label) },
                ControlType = ControlTypes.Button,
                OnActivate = DeckInfo,
            });
        }

        /// <summary>T: the clocks running now, most pressing first: your action timer (online turn limit),
        /// the inactivity countdown (before an AI takes your seat), the Nope window.</summary>
        public static void SpeakTimers()
        {
            var lines = new List<string>();
            var action = UnityEngine.Object.FindObjectOfType<EK.View.ActionTimerOverlay>();
            if (action != null && action.m_CanvasCountdown != null && action.m_CanvasCountdown.alpha > 0.05f && action.m_remainingTime > 0)
                lines.Add(Loc.T("timer.action_left", new { seconds = UnityEngine.Mathf.CeilToInt(action.m_remainingTime) }));
            var idle = UnityEngine.Object.FindObjectOfType<EK.View.InactivityOverlay>();
            if (idle != null && idle.m_CountdownActive)
            {
                var n = idle.m_CountdownText != null ? GameUi.Clean(idle.m_CountdownText.text) : null;
                lines.Add(Loc.T("timer.idle_left", new { seconds = n ?? "" }));
            }
            var nope = Game.TimerPatch.NopeSecondsLeft();
            if (nope.HasValue)
                lines.Add(nope.Value < 0 ? Loc.T("timer.nope_open") : Loc.T("timer.nope_left", new { seconds = UnityEngine.Mathf.Max(1, UnityEngine.Mathf.CeilToInt(nope.Value)) }));
            Tts.Speak(lines.Count > 0 ? string.Join(". ", lines) : Loc.T("timer.none"), interrupt: true);
        }

        /// <summary>H: the hint the game is showing in its hint box ("To play a Tacocat pair..."), if any.
        /// Not spoken on its own: many hints describe mouse/controller handling.</summary>
        public static void SpeakHint()
        {
            var lines = new List<string>();
            var tutorial = Tutorial.Instruction();
            if (tutorial != null) lines.Add(tutorial);
            var box = UnityEngine.Object.FindObjectOfType<EK.UI.HandHintBox>();
            if (box != null)
                foreach (var t in box.GetComponentsInChildren<TMPro.TMP_Text>(false))
                {
                    if (!t.isActiveAndEnabled) continue;
                    var s = GameUi.Clean(t.text);
                    if (!string.IsNullOrWhiteSpace(s) && !lines.Contains(s)) lines.Add(s);
                }
            Tts.Speak(lines.Count > 0 ? string.Join(". ", lines) : Loc.T("table.no_hint"), interrupt: true);
        }

        // ---- reactions ----

        private static readonly string[] EmojiNames = { "REVENGE", "AMUSED", "COOL", "GREATJOB", "SAD", "NERVOUS" }; // EEmoji order = picker buttons
        private bool _reactionsOpen;

        /// <summary>E: open (or close) the reactions list.</summary>
        public void ToggleReactions()
        {
            if (BehindTutorialPanel()) return;
            var picker = UnityEngine.Object.FindObjectOfType<EK.View.EmojiPickerView>(true);
            if (picker == null || picker.m_EmojiPickedCallback == null) { Tts.Speak(Loc.T("table.reactions_unavailable"), interrupt: true); return; }
            _reactionsOpen = !_reactionsOpen;
            if (_reactionsOpen) Navigation.FocusStop("reactions");
            else Navigation.FocusStop("hand");
        }

        private void SendEmoji(int index)
        {
            var picker = UnityEngine.Object.FindObjectOfType<EK.View.EmojiPickerView>(true);
            _reactionsOpen = false;
            Navigation.FocusStop("hand");
            if (picker == null) return;
            try { picker._PickEmoji(index); }
            catch (Exception e) { Main.Log?.Warning("[table] emoji: " + e.Message); return; }
            Tts.Speak(Loc.T("table.sent_reaction", new { reaction = Loc.T("emoji." + EmojiNames[index]) }), interrupt: true);
        }

        /// <summary>I / the Deck Info action: the game's own in-game info button (the deck's card list).</summary>
        public static void DeckInfo()
        {
            if (BehindTutorialPanel()) return;
            var btn = UnityEngine.Object.FindObjectOfType<EK.View.GameView>()?.InfoBtn;
            if (btn != null && btn.isActiveAndEnabled) GameUi.Submit(btn);
            else Tts.Speak(Loc.T("table.deck_info_unavailable"), interrupt: true);
        }

        private NodeVtable CardVtable(GameCard card)
        {
            string content = card.CardContentId;
            string uid = card.UniqueId;
            return new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(() => Table.CardName(card), kind: AnnouncementKinds.Label),
                    new NodeAnnouncement(() => _marked.Contains(uid) ? Loc.T("table.selected") : null, kind: AnnouncementKinds.Selected), // Space confirms it
                    new NodeAnnouncement(() => card.Marked ? Loc.T("table.publicly_marked") : null, kind: AnnouncementKinds.Value),
                    new NodeAnnouncement(() => CardText.Rules(content), kind: AnnouncementKinds.Tooltip),
                },
                ControlType = ControlTypes.Card,
                SearchText = () => Table.CardName(card),
                Description = () => Localization.Art.Card(content),
                OnActivate = () => Play(card),
                OnTooltip = () =>
                {
                    if (Tutorial.OnInspectKey(card)) return; // closed the tutorial's inspect view
                    var full = CardText.ExtendedRules(content);
                    Tts.Speak(full ?? Loc.T("nav.no_details"), interrupt: true);
                },
            };
        }

        // Hold automatic announcements while the game animates (cap: a stuck queue can't silence the table).
        private const int MaxHoldFrames = 600;
        private int _busySince = -1;

        public override bool SilentRelanding => true;

        public override List<string> GetHelpMessages() => new List<string>
        {
            Loc.T("help.table_play", new { play = HelpScreen.FirstKey("ui.activate"), mark = HelpScreen.FirstKey("game.mark") }),
            Loc.T("help.table_stops", new { next = HelpScreen.FirstKey("ui.next") }),
        };

        // Letters are the table's hotkeys (D draw, N nope, S status, P players): no type-ahead search.
        public override bool AllowsTypeahead => false;

        public override bool HoldAnnouncements
        {
            get
            {
                // A tutorial panel waiting for its button holds the game itself (the first one sits over the
                // opening cutscene until it's dismissed): it's the one thing to read now.
                if (Tutorial.PromptToken != 0) { _busySince = -1; return false; }
                if (Game.TableEvents.InSetup) return true; // the opening cutscene: the table is read after it
                if (!Table.Busy) { _busySince = -1; return false; }
                int now = UnityEngine.Time.frameCount;
                if (_busySince < 0) _busySince = now;
                return now - _busySince < MaxHoldFrames;
            }
        }

        // When the game starts waiting on a decision of ours, take focus to it (spoken when the hold lifts).
        private EPlayerState _lastState = EPlayerState.Idle;

        private long _lastTutorialPrompt;
        private bool _tutorialFocusPending;

        public override void OnUpdate()
        {
            TablePrompts.Tick();
            Tutorial.Tick();
            TickHeld();
            // A tutorial panel takes focus when it comes up. It can come up before the table's graph has it
            // (the first one arrives with the table itself), so keep asking until focus is in the prompt.
            long tutorial = Tutorial.PromptToken;
            if (tutorial != _lastTutorialPrompt)
            {
                _lastTutorialPrompt = tutorial;
                _tutorialFocusPending = tutorial != 0;
            }
            if (_tutorialFocusPending && ScreenManager.Current == this)
            {
                var focused = Navigation.FocusedNodeId?.StructuralKey as string;
                if (focused != null && focused.StartsWith("prompt:")) _tutorialFocusPending = false;
                else Navigation.FocusStop("prompt");
            }
            var state = Table.MyState;
            if (state == _lastState) return;
            _lastState = state;
            if (TablePrompts.For(state) != null) Navigation.FocusStop("prompt");
        }

        // ---- table lines ----

        private static string TurnLine()
        {
            var cur = Table.Current;
            if (cur == null) return null;
            var line = Table.IsMe(cur.PlayerId) ? Loc.T("table.your_turn") : Loc.T("table.players_turn", new { name = cur.PlayerName });
            int turns = Table.TurnsOf(cur);
            if (turns > 1) line = Loc.T("table.with_turns", new { line, count = turns });
            return line;
        }

        private static string NextLine()
        {
            var next = Table.Next;
            if (next == null) return null;
            var name = Table.IsMe(next.PlayerId) ? Loc.T("table.you") : next.PlayerName;
            var d = Table.Data;
            return Loc.T(d != null && d.ReversedPlayOrder ? "table.next_reversed" : "table.next", new { name });
        }

        private static string DrawLine()
        {
            var line = Loc.N("table.draw_pile", Table.DrawCount, new { count = Table.DrawCount, chance = Table.ExplodeChance });
            var d = Table.Data;
            // Face-up cards in the pile (an Imploding Kitten put back face up) are public, with their place.
            var pile = d?.DrawPile;
            if (pile != null)
                for (int i = pile.Count - 1; i >= 0; i--)
                {
                    var c = pile[i];
                    if (c == null || !c.FaceUp) continue;
                    int fromTop = pile.Count - i;
                    line += ". " + (fromTop == 1 ? Loc.T("table.face_up_top", new { card = Table.CardName(c) })
                        : Loc.T("table.face_up_at", new { card = Table.CardName(c), n = fromTop }));
                }
            if (d != null && d.DrawingFromTheBottom) line += ". " + Loc.T("table.drawing_bottom");
            var stash = d?.StashPile;
            if (stash != null && stash.Count > 0) line += ". " + Loc.N("table.stash", stash.Count, new { count = stash.Count });
            return line;
        }

        private static string DiscardLine()
        {
            var top = Table.TopDiscard;
            return top == null
                ? Loc.T("table.discard_empty")
                : Loc.N("table.discard_pile", Table.DiscardCount, new { count = Table.DiscardCount, card = Table.CardName(top) });
        }

        private static string PlayerLine(PlayerData p)
        {
            if (p == null) return null;
            var name = Table.IsMe(p.PlayerId) ? Loc.T("table.you_capital") : p.PlayerName;
            if (p.Out) return Loc.T("table.player_out", new { name });
            int n = p.PlayerHand?.Count ?? 0;
            var line = Loc.N("table.player_cards", n, new { name, count = n });
            int turns = Table.TurnsOf(p);
            if (turns > 1) line = Loc.T("table.with_turns", new { line, count = turns });
            // Public facts about a player: cards marked in their hand, cards in front of them.
            if (!Table.IsMe(p.PlayerId))
            {
                var marked = new List<string>();
                foreach (var c in Table.Hand(p)) if (c.Marked) marked.Add(Table.CardName(c));
                if (marked.Count > 0) line += ", " + Loc.T("table.player_marked", new { cards = GameUi.JoinAnd(marked) });
            }
            var front = new List<string>();
            var cards = Table.Data?.m_GameCards;
            foreach (var id in new[] { p.PlayFieldIllTakeThatCardId, p.PlayFieldBarkingKittenCardId })
                if (!string.IsNullOrEmpty(id) && cards != null && cards.ContainsKey(id)) front.Add(Table.CardName(cards[id]));
            if (p.PlayFieldHasTowerOfPower) front.Add(Loc.T("table.tower_of_power"));
            if (front.Count > 0) line += ", " + Loc.T(Table.IsMe(p.PlayerId) ? "table.in_front_you" : "table.in_front", new { cards = GameUi.JoinAnd(front) });
            var cur = Table.Current;
            if (cur != null && cur.PlayerId == p.PlayerId) line = Loc.T("table.player_current", new { line });
            return line;
        }

        // ---- actions ----

        private static bool CanDraw() => Table.MyState == EPlayerState.PlayTurn || Table.MyState == EPlayerState.DrawFromTheBottom;

        private static bool HasNope()
        {
            foreach (var c in Table.Hand(Table.Me)) if (c.CardType.ToString() == "Nope") return true;
            return false;
        }

        private static bool CanNope() => HasNope() && Table.MyState == EPlayerState.React;

        // A tutorial panel ("How It Works...", "That's It!") covers the table: nothing under it can be
        // clicked. The game underneath is live all the same (the last panel sits over a finished
        // tutorial game: D drew a card, an Exploding Kitten, behind it), so the table's actions wait
        // for the panel like the mouse does.
        private static bool BehindTutorialPanel()
        {
            if (Tutorial.PromptToken == 0) return false;
            Tts.Speak(Loc.T("tutorial.panel_first"), interrupt: true);
            Navigation.FocusStop("prompt");
            return true;
        }

        public static void Draw()
        {
            if (BehindTutorialPanel()) return;
            if (!CanDraw()) { Tts.Speak(Loc.T("table.cant_draw"), interrupt: true); return; }
            var input = Table.Input;
            if (input == null) return;
            WhenListening(TurnListening, CanDraw, () => input.DrawCardDispatcher.Dispatch());
        }

        // The state says it's your move a moment before the game listens for it (it finishes its animations
        // first): an input sent in that gap reaches nobody and is lost without a word. Such a press is held
        // until the game listens, and dropped when the move isn't yours any more or it takes too long.
        private static Func<bool> _heldReady, _heldValid;
        private static Action _heldSend;
        private static float _heldUntil;
        private const float HoldSeconds = 5f;

        // Only your own turn listens for a draw. (Card plays always have a listener: between turns it's the one
        // for instant cards, which lets any other card fall through.)
        private static bool TurnListening() => Table.Input?.DrawCardDispatcher.m_Subscribers.Count > 0;

        private static void WhenListening(Func<bool> ready, Func<bool> valid, Action send)
        {
            _heldSend = null; // a newer press replaces a held one
            if (ready()) { send(); return; }
            _heldReady = ready;
            _heldValid = valid;
            _heldSend = send;
            _heldUntil = UnityEngine.Time.unscaledTime + HoldSeconds;
            Main.Log?.Log("[table] holding a move until the game listens");
        }

        private static void TickHeld()
        {
            if (_heldSend == null) return;
            if (!Table.InGame || !_heldValid()) { _heldSend = null; return; }
            if (_heldReady())
            {
                var send = _heldSend;
                _heldSend = null;
                send();
            }
            else if (UnityEngine.Time.unscaledTime > _heldUntil)
            {
                _heldSend = null;
                Tts.Speak(Loc.T("table.not_now"), interrupt: true);
            }
        }

        public static void Nope()
        {
            if (BehindTutorialPanel()) return;
            if (!CanNope()) { Tts.Speak(Loc.T("table.cant_nope"), interrupt: true); return; }
            Table.Input?.NopeShortcutDispatcher.Dispatch();
        }

        private void Play(GameCard card)
        {
            if (BehindTutorialPanel()) return;
            var input = Table.Input;
            if (input == null) return;
            var state = Table.MyState;
            if (state == EPlayerState.Idle)
            {
                // Not your turn: one "instant" card (CardType.Instant: Nope and the "Now" cards), while the
                // game allows it (HIdleState.ValidatePlayCards, decompiled: a single card; Nope needs
                // GameData.CanNope for you, any other needs GameData.CanNow).
                var d = Table.Data;
                var me = Table.Me;
                bool instant = card.CardData != null && card.CardData.Instant;
                bool allowed = instant && d != null && me != null && _marked.Count < 2
                    && (card.CardType.ToString() == "Nope" ? d.CanNope(me.PlayerId) : d.CanNow());
                if (!allowed)
                {
                    Tts.Speak(instant ? Loc.T("event.cant_play", new { card = Table.CardName(card) }) : Loc.T("table.not_now"), interrupt: true);
                    return;
                }
                _marked.Clear();
                input.PlayCardDispatcher.Dispatch(card);
                return;
            }
            if (state != EPlayerState.PlayTurn && state != EPlayerState.React)
            {
                Tts.Speak(Loc.T("table.not_now"), interrupt: true);
                return;
            }
            // Marked pair/triple: play them together (the game decides whether it's a valid combo).
            if (_marked.Count >= 2)
            {
                var combo = new Il2CppSystem.Collections.Generic.List<GameCard>();
                foreach (var id in _marked) if (_hand.TryGetValue(id, out var c)) combo.Add(c);
                _marked.Clear();
                WhenListening(() => state != EPlayerState.PlayTurn || TurnListening(), () => Table.MyState == state, () => input.PlayComboDispatcher.Dispatch(combo));
                return;
            }
            _marked.Clear();
            WhenListening(() => state != EPlayerState.PlayTurn || TurnListening(), () => Table.MyState == state, () => input.PlayCardDispatcher.Dispatch(card));
        }

        /// <summary>Space: mark or unmark the focused hand card for a combo.</summary>
        public void ToggleMark()
        {
            if (BehindTutorialPanel()) return;
            var id = Navigation.FocusedNodeId?.StructuralKey as string;
            if (id == null || !id.StartsWith("card:")) { Tts.Speak(Loc.T("table.mark_not_card"), interrupt: true); return; }
            var uid = id.Substring("card:".Length);
            if (!_hand.TryGetValue(uid, out var card)) return;
            bool on = !_marked.Contains(uid);
            if (on) _marked.Add(uid); else _marked.Remove(uid);
            var name = Table.CardName(card);
            Tts.Speak(Loc.T(on ? "table.marked_card" : "table.unmarked_card", new { card = name, count = _marked.Count }), interrupt: true);
        }

        // ---- status hotkeys ----

        public static void SpeakStatus()
            => Tts.Speak(string.Join(". ", NonEmpty(TurnLine(), NextLine(), DrawLine(), DiscardLine())), interrupt: true);

        public static void SpeakPlayers()
        {
            var lines = new List<string>();
            foreach (var p in Table.Players) lines.Add(PlayerLine(p));
            Tts.Speak(string.Join(". ", NonEmpty(lines.ToArray())), interrupt: true);
        }

        private static IEnumerable<string> NonEmpty(params string[] parts)
        {
            foreach (var p in parts) if (!string.IsNullOrEmpty(p)) yield return p;
        }

        // Escape at the table: the game's own in-game menu (settings / leave game), as its settings button does.
        public override IEnumerable<ElementAction> GetActions()
        {
            yield return new ElementAction(ActionIds.Back, Message.Localized("ui", "action.back"), _ => OpenSettings());
        }

        private static void OpenSettings()
        {
            if (Tutorial.CloseInspect()) return; // the tutorial's inspect view is up: Escape dismisses it

            var btn = UnityEngine.GameObject.Find("SettingsButton");
            var sel = btn != null ? btn.GetComponent<UnityEngine.UI.Selectable>() : null;
            if (sel == null) return;
            // The game's own Escape is stopped at GameView._ShowSettings (MenuEscapePatch); this one is ours.
            MenuEscapePatch.ShowSettingsFromMod = true;
            try { GameUi.Submit(sel); }
            finally { MenuEscapePatch.ShowSettingsFromMod = false; }
        }
    }
}
