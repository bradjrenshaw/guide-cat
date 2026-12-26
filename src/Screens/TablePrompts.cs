using System;
using System.Collections.Generic;
using EK.Data;
using EK.Logic.Player;
using GuideCat.Game;
using GuideCat.UI;
using GuideCat.UI.Graph;

namespace GuideCat.Screens
{
    /// <summary>
    /// The decisions the game waits on, one per player state: when the local player's state is one of these,
    /// the table shows a Prompt stop (first in Tab order), moves focus into it and announces it. Each option
    /// fires the game's own input event for that decision.
    /// </summary>
    internal static class TablePrompts
    {
        public sealed class Option
        {
            public string Key;
            public Func<string> Label;
            public Func<string> Detail; // optional
            public GameCard Card; // the card shown for this option, if it is one (for its picture's description)
            public Action Choose;
            public bool Text; // a line to read, not a choice
        }

        public sealed class Prompt
        {
            public string Title;
            public List<Option> Options = new List<Option>();
        }

        /// <summary>The prompt for a state, or null when the state isn't a decision for us.</summary>
        public static Prompt For(EPlayerState state)
        {
            var input = Table.Input;
            if (input == null) return null;
            // A tutorial panel waiting for its button is over everything else.
            var tutorial = Tutorial.Prompt();
            if (tutorial != null) return tutorial;
            switch (state)
            {
                case EPlayerState.PickPlayerForFavor:
                case EPlayerState.PickPlayerForTargetedAttack:
                case EPlayerState.PickPlayerForTwoCardCombo:
                case EPlayerState.PickPlayerForThreeCardCombo:
                case EPlayerState.PickPlayerForMark:
                case EPlayerState.PickPlayerForIllTakeThat:
                case EPlayerState.PickPlayerForBarkingKittenCombo:
                    return PickPlayer(state);

                case EPlayerState.PickCardForTwoCardCombo:
                case EPlayerState.PickCardForMark:
                    return PickOpponentCard();

                // Three of a kind: this state is the TARGET's (HPickCardForThreeCardComboState gathers the
                // target's cards of the named type on Enter): hand over one of yours.
                case EPlayerState.PickCardForThreeCardCombo:
                    return GiveNamedCard();

                case EPlayerState.PickCardForFavor:
                    return PickCardFromHand(Loc.T("prompt.give_favor"), c => Table.Input?.GiveCardDispatcher.Dispatch(c));

                case EPlayerState.PickCardTypeForThreeCardCombo:
                    return PickCardType();

                case EPlayerState.Defuse:
                    return Defuse();

                case EPlayerState.PlantExplodingKitten:
                    return Plant(Loc.T("prompt.plant"));

                case EPlayerState.SeeTheFutureCardReveal:
                case EPlayerState.SeeTheFutureConfirm:
                    return SeeTheFuture(Loc.T("prompt.see_the_future"));

                // Share the Future: the next player is shown (in the new order) what the sharer arranged.
                case EPlayerState.ShareTheFutureOpponentConfirm:
                    return SeeTheFuture(Loc.T("prompt.shared_future"));

                // Alter / Share the Future: put the revealed cards back in an order of your choosing.
                case EPlayerState.PickCardOrderForAlterTheFuture:
                case EPlayerState.PickCardOrderForShareTheFuture:
                    return Reorder();

                // Garbage Collection / Potluck: every player puts a card from their hand into the draw pile
                // (HPickCardFor*State subscribe SendCardToDrawPile, decompiled).
                case EPlayerState.PickCardForGarbageCollection:
                    return PickCardFromHand(Loc.T("prompt.garbage_collection"), c => Table.Input?.SendCardToDrawPileDispatcher.Dispatch(c));
                case EPlayerState.PickCardForPotluck:
                    return PickCardFromHand(Loc.T("prompt.potluck"), c => Table.Input?.SendCardToDrawPileDispatcher.Dispatch(c));

                // Tower of Power: take a card from the stash (PickCard, decompiled).
                case EPlayerState.PickCardFromStash:
                    return PickFromStash();

                // Draw from the Bottom: the draw itself is the DrawCard input (decompiled).
                case EPlayerState.DrawFromTheBottom:
                    return new Prompt
                    {
                        Title = Loc.T("prompt.draw_bottom"),
                        Options = { new Option { Key = "drawbottom", Label = () => Loc.T("prompt.draw_bottom_action"), Choose = () => Table.Input?.DrawCardDispatcher.Dispatch() } },
                    };

                // Bury: put the drawn card back anywhere (same PlantCard input and positions as the kitten).
                case EPlayerState.PlantBuryCardState:
                    return Plant(Loc.T("prompt.bury", new { card = PlantCardName() }));

                default:
                    return null;
            }
        }

