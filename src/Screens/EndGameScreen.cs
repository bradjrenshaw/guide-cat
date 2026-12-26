using System.Collections.Generic;
using GuideCat.Game;
using GuideCat.UI;
using GuideCat.UI.Graph;
using UnityEngine;

namespace GuideCat.Screens
{
    /// <summary>
    /// The game-over podium (EK.EndGameView). It isn't one of the game's menus, so the generic menu
    /// screen never sees it. Reads the rankings as the podium shows them ("1st: Karen", "2nd: You") and
    /// offers its Continue button. Each podium slot (First..Fifth) holds a name label with a "Ranking" child.
    /// </summary>
    public sealed class EndGameScreen : Screen
    {
        public static readonly EndGameScreen Instance = new EndGameScreen();

        public override string Key => "endgame";
        public override int Layer => -5; // under any menu or popup opened from it
        public override string ScreenName => Loc.T("endgame.name");

        private static readonly string[] Slots = { "First", "Second", "Third", "Fourth", "Fifth" };

        private static EK.EndGameView View()
        {
            var v = Object.FindObjectOfType<EK.EndGameView>();
            return v != null && v.gameObject.activeInHierarchy ? v : null;
        }

        public override bool IsActive() => !Table.InGame && View() != null;

        public override string Description
        {
            get
            {
                var view = View();
                if (view == null) return null;
                foreach (var p in Phases(view))
                {
                    if (p.TryCast<EK.View.LeaderboardsPointProgressionEndGameView>() != null) return Localization.Art.Of("screen.endgame.treats");
                    if (p.TryCast<EK.UI.LeaderboardsCurrentLeaderboardPositionView>() != null) return Localization.Art.Of("screen.endgame.position");
                    var change = p.TryCast<EK.LeaderboardsRankChangeEndGameView>();
                    return change != null ? Localization.Art.Of(change.m_RankedUp ? "screen.endgame.rankup" : "screen.endgame.rankdown") : null;
                }
                return Rankings(view).Count == 1 ? Localization.Art.Of("screen.endgame.left") : Localization.Art.Of("screen.endgame");
            }
        }

        public override void Build(GraphBuilder b)
        {
            var view = View();
            if (view == null) return;

            b.BeginStop("results");
            // Signed in, after the podium come the leaderboard phases (treats earned, rank progress,
            // rank change, leaderboard position). One shows at a time, under a shared header.
            var phases = Phases(view);

            int n = 0;
            if (phases.Count == 0)
            {
                // The result banner ("You left the game, 2nd place"); the winner's own "WINNER" banner is
                // covered by the rankings.
                var banner = ResultBanner(view);
                if (banner != null) b.AddLabel(ControlId.Structural("banner"), () => banner);
                var ranks = Rankings(view);
                foreach (var (pos, line, slot) in ranks)
                {
                    var text = line;
                    var who = slot;
                    // Only the winner is still in one piece; leaving a game puts you on your own, but not as the winner.
                    bool alive = pos == 0 && ranks.Count > 1;
                    b.AddItem(ControlId.Structural("rank:" + pos), new NodeVtable
                    {
                        Announcements = new[] { new NodeAnnouncement(() => text) },
                        Description = () => PodiumArt(who, alive),
                    });
                }
                if (ranks.Count == 0) b.AddLabel(ControlId.Structural("rank:none"), () => Loc.T("event.game_over"));
            }
            else
            {
                // "You earned +3 Treats"
                var header = Header(view);
                if (header != null) b.AddLabel(ControlId.Structural("phase:header"), () => header);
                foreach (var phaseView in phases)
                {
                    var lines = PhaseLines(phaseView, header);
                    foreach (var line in lines)
                    {
                        var text = line;
                        b.AddItem(ControlId.Structural("phase:" + (n++)), new NodeVtable
                        {
                            Announcements = new[] { new NodeAnnouncement(() => text) },
                            Description = () => RankArt(text),
                        });
                    }
                }
            }

            // Side by side as on screen (none is there yet while the screen opens). The last page of a finished game
            // has Main Menu, Rematch or New game where Continue was.
            var buttons = new List<(string name, string fallback, UnityEngine.UI.Selectable sel)>();
            foreach (var (bn, bf) in new[] { ("QuitButton", "endgame.quit"), ("RematchButton", "endgame.continue"), ("NewGameBtn", "endgame.continue"), ("ContinueButton", "endgame.continue"), ("MainMenuButton", "endgame.continue") })
            {
                var t = FindChild(view.transform, bn, activeOnly: true);
                var s = t != null ? t.GetComponent<UnityEngine.UI.Selectable>() : null;
                if (s != null && !(bn == "MainMenuButton" && buttons.Exists(x => x.name == "ContinueButton"))) buttons.Add((bn, bf, s));
            }
            if (buttons.Count == 0) { BuildReactions(b, view); return; }
            b.StartRow();
            foreach (var (name, fallback, sel) in buttons)
            {
                var key = fallback;
                bool isContinue = name == "ContinueButton";
                // Main Menu takes Continue's place on the last page: one position, so focus stays there and says
                // the new name, rather than falling back to Quit.
                bool forward = isContinue || name == "MainMenuButton";
                b.AddItem(ControlId.Structural(forward ? "forward" : name), new NodeVtable
                {
                    Announcements = new[] { new NodeAnnouncement(() => GameUi.Label(sel) ?? Loc.T(key), live: forward, kind: AnnouncementKinds.Label) },
                    ControlType = ControlTypes.Button,
                    OnActivate = () => { if (isContinue) Continue(sel); else GameUi.Submit(sel); },
                });
            }
            b.EndRow();
            BuildReactions(b, view);
        }

