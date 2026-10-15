using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Match;
using UnityEngine.UIElements;

namespace FantasyManager.UI
{
    /// <summary>Everything MatchResultScreen needs (args bag, AcquireResultArgs precedent).</summary>
    public sealed class MatchResultArgs
    {
        public VisualTreeAsset Tree;                 // MatchResult.uxml

        public MatchOutcome Outcome;
        public float Team0Hp, Team0MaxHp, Team1Hp, Team1MaxHp;

        public MatchSettlementResult Settlement;     // null = not settled (test run / service missing / failure)
        public MatchStatsSnapshot Stats;             // null = no collector -> "—"
        public bool IsTestRun;                       // direct Play of the Match scene (reason for a null Settlement)

        public IGameDataProvider Data;               // essence + character display names
        public IHeroCollection Heroes;               // MVP name
        public SceneFlow SceneFlow;                  // null -> Error + buttons re-enabled
        public IDeckPresets Presets;                 // [한번 더]: LastUsedIndex
    }

    /// <summary>
    /// Match result screen (rewards-season spec §7, mockup 09). Pushed once by MatchEntry when the
    /// match reaches MatchEnd; shows the verdict + score line, the battle-stat panel and the reward
    /// panel, with [로비로] / [⚔ 한번 더]. No back/Esc (leaving needs a button, spec §7.2). Buttons are
    /// bound through the base helpers (ctor ↔ Dispose, -= then +=). All logic in C#, layout in UXML/USS.
    /// </summary>
    public sealed class MatchResultScreen : ScreenController
    {
        private const string PosClass = "mr-value--pos";
        private const string NegClass = "mr-value--neg";
        private static readonly string[] SignClasses = { PosClass, NegClass };
        private static readonly string[] VerdictClasses = { "mr-verdict--win", "mr-verdict--lose", "mr-verdict--draw" };

        private readonly MatchResultArgs _args;
        private readonly Button _lobbyButton;
        private readonly Button _againButton;

        public MatchResultScreen(MatchResultArgs args)
            : base(args?.Tree)
        {
            _args = args ?? new MatchResultArgs();

            BuildVerdict();
            BuildStats();
            BuildRewards();

            _lobbyButton = Require<Button>("btn-lobby");
            _againButton = Require<Button>("btn-again");
            RegisterClick(_lobbyButton, OnLobbyClicked);
            RegisterClick(_againButton, OnAgainClicked);
        }

        // No back / Esc: the player leaves only through a button (spec §7.2, UE decision #16).
        public override bool OnBackRequested() => true;

        // ── Verdict + score line ─────────────────────────────────────────

        private void BuildVerdict()
        {
            Label verdict = Require<Label>("verdict-label");
            if (verdict != null)
            {
                verdict.text = MatchResultText.Verdict(_args.Outcome);
                string cls = _args.Outcome switch
                {
                    MatchOutcome.Win => VerdictClasses[0],
                    MatchOutcome.Lose => VerdictClasses[1],
                    _ => VerdictClasses[2],
                };
                UiStyleClasses.SetExclusive(verdict, VerdictClasses, cls);
            }

            Label score = Require<Label>("score-label");
            if (score != null)
            {
                score.text = MatchResultText.ScoreLine(_args.Team0Hp, _args.Team0MaxHp, _args.Team1Hp, _args.Team1MaxHp);
            }
        }

        // ── Battle stats panel ───────────────────────────────────────────

        private void BuildStats()
        {
            MatchStatsSnapshot s = _args.Stats;
            SetText("stat-time", s != null ? MatchResultText.Time(s.BattleSeconds) : MatchResultText.Dash);
            SetText("stat-rounds", s != null ? MatchResultText.Rounds(s.RoundsPlayed, s.MaxRounds) : MatchResultText.Dash);
            SetText("stat-dealt", s != null ? MatchResultText.Number(s.Team0DamageDealt) : MatchResultText.Dash);
            SetText("stat-taken", s != null ? MatchResultText.Number(s.Team0DamageTaken) : MatchResultText.Dash);
            SetText("stat-mvp", MvpName(s));
        }

        private string MvpName(MatchStatsSnapshot s)
        {
            if (s == null || string.IsNullOrEmpty(s.MvpHeroId)) return MatchResultText.Dash;

            HeroInfo hero = _args.Heroes?.Get(s.MvpHeroId);
            if (hero == null) return MatchResultText.Dash;

            string name = _args.Data?.GetById<CharacterData>(hero.Genetic.CharacterId)?.DisplayName;
            return string.IsNullOrEmpty(name) ? MatchResultText.Dash : name;
        }