        private static Prompt PickPlayer(EPlayerState state)
        {
            var p = new Prompt { Title = Loc.T("prompt.pick_player." + state) };
            foreach (var pl in Table.Players)
            {
                if (Table.IsMe(pl.PlayerId) || pl.Out) continue;
                var id = pl.PlayerId;
                var name = pl.PlayerName;
                p.Options.Add(new Option
                {
                    Key = "player:" + id,
                    Label = () => name,
                    Detail = () => { int n = Table.Player(id)?.PlayerHand?.Count ?? 0; return Loc.N("table.cards_count", n, new { count = n }); },
                    Choose = () => Table.Input?.PickPlayerDispatcher.Dispatch(id),
                });
            }
            // Kept even with one possible target (the game then picks it itself after ~1.5 s): it's the
            // game's own decision moment, and variants may change who can be targeted.
            return p;
        }

        // A face-down card from the player you targeted (the last player you picked, from the game's history).
        private static Prompt PickOpponentCard()
        {
            var targetId = LastPickedPlayer();
            var target = targetId != null ? Table.Player(targetId) : null;
            var p = new Prompt { Title = Loc.T("prompt.pick_opponent_card", new { name = target?.PlayerName ?? "" }) };
            if (target == null) return p;
            var cards = Table.Hand(target);
            for (int i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                int n = i + 1;
                p.Options.Add(new Option
                {
                    Key = "opp:" + card.UniqueId,
                    Label = () => Loc.T("prompt.face_down_card", new { n }),
                    Choose = () => Table.Input?.PickCardDispatcher.Dispatch(card),
                });
            }
            return p;
        }

        private static Prompt PickCardFromHand(string title, Action<GameCard> choose)
        {
            var p = new Prompt { Title = title };
            foreach (var c in Table.Hand(Table.Me))
            {
                var card = c;
                p.Options.Add(new Option
                {
                    Key = "give:" + card.UniqueId,
                    Label = () => Table.CardName(card),
                    Card = card,
                    Detail = () => CardText.Rules(card.CardContentId),
                    Choose = () => choose(card),
                });
            }
            return p;
        }

        // Someone's three of a kind named a card you hold: give them one (the game's own wording).
        private static Prompt GiveNamedCard()
        {
            var named = LastAction<EK.Action.ActionPickCardType>();
            if (named == null) return null;
            var type = named.m_PickedCardType;
            var asker = PlayerIdOf(named);
            var cards = new List<GameCard>();
            foreach (var c in Table.Hand(Table.Me)) if (c.CardType == type) cards.Add(c);
            if (cards.Count == 0) return null; // the game answers "You have no X" by itself
            var cardName = Table.CardName(cards[0]);
            var title = CardText.Term("GeneralGameplay/Info/GiveSpecificCard_YouOpponentNow");
            title = title != null
                ? GameUi.Clean(title.Replace("{Opponent}", Table.NameOf(asker)).Replace("{Card}", cardName))
                : Loc.T("prompt.give_named", new { name = Table.NameOf(asker), card = cardName });
            var p = new Prompt { Title = title };
            foreach (var c in cards)
            {
                var card = c;
                p.Options.Add(new Option
                {
                    Key = "give3:" + card.UniqueId,
                    // GiveCard: the state subscribes PlayCard (Nope), GiveCard and NopeShortcut, not PickCard (decompiled Enter).
                    Label = () => Table.CardName(card),
                    Card = card,
                    Choose = () => Table.Input?.GiveCardDispatcher.Dispatch(card),
                });
            }
            return p;
        }

        private static T LastAction<T>() where T : EK.Action.BaseAction
        {
            var acts = Table.Data?.GameHistory?.Actions;
            if (acts == null) return null;
            for (int i = acts.Count - 1; i >= 0; i--)
            {
                var a = acts[i]?.TryCast<T>();
                if (a != null) return a;
            }
            return null;
        }