        // ---- sound reactions ----
        // Online, the results have a megaphone button that opens six sounds to play to everybody (with a button to
        // close them again). It waits, transparent, until the game shows it. Buttons are in ESFXReaction order.

        private static readonly string[] SfxNames = { "CLAP", "CRICKET", "DRUM", "FART", "MEOW", "SADHORN" };
        private bool? _sfxFocus; // opened (true) or closed (false) from here: focus follows once the game has done it

        private static EK.View.SFXReactionsBaloonView Reactions(EK.EndGameView view)
        {
            var v = view != null ? view.m_SfxReactionsBaloonView : null;
            if (v == null || !v.gameObject.activeInHierarchy || v.m_SfxReactionPickerView == null) return null;
            return v.m_CanvasGroup == null || v.m_CanvasGroup.alpha > 0.05f ? v : null;
        }

        private static bool PickerOpen(EK.View.SFXReactionsBaloonView v)
            => v.m_SfxReactionPickerView.m_BG != null && v.m_SfxReactionPickerView.m_BG.isActiveAndEnabled;

        private void BuildReactions(GraphBuilder b, EK.EndGameView view)
        {
            var v = Reactions(view);
            if (v == null) return;
            var picker = v.m_SfxReactionPickerView;
            b.BeginStop("reactions");
            if (!PickerOpen(v))
            {
                if (v.m_ReactionButton != null && v.m_ReactionButton.gameObject.activeInHierarchy)
                    AddReaction(b, "sfx:open", v.m_ReactionButton, () => Loc.T("table.reactions"), "sfx.open", () => _sfxFocus = true);
                return;
            }
            b.PushContext(Loc.T("table.reactions"), Loc.T("role.list"));
            for (int i = 0; i < SfxNames.Length && i < picker.m_ReactionButtons.Length; i++)
            {
                var button = picker.m_ReactionButtons[i]?.Button;
                if (button == null || !button.gameObject.activeInHierarchy) continue;
                var name = SfxNames[i];
                AddReaction(b, "sfx:" + i, button, () => Loc.T("sfx." + name), "sfx." + name,
                    () => Tts.Speak(Loc.T("table.sent_reaction", new { reaction = Loc.T("sfx." + name) }), interrupt: true));
            }
            if (picker.m_CloseButton != null && picker.m_CloseButton.gameObject.activeInHierarchy)
                AddReaction(b, "sfx:close", picker.m_CloseButton, () => Loc.T("label.close"), null, () => _sfxFocus = false);
            b.PopContext();
        }

        private static void AddReaction(GraphBuilder b, string id, UnityEngine.UI.Selectable sel, System.Func<string> label, string art, System.Action pressed)
        {
            b.AddItem(ControlId.Structural(id), new NodeVtable
            {
                Announcements = new[]
                {
                    new NodeAnnouncement(label, kind: AnnouncementKinds.Label),
                    // After a sound the game has you wait a moment before the next.
                    new NodeAnnouncement(() => sel != null && !sel.IsInteractable() ? Loc.T("state.disabled") : null, kind: AnnouncementKinds.Enabled),
                },
                ControlType = ControlTypes.Button,
                Description = () => art != null ? Localization.Art.Of(art) : null,
                OnActivate = () =>
                {
                    if (sel == null || !sel.IsInteractable()) { Tts.Speak(Loc.T("state.disabled"), interrupt: true); return; }
                    GameUi.Submit(sel);
                    pressed();
                },
            });
        }