        // ── Reward panel ─────────────────────────────────────────────────

        private void BuildRewards()
        {
            VisualElement rowGold = Require<VisualElement>("row-gold");
            VisualElement rowEssence = Require<VisualElement>("row-essence");
            VisualElement rowRp = Require<VisualElement>("row-rp");
            Label transition = Require<Label>("rp-transition");
            Label wipe = Require<Label>("wipe-line");
            Label note = Require<Label>("reward-note");

            MatchSettlementResult r = _args.Settlement;
            if (r == null)
            {
                // Not settled: test run (direct Play) vs service missing/failure (spec §7.1 exceptions).
                Show(rowGold, false);
                Show(rowEssence, false);
                Show(rowRp, false);
                Show(transition, false);
                Show(wipe, false);
                SetNote(note, MatchResultText.NoSettlementText(_args.IsTestRun));
                return;
            }

            bool grantedGold = !r.RewardMissing && r.Gold > 0;
            bool grantedEssence = !r.RewardMissing && r.Essence > 0;
            Show(rowGold, grantedGold);
            Show(rowEssence, grantedEssence);
            if (grantedGold) SetValue("reward-gold", MatchResultText.Plus(r.Gold), 1);
            if (grantedEssence)
            {
                SetText("essence-name", EssenceName(r.EssenceKey));
                SetValue("reward-essence", MatchResultText.Plus(r.Essence), 1);
            }
            SetNote(note, r.RewardMissing ? MatchResultText.RewardMissing : null);

            // RP row always shows (RP is applied even when the reward row is missing, spec #14).
            // The shown delta is the APPLIED change so it always matches the before → after line
            // (the floor at 0 can clip the request).
            Show(rowRp, true);
            int applied = r.Rank.AppliedDelta;
            SetValue("reward-rp", MatchResultText.SignedDelta(applied), applied);
            SetLabel(transition, MatchResultText.RankTransition(r.Rank.Before, r.Rank.After));
            SetLabel(wipe, MatchResultText.WipeLine(r.WipeBonus)); // null → hidden
        }

        private string EssenceName(string key)
        {
            if (string.IsNullOrEmpty(key)) return MatchResultText.Dash;
            string name = _args.Data?.GetByKey<EssenceTypeData>(key)?.DisplayName;
            return string.IsNullOrEmpty(name) ? key : name; // lookup failed → the key itself
        }

        // ── Buttons (spec §7.3) ──────────────────────────────────────────

        // internal = EditMode seam (no panel → no click dispatch).
        internal void OnLobbyClicked()
        {
            SetButtonsEnabled(false); // no double scene load
            SceneFlow flow = _args.SceneFlow;
            if (flow == null)
            {
                Log.Error("MatchResultScreen: SceneFlow is not available — cannot load the Lobby.");
                SetButtonsEnabled(true);
                return;
            }
            flow.LoadLobby();
        }

        internal void OnAgainClicked()
        {
            SetButtonsEnabled(false);
            SceneFlow flow = _args.SceneFlow;
            IDeckPresets presets = _args.Presets;
            if (flow == null || presets == null)
            {
                Log.Error("MatchResultScreen: SceneFlow/IDeckPresets missing — cannot start another match.");
                SetButtonsEnabled(true);
                return;
            }

            // Same preset, new seed (non-deterministic source in v1, like the lobby's 매치 시작).
            flow.LoadMatch(new MatchRequest
            {
                PresetIndex = presets.LastUsedIndex,
                MatchSeed = System.Environment.TickCount,
            });
        }

        private void SetButtonsEnabled(bool enabled)
        {
            _lobbyButton?.SetEnabled(enabled);
            _againButton?.SetEnabled(enabled);
        }

        // ── Small helpers ────────────────────────────────────────────────

        private void SetText(string name, string text)
        {
            Label label = Require<Label>(name);
            if (label != null) label.text = text;
        }

        // sign > 0 → win color, < 0 → lose color, 0 → default ink.
        private void SetValue(string name, string text, int sign)
        {
            Label label = Require<Label>(name);
            if (label == null) return;
            label.text = text;
            UiStyleClasses.SetExclusive(label, SignClasses, sign > 0 ? PosClass : sign < 0 ? NegClass : null);
        }

        private static void SetLabel(Label label, string text)
        {
            if (label == null) return;
            label.text = text ?? string.Empty;
            label.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private static void SetNote(Label note, string text) => SetLabel(note, text);

        private static void Show(VisualElement element, bool visible)
        {
            if (element != null) element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
