namespace FantasyManager.Data
{
    /// <summary>
    /// Match settlement (rewards-season spec §5). Implemented by Meta
    /// (MatchSettlementService): verdict → rank point (normalized ratio + wipe bonus) →
    /// match reward (Gold + Essence) → RP applied → ONE save. The caller
    /// (MatchController) guarantees one call per match.
    /// </summary>
    public interface IMatchSettlement
    {
        MatchSettlementResult Settle(MatchSettlementInput input);
    }

    /// <summary>End-of-match snapshot handed to the settlement (spec §5.1). Team0 = player.</summary>
    public readonly struct MatchSettlementInput
    {
        public readonly float Team0Hp;
        public readonly float Team0MaxHp;
        public readonly float Team1Hp;
        public readonly float Team1MaxHp;

        /// <summary>Every member of the team is dead (!IsAlive).</summary>
        public readonly bool Team0Wiped;
        public readonly bool Team1Wiped;

        public MatchSettlementInput(float team0Hp, float team0MaxHp, float team1Hp, float team1MaxHp,
            bool team0Wiped, bool team1Wiped)
        {
            Team0Hp = team0Hp;
            Team0MaxHp = team0MaxHp;
            Team1Hp = team1Hp;
            Team1MaxHp = team1MaxHp;
            Team0Wiped = team0Wiped;
            Team1Wiped = team1Wiped;
        }
    }

    /// <summary>What the settlement did (spec §5.1). Display input for the result screen (R2).</summary>
    public sealed class MatchSettlementResult
    {
        public MatchOutcome Outcome;

        /// <summary>Normalized-ratio base (0 on Draw). RequestedDelta = BaseDelta + WipeBonus.</summary>
        public int BaseDelta;

        /// <summary>+Bonus if the enemy was wiped, −Bonus if Team0 was wiped (both → 0).</summary>
        public int WipeBonus;

        public RankPointChange Rank;

        /// <summary>Gold granted (0 = none / reward row missing).</summary>
        public long Gold;

        /// <summary>Essence kind of <see cref="Essence"/> (row value; null when no row).</summary>
        public string EssenceKey;

        /// <summary>Essence granted (0 = none / skipped because the key was empty or unknown).</summary>
        public long Essence;

        /// <summary>No MatchRewardTable row → no currency granted (RP is still applied).</summary>
        public bool RewardMissing;

        public int RequestedDelta => BaseDelta + WipeBonus;
    }
}
