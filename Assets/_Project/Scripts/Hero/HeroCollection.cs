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

        public HeroCollection(SaveService save)
        {
            _save = save;
        }

        public int Count => _heroes.Count;

        public event Action Changed;

        public HeroInfo Get(string heroId) => _heroes.TryGetValue(heroId, out var hero) ? hero : null;

        // .ToList() kept as-is for this step (spec Q5) — revisit caching/a
        // read-only view once 8단계 UI shows actual call frequency.
        public IReadOnlyList<HeroInfo> GetAll() => _heroes.Values.ToList();

        public IReadOnlyList<HeroInfo> GetByCharacterId(int characterId) =>
            _heroes.Values.Where(h => h.Genetic.CharacterId == characterId).ToList();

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
            _heroes[hero.HeroId] = hero;
            Changed?.Invoke();
        }

        public bool Remove(string heroId)
        {
            bool removed = _heroes.Remove(heroId);
            if (removed) Changed?.Invoke();
            return removed;
        }

        // Boot-time load: SaveData.Heroes (List) -> runtime Dictionary. Does
        // not fire Changed — no subscribers exist at boot, and this is a bulk
        // rebuild, not an incremental change (spec §4.2/§7.2).
        public void Load()
        {
            _heroes.Clear();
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
            }
        }

        // Dictionary -> SaveData.Heroes (List), then full-file write via SaveService.
        public void Save()
        {
            _save.Data.Heroes = _heroes.Values.ToList();
            _save.Save();
        }
    }
}
