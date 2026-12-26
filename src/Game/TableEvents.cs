using System;
using System.Collections.Generic;
using EK.Data;
using EK.Events.Feedback;
using EK.Feedback;

namespace GuideCat.Game
{
    /// <summary>
    /// Spoken game events. The game's presentation is driven by feedback events (FeedbackDispatchers: "a
    /// card was drawn", "a card was played", "an Exploding Kitten was revealed", ...), each carrying the
    /// resolved player and card, and fired in step with what a sighted player sees. We subscribe a listener
    /// that speaks and returns no feedback: the dispatcher skips null results (decompiled: it builds a
    /// ParallelFeedback and adds only non-null handler results), so the game's animations are untouched.
    ///
    /// Only public information is spoken: another player's drawn card stays hidden unless the game reveals
    /// it (an Exploding Kitten). Subscriptions are per game context (re-made when a new game starts) and are
    /// all removed on <see cref="Clear"/> (module unload), so hot reloads never double-speak.
    /// </summary>
    public static class TableEvents
    {
        private static readonly List<Action> _unsubscribe = new List<Action>();
        private static IntPtr _context;

        // Names by player id, kept while the players are on the table: a player leaving is announced after
        // their data is gone.
        private static readonly Dictionary<string, string> _names = new Dictionary<string, string>();
        private static int _namesFrame;

        private static void RememberNames()
        {
            if (UnityEngine.Time.frameCount - _namesFrame < 30) return;
            _namesFrame = UnityEngine.Time.frameCount;
            var players = Table.Data?.Players;
            if (players == null) return;
            foreach (var p in players)
                if (p != null && !string.IsNullOrEmpty(p.PlayerId) && !string.IsNullOrEmpty(p.PlayerName)) _names[p.PlayerId] = p.PlayerName;
        }

        private static string Known(string pid)
        {
            if (Table.IsMe(pid)) return Table.NameOf(pid);
            var p = Table.Player(pid);
            if (p != null && !string.IsNullOrEmpty(p.PlayerName)) return p.PlayerName;
            return _names.TryGetValue(pid ?? "", out var n) ? n : Loc.T("value.unlabelled");
        }

        public static void Tick()
        {
            WatchSetup();
            WatchTurns();
            WatchHeldKitten();
            RememberNames();
            var ctx = Table.Context;
            IntPtr now = ctx != null ? ctx.Pointer : IntPtr.Zero;
            if (now == _context) return;
            Clear();
            _context = now;
            if (ctx == null) return;
            try { Subscribe(ctx.EventDispatcher.FeedbackDispatchers); }
            catch (Exception e) { Main.Log?.Error("[events] subscribe failed: " + e); }
        }

        private static IntPtr _results;

        /// <summary>The results page keeps the sound reactions going after the table (and the rest of its events) is gone.</summary>
        public static void ListenAtResults(EK.EndGameView view)
        {
            var ctx = view.m_GameContext;
            if (ctx == null || _context != IntPtr.Zero || _results == ctx.Pointer) return;
            _results = ctx.Pointer;
            var me = view.m_LocalPlayerData?.PlayerId;
            var players = ctx.GameData?.Players;
            if (players != null)
                foreach (var p in players)
                    if (p != null && !string.IsNullOrEmpty(p.PlayerId) && !string.IsNullOrEmpty(p.PlayerName)) _names[p.PlayerId] = p.PlayerName;
            try
            {
                On(ctx.EventDispatcher.FeedbackDispatchers.SFXReactionDispatcher, (pid, sfx) =>
                {
                    if (pid != me) Say(Loc.T("event.reaction", new { name = Known(pid), reaction = Loc.T("sfx." + sfx) }));
                });
            }
            catch (Exception e) { Main.Log?.Warning("[events] results: " + e.Message); }
        }

        /// <summary>The results page has closed.</summary>
        public static void LeaveResults() { if (_results != IntPtr.Zero) Clear(); }