        // Three of a kind: name any card type in this game (whatever's in the deck's card set).
        private static Prompt PickCardType()
        {
            var p = new Prompt { Title = Loc.T("prompt.pick_card_type") };
            var seen = new HashSet<string>();
            var cards = Table.Data?.m_GameCards;
            if (cards == null) return p;
            foreach (var kv in cards)
            {
                var card = kv.Value;
                if (card == null) continue;
                var type = card.CardType;
                // The game's picker lists every card type in the game except the two kittens
                // (PickCardTypeView.FEEDBACK_SetupPickerOptions skips ExplodingKitten and ImplodingKitten).
                string typeName = type.ToString();
                if (typeName == "ExplodingKitten" || typeName == "ImplodingKitten") continue;
                var name = Table.CardName(card);
                if (name == null || !seen.Add(typeName)) continue;
                p.Options.Add(new Option
                {
                    Key = "type:" + type,
                    Label = () => name,
                    Choose = () => Table.Input?.PickCardTypeDispatcher.Dispatch(type),
                });
            }
            p.Options.Sort((a, b) => string.Compare(a.Label(), b.Label(), StringComparison.CurrentCulture));
            return p;
        }

        private static Prompt Defuse()
        {
            var p = new Prompt { Title = Loc.T("prompt.defuse") };
            foreach (var c in Table.Hand(Table.Me))
            {
                if (c.CardType.ToString() != "Defuse") continue;
                var card = c;
                p.Options.Add(new Option
                {
                    Key = "defuse:" + card.UniqueId,
                    Label = () => Table.CardName(card),
                    Card = card,
                    Choose = () => Table.Input?.DefuseExplodingKitten.Dispatch(card),
                });
                break; // one is enough: any Defuse does the same
            }
            return p;
        }

        // Where to put the Exploding Kitten back: every position from the top of the draw pile to the bottom.
        // Positions: the input counts from the top (HPlantCardState._PlantCardAt: insert index = pile count -
        // input, decompiled): 0 is the top, the pile's size the bottom.
        private static Prompt Plant(string title)
        {
            var p = new Prompt { Title = title };
            int count = Table.DrawCount;
            for (int i = 0; i <= count; i++)
            {
                int pos = i;
                string label = pos == 0 ? Loc.T("prompt.plant_top")
                    : pos == count ? Loc.T("prompt.plant_bottom")
                    : Loc.N("prompt.plant_under", pos, new { n = pos });
                p.Options.Add(new Option
                {
                    Key = "plant:" + pos,
                    Label = () => label,
                    Choose = () => Table.Input?.PlantCardDispatcher.Dispatch(pos),
                });
            }
            return p;
        }

        // The top of the draw pile is the END of GameData.DrawPile (verified: the next draw was card 1).
        private static Prompt SeeTheFuture(string title)
        {
            var p = new Prompt { Title = title };
            var pile = Table.Data?.DrawPile;
            if (pile != null)
                for (int i = 0; i < RevealCount && i < pile.Count; i++)
                {
                    var card = pile[pile.Count - 1 - i];
                    int n = i + 1;
                    p.Options.Add(new Option
                    {
                        Key = "future:" + n,
                        Label = () => Loc.T("prompt.future_card", new { n, card = Table.CardName(card) }),
                        Card = card,
                        Choose = () => { },
                    });
                }
            p.Options.Add(new Option
            {
                Key = "future:done",
                Label = () => Loc.T("prompt.done"),
                Choose = () => Table.Input?.ConfirmDispatcher.Dispatch(),
            });
            return p;
        }

        /// <summary>How many cards the last future reveal showed (3, or 5 for the 5x cards): set from the
        /// game's reveal events. The cards themselves are read from the draw pile, top first.</summary>
        public static int RevealCount = 3;