        private void FollowReactions(EK.EndGameView view)
        {
            if (_sfxFocus == null) return;
            var v = Reactions(view);
            if (v == null) { _sfxFocus = null; return; }
            if (PickerOpen(v) != _sfxFocus) return;
            _sfxFocus = null;
            Navigation.FocusStop("reactions");
        }

        private static List<Component> Phases(EK.EndGameView view)
        {
            var phases = new List<Component>();
            foreach (var phaseView in new Component[] { view.m_PointProgressView, view.m_HoFPointProgressView, view.m_RankChangeView,
                                                          view.m_HoFRankChangeView, view.m_CurrentLeaderboardPositionView, view.m_CurrentHoFLeaderboardPositionView })
                if (phaseView != null && phaseView.gameObject.activeInHierarchy) phases.Add(phaseView);
            return phases;
        }

        // Continue swaps the phase under the cursor (which stays on Continue): read the new one.
        private string _phaseKey;

        private void AnnouncePhase(EK.EndGameView view)
        {
            var phases = Phases(view);
            var key = string.Join("|", phases.ConvertAll(p => p.gameObject.name));
            if (key == _phaseKey) return;
            bool first = _phaseKey == null;
            _phaseKey = key;
            if (first || phases.Count == 0) return;
            var lines = new List<string>();
            var header = Header(view);
            if (header != null) lines.Add(header);
            foreach (var p in phases) lines.AddRange(PhaseLines(p, header));
            if (lines.Count > 0) Tts.Speak(string.Join(". ", lines), interrupt: true);
        }

        // The phases' shared header: "You Earned" "+3" (and a treat icon) -> "You earned +3 Treats".
        private static string Header(EK.EndGameView view)
        {
            // "Rank up" "Silver": said by the rank change's own line, along with its badge.
            foreach (var p in Phases(view)) if (p.TryCast<EK.LeaderboardsRankChangeEndGameView>() != null) return null;
            var top = FindChild(view.transform, "Header", activeOnly: true);
            if (top == null) return null;
            var parts = new List<string>();
            bool treats = false;
            foreach (var t in top.GetComponentsInChildren<TMPro.TMP_Text>(false))
            {
                var c = GameUi.Clean(t.text);
                if (string.IsNullOrWhiteSpace(c) || InSeasonTimer(view, t)) continue; // the timer has its own line
                parts.Add(c);
                if (FindChild(t.transform, "TreatSymbol", activeOnly: true) != null) treats = true;
            }
            if (parts.Count == 0) return null;
            var text = string.Join(" ", parts);
            text = char.ToUpper(text[0]) + text.Substring(1).ToLowerInvariant();
            return treats ? Loc.T("endgame.with_treats", new { text }) : text;
        }

        private static bool InSeasonTimer(EK.EndGameView view, TMPro.TMP_Text t)
        {
            foreach (var p in new[] { view.m_CurrentLeaderboardPositionView, view.m_CurrentHoFLeaderboardPositionView })
            {
                var timer = p != null ? p.m_SeasonTimer : null;
                if (timer != null && ((timer.m_CurrentSeason != null && timer.m_CurrentSeason.Pointer == t.Pointer)
                                      || (timer.m_SeasonEnd != null && timer.m_SeasonEnd.Pointer == t.Pointer))) return true;
            }
            return false;
        }

        // ---- the leaderboard phases, read from their fields (decompiled Init methods) ----

        private static List<string> PhaseLines(Component phase, string header)
        {
            List<string> lines = null;
            try
            {
                var points = phase.TryCast<EK.View.LeaderboardsPointProgressionEndGameView>();
                var change = phase.TryCast<EK.LeaderboardsRankChangeEndGameView>();
                var position = phase.TryCast<EK.UI.LeaderboardsCurrentLeaderboardPositionView>();
                if (points != null) lines = PointLines(points);
                else if (change != null) lines = RankChangeLines(change);
                else if (position != null) lines = PositionLines(position);
            }
            catch (System.Exception e) { Main.Log?.Warning("[endgame] phase: " + e.Message); }
            lines = lines != null && lines.Count > 0 ? lines : TextLines(phase);
            // The shared header is read once, above.
            if (header != null) lines.RemoveAll(l => header.ToLowerInvariant().Contains(l.ToLowerInvariant()));
            return lines;
        }

