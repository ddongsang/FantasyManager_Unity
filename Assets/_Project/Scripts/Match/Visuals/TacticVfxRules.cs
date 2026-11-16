using System.Collections.Generic;
using FantasyManager.Combat;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Pure decisions of the team-tactic markers (team-tactics §9 / §9.1), EditMode-tested. Everything is read-only sim
    /// state in, a verdict out: HeroView.LateUpdate feeds it and hands the result to TacticVfxView. No allocation.
    /// </summary>
    internal static class TacticVfxRules
    {
        internal const int MaxAuraLevel = 4; // LastStand ring levels (dead count, capped)

        // LastStand ring (§9.1): orange (1 fallen) -> red (4 fallen); pulse faster with stacks. TODO tuning at the smoke.
        internal static readonly Color RingOrange = new Color(1f, 0.55f, 0.1f, 1f);
        internal static readonly Color RingRed = new Color(1f, 0.1f, 0.05f, 1f);
        internal static readonly Color BurstColor = new Color(1f, 0.95f, 0.7f, 1f);
        internal const float BurstSeconds = 0.35f; // TODO (§9.1)
        internal const float BurstScale = 1.5f;    // TODO (§9.1)
        internal const float PulseBaseHz = 0.8f;
        internal const float PulseHzPerLevel = 0.7f;
        internal const float BobHz = 1.2f;         // ▼ marker bob (cycles per second, real time)
        internal const float BobAmplitude = 4f;    // canvas units (HP bar canvas: 100 x 12, scale 0.01)

        /// <summary>The FocusFire leader of a team = the hero named by LeaderHeroId, only while the team's Op is FocusFire (live read).</summary>
        internal static HeroCombatant FindLeader(IReadOnlyList<HeroCombatant> team, in TeamTactics tactics)
        {
            if (team == null || tactics.Op != OpTactic.FocusFire || string.IsNullOrEmpty(tactics.LeaderHeroId)) return null;
            for (int i = 0; i < team.Count; i++)
            {
                HeroCombatant c = team[i];
                if (c != null && c.HeroId == tactics.LeaderHeroId) return c;
            }
            return null;
        }

        /// <summary>
        /// FocusFire ▼ on <paramref name="self"/> (§9): round running, the enemy leader alive, and its CurrentTarget is
        /// this hero while it is alive AND targetable (a dead / retreating target gets none).
        /// </summary>
        internal static bool IsFocusMarked(bool running, HeroCombatant enemyLeader, HeroCombatant self)
        {
            if (!running || enemyLeader == null || self == null || !enemyLeader.IsAlive) return false;
            HeroCombatant target = enemyLeader.CurrentTarget;
            return target != null && ReferenceEquals(target, self) && self.IsTargetable;
        }

        /// <summary>Preserve "후퇴" badge (§9): round running and RetreatRemaining &gt; 0 (a corpse never reads as retreating).</summary>
        internal static bool IsRetreating(bool running, HeroCombatant self) =>
            running && self != null && self.IsAlive && self.RetreatRemaining > 0f;

        /// <summary>Is <paramref name="self"/> its team's leader (LeaderHeroId, ANY Op — §9.1 crown on both teams).</summary>
        internal static bool IsTeamLeader(HeroCombatant self, in TeamTactics tactics) =>
            self != null && !string.IsNullOrEmpty(tactics.LeaderHeroId) && self.HeroId == tactics.LeaderHeroId;

        /// <summary>Leader crown (§9.1): round running, this is its team's leader, and it is alive (dead = HP bar gone).</summary>
        internal static bool ShowsCrown(bool running, bool isLeader, HeroCombatant self) =>
            running && isLeader && self != null && self.IsAlive;

        /// <summary>Fallen heroes of a team (alive == false), the LastStand input.</summary>
        internal static int CountDead(IReadOnlyList<HeroCombatant> team)
        {
            if (team == null) return 0;
            int n = 0;
            for (int i = 0; i < team.Count; i++)
            {
                if (team[i] != null && !team[i].IsAlive) n++;
            }
            return n;
        }

        /// <summary>
        /// LastStand ring level 0..4 (§9): the team's CURRENT Op is LastStand, this hero is still alive, the round is
        /// running; level = fallen allies, capped at 4. 0 = ring keeps the team colour.
        /// </summary>
        internal static int AuraLevel(bool running, OpTactic ownOp, bool selfAlive, int deadCount)
        {
            if (!running || ownOp != OpTactic.LastStand || !selfAlive || deadCount <= 0) return 0;
            return deadCount > MaxAuraLevel ? MaxAuraLevel : deadCount;
        }

        /// <summary>
        /// LastStand one-shot burst (§9): ONLY when the dead count rose since the previous running frame.
        /// <paramref name="previousDead"/> &lt; 0 = first draw (new round / view just (re)started): ring only, no burst.
        /// Needs a ring level (so a non-LastStand team or a dead hero never bursts).
        /// </summary>
        internal static bool ShouldBurst(int previousDead, int deadNow, int auraLevel) =>
            previousDead >= 0 && deadNow > previousDead && auraLevel > 0;

        // ── LastStand ring look (§9.1) ──

        /// <summary>Base ring colour per level: orange at 1, red at 4 (level clamped to 1..4).</summary>
        internal static Color RingColor(int level)
        {
            int l = level < 1 ? 1 : level > MaxAuraLevel ? MaxAuraLevel : level;
            return Color.Lerp(RingOrange, RingRed, (l - 1) / (float)(MaxAuraLevel - 1));
        }

        /// <summary>Pulse speed in Hz: faster with more fallen allies (level 1 = 0.8 Hz ... level 4 = 2.9 Hz).</summary>
        internal static float PulseHz(int level)
        {
            int l = level < 1 ? 1 : level > MaxAuraLevel ? MaxAuraLevel : level;
            return PulseBaseHz + PulseHzPerLevel * (l - 1);
        }

        /// <summary>0..1 sine pulse of <paramref name="timeSeconds"/> at <paramref name="hz"/>.</summary>
        internal static float Pulse01(float timeSeconds, float hz) =>
            0.5f + 0.5f * Mathf.Sin(timeSeconds * hz * 2f * Mathf.PI);

        /// <summary>
        /// The ring's colour + scale multiplier for this frame. level 0 and no burst = (team colour, 1). Level &gt; 0 =
        /// level colour, brightness and size pulsing (stronger with stacks). Burst (0..1, remaining fraction) = blend to a
        /// bright flash and scale up to <see cref="BurstScale"/>, falling back to normal as it reaches 0.
        /// </summary>
        internal static Color RingLook(int level, float timeSeconds, float burst01, Color teamColor, out float scale)
        {
            scale = 1f;
            Color c = teamColor;
            if (level > 0)
            {
                int l = level > MaxAuraLevel ? MaxAuraLevel : level;
                float p = Pulse01(timeSeconds, PulseHz(l));
                Color b = RingColor(l);
                float brightness = Mathf.Lerp(0.55f + 0.05f * l, 1f, p); // stronger floor with stacks
                c = new Color(b.r * brightness, b.g * brightness, b.b * brightness, teamColor.a);
                scale = 1f + 0.04f * l * p;
            }
            if (burst01 > 0f)
            {
                float t = burst01 > 1f ? 1f : burst01;
                c = Color.Lerp(c, new Color(BurstColor.r, BurstColor.g, BurstColor.b, teamColor.a), t);
                scale *= 1f + (BurstScale - 1f) * t;
            }
            return c;
        }

        /// <summary>▼ marker vertical bob in canvas units (visual-only, real time).</summary>
        internal static float BobOffset(float timeSeconds) =>
            Mathf.Sin(timeSeconds * BobHz * 2f * Mathf.PI) * BobAmplitude;
    }
}
