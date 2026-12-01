using System.Collections.Generic;
using EK.Data;
using EK.Logic.Player;
using UnityEngine;

namespace GuideCat.Game
{
    /// <summary>
    /// Read access to a game in progress: the live <c>GameContext</c> (held by the scene's GameView), its
    /// GameData (piles, play order, players and their hands) and each player's logic state (PlayTurn, React,
    /// PickPlayerForFavor, ...: one state per decision the game is waiting on). Plus the game's own input
    /// events (<see cref="Input"/>): dispatching those is exactly what its UI does when a card is dragged
    /// to the pile or a player is clicked, so every action goes through the game's normal flow.
    /// </summary>
    public static class Table
    {
        private static EK.View.GameView _view;
        private static int _viewFrame = -1;

        private static EK.View.GameView View
        {
            get
            {
                if (_viewFrame != Time.frameCount)
                {
                    _viewFrame = Time.frameCount;
                    if (_view == null || _view.WasCollected || !_view.isActiveAndEnabled)
                        _view = Object.FindObjectOfType<EK.View.GameView>();
                }
                return _view;
            }
        }

        public static EK.GameContext Context
        {
            get
            {
                var v = View;
                return v != null ? v.m_GameContext : null;
            }
        }

        public static GameData Data => Context?.GameData;

        /// <summary>A game is on the table (set up and not over).</summary>
        public static bool InGame
        {
            get
            {
                var d = Data;
                return d != null && !d.Ended && d.Players != null && d.Players.Length > 0 && d.CurrentPhase.ToString() == "Board";
            }
        }

        public static EK.Events.Input.InputEventDispatchers Input => Context?.EventDispatcher?.InputDispatchers;

        /// <summary>The local player: the one whose hand the game shows. Each seat's logic says how it's
        /// controlled (EPlayerLogicType Human / AI / Remote); the game's own GetFirstHumanFeedbackPlayerId
        /// picks the locally-controlled Human (decompiled), so online opponents (Remote) aren't "you".
        /// Falls back to the first Human player.</summary>
        public static PlayerData Me
        {
            get
            {
                var d = Data;
                if (d == null) return null;
                if (_meFrame != Time.frameCount)
                {
                    _meFrame = Time.frameCount;
                    _meId = null;
                    try { _meId = Context?.GameLogic?.GetFirstHumanFeedbackPlayerId(Context); } catch { }
                }
                foreach (var p in d.Players)
                    if (p != null && _meId != null && p.PlayerId == _meId) return p;
                foreach (var p in d.Players)
                    if (p != null && p.PlayerType.ToString() == "Human") return p;
                return null;
            }
        }
        private static int _meFrame = -1;
        private static string _meId;

        public static IEnumerable<PlayerData> Players
        {
            get
            {
                var d = Data;
                if (d == null) yield break;
                foreach (var p in d.Players) if (p != null) yield return p;
            }
        }

        public static PlayerData Player(string id)
        {
            foreach (var p in Players) if (p.PlayerId == id) return p;
            return null;
        }

        public static EPlayerState StateOf(PlayerData p) => p == null ? EPlayerState.Idle : (EPlayerState)p.LogicStateIndex;
        public static EPlayerState MyState => StateOf(Me);

        /// <summary>Whose turn it is (play order indexes into Players).</summary>
        public static PlayerData Current
        {
            get
            {
                var d = Data;
                if (d == null || d.PlayOrder == null) return null;
                int i = d.CurrentlyPlayingPlayOrderIndex;
                if (i < 0 || i >= d.PlayOrder.Length) return null;
                int idx = d.PlayOrder[i];
                return idx >= 0 && idx < d.Players.Length ? d.Players[idx] : null;
            }
        }

        public static bool IsMe(string playerId) => Me != null && Me.PlayerId == playerId;

        /// <summary>Who plays after the current player, in the current direction (reversed by Reverse
        /// cards), skipping players who are out.</summary>
        public static PlayerData Next
        {
            get
            {
                var d = Data;
                if (d == null || d.PlayOrder == null || d.PlayOrder.Length == 0) return null;
                int n = d.PlayOrder.Length, step = d.ReversedPlayOrder ? -1 : 1, i = d.CurrentlyPlayingPlayOrderIndex;
                for (int k = 1; k <= n; k++)
                {
                    int idx = d.PlayOrder[((i + step * k) % n + n) % n];
                    var p = idx >= 0 && idx < d.Players.Length ? d.Players[idx] : null;
                    if (p != null && !p.Out) return p;
                }
                return null;
            }
        }

        /// <summary>Turns the player still has to take this round: PlayerData.Moves (2 after being Attacked,
        /// 1 normally, 0 when it isn't their turn). Sampled: PlayerData.Turns is the count of turns TAKEN.</summary>
        public static int TurnsOf(PlayerData p) => p == null ? 0 : p.Moves;

        /// <summary>The discard pile, top card first.</summary>
        public static List<GameCard> Discards
        {
            get
            {
                var list = new List<GameCard>();
                var pile = Data?.DiscardPile;
                if (pile == null) return list;
                for (int i = pile.Count - 1; i >= 0; i--) list.Add(pile[i]);
                return list;
            }
        }

        /// <summary>"you" for the local player, else the player's name.</summary>
        /// <summary>True while the game is still playing out feedback (card animations, reveals, cards flying
        /// to hands): the GameContext's feedback queue or the game view's async one hasn't finished. Measured:
        /// false within a few frames of a play, true again once the animations settle.</summary>
        public static bool Busy
        {
            get
            {
                try
                {
                    var ctx = Context;
                    if (ctx == null) return false;
                    var fc = ctx.FeedbackController?.TryCast<EK.Feedback.FeedbackController>();
                    if (fc != null && !fc.IsFinished()) return true;
                    var gv = UnityEngine.Object.FindObjectOfType<EK.View.GameView>();
                    var async = gv != null ? gv.m_AsyncFeedbackController : null;
                    return async != null && !async.IsFinished();
                }
                catch { return false; }
            }
        }

        public static string NameOf(string playerId)
        {
            if (IsMe(playerId)) return Loc.T("table.you");
            var p = Player(playerId);
            return p != null ? p.PlayerName : playerId;
        }

        public static List<GameCard> Hand(PlayerData p)
        {
            var list = new List<GameCard>();
            if (p?.PlayerHand == null) return list;
            foreach (var c in p.PlayerHand) list.Add(c);
            return list;
        }

        public static string CardName(GameCard c) => c == null ? null : CardText.Name(c.CardContentId) ?? c.CardType.ToString();

        public static int DrawCount => Data?.DrawPile?.Count ?? 0;
        public static int DiscardCount => Data?.DiscardPile?.Count ?? 0;

        public static GameCard TopDiscard
        {
            get
            {
                var pile = Data?.DiscardPile;
                return pile != null && pile.Count > 0 ? pile[pile.Count - 1] : null;
            }
        }

        /// <summary>The explode-o-meter's figure: exploding kittens left in the draw pile over its size, as
        /// a whole percent (the game shows this on the table).</summary>
        public static int ExplodeChance
        {
            get
            {
                var pile = Data?.DrawPile;
                if (pile == null || pile.Count == 0) return 0;
                int ek = 0;
                foreach (var c in pile) if (c.CardType.ToString() == "ExplodingKitten") ek++;
                return Mathf.RoundToInt(100f * ek / pile.Count);
            }
        }
    }
}