        private static string Text(TMPro.TMP_Text t)
            => t != null && t.isActiveAndEnabled ? NullIfBlank(GameUi.Clean(t.text)) : null;

        private static string NullIfBlank(string s) => string.IsNullOrWhiteSpace(s) ? null : s;

        // The badge of the rank a line names ("Next, Silver rank: 30 Treats").
        private static string RankArt(string line)
        {
            foreach (var rank in new[] { "Bronze", "Silver", "Gold", "Platinum", "Emerald", "Sapphire", "Ruby", "Diamond" })
                if (line.IndexOf(Loc.T("endgame.rank_named", new { rank = RankTitle(rank) }), System.StringComparison.OrdinalIgnoreCase) >= 0) return Localization.Art.Of("rank." + rank);
            return null;
        }

        // The rank in the game's language, by its English name (the one its files use).
        private static string RankTitle(string rank)
        {
            try { return NullIfBlank(GameUi.Clean(I2.Loc.LocalizationManager.GetTranslation("Leaderboards/" + rank + "Rank"))) ?? rank; }
            catch (System.Exception) { return rank; }
        }

        // A rank's name from its badge sprite (IconBronzeLeaderboardLarge -> Bronze).
        private static string RankName(UnityEngine.UI.Image img)
        {
            if (img == null || !img.isActiveAndEnabled || img.sprite == null) return null;
            var m = System.Text.RegularExpressions.Regex.Match(img.sprite.name, "^(?:Icon)?([A-Z][a-z]+)");
            return m.Success ? RankTitle(m.Groups[1].Value) : null;
        }

        // Treat progress: your total, the rank you're in and the next one on the bar ("Total: 3 Treats",
        // "Bronze rank: 0 Treats", "Next, Silver rank: 30 Treats"); at the top rank the bar's end is the
        // top rank's badge (and its holder); between seasons, the time to the next one.
        private static List<string> PointLines(EK.View.LeaderboardsPointProgressionEndGameView v)
        {
            var lines = new List<string>();
            if (v.m_HeaderDowntimeParent != null && v.m_HeaderDowntimeParent.activeInHierarchy)
            {
                var wait = Text(v.m_NextSeasonTimerLbl);
                if (wait != null) lines.Add(wait);
            }
            // The total under the bar counts up or down to the new one (m_PlayerCount is the top rank's, shown
            // only there): read where it ends.
            var total = Text(v.m_PlayerCount) ?? (Text(v.m_TreatChangeLabel) != null ? v.m_EndTreats.ToString() : null);
            if (total != null) lines.Add(Loc.T("endgame.total", new { count = total }));
            var lower = RankName(v.m_LowerRankSymbol);
            var lowerPts = Text(v.m_LowerRankTreatCount);
            if (lower != null && lowerPts != null) lines.Add(Loc.T("endgame.rank_at", new { rank = lower, count = lowerPts }));
            var higher = RankName(v.m_HigherRankSymbol);
            var higherPts = Text(v.m_HigherRankTreatCount);
            if (higher != null && higherPts != null) lines.Add(Loc.T("endgame.next_rank_at", new { rank = higher, count = higherPts }));
            if (v.m_TopRankWrapper != null && v.m_TopRankWrapper.activeInHierarchy)
            {
                var top = RankName(v.m_TopRankImage);
                var holder = Text(v.m_TopRankPlayerName);
                if (top != null) lines.Add(holder != null ? Loc.T("endgame.top_rank_held", new { rank = top, name = holder }) : Loc.T("endgame.top_rank", new { rank = top }));
            }
            return lines;
        }

        // Rank change: "Ranked up: Silver rank", then "Chaosbringer216: 33 Treats".
        private static List<string> RankChangeLines(EK.LeaderboardsRankChangeEndGameView v)
        {
            var lines = new List<string>();
            var rank = Text(v.m_HeaderRankLbl);
            var dir = Loc.T(v.m_RankedUp ? "endgame.ranked_up" : "endgame.ranked_down");
            lines.Add(rank != null ? Loc.T("endgame.rank_change", new { dir, rank }) : dir);
            var name = Text(v.m_PlayerNameLabel);
            var count = Text(v.m_TreatCountLbl);
            if (name != null && count != null) lines.Add(Loc.T("endgame.player_treats", new { name, count }));
            return lines;
        }