        // ---- Alter / Share the Future: choose the new order one card at a time, top first ----
        // The game's own path (decompiled): the reorder view (AlterTheFutureView; ShareTheFutureView derives
        // from it) holds the revealed cards in m_Cards, top first, as children of its cards container. Its
        // Confirm button calls Confirm(): the base disables the button and sends the Confirm input, then for
        // each card (last to first) it adds "index in m_Cards minus current sibling index" to a list and sends
        // that as PickCardOrder. ActionAlterTheFutureEnd.Do applies it as DISPLACEMENTS: for the revealed
        // cards at DrawPile[base + i] (i = 0 the deepest), new[base + i + order[i]] = old[base + i].
        //
        // So the mod does what a sighted player does: puts the view's cards in the chosen order (sibling
        // indexes) and presses the view's Confirm button once the game has it enabled. (Sending absolute
        // places straight to PickCardOrder, as this did before, threw inside the game's logic and left the
        // game stuck on the reorder view.)
        private static readonly List<int> _order = new List<int>(); // relative indexes, in chosen top-first order
        private static int _orderState = -1;
        private static bool _orderSent;

        // The order waiting for the view's Confirm button: the chosen cards' ids, top first.
        private static List<string> _pendingOrder;
        private static int _pendingSince;

        private static EK.View.AlterTheFutureView ReorderView()
        {
            foreach (var v in UnityEngine.Object.FindObjectsOfType<EK.View.AlterTheFutureView>())
                if (v != null && v.gameObject.activeInHierarchy && v.m_Cards != null && v.m_Cards.Length > 0) return v;
            return null;
        }

        /// <summary>Ticked by the table screen: presses the reorder view's Confirm when it's ready.</summary>
        public static void Tick()
        {
            if (_pendingOrder == null) return;
            var state = Table.MyState;
            bool ordering = state == EPlayerState.PickCardOrderForAlterTheFuture || state == EPlayerState.PickCardOrderForShareTheFuture;
            if (!ordering) { _pendingOrder = null; return; }
            var view = ReorderView();
            int waited = UnityEngine.Time.frameCount - _pendingSince;
            var button = view != null ? view.m_ConfirmButton : null;
            if (button != null && button.isActiveAndEnabled && button.IsInteractable())
            {
                // Arrange the view's cards as chosen (re-applied here: the container may have re-laid them
                // out), then press its button. Confirm reads the order from the sibling indexes.
                for (int k = 0; k < _pendingOrder.Count; k++)
                    foreach (var cv in view.m_Cards)
                        if (cv != null && cv.GameCard != null && cv.GameCard.UniqueId == _pendingOrder[k]) { cv.transform.SetSiblingIndex(k); break; }
                Main.Log?.Log("[prompts] reorder: pressing the view's Confirm, order " + string.Join(",", _pendingOrder));
                _pendingOrder = null;
                GameUi.Submit(button);
                return;
            }
            if (waited > 900)
            {
                // The button never came up: say so, and let the player choose again.
                Main.Log?.Warning("[prompts] reorder: Confirm button not available (view " + (view != null) + ")");
                _pendingOrder = null;
                _orderSent = false;
                Tts.Speak(Loc.T("prompt.reorder_failed"), interrupt: true);
            }
        }

