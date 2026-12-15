using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Data;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Shared fixtures for the skills K1 EditMode tests (skills spec §14.2): SkillDef / effect builders,
    /// static role-less units (default Role → no BehaviorEvaluator candidate → no WeightedPick draw, so the
    /// only RNG consumers are the explicit rolls each test reasons about), a sim factory with a configurable
    /// initial-cooldown ratio, a full ISimObserver + ISkillObserver recorder, and the shipped SkillTable rows.
    /// </summary>
    internal static class SkillTestSupport
    {
        public const float Dt = 1f / 30f;
        public const float RoundLength = 60f;

        public static SkillEffectDef Fx(SkillEffectType type, EffectScope scope = EffectScope.Target, float power = 0f,
            float duration = 0f, StatKind stat = StatKind.None, float mul = 1f, float bonusHpBelow = 0f, float bonusPower = 0f) =>
            new SkillEffectDef(type, scope, power, duration, stat, mul, bonusHpBelow, bonusPower);

        public static SkillDef Skill(int id, SkillEffectDef[] effects, SkillTargetSide side = SkillTargetSide.Enemy,
            SkillDelivery delivery = SkillDelivery.Instant, float range = 0f, float projectileSpeed = 0f, float radius = 0f,
            RadiusCenter center = RadiusCenter.Target, float cooldown = 1000f, SkillAutoRule rule = SkillAutoRule.TargetInRange,
            float autoParam = 0f, int baseId = 0, SkillMoveKind move = SkillMoveKind.None, float moveDistance = 0f,
            float moveSeconds = 0f) =>
            new SkillDef(id, baseId != 0 ? baseId : id, "S" + id, side, delivery, range, projectileSpeed, radius, center,
                cooldown, rule, autoParam, effects, move, moveDistance, moveSeconds);

        public static SkillEffectDef[] Fxs(params SkillEffectDef[] effects) => effects;

        public static HeroCombatant Unit(string id, int team, float x, float y = 0f, float maxHp = 100000f,
            float attack = 100f, float defense = 0f, float moveSpeed = 0f, float range = 1000f, float cooldown = 1000f,
            float evade = 0f, float crit = 0f, float projectileSpeed = 0f, float currentHp = -1f,
            HeroRoleAssignment role = default, TacticSlot[] slots = null)
        {
            var stats = new CombatStats(maxHp, attack, defense, moveSpeed, range, evade, crit, 1.5f, cooldown, projectileSpeed);
            return new HeroCombatant
            {
                HeroId = id, TeamId = team, ClassId = "Test", DisplayName = id,
                Stats = stats, CurrentHp = currentHp >= 0f ? currentHp : maxHp, Position = new SimVec2(x, y),
                Role = role, TacticSlots = slots,
            };
        }

        public static void Equip(HeroCombatant c, SkillDef genetic, SkillDef cls = null)
        {
            c.Skills[HeroCombatant.GeneticSkillIndex].Def = genetic;
            c.Skills[HeroCombatant.ClassSkillIndex].Def = cls;
            c.RecomputeSkillAuto();
        }

        // Spec §13 defaults + the three skill keys (ratio configurable: 0 → skills ready on tick 1).
        // combat-baseline keys (move lock / backpedal / arena) take the CombatTuning defaults.
        public static CombatTuning Tuning(float initialRatio = 0f, float dotInterval = 0.5f) =>
            new CombatTuning(5f, 1.5f, -0.1f, 0.1f, 1f, 200f, 300f, 0.9f, initialRatio, dotInterval, 1000f);

        public static CombatSimulation Sim(List<HeroCombatant> units, ISimObserver obs = null, int seed = 1,
            float initialRatio = 0f, float roundLength = RoundLength, float team0HoldMul = 1f, float team1HoldMul = 1f) =>
            new CombatSimulation(units, CombatRng.ForRound(seed, 1), Dt, roundLength, obs, team0HoldMul, team1HoldMul,
                Tuning(initialRatio));

        // team-tactics §11.1 — same fixture with both teams' tactics (hold 1/1, TeamTacticTuning.Default unless given).
        public static CombatSimulation TacticSim(List<HeroCombatant> units, TeamTactics team0, TeamTactics team1,
            ISimObserver obs = null, int seed = 1, float initialRatio = 0f, float roundLength = RoundLength,
            float dt = Dt, int round = 1, TeamTacticTuning? tacticTuning = null) =>
            new CombatSimulation(units, CombatRng.ForRound(seed, round), dt, roundLength, obs, 1f, 1f,
                Tuning(initialRatio), team0, team1, tacticTuning ?? TeamTacticTuning.Default);

        // Ticks the sim, stamping the recorder's tick number first (1-based, = the sim's tick count).
        public static bool Step(CombatSimulation sim, SkillRecorder rec)
        {
            if (rec != null) rec.Now++;
            return sim.Tick();
        }

        public static void Run(CombatSimulation sim, SkillRecorder rec, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                if (Step(sim, rec)) return;
            }
        }

        public static TacticSlot SkillSlot(int index, ActionCategory category, TargetSelector selector,
            int conditionId = 0, ConditionCategory condCategory = ConditionCategory.None, Comparator comparator = Comparator.None,
            TacticTarget condTarget = TacticTarget.Self, int param = 0, bool enabled = true) =>
            new TacticSlot
            {
                SlotIndex = index,
                ConditionId = conditionId,
                ConditionCategory = condCategory,
                ConditionComparator = comparator,
                ConditionTarget = condTarget,
                ConditionParam = param,
                ActionId = category == ActionCategory.GeneticSkill ? 4 : category == ActionCategory.ClassSkill ? 7 : 1,
                ActionCategory = category,
                ActionSelector = selector,
                Enabled = enabled,
                UtilityScore = 1f,
            };

        // ── Shipped SkillTable rows (copy of Assets/_Project/Data/SkillTable.csv, spec §2.1/§12.2) ──
        public static SkillData Row(int id, string name, int baseId, string side, string delivery, float range, float speed,
            float radius, string center, float cooldown, string rule, float param,
            string e1Type, string e1Scope, float e1Power, float e1Dur, string e1Stat, float e1Mul,
            string e2Type, string e2Scope, float e2Power, float e2Dur, string e2Stat, float e2Mul,
            float e1BonusBelow = 0f, float e1BonusPower = 0f, string moveKind = "", float moveDistance = 0f,
            float moveSeconds = 0f) =>
            new SkillData
            {
                MoveKind = moveKind, MoveDistance = moveDistance, MoveSeconds = moveSeconds,
                Id = id, DisplayName = name, Description = name, BaseSkillId = baseId, TargetSide = side, Delivery = delivery,
                Range = range, ProjectileSpeed = speed, Radius = radius, RadiusCenter = center, Cooldown = cooldown,
                AutoRule = rule, AutoParam = param,
                E1_Type = e1Type, E1_Scope = e1Scope, E1_Power = e1Power, E1_Duration = e1Dur, E1_Stat = e1Stat, E1_Mul = e1Mul,
                E2_Type = e2Type, E2_Scope = e2Scope, E2_Power = e2Power, E2_Duration = e2Dur, E2_Stat = e2Stat, E2_Mul = e2Mul,
                E1_BonusHpBelow = e1BonusBelow, E1_BonusPower = e1BonusPower,
                Tag1 = "", Tag2 = "",
            };

        // hero-roster §10.2.1 tag table by BaseSkillId (enhanced = same as base; class skills have none).
        private static readonly Dictionary<int, (string tag1, string tag2)> ShippedTags = new()
        {
            { 1, ("Strike", "") }, { 2, ("Fire", "") }, { 3, ("Heal", "") }, { 4, ("Protect", "") }, { 5, ("Buff", "") },
            { 6, ("Strike", "Poison") }, { 7, ("Protect", "") }, { 8, ("Strike", "Movement") }, { 9, ("Buff", "") },
            { 10, ("Strike", "Movement") }, { 11, ("Debuff", "") }, { 12, ("Shot", "") }, { 13, ("Debuff", "Movement") },
            { 14, ("Shot", "Poison") }, { 15, ("Fire", "") }, { 16, ("Dark", "Debuff") }, { 17, ("Dark", "Heal") },
            { 18, ("Buff", "") }, { 19, ("Heal", "Protect") },
        };

        private static SkillData[] WithShippedTags(SkillData[] rows)
        {
            foreach (SkillData row in rows)
            {
                if (!ShippedTags.TryGetValue(row.BaseSkillId, out var tags)) continue;
                row.Tag1 = tags.tag1;
                row.Tag2 = tags.tag2;
            }
            return rows;
        }

        public static SkillData[] ShippedRows() => WithShippedTags(new[]
        {
            Row(1, "강타", 1, "Enemy", "Instant", 0, 0, 0, "Target", 6, "TargetInRange", 0, "Damage", "Target", 2.2f, 0, "", 1, "None", "Target", 0, 0, "", 1),
            Row(2, "화염구", 2, "Enemy", "Projectile", 800, 1000, 150, "Target", 8, "TargetInRange", 0, "Damage", "Target", 1.4f, 0, "", 1, "None", "Target", 0, 0, "", 1),
            Row(3, "치유", 3, "Ally", "Instant", 600, 0, 0, "Target", 5, "AllyHpBelow", 70, "Heal", "Target", 2.5f, 0, "", 1, "None", "Target", 0, 0, "", 1),
            Row(4, "방어막", 4, "Ally", "Instant", 600, 0, 0, "Target", 10, "AllyRecentlyAttacked", 0, "Shield", "Target", 3.0f, 5, "", 1, "None", "Target", 0, 0, "", 1),
            Row(5, "가속", 5, "Self", "Instant", 0, 0, 0, "Caster", 10, "HasTarget", 0, "StatMod", "Caster", 0, 4, "MoveSpeed", 1.4f, "StatMod", "Caster", 0, 4, "AttackCooldown", 0.7f),
            Row(6, "독격", 6, "Enemy", "Instant", 0, 0, 0, "Target", 8, "TargetInRange", 0, "Damage", "Target", 1.0f, 0, "", 1, "DoT", "Target", 0.3f, 4, "", 1),
            Row(7, "도발", 7, "Self", "Instant", 0, 0, 300, "Caster", 12, "EnemiesInRadius", 1, "Taunt", "Target", 0, 3, "", 1, "StatMod", "Caster", 0, 3, "Defense", 1.5f),
            // hero-roster R2 / R2b base rows (CSV order: bases by Id, then enhanced, then class)
            Row(8, "도약 강타", 8, "Enemy", "Instant", 700, 0, 200, "Caster", 14, "TargetBeyond", 300, "Damage", "Target", 1.0f, 0, "", 1, "StatMod", "Target", 0, 3, "MoveSpeed", 0.7f, moveKind: "Leap", moveSeconds: 0.6f),
            Row(9, "전투 함성", 9, "Ally", "Instant", 0, 0, 300, "Caster", 12, "HasTarget", 0, "StatMod", "Target", 0, 4, "AttackCooldown", 0.85f, "StatMod", "Target", 0, 4, "Defense", 1.15f),
            Row(10, "그림자 걸음", 10, "Enemy", "Instant", 600, 0, 0, "Target", 12, "TargetBeyond", 300, "Damage", "Target", 1.5f, 0, "", 1, "None", "Target", 0, 0, "", 1, moveKind: "Blink"),
            Row(11, "연막", 11, "Self", "Instant", 0, 0, 250, "Caster", 12, "EnemiesInRadius", 1, "StatMod", "Target", 0, 3, "AttackCooldown", 1.3f, "StatMod", "Caster", 0, 3, "MoveSpeed", 1.3f),
            Row(12, "저격", 12, "Enemy", "Projectile", 1100, 0, 0, "Target", 12, "TargetInRange", 0, "Damage", "Target", 2.0f, 0, "", 1, "None", "Target", 0, 0, "", 1, 50f, 2.6f),
            Row(13, "뒤로 도약", 13, "Enemy", "Instant", 200, 0, 0, "Target", 12, "EnemyWithin", 200, "StatMod", "Target", 0, 2, "MoveSpeed", 0.7f, "None", "Target", 0, 0, "", 1, moveKind: "Vault", moveDistance: 400f, moveSeconds: 0.4f),
            Row(14, "독화살 비", 14, "Enemy", "Projectile", 0, 0, 200, "Target", 10, "TargetInRange", 0, "DoT", "Target", 0.25f, 5, "", 1, "None", "Target", 0, 0, "", 1),
            Row(15, "화염 폭풍", 15, "Enemy", "Projectile", 0, 0, 250, "Target", 12, "TargetInRange", 0, "Damage", "Target", 1.0f, 0, "", 1, "None", "Target", 0, 0, "", 1),
            Row(16, "마력 약화", 16, "Enemy", "Projectile", 0, 0, 150, "Target", 10, "TargetInRange", 0, "Damage", "Target", 0.6f, 0, "", 1, "StatMod", "Target", 0, 4, "Defense", 0.75f),
            Row(17, "생명 흡수", 17, "Enemy", "Projectile", 0, 0, 0, "Target", 8, "TargetInRange", 0, "Damage", "Target", 1.2f, 0, "", 1, "LifeSteal", "Caster", 0.7f, 0, "", 1),
            Row(18, "축복의 기도", 18, "Ally", "Instant", 600, 0, 0, "Target", 10, "AllyRecentlyAttacked", 0, "StatMod", "Target", 0, 4, "AttackCooldown", 0.75f, "StatMod", "Target", 0, 4, "Defense", 1.2f),
            Row(19, "성역", 19, "Ally", "Instant", 250, 0, 250, "Caster", 12, "AllyHpBelow", 80, "Heal", "Target", 0.6f, 0, "", 1, "StatMod", "Target", 0, 4, "Defense", 1.25f),
            Row(101, "강타+", 1, "Enemy", "Instant", 0, 0, 0, "Target", 6, "TargetInRange", 0, "Damage", "Target", 2.86f, 0, "", 1, "None", "Target", 0, 0, "", 1),
            Row(102, "화염구+", 2, "Enemy", "Projectile", 800, 1000, 150, "Target", 8, "TargetInRange", 0, "Damage", "Target", 1.82f, 0, "", 1, "None", "Target", 0, 0, "", 1),
            Row(103, "치유+", 3, "Ally", "Instant", 600, 0, 0, "Target", 5, "AllyHpBelow", 70, "Heal", "Target", 3.25f, 0, "", 1, "None", "Target", 0, 0, "", 1),
            Row(104, "방어막+", 4, "Ally", "Instant", 600, 0, 0, "Target", 10, "AllyRecentlyAttacked", 0, "Shield", "Target", 3.9f, 6, "", 1, "None", "Target", 0, 0, "", 1),
            Row(105, "가속+", 5, "Self", "Instant", 0, 0, 0, "Caster", 10, "HasTarget", 0, "StatMod", "Caster", 0, 5, "MoveSpeed", 1.52f, "StatMod", "Caster", 0, 5, "AttackCooldown", 0.61f),
            Row(106, "독격+", 6, "Enemy", "Instant", 0, 0, 0, "Target", 8, "TargetInRange", 0, "Damage", "Target", 1.3f, 0, "", 1, "DoT", "Target", 0.39f, 5, "", 1),
            Row(107, "도발+", 7, "Self", "Instant", 0, 0, 300, "Caster", 12, "EnemiesInRadius", 1, "Taunt", "Target", 0, 4, "", 1, "StatMod", "Caster", 0, 4, "Defense", 1.65f),
            Row(108, "도약 강타+", 8, "Enemy", "Instant", 700, 0, 200, "Caster", 14, "TargetBeyond", 300, "Damage", "Target", 1.3f, 0, "", 1, "StatMod", "Target", 0, 4, "MoveSpeed", 0.61f, moveKind: "Leap", moveSeconds: 0.6f),
            Row(109, "전투 함성+", 9, "Ally", "Instant", 0, 0, 300, "Caster", 12, "HasTarget", 0, "StatMod", "Target", 0, 5, "AttackCooldown", 0.81f, "StatMod", "Target", 0, 5, "Defense", 1.2f),
            Row(110, "그림자 걸음+", 10, "Enemy", "Instant", 600, 0, 0, "Target", 12, "TargetBeyond", 300, "Damage", "Target", 1.95f, 0, "", 1, "None", "Target", 0, 0, "", 1, moveKind: "Blink"),
            Row(111, "연막+", 11, "Self", "Instant", 0, 0, 250, "Caster", 12, "EnemiesInRadius", 1, "StatMod", "Target", 0, 4, "AttackCooldown", 1.39f, "StatMod", "Caster", 0, 4, "MoveSpeed", 1.39f),
            Row(112, "저격+", 12, "Enemy", "Projectile", 1100, 0, 0, "Target", 12, "TargetInRange", 0, "Damage", "Target", 2.6f, 0, "", 1, "None", "Target", 0, 0, "", 1, 50f, 3.38f),
            Row(113, "뒤로 도약+", 13, "Enemy", "Instant", 200, 0, 0, "Target", 12, "EnemyWithin", 200, "StatMod", "Target", 0, 3, "MoveSpeed", 0.61f, "None", "Target", 0, 0, "", 1, moveKind: "Vault", moveDistance: 400f, moveSeconds: 0.4f),
            Row(114, "독화살 비+", 14, "Enemy", "Projectile", 0, 0, 200, "Target", 10, "TargetInRange", 0, "DoT", "Target", 0.33f, 6, "", 1, "None", "Target", 0, 0, "", 1),
            Row(115, "화염 폭풍+", 15, "Enemy", "Projectile", 0, 0, 250, "Target", 12, "TargetInRange", 0, "Damage", "Target", 1.3f, 0, "", 1, "None", "Target", 0, 0, "", 1),
            Row(116, "마력 약화+", 16, "Enemy", "Projectile", 0, 0, 150, "Target", 10, "TargetInRange", 0, "Damage", "Target", 0.78f, 0, "", 1, "StatMod", "Target", 0, 5, "Defense", 0.68f),
            Row(117, "생명 흡수+", 17, "Enemy", "Projectile", 0, 0, 0, "Target", 8, "TargetInRange", 0, "Damage", "Target", 1.56f, 0, "", 1, "LifeSteal", "Caster", 0.91f, 0, "", 1),
            Row(118, "축복의 기도+", 18, "Ally", "Instant", 600, 0, 0, "Target", 10, "AllyRecentlyAttacked", 0, "StatMod", "Target", 0, 5, "AttackCooldown", 0.68f, "StatMod", "Target", 0, 5, "Defense", 1.26f),
            Row(119, "성역+", 19, "Ally", "Instant", 250, 0, 250, "Caster", 12, "AllyHpBelow", 80, "Heal", "Target", 0.78f, 0, "", 1, "StatMod", "Target", 0, 5, "Defense", 1.33f),
            Row(201, "휩쓸기", 201, "Self", "Instant", 0, 0, 200, "Caster", 9, "EnemiesInRadius", 2, "Damage", "Target", 1.2f, 0, "", 1, "None", "Target", 0, 0, "", 1),
            Row(202, "약점 사격", 202, "Enemy", "Projectile", 900, 0, 0, "Target", 9, "TargetInRange", 0, "Damage", "Target", 1.6f, 0, "", 1, "StatMod", "Target", 0, 4, "Defense", 0.7f),
            Row(203, "서리 폭발", 203, "Enemy", "Projectile", 800, 0, 200, "Target", 10, "TargetInRange", 0, "Damage", "Target", 0.8f, 0, "", 1, "StatMod", "Target", 0, 3, "MoveSpeed", 0.6f),
            Row(204, "급소 찌르기", 204, "Enemy", "Instant", 0, 0, 0, "Target", 10, "TargetInRange", 0, "Damage", "Target", 1.5f, 0, "", 1, "None", "Target", 0, 0, "", 1, 50f, 2.5f),
            Row(205, "치유의 빛", 205, "Ally", "Instant", 300, 0, 300, "Caster", 12, "AllyHpBelow", 80, "Heal", "Target", 1.2f, 0, "", 1, "None", "Target", 0, 0, "", 1),
        });

        public static SkillCatalog ShippedCatalog() => SkillCatalog.Build(new FakeGameData().Add(ShippedRows()));
    }

    /// <summary>Records every ISimObserver + ISkillObserver call with the tick it happened on (read-only).</summary>
    internal sealed class SkillRecorder : ISimObserver, ISkillObserver
    {
        public int Now; // stamped by SkillTestSupport.Step

        public readonly List<(int tick, HeroCombatant attacker, HeroCombatant target, float flight)> Started = new();
        public readonly List<(int tick, HeroCombatant attacker, HeroCombatant target, AttackResult result)> Resolved = new();
        public readonly List<(int tick, HeroCombatant hero)> Died = new();
        public readonly List<(int tick, HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primary, float flight, SimVec2 casterPos)> Casts = new();
        public readonly List<(int tick, HeroCombatant caster, SkillDef skill, SimVec2 center)> Detonations = new();
        public readonly List<(int tick, HeroCombatant caster, HeroCombatant target, SkillDef skill, AttackResult result)> Hits = new();
        public readonly List<(int tick, HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount)> Heals = new();
        public readonly List<(int tick, HeroCombatant target, StatusKind kind, SkillDef skill, int ticks)> StatusApplied = new();
        public readonly List<(int tick, HeroCombatant target, StatusKind kind)> StatusEnded = new();
        public readonly List<(int tick, HeroCombatant source, HeroCombatant target, float damage)> Dots = new();
        public readonly List<(int tick, HeroCombatant target, float hpLost, float absorbed)> DamageTaken = new();
        public readonly List<(int tick, HeroCombatant caster, SkillDef skill, SkillMoveKind kind, SimVec2 from, SimVec2 to, float seconds)> Moves = new();

        public void OnSkillMoved(HeroCombatant caster, SkillDef skill, SkillMoveKind kind, SimVec2 from, SimVec2 to,
            float seconds) =>
            Moves.Add((Now, caster, skill, kind, from, to, seconds));

        // Ordered names of the damage-related events ("Taken", "Resolved", "Hit", "Dot", "Died") for order checks.
        public readonly List<string> Sequence = new();

        public void OnAttackStarted(HeroCombatant attacker, HeroCombatant target, float flightSeconds) =>
            Started.Add((Now, attacker, target, flightSeconds));

        public void OnAttackResolved(HeroCombatant attacker, HeroCombatant target, in AttackResult result)
        {
            Resolved.Add((Now, attacker, target, result));
            Sequence.Add("Resolved");
        }

        public void OnHeroDied(HeroCombatant hero)
        {
            Died.Add((Now, hero));
            Sequence.Add("Died");
        }

        public void OnDamageTaken(HeroCombatant target, float hpLost, float absorbed)
        {
            DamageTaken.Add((Now, target, hpLost, absorbed));
            Sequence.Add("Taken");
        }

        public void OnSkillCast(HeroCombatant caster, SkillSlotKind kind, SkillDef skill, HeroCombatant primaryTarget,
            float flightSeconds) =>
            Casts.Add((Now, caster, kind, skill, primaryTarget, flightSeconds, caster.Position));

        public void OnSkillDetonated(HeroCombatant caster, SkillDef skill, SimVec2 center) =>
            Detonations.Add((Now, caster, skill, center));

        public void OnSkillHit(HeroCombatant caster, HeroCombatant target, SkillDef skill, in AttackResult result)
        {
            Hits.Add((Now, caster, target, skill, result));
            Sequence.Add("Hit");
        }

        public void OnHealed(HeroCombatant caster, HeroCombatant target, SkillDef skill, float amount) =>
            Heals.Add((Now, caster, target, skill, amount));

        public void OnStatusApplied(HeroCombatant target, StatusKind kind, SkillDef skill, int ticks) =>
            StatusApplied.Add((Now, target, kind, skill, ticks));

        public void OnStatusEnded(HeroCombatant target, StatusKind kind) => StatusEnded.Add((Now, target, kind));

        public void OnDotTick(HeroCombatant source, HeroCombatant target, float damage)
        {
            Dots.Add((Now, source, target, damage));
            Sequence.Add("Dot");
        }
    }
}