        public static void Clear()
        {
            _results = IntPtr.Zero;
            foreach (var u in _unsubscribe)
            {
                try { u(); } catch (Exception e) { Main.Log?.Warning("[events] unsubscribe: " + e.Message); }
            }
            _unsubscribe.Clear();
            _context = IntPtr.Zero;
            InSetup = false;
        }

        private static void Say(string text)
        {
            if (string.IsNullOrEmpty(text) || !FocusMode.Active) return;
            // "{name} played ..." with the local player's "you" starts a sentence: capitalize it.
            if (char.IsLower(text[0])) text = char.ToUpper(text[0]) + text.Substring(1);
            Tts.Speak(text);
        }

        // "You drew an Imploding Kitten!", once per draw: the draw can arrive as two events.
        private static string _ownKitten;
        private static int _ownKittenFrame;
        private static void SayOwnKitten(GameCard card)
        {
            string id = card?.UniqueId;
            int now = UnityEngine.Time.frameCount;
            if (id != null && id == _ownKitten && now - _ownKittenFrame < 300) return;
            _ownKitten = id; _ownKittenFrame = now;
            Say(Loc.You("event.drew_exploding", true, new { name = Table.NameOf(Table.Me?.PlayerId), card = Name(card) }));
        }

        /// <summary>A line from the game's own info banner (InfoBannerPatch).</summary>
        public static void SayBanner(string text) => Say(text);

        private static string Name(GameCard c) => Table.CardName(c);

        private static string CardById(string id)
        {
            var cards = Table.Data?.m_GameCards;
            return cards != null && id != null && cards.ContainsKey(id) ? Name(cards[id]) : null;
        }

        // ---- game setup ----
        // The opening cutscene (GameSetupView): the deck shown and shuffled, cards dealt, the draw pile
        // with its odds, then who goes first and the game's joke reason ("The one who deserves the cone
        // of shame goes first!" / "That means you, Bill"). Its text is read as it settles; the table
        // waits until it's over (TableScreen.HoldAnnouncements), which is the first turn.
        public static bool InSetup { get; private set; }
        private static bool _deckSaid;
        private static readonly Dictionary<IntPtr, string> _setupSaid = new Dictionary<IntPtr, string>();
        private static readonly Dictionary<IntPtr, (string text, int frame)> _settling = new Dictionary<IntPtr, (string, int)>();

        private static void BeginSetup()
        {
            if (InSetup) return;
            InSetup = true;
            _deckSaid = false;
            _setupSaid.Clear();
            _settling.Clear();
            Say(Loc.T("setup.start"));
        }

        private static void EndSetup() => InSetup = false;

        // Turns added to you during your own turn (Personal Attack: "take 3 turns in a row"): the game
        // only changes the counter on your seat. Turns you start with are in the "Your turn" line.
        private static int _myTurns = -1;

        private static void WatchTurns()
        {
            var me = Table.InGame ? Table.Me : null;
            var cur = me != null ? Table.Current : null;
            if (cur == null || cur.PlayerId != me.PlayerId) { _myTurns = -1; return; }
            int n = Table.TurnsOf(me);
            if (_myTurns >= 0 && n > _myTurns && n > 1) Say(Loc.T("event.turns_now", new { count = n }));
            _myTurns = n;
        }

        // An Exploding Kitten drawn into a hand that holds a Streaking Kitten ("you may secretly hold one
        // exploding kitten without blowing up"): no explosion event follows the draw. You are told you're
        // carrying it; for anyone else it's a card like any other (it is secret).
        private static string _heldKittenPid, _heldKittenCard;
        private static int _heldKittenFrame;

        private static void WatchHeldKitten()
        {
            if (_heldKittenCard == null || UnityEngine.Time.frameCount - _heldKittenFrame < 20) return;
            string pid = _heldKittenPid, id = _heldKittenCard;
            _heldKittenCard = null;
            var p = Table.Player(pid);
            if (p == null) return;
            bool held = false;
            foreach (var c in Table.Hand(p)) if (c.UniqueId == id) { held = true; break; }
            if (!held) return;
            Say(Table.IsMe(pid) ? Loc.T("event.kitten_held") : Loc.T("event.drew", new { name = Table.NameOf(pid) }));
        }

