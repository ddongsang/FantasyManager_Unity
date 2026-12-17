using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Hero;
using FantasyManager.Match;
using FantasyManager.Meta;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// map-terrain M6a (§10.2/§10.3, §11): enemy deck snapshots are assembled through the player's per-hero path —
    /// left-side coordinates clamped → X-flipped → moved off blocked cells, waypoints flipped then normalized for team 1
    /// (✅M6-D4); same stats/skills/tactics/leader trait as the player build; the converted presets 1·2 reproduce the
    /// old CSV assembly (expected values captured from the pre-M6 code, Logs/cli/m6-old-presets.txt); the Setup preview
    /// equals the assembly.
    /// </summary>
    public class EnemyDeckAssemblyTests
    {
        private static MatchConfig Cfg() => new MatchConfig { MaxRounds = 3, RoundLengthSeconds = 60f, TickRateHz = 30f };

        // Default arena (1100 × 700, cell 50, R 40) with one rock at (500, 0) r 30 → inflated 70 (see MapLoadTests).
        private static SimMap EnemyRockMap() =>
            new SimMap("Rock", 1100f, 700f, 50f, 40f, new[] { MapGridTests.Circle(500f, 0f, 30f) });

        private static LineupEntryData Entry(string id, float x, float y, params (float x, float y)[] waypoints)
        {
            var e = new LineupEntryData { HeroId = id, PosX = x, PosY = y };
            foreach ((float wx, float wy) in waypoints) e.Waypoints.Add(new WaypointData(wx, wy));
            return e;
        }

        private static EnemyDeckData DeckOf(IGameDataProvider data, int id, params LineupEntryData[] lineup)
        {
            var deck = new EnemyDeckData
            {
                Id = id, Name = $"deck {id}", Heroes = new List<HeroInfo>(),
                Deck = new DeckPresetData { InUse = true, Heroes = new List<LineupEntryData>(lineup) },
            };
            foreach (LineupEntryData e in lineup)
                deck.Heroes.Add(EnemyDeckTestSupport.Hero(data, e.HeroId, MetaUiTestSupport.WarriorCharId));
            return deck;
        }

        private static MatchSetup BuildEnemyOnly(IGameDataProvider data, SimMap map = null) =>
            MatchAssembler.Build(data, null, new List<LineupEntryData>(), 0, Cfg(), map: map);

        // ── §11 EnemyDeck_MirroredAtAssembly ─────────────────────────────

        [Test]
        public void EnemyDeck_MirroredAtAssembly()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(DeckOf(data, 1,
                Entry("E1_0", -500f, 0f),                                           // → (500, 0): blocked on the rock map
                Entry("E1_1", -600f, 200f, (-300f, 100f), (-100f, -50f)),           // waypoints flipped
                Entry("E1_2", -1100f, 800f),                                        // out of zone → clamp → (1000, 700)
                Entry("E1_3", -700f, -300f, (-500f, 0f))));                         // waypoint flips INTO the rock

            // Open map: clamp + flip only.
            MatchSetup open = BuildEnemyOnly(data);
            Assert.AreEqual(4, open.Team1.Count);
            Assert.AreEqual(new SimVec2(500f, 0f), open.Team1[0].Position);
            Assert.AreEqual(new SimVec2(600f, 200f), open.Team1[1].Position);
            Assert.AreEqual(new SimVec2(1000f, 700f), open.Team1[2].Position, "clamped into the PlayerZone, then flipped");
            Assert.AreEqual(2, open.Team1[1].PendingWaypoints.Count);
            Assert.AreEqual(new SimVec2(300f, 100f), open.Team1[1].PendingWaypoints[0]);
            Assert.AreEqual(new SimVec2(100f, -50f), open.Team1[1].PendingWaypoints[1]);
            Assert.AreEqual(new SimVec2(500f, 0f), open.Team1[3].PendingWaypoints[0], "open map: no snapping");

            // Rock map: the flipped position is moved off the blocked cell (team 1, §6.4), the flipped waypoint is
            // normalized for team 1 on the FLIPPED coordinates (§4.3).
            SimMap map = EnemyRockMap();
            MatchSetup rock = BuildEnemyOnly(data, map);
            Assert.AreEqual(new SimVec2(425f, 25f), rock.Team1[0].Position, "same relocation as MapLoadTests (team-1 order)");
            Assert.IsFalse(PlacementRules.IsBlocked(map, rock.Team1[0].Position, 1));
            Assert.AreEqual(new SimVec2(600f, 200f), rock.Team1[1].Position, "free cell → unchanged");

            RoutePoints expected = WaypointRules.Normalize(new List<WaypointData> { new WaypointData(500f, 0f) }, map, 1,
                rock.Tuning, "probe");
            SimVec2 snapped = rock.Team1[3].PendingWaypoints[0];
            Assert.AreEqual(expected[0], snapped);
            Assert.AreNotEqual(new SimVec2(500f, 0f), snapped, "the flipped point was inside the rock → snapped");
            Assert.IsFalse(PlacementRules.IsBlocked(map, snapped, 1));
        }

        // ── §11 EnemyDeck_SameBuildAsPlayer ──────────────────────────────

        [Test]
        public void EnemyDeck_SameBuildAsPlayer()
        {
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            data.Add(new LeaderTraitData { Id = 1, EffectType = "MeleeDamageUp", Param1 = 0.08f });

            LineupEntryData entry = Entry("hero", -450f, 120f, (-300f, 300f));
            entry.RolePosition = "Retreat";
            entry.RoleTarget = string.Empty; // empty axis → class default (Nearest), for BOTH teams (✅M6-D6)
            entry.RoleReaction = "Avenger";
            entry.TacticSlots.Add(new TacticSlotData
            {
                SlotIndex = 2, ConditionId = 1, ConditionTarget = "Enemy", ConditionParam = 40, ActionId = 3,
                Enabled = true, UtilityScore = 1.7f,
            });

            HeroInfo playerHero = MetaUiTestSupport.MakeHero("hero", MetaUiTestSupport.WarriorCharId);
            HeroInfo enemyHero = MetaUiTestSupport.MakeHero("hero", MetaUiTestSupport.WarriorCharId); // same genetics
            HeroCollection heroes = MetaUiTestSupport.Collection();
            heroes.Add(playerHero);
            data.Add(new EnemyDeckData
            {
                Id = 1, Name = "mirror", Heroes = new List<HeroInfo> { enemyHero },
                Deck = new DeckPresetData { InUse = true, Heroes = new List<LineupEntryData> { entry.DeepCopy() } },
            });

            MatchSetup setup = MatchAssembler.Build(data, heroes, new List<LineupEntryData> { entry }, 0, Cfg());
            HeroCombatant p = setup.Team0[0];
            HeroCombatant e = setup.Team1[0];

            Assert.AreEqual(p.HeroId, e.HeroId);
            Assert.AreEqual(1, e.TeamId);
            Assert.AreEqual(-p.Position.X, e.Position.X, "only the X sign differs");
            Assert.AreEqual(p.Position.Y, e.Position.Y);
            Assert.AreEqual(p.ClassId, e.ClassId);
            Assert.AreEqual(p.CharacterId, e.CharacterId);
            Assert.AreEqual(p.DisplayName, e.DisplayName);
            AssertSameStats(p.Stats, e.Stats);
            Assert.AreEqual(p.Role, e.Role);
            Assert.AreEqual(new HeroRoleAssignment(PositionBehavior.Retreat, TargetPriority.Nearest, ReactionPattern.Avenger), e.Role);
            CollectionAssert.AreEqual(p.TacticSlots, e.TacticSlots, "tactic slots (작전 8행)");
            for (int s = 0; s < p.Skills.Length; s++)
            {
                Assert.AreSame(p.Skills[s].Def, e.Skills[s].Def, $"skill slot {s}");
                Assert.AreEqual(p.Skills[s].AutoEnabled, e.Skills[s].AutoEnabled, $"skill slot {s} auto");
            }
            Assert.IsNotNull(p.LeaderTrait);
            Assert.AreSame(p.LeaderTrait, e.LeaderTrait, "leader trait (one def per match)");
            Assert.AreEqual(1, e.PendingWaypoints.Count);
            Assert.AreEqual(-p.PendingWaypoints[0].X, e.PendingWaypoints[0].X, "waypoint X mirrored");
            Assert.AreEqual(p.PendingWaypoints[0].Y, e.PendingWaypoints[0].Y);
        }

        private static void AssertSameStats(CombatStats a, CombatStats b)
        {
            Assert.AreEqual(a.MaxHp, b.MaxHp);
            Assert.AreEqual(a.Attack, b.Attack);
            Assert.AreEqual(a.Defense, b.Defense);
            Assert.AreEqual(a.MoveSpeed, b.MoveSpeed);
            Assert.AreEqual(a.AttackRange, b.AttackRange);
            Assert.AreEqual(a.EvadeChance, b.EvadeChance);
            Assert.AreEqual(a.CritChance, b.CritChance);
            Assert.AreEqual(a.CritMultiplier, b.CritMultiplier);
            Assert.AreEqual(a.AttackCooldown, b.AttackCooldown);
            Assert.AreEqual(a.ProjectileSpeed, b.ProjectileSpeed);
        }

        // ── §11 EnemyDeck_ConvertedMatchesOldPresets (§10.3) ─────────────

        // Expected values = the PRE-M6 CSV assembly (EnemyPresetTable rows 1·2 via AddEnemySlot), captured before the
        // conversion into Logs/cli/m6-old-presets.txt (seed 0 → preset 1, seed 1 → preset 2). Never regenerate them
        // from the new code (.claude/rules/tests.md). hero-roster R5 (user 2026-12-16): the four personality stats
        // are the captured value x the snapshot hero's personality multiplier. Slots = the capture's own slot text, every field:
        // "{SlotIndex}:c{ConditionId}/{ConditionCategory}/{Comparator}/{ConditionTarget}/p{ConditionParam}
        //  a{ActionId}/{ActionCategory}/{ActionSelector} en={Enabled} u={UtilityScore}" (SlotText below).
        // DisplayName: the capture's names are mojibake, so the expectation is the real CharacterTable DisplayName
        // (the old code named enemies by the character; the snapshot hero's DisplayName "" falls back to it).
        private readonly struct Old
        {
            public readonly string Id; public readonly int Char; public readonly string Class;
            public readonly float X, Y;
            public readonly float Hp, Atk, Def, Spd, Rng, Eva, Crit, CritMul, Cd, Proj;
            public readonly PositionBehavior Pos; public readonly TargetPriority Tgt; public readonly ReactionPattern Rea;
            public readonly int SkillG, SkillC, Leader;
            public readonly string[] Slots;

            public Old(string id, int ch, string cls, float x, float y,
                float hp, float atk, float def, float spd, float rng, float eva, float crit, float critMul, float cd, float proj,
                PositionBehavior pos, TargetPriority tgt, ReactionPattern rea, int skillG, int skillC, int leader,
                params string[] slots)
            {
                Id = id; Char = ch; Class = cls; X = x; Y = y;
                Hp = hp; Atk = atk; Def = def; Spd = spd; Rng = rng; Eva = eva; Crit = crit; CritMul = critMul; Cd = cd; Proj = proj;
                Pos = pos; Tgt = tgt; Rea = rea; SkillG = skillG; SkillC = skillC; Leader = leader; Slots = slots;
            }
        }

        // Slot texts copied verbatim from Logs/cli/m6-old-presets.txt (per class default tactics).
        private const string S0Nearest = "0:c0/None/None/Self/p0 a1/Attack/Nearest en=True u=1";
        private const string S0LowestHp = "0:c0/None/None/Self/p0 a2/Attack/LowestHP en=True u=1";
        private const string S0HighestHp = "0:c0/None/None/Self/p0 a3/Attack/HighestHP en=True u=1";
        private const string WarriorS1 = "1:c1/HP/LessThan/Enemy/p30 a2/Attack/LowestHP en=True u=1.2";
        private const string RogueS1 = "1:c1/HP/LessThan/Enemy/p40 a2/Attack/LowestHP en=True u=1.2";
        private const string MageS1 = "1:c1/HP/LessThan/Enemy/p40 a2/Attack/LowestHP en=True u=1.1";
        private const string ArcherS1 = "1:c1/HP/LessThan/Enemy/p50 a3/Attack/HighestHP en=True u=1.1";
        private const string HealerS1 = "1:c1/HP/LessThan/Self/p50 a1/Attack/Nearest en=True u=1";

        private static string SlotText(TacticSlot t) =>
            $"{t.SlotIndex}:c{t.ConditionId}/{t.ConditionCategory}/{t.ConditionComparator}/{t.ConditionTarget}/p{t.ConditionParam} " +
            $"a{t.ActionId}/{t.ActionCategory}/{t.ActionSelector} en={t.Enabled} " +
            $"u={t.UtilityScore.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

        private static readonly Old[] Preset1 =
        {
            new Old("E1_0", 6, "Warrior", 1000f, -400f, 6600f, 105f, 70f, 100f, 200f, 0f, 5f, 1.5f, 1f, 0f,
                PositionBehavior.HoldLine, TargetPriority.Nearest, ReactionPattern.Protector, 7, 201, 6, S0Nearest, WarriorS1),
            new Old("E1_1", 4, "Rogue", 900f, -200f, 3600f, 143f, 35f, 140f, 150f, 5f, 15f, 1.5f, 1f, 0f,
                PositionBehavior.Flank, TargetPriority.LowestHP, ReactionPattern.Opportunist, 6, 204, 4, S0Nearest, RogueS1),
            // ✅M6-D1: the old CSV X was 1100 (outside the |X| 200~1000 zone); converted as 1000 — intended exception.
            new Old("E1_2", 3, "Mage", 1000f, 0f, 4200f, 100f, 30f, 85f, 800f, 0f, 10f, 1.5f, 1f, 1000f,
                PositionBehavior.Retreat, TargetPriority.HighestThreat, ReactionPattern.Avenger, 2, 203, 3, S0HighestHp, MageS1),
            new Old("E1_3", 2, "Archer", 900f, 200f, 4800f, 90f, 40f, 110f, 700f, 5f, 10f, 1.5f, 1f, 1400f,
                PositionBehavior.Retreat, TargetPriority.HighestThreat, ReactionPattern.Independent, 2, 202, 2, S0LowestHp, ArcherS1),
            new Old("E1_4", 5, "Healer", 1000f, 400f, 4500f, 60f, 40f, 85f, 500f, 0f, 5f, 2f, 1f, 1000f,
                PositionBehavior.Retreat, TargetPriority.LowestHP, ReactionPattern.Assistant, 3, 205, 5, S0Nearest, HealerS1),
        };

        private static readonly Old[] Preset2 =
        {
            new Old("E2_0", 1, "Warrior", 800f, -150f, 6000f, 120f, 50f, 110f, 200f, 0f, 5f, 1.5f, 1f, 0f,
                PositionBehavior.HoldLine, TargetPriority.Nearest, ReactionPattern.Protector, 1, 201, 1, S0Nearest, WarriorS1),
            new Old("E2_1", 1, "Warrior", 800f, 150f, 6000f, 120f, 50f, 110f, 200f, 0f, 5f, 1.5f, 1f, 0f,
                PositionBehavior.HoldLine, TargetPriority.Nearest, ReactionPattern.Protector, 1, 201, 1, S0Nearest, WarriorS1),
            new Old("E2_2", 2, "Archer", 1000f, 0f, 4800f, 90f, 40f, 110f, 700f, 5f, 10f, 1.5f, 1f, 1400f,
                PositionBehavior.Flank, TargetPriority.Nearest, ReactionPattern.Opportunist, 2, 202, 2, S0LowestHp, ArcherS1),
            // ✅M6-D1: old X 1100 → 1000 (E2_3 and E2_4), intended exception.
            new Old("E2_3", 3, "Mage", 1000f, -300f, 4200f, 100f, 30f, 85f, 800f, 0f, 10f, 1.5f, 1f, 1000f,
                PositionBehavior.Retreat, TargetPriority.HighestThreat, ReactionPattern.Avenger, 2, 203, 3, S0HighestHp, MageS1),
            new Old("E2_4", 5, "Healer", 1000f, 300f, 4500f, 60f, 40f, 85f, 500f, 0f, 5f, 2f, 1f, 1000f,
                PositionBehavior.Retreat, TargetPriority.LowestHP, ReactionPattern.Assistant, 3, 205, 5, S0Nearest, HealerS1),
        };

        [Test]
        public void EnemyDeck_ConvertedMatchesOldPresets()
        {
            var data = new BundledJsonProvider();
            data.LoadAll();
            Assert.IsTrue(data.IsLoaded, "bundled game data failed to load");

            AssertPreset(data, 0, Preset1, MoveTactic.ForcedMarch, OpTactic.AllIn, "E1_0");
            AssertPreset(data, 1, Preset2, MoveTactic.Phalanx, OpTactic.Preserve, "E2_0");
        }

        private static void AssertPreset(IGameDataProvider data, int seed, Old[] expected, MoveTactic move, OpTactic op,
            string leader)
        {
            // No player team: the enemy deck path does not depend on it (only the mirror fallback would).
            MatchSetup setup = MatchAssembler.Build(data, null, new List<LineupEntryData>(), seed, Cfg());

            // Unity's NUnit has no Assert.Multiple — collect every mismatch, then fail once.
            var errors = new System.Text.StringBuilder();
            void Check<T>(string what, T exp, T act)
            {
                if (!EqualityComparer<T>.Default.Equals(exp, act)) errors.Append($"{what}: expected {exp} actual {act}; ");
            }

            Check($"seed {seed} count", expected.Length, setup.Team1.Count);
            Check($"seed {seed} move", move, setup.Team1Tactics.Move);
            Check($"seed {seed} op", op, setup.Team1Tactics.Op);
            Check($"seed {seed} leader", leader, setup.Team1Tactics.LeaderHeroId);

            for (int i = 0; i < expected.Length && i < setup.Team1.Count; i++)
            {
                Old o = expected[i];
                HeroCombatant c = setup.Team1[i];
                string k = o.Id;
                Check($"{k} id", o.Id, c.HeroId);
                Check($"{k} char", o.Char, c.CharacterId);
                Check($"{k} class", o.Class, c.ClassId);
                Check($"{k} displayName", data.GetById<CharacterData>(o.Char)?.DisplayName, c.DisplayName);
                Check($"{k} x", o.X, c.Position.X);
                Check($"{k} y", o.Y, c.Position.Y);
                PersonalityAlleleData p = data.GetById<PersonalityAlleleData>(c.PersonalityId);
                Check($"{k} personality", true, p != null);
                Check($"{k} hp", (float)(o.Hp * (p?.HpMul ?? 1f)), c.Stats.MaxHp);
                Check($"{k} atk", (float)(o.Atk * (p?.AttackMul ?? 1f)), c.Stats.Attack);
                Check($"{k} def", (float)(o.Def * (p?.DefenseMul ?? 1f)), c.Stats.Defense);
                Check($"{k} spd", (float)(o.Spd * (p?.SpeedMul ?? 1f)), c.Stats.MoveSpeed);
                Check($"{k} rng", o.Rng, c.Stats.AttackRange);
                Check($"{k} eva", o.Eva, c.Stats.EvadeChance);
                Check($"{k} crit", o.Crit, c.Stats.CritChance);
                Check($"{k} critMul", o.CritMul, c.Stats.CritMultiplier);
                Check($"{k} cd", o.Cd, c.Stats.AttackCooldown);
                Check($"{k} proj", o.Proj, c.Stats.ProjectileSpeed);
                Check($"{k} role", new HeroRoleAssignment(o.Pos, o.Tgt, o.Rea), c.Role);
                Check($"{k} skillG", o.SkillG, c.Skills[HeroCombatant.GeneticSkillIndex].Def?.Id ?? 0);
                Check($"{k} skillC", o.SkillC, c.Skills[HeroCombatant.ClassSkillIndex].Def?.Id ?? 0);
                Check($"{k} autoG", true, c.Skills[HeroCombatant.GeneticSkillIndex].AutoEnabled);
                Check($"{k} autoC", true, c.Skills[HeroCombatant.ClassSkillIndex].AutoEnabled);
                Check($"{k} leaderTrait", o.Leader, c.LeaderTrait?.Id ?? 0);
                Check($"{k} isTacticLeader", false, c.IsTacticLeader);
                Check($"{k} slot count", o.Slots.Length, c.TacticSlots?.Length ?? 0);
                for (int s = 0; s < o.Slots.Length && c.TacticSlots != null && s < c.TacticSlots.Length; s++)
                {
                    Check($"{k} slot {s}", o.Slots[s], SlotText(c.TacticSlots[s]));
                }
            }
            Assert.IsEmpty(errors.ToString());
        }

        // ── §11 EnemyDeck_PreviewMatchesAssembly ─────────────────────────

        [TestCase(false)]
        [TestCase(true)]
        public void EnemyDeck_PreviewMatchesAssembly(bool withMap)
        {
            SimMap map = withMap ? EnemyRockMap() : null;
            FakeGameData data = MetaUiTestSupport.StandardProvider();
            EnemyDeckData deck = DeckOf(data, 3,
                Entry("E3_0", -500f, 0f),        // blocked on the rock map
                Entry("E3_1", -1100f, -800f),    // out of zone → clamped
                Entry("E3_2", -300f, 350f));
            deck.Deck.Heroes.Insert(1, Entry("E3_missing", -400f, 0f)); // no snapshot hero → skipped by both
            data.Add(deck);

            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning,
                new System.Text.RegularExpressions.Regex("E3_missing"));
            MatchSetup setup = BuildEnemyOnly(data, map);

            var preview = new List<EnemyPreviewSlot>();
            EnemyPreviewSlot.Collect(MatchAssembler.PickEnemyDeck(data, 0), preview, map, PlayerZone.FromData(data));

            Assert.AreEqual(3, setup.Team1.Count);
            Assert.AreEqual(setup.Team1.Count, preview.Count);
            for (int i = 0; i < preview.Count; i++)
            {
                Assert.AreEqual(setup.Team1[i].HeroId, preview[i].Id, $"#{i} id");
                Assert.AreEqual(setup.Team1[i].CharacterId, preview[i].CharacterId, $"#{i} character");
                Assert.AreEqual(setup.Team1[i].Position, new SimVec2(preview[i].PosX, preview[i].PosY), $"#{i} position");
            }
            Assert.AreEqual(new SimVec2(1000f, -700f), new SimVec2(preview[1].PosX, preview[1].PosY), "clamp → flip");
            if (withMap) Assert.AreEqual(new SimVec2(425f, 25f), new SimVec2(preview[0].PosX, preview[0].PosY), "relocated");
        }
    }
}
