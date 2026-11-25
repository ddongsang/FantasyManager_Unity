using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Combat
{
    /// <summary>
    /// LeaderTraitData rows → LeaderTraitDef, resolved ONCE per match (deck-leader spec §1 — the SkillCatalog
    /// pattern). MatchAssembler builds one catalog and hands it to every CombatantFactory call, so heroes share
    /// def instances and an unknown EffectType warns once per row, not once per hero. Assembly-time only.
    /// Callers that pass no catalog (tests, experiments, legacy tooling) get LeaderTrait = null → no leader
    /// effect → bit-identical to the pre-leader sim (spec §7.0).
    /// </summary>
    public sealed class LeaderTraitCatalog
    {
        private readonly Dictionary<int, LeaderTraitDef> _byId;
        private readonly HashSet<int> _known;       // every row Id, resolved or not (unknown EffectType = known, null def)
        private readonly HashSet<int> _warnedMissing = new HashSet<int>();

        private LeaderTraitCatalog(Dictionary<int, LeaderTraitDef> byId, HashSet<int> known)
        {
            _byId = byId;
            _known = known;
        }

        public int Count => _byId.Count;

        /// <summary>All LeaderTraitData rows (file order). Duplicate Id: first row wins + Warn.</summary>
        public static LeaderTraitCatalog Build(IGameDataProvider data)
        {
            IReadOnlyList<LeaderTraitData> rows = data?.GetRows<LeaderTraitData>();
            int count = rows?.Count ?? 0;
            var byId = new Dictionary<int, LeaderTraitDef>(count);
            var known = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                LeaderTraitData row = rows[i];
                if (row == null) continue;
                if (!known.Add(row.Id))
                {
                    Log.Warn($"[Combat] LeaderTraitCatalog: duplicate LeaderTraitTable Id={row.Id} — first row kept.");
                    continue;
                }
                LeaderTraitDef def = LeaderTraitDef.Resolve(row); // unknown EffectType → Warn + null
                if (def != null) byId[row.Id] = def;
            }
            return new LeaderTraitCatalog(byId, known);
        }

        /// <summary>Catalog from already-built definitions (tests / tooling). Duplicate Id: first wins.</summary>
        public static LeaderTraitCatalog FromDefs(params LeaderTraitDef[] defs)
        {
            var byId = new Dictionary<int, LeaderTraitDef>(defs?.Length ?? 0);
            var known = new HashSet<int>();
            if (defs != null)
            {
                foreach (LeaderTraitDef d in defs)
                {
                    if (d != null && known.Add(d.Id)) byId[d.Id] = d;
                }
            }
            return new LeaderTraitCatalog(byId, known);
        }

        /// <summary>
        /// The def for a trait Id. id &lt;= 0 → null silently (no trait). A row with an unknown EffectType → null
        /// (already warned at Build). An Id absent from a non-empty table → null + one Warn per id (data hole — the
        /// importer also checks CharacterTable against LeaderTraitTable).
        /// </summary>
        public LeaderTraitDef Find(int id)
        {
            if (id <= 0) return null;
            if (_byId.TryGetValue(id, out LeaderTraitDef def)) return def;
            // No table at all (test fakes; the real provider already Errors on a missing LeaderTraitTable) → silent.
            if (_known.Count > 0 && !_known.Contains(id) && _warnedMissing.Add(id))
            {
                Log.Warn($"[Combat] LeaderTraitCatalog: leader trait Id={id} not in LeaderTraitTable — no leader effect.");
            }
            return null;
        }
    }
}