        // Leaderboard position: the board's rows around you, in order ("12th: Karen, 40 Treats"; yours says
        // "you" and whether you moved up or down), then the season's timer lines.
        private static List<string> PositionLines(EK.UI.LeaderboardsCurrentLeaderboardPositionView v)
        {
            var lines = new List<string>();
            if (v.m_Loading != null && v.m_Loading.activeInHierarchy) { lines.Add(Loc.T("endgame.loading")); return lines; }
            var entries = new List<EK.UI.PlayerRankEntry>();
            if (v.m_RankEntriesParent != null)
                foreach (var e in v.m_RankEntriesParent.GetComponentsInChildren<EK.UI.PlayerRankEntry>(false)) entries.Add(e);
            if (entries.Count == 0 && v.m_PlayerRankEntry != null && v.m_PlayerRankEntry.gameObject.activeInHierarchy) entries.Add(v.m_PlayerRankEntry);
            foreach (var e in entries)
            {
                var pos = Text(e.m_RankLiteral);
                var name = Text(e.m_PlayerName);
                var count = Text(e.m_TreatCount);
                if (name == null) continue;
                var rank = RankName(e.m_PlayerRankSymbol);
                bool me = e.m_Background != null && v.m_LocalPlayerEntryBackground != null && e.m_Background.sprite != null
                          && e.m_Background.sprite.Pointer == v.m_LocalPlayerEntryBackground.Pointer;
                var line = Loc.T("endgame.board_row", new { pos = pos ?? "", name, count = count ?? "" });
                if (rank != null) line += ", " + Loc.T("endgame.rank_named", new { rank });
                if (me)
                {
                    line += ", " + Loc.T("endgame.you_marker");
                    var arrow = v.m_RankChangeSymbol;
                    // Neither color: you stayed where you were, and no arrow is drawn.
                    if (arrow != null && arrow.isActiveAndEnabled && arrow.color.a > 0.05f)
                    {
                        if (Close(arrow.color, v.m_RankedUpColor)) line += ", " + Loc.T("endgame.moved_up");
                        else if (Close(arrow.color, v.m_RankedDownColor)) line += ", " + Loc.T("endgame.moved_down");
                    }
                }
                lines.Add(line);
            }
            var timer = v.m_SeasonTimer;
            if (timer != null)
            {
                var season = Text(timer.m_CurrentSeason);
                var ends = Text(timer.m_SeasonEnd);
                var both = season == null ? ends : ends == null ? season : season + " " + ends; // one sentence on screen
                if (both != null) lines.Add(both);
            }
            return lines;
        }

        private static bool Close(Color a, Color b)
            => Mathf.Abs(a.r - b.r) < 0.05f && Mathf.Abs(a.g - b.g) < 0.05f && Mathf.Abs(a.b - b.b) < 0.05f;

        private static List<string> TextLines(Component phase)
        {
            var lines = new List<string>();
            foreach (var t in phase.GetComponentsInChildren<TMPro.TMP_Text>(false))
            {
                var line = GameUi.Clean(t.text);
                if (!string.IsNullOrWhiteSpace(line)) lines.Add(line);
            }
            return lines;
        }

        // Continue advances one phase. Without leaderboard data (offline / not signed in: m_DataFetched
        // false) the later phases are empty and a press visibly does nothing, so keep pressing (a few frames
        // apart, as the game ignores presses while its feedback is busy) until the screen leaves.
        private int _pendingPresses;
        private int _nextPressFrame;
        private UnityEngine.UI.Selectable _continue;

        private void Continue(UnityEngine.UI.Selectable sel)
        {
            GameUi.Submit(sel);
            var view = View();
            if (view != null && !view.m_DataFetched)
            {
                _continue = sel;
                _pendingPresses = 4; // phases left at most (decompiled _AdvancePhase exits past the last)
                _nextPressFrame = Time.frameCount + 20;
            }
        }