        private static void WatchSetup()
        {
            if (!InSetup) return;
            var v = UnityEngine.Object.FindObjectOfType<EK.View.GameSetupView>();
            if (v == null) return;

            // The draw pile, once the explodometer shows its count and odds.
            if (!_deckSaid && v.m_Meter != null)
            {
                string count = null, odds = null;
                foreach (var t in v.m_Meter.GetComponentsInChildren<TMPro.TMP_Text>())
                {
                    if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || !GameUi.OnScreen(t.gameObject, scrollReachable: false)) continue;
                    if (t.gameObject.name == "CardCount") count = GameUi.Clean(t.text);
                    else if (t.gameObject.name == "ExplodePercentage") odds = GameUi.Clean(t.text);
                }
                if (count != null && odds != null)
                {
                    _deckSaid = true;
                    Say(Loc.T("setup.deck", new { count, odds }));
                }
            }

            // Who goes first: the heading, then the line naming them, each once it stops changing.
            var group = v.m_FirstPlayerParentCanvasGroup;
            if (group == null || !group.gameObject.activeInHierarchy || group.alpha < 0.5f) return;
            foreach (var t in new TMPro.TMP_Text[] { v.m_HeaderLbl, v.m_BottomMsg })
            {
                if (t == null || !t.isActiveAndEnabled) continue;
                var text = GameUi.Clean(t.text);
                if (string.IsNullOrWhiteSpace(text)) continue;
                int now = UnityEngine.Time.frameCount;
                if (!_settling.TryGetValue(t.Pointer, out var s) || s.text != text) { _settling[t.Pointer] = (text, now); continue; }
                if (now - s.frame < 10) continue;
                if (_setupSaid.TryGetValue(t.Pointer, out var said) && said == text) continue;
                _setupSaid[t.Pointer] = text;
                Say(text);
            }
        }