        private static Prompt Reorder()
        {
            var pile = Table.Data?.DrawPile;
            int n = pile == null ? 0 : System.Math.Min(RevealCount, pile.Count);
            int stateKey = (int)Table.MyState * 1000 + (pile?.Count ?? 0);
            if (_orderState != stateKey) { _order.Clear(); _orderState = stateKey; _orderSent = false; _pendingOrder = null; }
            // Sent, waiting for the game to take it: nothing to choose.
            if (_orderSent) return new Prompt { Title = Loc.T("prompt.reorder_wait") };
            int position = _order.Count + 1;
            var p = new Prompt { Title = Loc.T("prompt.reorder", new { n = position }) };
            if (pile == null || n == 0) return p;
            int baseIndex = pile.Count - n;
            // Remaining cards, top first as they lie now.
            for (int rel = n - 1; rel >= 0; rel--)
            {
                if (_order.Contains(rel)) continue;
                int r = rel;
                var card = pile[baseIndex + r];
                p.Options.Add(new Option
                {
                    Key = "order:" + r + ":" + position,
                    Label = () => Table.CardName(card),
                    Card = card,
                    Choose = () =>
                    {
                        _order.Add(r);
                        if (_order.Count == n - 1)
                            for (int k = 0; k < n; k++) if (!_order.Contains(k)) { _order.Add(k); break; }
                        if (_order.Count < n) { Tts.Speak(Loc.T("prompt.reorder", new { n = _order.Count + 1 }), interrupt: true); return; }

                        // Confirm the order as chosen, top first.
                        var names = new List<string>();
                        var ids = new List<string>();
                        foreach (var rel0 in _order) { var c = pile[baseIndex + rel0]; names.Add(Table.CardName(c)); ids.Add(c.UniqueId); }
                        Tts.Speak(Loc.T("prompt.reorder_done", new { cards = string.Join(", ", names) }), interrupt: true);

                        if (ReorderView() != null)
                        {
                            _pendingOrder = ids;
                            _pendingSince = UnityEngine.Time.frameCount;
                        }
                        else
                        {
                            // No view to press (not expected): send what its Confirm would, the Confirm input
                            // and each card's displacement (k-th from the top lands at n - 1 - k).
                            var order = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>(n);
                            for (int k = 0; k < n; k++) order[_order[k]] = (n - 1 - k) - _order[k];
                            Main.Log?.Log("[prompts] reorder: no view, sending displacements " + string.Join(",", order));
                            Table.Input?.ConfirmDispatcher.Dispatch();
                            Table.Input?.PickCardOrderDispatcher.Dispatch(order);
                        }
                        _order.Clear();
                        _orderSent = true;
                    },
                });
            }
            if (_order.Count > 0)
                p.Options.Add(new Option { Key = "order:restart", Label = () => Loc.T("prompt.reorder_restart"), Choose = () => _order.Clear() });
            return p;
        }

        // Tower of Power: a steal from its wearer takes a card from the stash instead, BLINDLY. The game
        // chooses the card when the state begins (ActionSetPlayerState_PickCardFromStash.Do: U.GetRandomCard
        // into GameData.NextStashDrawCardId) and its one "take" button sends that card
        // (PickStashCardView._OnTakeCardFromStashButtonPressed). So: one action, and no card names.
        private static Prompt PickFromStash()
        {
            var p = new Prompt { Title = Loc.T("prompt.stash") };
            p.Options.Add(new Option
            {
                Key = "stash:take",
                Label = () => Loc.T("prompt.stash_take"),
                Choose = () =>
                {
                    var d = Table.Data;
                    var id = d?.NextStashDrawCardId;
                    var cards = d?.m_GameCards;
                    if (!string.IsNullOrEmpty(id) && cards != null && cards.ContainsKey(id))
                    {
                        Table.Input?.PickCardDispatcher.Dispatch(cards[id]);
                        return;
                    }
                    // The game's choice isn't there (never seen): still blind, any stash card, so the
                    // prompt can't be a dead end.
                    var stash = d?.StashPile;
                    if (stash != null && stash.Count > 0)
                        Table.Input?.PickCardDispatcher.Dispatch(stash[UnityEngine.Random.Range(0, stash.Count)]);
                },
            });
            return p;
        }

        private static string PlantCardName()
        {
            var id = Table.Me?.PlantTargetCardId;
            var cards = Table.Data?.m_GameCards;
            return id != null && cards != null && cards.ContainsKey(id) ? Table.CardName(cards[id]) : Loc.T("prompt.the_card");
        }

        /// <summary>The player the local player last picked (ActionPickPlayer in the game history).</summary>
        public static string LastPickedPlayer()
        {
            var me = Table.Me;
            var acts = Table.Data?.GameHistory?.Actions;
            if (me == null || acts == null) return null;
            for (int i = acts.Count - 1; i >= 0; i--)
            {
                var pick = acts[i]?.TryCast<EK.Action.ActionPickPlayer>();
                if (pick == null) continue;
                // The picker is the action's player id (a PlayerAction field, read through the IL2CPP class).
                if (PlayerIdOf(acts[i]) == me.PlayerId) return pick.PickedPlayerId;
            }
            return null;
        }

        private static string PlayerIdOf(EK.Action.BaseAction a)
        {
            try
            {
                var f = a.GetIl2CppType().GetField("m_PlayerId",
                    Il2CppSystem.Reflection.BindingFlags.Instance | Il2CppSystem.Reflection.BindingFlags.Public | Il2CppSystem.Reflection.BindingFlags.NonPublic);
                return f?.GetValue(a)?.ToString();
            }
            catch { return null; }
        }
    }
}