        public override void OnUpdate()
        {
            var v = View();
            if (v != null) { AnnouncePhase(v); FollowReactions(v); TableEvents.ListenAtResults(v); }
            if (_pendingPresses <= 0 || Time.frameCount < _nextPressFrame) return;
            var view = View();
            if (view == null || _continue == null || view.m_DataFetched) { _pendingPresses = 0; return; }
            _pendingPresses--;
            _nextPressFrame = Time.frameCount + 20;
            GameUi.Submit(_continue);
        }

        public override void OnPop() { _pendingPresses = 0; _continue = null; _phaseKey = null; _sfxFocus = null; TableEvents.LeaveResults(); }

        public override IEnumerable<ElementAction> GetActions() { yield break; }

        private static string ResultBanner(EK.EndGameView view)
        {
            var banners = FindChild(view.transform, "Banners", activeOnly: true);
            if (banners == null) return null;
            var parts = new List<string>();
            for (int i = 0; i < banners.childCount; i++)
            {
                var b = banners.GetChild(i);
                if (!b.gameObject.activeInHierarchy || b.name == "WinnerBanner") continue;
                foreach (var t in b.GetComponentsInChildren<TMPro.TMP_Text>(false))
                {
                    var s = GameUi.Clean(t.text);
                    if (!string.IsNullOrWhiteSpace(s)) parts.Add(s);
                }
            }
            if (parts.Count == 0) return null;
            // "YOU LEFT THE GAME" "2nd" "PLACE": sentence case, rank and its word joined.
            var text = parts[0] + (parts.Count > 1 ? ", " + string.Join(" ", parts.GetRange(1, parts.Count - 1)) : "");
            return char.ToUpper(text[0]) + text.Substring(1).ToLowerInvariant();
        }

        // Who stands on a banner: their outfit, or what the explosion left of it.
        private static string PodiumArt(Transform slot, bool alive)
        {
            var avatar = slot != null ? slot.GetComponentInChildren<EK.UI.AvatarLoader>() : null;
            var data = avatar != null ? avatar.m_CurrentAvatarData : null;
            var outfit = data != null ? Localization.Art.Of("outfit." + data.UniqueId) : null;
            return alive || outfit == null ? outfit : Localization.Art.Of("podium.exploded")?.Replace("{outfit}", outfit);
        }

        /// <summary>The podium, best first: "1st: Karen", "2nd: You".</summary>
        private static List<(int, string, Transform)> Rankings(EK.EndGameView view)
        {
            var result = new List<(int, string, Transform)>();
            // Leaving a game shows only your banner, moved into the first place's slot: "Fifth" is then found
            // both there and as its own slot, so each banner is read once.
            var read = new HashSet<System.IntPtr>();
            for (int i = 0; i < Slots.Length; i++)
            {
                var slot = FindChild(view.transform, Slots[i]);
                if (slot == null || !slot.gameObject.activeInHierarchy) continue;
                var rankT = FindChild(slot, "Ranking", activeOnly: true);
                if (rankT == null || !rankT.gameObject.activeInHierarchy || !read.Add(rankT.Pointer)) continue;
                var rank = GameUi.Clean(rankT.GetComponent<TMPro.TMP_Text>()?.text);
                // The name is the Ranking's parent (opponents) or a sibling label (the local player's banner).
                var name = GameUi.Clean(rankT.parent.GetComponent<TMPro.TMP_Text>()?.text);
                if (string.IsNullOrEmpty(name))
                    for (int k = 0; k < rankT.parent.childCount && string.IsNullOrEmpty(name); k++)
                    {
                        var sib = rankT.parent.GetChild(k);
                        if (sib == rankT || !sib.gameObject.activeInHierarchy) continue;
                        name = GameUi.Clean(sib.GetComponent<TMPro.TMP_Text>()?.text);
                    }
                if (string.IsNullOrEmpty(name)) continue;
                bool me = FindChild(slot, "YouIndicator") is Transform y && y.gameObject.activeInHierarchy;
                if (me) name = Loc.T("endgame.you", new { name });
                result.Add((i, Loc.T("endgame.rank", new { rank, name }), slot));
            }
            return result;
        }

        private static Transform FindChild(Transform t, string name, bool activeOnly = false)
        {
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i);
                if (activeOnly && !c.gameObject.activeInHierarchy) continue;
                if (c.name == name) return c;
                var deep = FindChild(c, name, activeOnly);
                if (deep != null) return deep;
            }
            return null;
        }
    }
}