        private static void Subscribe(FeedbackEventDispatchers fd)
        {
            On(fd.GameSetup, BeginSetup);
            On(fd.GameSetupCutscene, BeginSetup);
            On(fd.EndGameDispatcher, EndSetup);
            On(fd.StartTurnDispatcher, pid =>
            {
                EndSetup();
                var line = Table.IsMe(pid) ? Loc.T("event.your_turn") : Loc.T("event.turn", new { name = Table.NameOf(pid) });
                int left = Table.TurnsOf(Table.Player(pid)); // after an Attack: "Bill's turn, 2 turns left"
                Say(left > 1 ? Loc.T("table.with_turns", new { line, count = left }) : line);
            });

            On(fd.DrawCardDispatcher, (pid, card) =>
            {
                // An Exploding Kitten has its own, louder event (DrawExploding), unless a Streaking Kitten
                // lets the drawer keep it: then it just joins the hand and nothing else is sent. Wait a
                // moment to see which it is (WatchHeldKitten).
                if (card != null && card.CardType.ToString() == "ExplodingKitten")
                {
                    _heldKittenPid = pid;
                    _heldKittenCard = card.UniqueId;
                    _heldKittenFrame = UnityEngine.Time.frameCount;
                    return;
                }
                // An Imploding Kitten comes through here AND through DrawExploding: say it once, loudly.
                if (card != null && Table.IsMe(pid) && card.CardType.ToString() == "ImplodingKitten") { SayOwnKitten(card); return; }
                Say(Table.IsMe(pid)
                    ? Loc.T("event.you_drew", new { card = Name(card) })
                    : Loc.T("event.drew", new { name = Table.NameOf(pid) }));
            });

            // An opponent's kitten draw, defuse and putting-back each have a banner of the game's own
            // (GeneralGameplay/Info: ExplodingKittenDrawn_Opponent, ImplodingKittenDrawn_Opponent,
            // ExplodingKittenDefuse_Opponent, PlaceCardOnDrawPile_Opponent), spoken by InfoBannerPatch. Those
            // banners are only for opponents, so the mod's own lines are for the local player.
            On(fd.DrawExplodingDispatcher, (pid, card) =>
            {
                if (card != null && card.UniqueId == _heldKittenCard) _heldKittenCard = null; // the loud kind
                if (Table.IsMe(pid)) SayOwnKitten(card);
            });

            // Other players' plays are announced by the game's own banner ("Karen played Attack"); ours aren't.
            On(fd.PlayCardDispatcher, (pid, card) =>
            {
                if (Table.IsMe(pid)) Say(Loc.You("event.played", true, new { name = Table.NameOf(pid), card = Name(card) }));
            });

            On(fd.PlayComboDispatcher, (pid, cards) =>
            {
                var names = new List<string>();
                if (cards != null) foreach (var c in cards) names.Add(Name(c));
                Say(Loc.You("event.played_combo", Table.IsMe(pid), new { name = Table.NameOf(pid), cards = GameUi.JoinAnd(names) }));
            });

            On(fd.PlayCardIntentDeclinedDispatcher, (pid, card) =>
            {
                if (Table.IsMe(pid)) Say(Tutorial.WithReminder(Loc.T("event.cant_play", new { card = Name(card) })));
            });
            On(fd.PlayComboIntentDeclinedDispatcher, (pid, cards) =>
            {
                if (Table.IsMe(pid)) Say(Tutorial.WithReminder(Loc.T("event.cant_play_combo")));
            });
            // The game refusing a draw (the tutorial, while it waits for something else) shows nothing.
            On(fd.DrawCardIntentDeclinedDispatcher, pid =>
            {
                if (Table.IsMe(pid)) Say(Tutorial.WithReminder(Loc.T("event.cant_draw")));
            });

            // Cards changing hands (steals, Favors, three of a kind) are announced by the game's own banners
            // ("Karen stole a Beard Cat from you", "Karen gave you a Skip"), which also know WHY the card moved.

            On(fd.DefuseDispatcher, (pid, card) =>
            {
                if (Table.IsMe(pid)) Say(Loc.You("event.defused", true, new { name = Table.NameOf(pid) }));
            });
            // "Bill exploded!" or, for an Imploding Kitten, "Bill imploded!" (the game's own wording:
            // PlayerData.OutReason is Explode / Implode / BarkingKitten).
            On(fd.ExplodeDispatcher, (pid, other) =>
            {
                var p = Table.Player(pid);
                bool imploded = p != null && p.OutReason == EK.Data.EPlayerOutReason.Implode;
                Main.Log?.Log("[events] explode " + pid + " other=" + other + " out=" + (p != null ? p.Out + "/" + p.OutReason : "?"));
                Say(Loc.You(imploded ? "event.imploded" : "event.exploded", Table.IsMe(pid), new { name = Table.NameOf(pid) }));
            });
            On(fd.ShuffleDispatcher, pid => Say(Loc.T("event.shuffled")));

            // See the Future: the prompt lists the cards top first (verified: drawing after it gave its
            // card 1). The game's reveal event lists them bottom of the three first, so it isn't spoken.

            // How many cards a future reveal shows (3 or 5): the prompts read the cards from the pile.
            On(fd.SeeTheFutureRevealCardsViewDispatcher, (pid, ids) => { if (ids != null) GuideCat.Screens.TablePrompts.RevealCount = ids.Length; });
            On(fd.AlterTheFutureRevealCardsViewDispatcher, (pid, ids) => { if (ids != null) GuideCat.Screens.TablePrompts.RevealCount = ids.Length; });
            On(fd.ShareTheFutureRevealCardsViewDispatcher, (pid, ids) => { if (ids != null) GuideCat.Screens.TablePrompts.RevealCount = ids.Length; });

            // Reactions: another player's emoji ("Bill: amused") or sound ("Bill: meow"). AIs send emoji too.
            On(fd.EmojiDispatcher, (pid, emoji, duration) =>
            {
                if (!Table.IsMe(pid)) Say(Loc.T("event.reaction", new { name = Table.NameOf(pid), reaction = Loc.T("emoji." + emoji) }));
            });
            On(fd.SFXReactionDispatcher, (pid, sfx) =>
            {
                if (!Table.IsMe(pid)) Say(Loc.T("event.reaction", new { name = Table.NameOf(pid), reaction = Loc.T("sfx." + sfx) }));
            });

            On(fd.RevealCardDispatcher, (pid, card) =>
            {
                Main.Log?.Log("[events] reveal " + pid + " " + Name(card));
                // Your own reveal is the drawn card flipping face up for you, not a showing to the table;
                // "You drew X" follows. Another player's card turned face up is news.
                if (Table.IsMe(pid)) return;
                Say(Loc.T("event.revealed", new { name = Table.NameOf(pid), card = Name(card) }));
            });
            // Fires when Draw From Bottom takes effect, before the draw itself. For you, the "Draw the bottom
            // card" prompt and "You drew X" follow, so only other players' are news.
            On(fd.DrawBottomCardDispatcher, pid => { if (!Table.IsMe(pid)) Say(Loc.T("event.drew_bottom", new { name = Table.NameOf(pid) })); });

            // I'll Take That: the drawn card goes to the player who put it in front of the drawer. The game
            // shows the card flying over but has no banner. (GameView._OnDrawIllTakeThatCard: two player ids
            // and the card; the drawer is the player whose turn it is.)
            On(fd.DrawIllTakeThatCardDispatcher, (a, b, card) =>
            {
                var turn = Table.Current?.PlayerId;
                string drawer = b == turn ? b : a, taker = b == turn ? a : b;
                var cardName = Name(card) ?? Loc.T("event.a_card");
                Say(Table.IsMe(drawer)
                    ? Loc.T("event.itt_took_yours", new { name = Table.NameOf(taker), card = cardName })
                    : Loc.You("event.itt_took", Table.IsMe(taker), new { name = Table.NameOf(taker), card = cardName, from = Table.NameOf(drawer) }));
            });

            // Tower of Power: the game's banner says who took a card from the stash, never which card; the
            // taker sees it arrive in their hand.
            On(fd.TakeCardFromStashFeedbackDispatcher, (pid, card) =>
            {
                if (Table.IsMe(pid) && card != null) Say(Loc.T("event.stash_took", new { card = Name(card) }));
            });

            // Barking Kitten: what the played Kitten did (ActionDoBarkingKitten.EOutcome). The defuse or
            // explosion that follows is announced as usual.
            On(fd.BarkingKittenTriggerDispatcher, info =>
            {
                if (info == null) return;
                var player = Table.NameOf(info.PlayerID);
                var target = Table.NameOf(info.TriggeredPlayerID);
                switch (info.Outcome)
                {
                    case EK.Action.ActionDoBarkingKitten.EOutcome.None:
                        Say(Loc.You("event.bk_stays", Table.IsMe(info.PlayerID), new { name = player })); break;
                    case EK.Action.ActionDoBarkingKitten.EOutcome.Combo:
                        Say(Table.IsMe(info.TriggeredPlayerID)
                            ? Loc.Variant("event.bk_combo", "_at_you", true, new { name = player, target })
                            : Loc.You("event.bk_combo", Table.IsMe(info.PlayerID), new { name = player, target }));
                        break;
                    default:
                        Say(Loc.You("event.bk_triggered", Table.IsMe(info.TriggeredPlayerID), new { target })); break;
                }
            });

            // I'll Take That being put in front of someone: the banner says "Fergus played I'll Take That"
            // but not at whom. The event names the target; the player whose turn it is played it.
            On(fd.IllTakeThatDispatcher, (pid, card) =>
            {
                var owner = Table.Current?.PlayerId;
                Say(Table.IsMe(pid)
                    ? Loc.T("event.itt_on_you", new { name = Table.NameOf(owner) })
                    : Loc.T("event.itt_on", new { target = Table.NameOf(pid) }));
            });

            // Garbage Collection / Potluck: your own card going into the draw pile (the game has no banner;
            // everyone does it at once, so only yours is said).
            On(fd.SendCardToLocationFeedbackDispatcher, (pid, card, where) =>
            {
                Main.Log?.Log("[events] sendcard " + pid + " " + Name(card) + " -> " + where);
                if (Table.IsMe(pid) && where == EK.View.CardView.ECardLocation.Deck)
                    Say(Loc.T("event.put_in_pile", new { card = Name(card) ?? Loc.T("event.a_card") }));
            });

            // Catomic Bomb: the game shows the Exploding Kittens pulled out and put back on top of the draw
            // pile (its rule: "Shuffle the deck. Put all the kittens face down on top."), with no text.
            On(fd.CatomicBombDispatcher, (pid, ids) =>
            {
                int count = ids != null ? ids.Length : 0;
                Main.Log?.Log("[events] catomic " + pid + " kittens=" + count);
                Say(count > 0 ? Loc.N("event.catomic", count, new { count }) : Loc.T("event.catomic_any"));
            });

            // A player leaving mid-game (online).
            On(fd.PlayerRemovedDispatcher, pid => { if (Table.InGame && !Table.IsMe(pid)) Say(Loc.T("event.player_left", new { name = Known(pid) })); });

            // Logged while we learn what they carry (tutorial / beginner hints, per-player status lines).
            On(fd.ShowHintForActivePlayerDispatcher, hint => Main.Log?.Log("[events] hint: " + hint));
            On(fd.ShowStateMessageForPlayer, msg => Main.Log?.Log("[events] state message: " + msg));

            On(fd.EndGameDispatcher, () =>
            {
                var winner = Table.Data?.WinnerPlayerId;
                if (string.IsNullOrEmpty(winner)) Say(Loc.T("event.game_over"));
                else Say(Table.IsMe(winner) ? Loc.T("event.you_win") : Loc.T("event.wins", new { name = Table.NameOf(winner) }));
            });
        }

