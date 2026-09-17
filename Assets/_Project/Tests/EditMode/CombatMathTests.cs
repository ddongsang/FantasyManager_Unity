using FantasyManager.Combat;
using NUnit.Framework;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// Group A (combat-sim-core spec §9) — CombatMath.ComputeAttackResult
    /// determinism/formula tests.
    /// </summary>
    public class CombatMathTests
    {
        private static CombatStats MakeStats(float maxHp = 100f, float attack = 50f, float defense = 10f,
            float moveSpeed = 100f, float attackRange = 400f, float evadeChance = 0f, float critChance = 0f,
            float critMultiplier = 1.5f, float attackCooldown = 1f)
        {
            return new CombatStats(maxHp, attack, defense, moveSpeed, attackRange, evadeChance, critChance,
                critMultiplier, attackCooldown);
        }

        [Test]
        public void ComputeAttackResult_SameSeed_SameResult()
        {
            CombatStats attacker = MakeStats(attack: 50f, critChance: 30f, critMultiplier: 1.5f);
            CombatStats target = MakeStats(defense: 20f, evadeChance: 20f);

            var rngA = CombatRng.ForRound(42, 1);
            var rngB = CombatRng.ForRound(42, 1);

            for (int i = 0; i < 200; i++)
            {
                AttackResult a = CombatMath.ComputeAttackResult(attacker, target, ref rngA);
                AttackResult b = CombatMath.ComputeAttackResult(attacker, target, ref rngB);

                Assert.AreEqual(a.Evaded, b.Evaded);
                Assert.AreEqual(a.Critical, b.Critical);
                Assert.AreEqual(a.Damage, b.Damage);
            }
        }

        [Test]
        public void ComputeAttackResult_FullEvade_AlwaysMisses()
        {
            CombatStats attacker = MakeStats(attack: 50f, critChance: 100f, critMultiplier: 2f);
            CombatStats target = MakeStats(defense: 0f, evadeChance: 100f);

            var rng = CombatRng.ForRound(1, 1);
            for (int i = 0; i < 50; i++)
            {
                AttackResult result = CombatMath.ComputeAttackResult(attacker, target, ref rng);
                Assert.IsTrue(result.Evaded);
                Assert.IsFalse(result.Critical);
                Assert.AreEqual(0f, result.Damage);
            }
        }

        [Test]
        public void ComputeAttackResult_DefenseReducesDamage()
        {
            CombatStats attacker = MakeStats(attack: 100f, critChance: 0f);
            CombatStats lowDefenseTarget = MakeStats(defense: 0f, evadeChance: 0f, critChance: 0f);
            CombatStats highDefenseTarget = MakeStats(defense: 100f, evadeChance: 0f, critChance: 0f);

            var rngLow = CombatRng.ForRound(5, 1);
            var rngHigh = CombatRng.ForRound(5, 1); // same seed -> same variance draw

            AttackResult lowDefResult = CombatMath.ComputeAttackResult(attacker, lowDefenseTarget, ref rngLow);
            AttackResult highDefResult = CombatMath.ComputeAttackResult(attacker, highDefenseTarget, ref rngHigh);

            Assert.IsFalse(lowDefResult.Evaded);
            Assert.IsFalse(highDefResult.Evaded);
            Assert.Less(highDefResult.Damage, lowDefResult.Damage);
        }

        [Test]
        public void ComputeAttackResult_MinDamageFloor()
        {
            CombatStats attacker = MakeStats(attack: 1f, critChance: 0f);
            CombatStats target = MakeStats(defense: 100f, evadeChance: 0f, critChance: 0f);

            var rng = CombatRng.ForRound(9, 1);
            for (int i = 0; i < 100; i++)
            {
                AttackResult result = CombatMath.ComputeAttackResult(attacker, target, ref rng);
                Assert.IsFalse(result.Evaded);
                Assert.IsFalse(result.Critical);
                Assert.That(result.Damage, Is.InRange(0.9f, 1.1f));
            }
        }

        [Test]
        public void ComputeAttackResult_CritMultiplies()
        {
            CombatStats attacker = MakeStats(attack: 100f, critChance: 100f, critMultiplier: 1.5f);
            CombatStats target = MakeStats(defense: 0f, evadeChance: 0f);
            const float baseDamage = 100f; // Attack 100 - Defense 0 * 0.5

            var rng = CombatRng.ForRound(13, 1);
            for (int i = 0; i < 100; i++)
            {
                AttackResult result = CombatMath.ComputeAttackResult(attacker, target, ref rng);
                Assert.IsFalse(result.Evaded);
                Assert.IsTrue(result.Critical);
                Assert.That(result.Damage, Is.InRange(baseDamage * 1.5f * 0.9f, baseDamage * 1.5f * 1.1f));
            }
        }
    }
}
