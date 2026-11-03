using FantasyManager.Combat;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Per-hero persistent status visuals (skills spec §13.5): one looping placeholder VFX per StatusKind
    /// (incl. DefenseDown). Added to the HeroView GameObject at runtime (no prefab wiring).
    ///
    /// Single source of truth = the combatant's own read-only status state: HeroView.LateUpdate computes the
    /// set of active kinds with <see cref="ComputeMask"/> and hands it to <see cref="Reconcile"/>, so an aura
    /// stays on while ANY status of its kind remains (two Slow sources, a refresh, a shield re-applied...) and
    /// goes off exactly when the last one is gone — including death and round resets, which fire no end event
    /// (§9.2). The observer's OnStatusApplied / OnStatusEnded therefore do not drive the visuals (two paths
    /// could disagree). Read-only: never touches sim state; no allocation.
    /// </summary>
    public sealed class StatusVfxView : MonoBehaviour
    {
        internal const int KindCount = 7; // StatusKind values; a test asserts it matches the enum

        private readonly PlaceholderVfx[] _loops = new PlaceholderVfx[KindCount];
        private PlaceholderVfxPool _pool;
        private SkillVisualCatalog _catalog; // may be null -> default colors
        private Vector3 _localOffset = new Vector3(0f, 0.9f, 0f);
        private uint _mask;

        internal uint ActiveMask => _mask;

        public void Init(PlaceholderVfxPool pool, SkillVisualCatalog catalog, float height)
        {
            _pool = pool;
            _catalog = catalog;
            _localOffset = new Vector3(0f, height, 0f);
        }

        /// <summary>Late catalog: the boot preload may finish after the HeroView was bound.</summary>
        public void SetCatalog(SkillVisualCatalog catalog) => _catalog = catalog;

        /// <summary>Makes the visible auras equal <paramref name="wanted"/> (bit per StatusKind). Cheap when unchanged.</summary>
        public void Reconcile(uint wanted)
        {
            if (wanted == _mask) return;
            for (int i = 0; i < KindCount; i++)
            {
                var kind = (StatusKind)i;
                bool want = IsOn(wanted, kind);
                bool have = IsOn(_mask, kind);
                if (want && !have) Show(kind);
                else if (!want && have) Hide(kind);
            }
        }

        public void Show(StatusKind kind)
        {
            int i = (int)kind;
            if (i < 0 || i >= KindCount) return;
            if (IsOn(_mask, kind)) return; // already on = keep
            _mask = With(_mask, kind);

            if (_pool == null) return;
            _loops[i] = _pool.AttachLoop(transform, _localOffset, SkillVisualCatalog.ResolveStatusColor(_catalog, kind));
        }

        public void Hide(StatusKind kind)
        {
            int i = (int)kind;
            if (i < 0 || i >= KindCount) return;
            _mask = Without(_mask, kind);
            Release(i, reparent: true);
        }

        /// <summary>PlayDeath: everything off. Idempotent.</summary>
        public void ClearAll()
        {
            _mask = 0;
            for (int i = 0; i < KindCount; i++) Release(i, reparent: true);
        }

        private void Release(int i, bool reparent)
        {
            PlaceholderVfx vfx = _loops[i];
            _loops[i] = null;
            if (vfx == null || _pool == null) return;
            if (reparent) _pool.Return(vfx);
            else _pool.ReturnInPlace(vfx);
        }

        // A deactivating / destroyed hero must not leave looping auras running — but re-parenting inside
        // OnDisable logs "Cannot set the parent while activating or deactivating". Stop in place; the pool
        // re-parents the instance the next time it is attached (AttachLoop).
        private void OnDisable()
        {
            _mask = 0;
            for (int i = 0; i < KindCount; i++) Release(i, reparent: false);
        }

        // ── Pure helpers (EditMode-testable) ─────────────────────────────

        /// <summary>
        /// Kinds currently active on a combatant, read-only and allocation-free (index loop over the status
        /// list): Shield while ShieldTicks &gt; 0, Taunt while taunted, plus every StatMod / DoT entry by its
        /// display kind (same mapping as the sim's StatusKindOf, §9.1).
        /// </summary>
        internal static uint ComputeMask(HeroCombatant c)
        {
            if (c == null || !c.IsAlive) return 0u;

            uint mask = 0;
            if (c.ShieldTicks > 0) mask = With(mask, StatusKind.Shield);
            if (c.IsTaunted) mask = With(mask, StatusKind.Taunt);

            var list = c.Statuses;
            for (int i = 0; i < list.Count; i++)
            {
                StatusEffect s = list[i];
                mask = With(mask, s.Type == SkillEffectType.DoT ? StatusKind.Poison : KindOfStatMod(s.Stat, s.Value));
            }
            return mask;
        }

        /// <summary>StatMod -> display kind by gameplay meaning (mirrors the sim's mapping, skills §9.1).</summary>
        internal static StatusKind KindOfStatMod(StatKind stat, float mul)
        {
            switch (stat)
            {
                case StatKind.MoveSpeed: return mul > 1f ? StatusKind.Haste : StatusKind.Slow;
                case StatKind.AttackCooldown: return mul < 1f ? StatusKind.Haste : StatusKind.Slow;
                case StatKind.Defense: return mul > 1f ? StatusKind.DefenseUp : StatusKind.DefenseDown;
                default: return StatusKind.Haste;
            }
        }

        internal static uint With(uint mask, StatusKind kind) => mask | (1u << (int)kind);
        internal static uint Without(uint mask, StatusKind kind) => mask & ~(1u << (int)kind);
        internal static bool IsOn(uint mask, StatusKind kind) => (mask & (1u << (int)kind)) != 0;
    }
}