        // ---- subscription plumbing: the dispatchers take the game's own delegate types, built from Funcs
        // that speak and return no feedback. Each subscription records its unsubscribe. ----

        private static void On(FeedbackEventDispatcher d, Action act)
        {
            if (d == null) return;
            FeedbackEventDispatcher.FeedbackGameEventHandler h = (Func<IFeedback>)(() => { Safe(act); return null; });
            d.Subscribe(h);
            _unsubscribe.Add(() => d.Unsubscribe(h));
        }

        private static void On<T1>(FeedbackEventDispatcher<T1> d, Action<T1> act)
        {
            if (d == null) return;
            FeedbackEventDispatcher<T1>.FeedbackGameEventHandler h = (Func<T1, IFeedback>)(a => { Safe(() => act(a)); return null; });
            d.Subscribe(h);
            _unsubscribe.Add(() => d.Unsubscribe(h));
        }

        private static void On<T1, T2>(FeedbackEventDispatcher<T1, T2> d, Action<T1, T2> act)
        {
            if (d == null) return;
            FeedbackEventDispatcher<T1, T2>.FeedbackGameEventHandler h = (Func<T1, T2, IFeedback>)((a, b) => { Safe(() => act(a, b)); return null; });
            d.Subscribe(h);
            _unsubscribe.Add(() => d.Unsubscribe(h));
        }

        private static void On<T1, T2, T3>(FeedbackEventDispatcher<T1, T2, T3> d, Action<T1, T2, T3> act)
        {
            if (d == null) return;
            FeedbackEventDispatcher<T1, T2, T3>.FeedbackGameEventHandler h = (Func<T1, T2, T3, IFeedback>)((a, b, c) => { Safe(() => act(a, b, c)); return null; });
            d.Subscribe(h);
            _unsubscribe.Add(() => d.Unsubscribe(h));
        }

        private static void Safe(Action a)
        {
            try { a(); } catch (Exception e) { Main.Log?.Error("[events] handler: " + e.Message); }
        }
    }
}
