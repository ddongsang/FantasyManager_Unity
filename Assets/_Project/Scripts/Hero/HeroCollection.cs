using System;
using System.Collections.Generic;
using System.Linq;
using FantasyManager.Core;
using FantasyManager.Data;

namespace FantasyManager.Hero
{
    /// <summary>
    /// Runtime hero registry + save glue (hero-data-model spec §3.2). Dictionary
    /// is the runtime lookup index only (not serialized); SaveData.Heroes
    /// (List, contributor pattern) is the persisted form — converted in
    /// Load/Save. Owned/assembled by the App composition root.
    /// </summary>
    public class HeroCollection : IHeroCollection
    {
        private readonly Dictionary<string, HeroInfo> _heroes = new();
        private readonly SaveService _save;
        private long _lastStampTicks; // monotonic AcquiredAt stamp floor (spec §3.4)

        public HeroCollection(SaveService save)
        {
            _save = save;
        }

        public int Count => _heroes.Count;

        public event Action Changed;

        public HeroInfo Get(string heroId) => _heroes.TryGetValue(heroId, out var hero) ? hero : null;

        // Deterministic order (meta-ui spec §3.4): AcquiredAtTicks ascending,
        // ties by HeroId ordinal. Dictionary enumeration order is unspecified
        // (freed slots are reused after Remove), so it is never relied on.
        // HeroId is unique, so the comparison is a total order and the
        // (unstable) List.Sort is still deterministic.
        // Fresh list per call kept (hero-data-model Q5) — revisit caching/a
        // read-only view if 8단계 UI shows a hot call frequency.
        private static readonly Comparison<HeroInfo> AcquisitionOrder = (a, b) =>
        {
            int byTicks = a.AcquiredAtTicks.CompareTo(b.AcquiredAtTicks);
            return byTicks != 0 ? byTicks : string.CompareOrdinal(a.HeroId, b.HeroId);
        };

        public IReadOnlyList<HeroInfo> GetAll() => SortedList(_heroes.Values.ToList());

        public IReadOnlyList<HeroInfo> GetByCharacterId(int characterId) =>
            SortedList(_heroes.Values.Where(h => h.Genetic.CharacterId == characterId).ToList());

        private static List<HeroInfo> SortedList(List<HeroInfo> list)
        {
            list.Sort(AcquisitionOrder);
            return list;
        }

        public void Add(HeroInfo hero)
        {
            if (hero == null || string.IsNullOrEmpty(hero.HeroId))
            {
                Log.Warn("HeroCollection.Add: rejected (null hero or empty HeroId).");
                return;
            }
            if (_heroes.ContainsKey(hero.HeroId))
            {
                Log.Warn($"HeroCollection.Add: rejected duplicate HeroId={hero.HeroId}.");
                return;
            }
            // Acquisition stamp (spec §3.4) — one place covers every path
            // (gacha/recruit/breeding/debug all go through Add). A non-zero
            // value (e.g. a re-added hero) is preserved. Strictly monotonic:
            // a same-frame batch grant (clock resolution ~1-15ms) would otherwise
            // tie and fall back to HeroId (a GUID) — random acquisition order.
            if (hero.AcquiredAtTicks == 0)
            {
                hero.AcquiredAtTicks = Math.Max(DateTime.UtcNow.Ticks, _lastStampTicks + 1);
            }
            _lastStampTicks = Math.Max(_lastStampTicks, hero.AcquiredAtTicks);
            _heroes[hero.HeroId] = hero;
            SyncSaveSection();
            Changed?.Invoke();
        }

        public bool Remove(string heroId)
        {
            bool removed = _heroes.Remove(heroId);
            if (removed)
            {
                SyncSaveSection();
                Changed?.Invoke();
            }
            return removed;
        }

        public void ClearBadge(HeroBadge badge)
        {
            if (badge == HeroBadge.None) return;

            bool changed = false;
            foreach (HeroInfo hero in _heroes.Values)
            {
                if ((hero.Badges & (int)badge) == 0) continue;
                hero.Badges &= ~(int)badge;
                changed = true;
            }
            if (!changed) return;

            SyncSaveSection();
            Changed?.Invoke();
        }

        public bool ClearBadge(string heroId, HeroBadge badge)
        {
            if (badge == HeroBadge.None || string.IsNullOrEmpty(heroId)) return false;
            if (!_heroes.TryGetValue(heroId, out HeroInfo hero)) return false;
            if ((hero.Badges & (int)badge) == 0) return false;

            hero.Badges &= ~(int)badge;
            SyncSaveSection();
            Changed?.Invoke();
            return true;
        }

        public int CountWithBadge(HeroBadge badge)
        {
            if (badge == HeroBadge.None) return 0;

            int count = 0;
            foreach (HeroInfo hero in _heroes.Values)
            {
                if ((hero.Badges & (int)badge) != 0) count++;
            }
            return count;
        }

        // Keeps SaveData.Heroes mirroring the index on every mutation (9단계 A2
        // fix, hero-data-model §4.2): any later SaveService.Save() — by whichever
        // service — persists the current heroes. Previously only Save() synced,
        // so "Add then SaveService.Save()" (DebugStarterTeam, acquisition
        // commits) silently dropped the new heroes. GetAll order keeps the file stable.
        private void SyncSaveSection()
        {
            if (_save?.Data == null) return;
            _save.Data.Heroes = SortedList(_heroes.Values.ToList());
        }

        // Boot-time load: SaveData.Heroes (List) -> runtime Dictionary. Does
        // not fire Changed — no subscribers exist at boot, and this is a bulk
        // rebuild, not an incremental change (spec §4.2/§7.2).
        public void Load()
        {
            _heroes.Clear();
            _lastStampTicks = 0;
            foreach (var hero in _save.Data.Heroes)
            {
                if (hero == null || !hero.IsValid())
                {
                    Log.Warn("HeroCollection.Load: skipped invalid hero entry.");
                    continue;
                }
                if (_heroes.ContainsKey(hero.HeroId))
                {
                    Log.Warn($"HeroCollection.Load: skipped duplicate HeroId={hero.HeroId}.");
                    continue;
                }
                _heroes[hero.HeroId] = hero;
                _lastStampTicks = Math.Max(_lastStampTicks, hero.AcquiredAtTicks);
            }
        }

        // Convenience full-file write. SaveData.Heroes is already in sync
        // (SyncSaveSection on every Add/Remove); re-sync defensively, then write.
        public void Save()
        {
            SyncSaveSection();
            _save.Save();
        }
    }
}
