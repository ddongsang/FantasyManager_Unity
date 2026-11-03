using FantasyManager.Combat;

namespace FantasyManager.Match
{
    /// <summary>
    /// Makes "one damage event = one number" (skills spec §13.2). The sim fires OnDamageTaken(target, hpLost,
    /// absorbed) FIRST and then the event that names the source (OnAttackResolved / OnSkillHit / OnDotTick) —
    /// §9.2. The view observer Records the former and the latter Takes it: the number is shown from the latter
    /// (it knows the style: crit / skill / DoT) using the former's REAL HP loss. An evade has no OnDamageTaken,
    /// so a Take finds nothing and no number is shown (MISS comes from the evade branch instead).
    /// Plain C#, single-slot (the two events are adjacent and synchronous). Observer-side only — never touches
    /// the sim.
    /// </summary>
    internal sealed class DamageNumberGate
    {
        private HeroCombatant _target;
        private float _hpLost;
        private float _absorbed;
        private bool _pending;

        public bool HasPending => _pending;

        public void Record(HeroCombatant target, float hpLost, float absorbed)
        {
            _target = target;
            _hpLost = hpLost;
            _absorbed = absorbed;
            _pending = true;
        }

        /// <summary>True (and the slot is consumed) only when a record for exactly this target is pending.</summary>
        public bool TryTake(HeroCombatant target, out float hpLost, out float absorbed)
        {
            if (_pending && ReferenceEquals(_target, target))
            {
                hpLost = _hpLost;
                absorbed = _absorbed;
                Discard();
                return true;
            }
            hpLost = 0f;
            absorbed = 0f;
            return false;
        }

        public void Discard()
        {
            _pending = false;
            _target = null;
        }
    }
}
