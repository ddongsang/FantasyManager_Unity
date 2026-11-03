using System;
using System.Collections.Generic;
using FantasyManager.Core;
using UnityEngine;
using UnityEngine.Pool;

namespace FantasyManager.Match
{
    /// <summary>
    /// Pools the cosmetic projectile views (hero-visuals §9). One ObjectPool per ProjectileKind, created lazily.
    /// Never blocks on asset loading: a prefab that is not cached yet is warmed through IAssetService and that
    /// launch is skipped (cosmetic only). Placed once in the Match scene; MatchLauncher calls Init.
    /// </summary>
    public class ProjectilePool : MonoBehaviour
    {
        private static readonly Action<GameObject> WarmNoop = _ => { };

        private readonly Dictionary<ProjectileKind, ObjectPool<ProjectileView>> _pools = new();
        private readonly Dictionary<ProjectileKind, GameObject> _prefabs = new();
        private readonly HashSet<ProjectileKind> _warned = new();
        private readonly List<ProjectileView> _active = new();

        private IAssetService _assets;
        private MatchController _clock;

        /// <summary>Number of in-flight views (EditMode seam).</summary>
        internal int ActiveCount => _active.Count;

        public void Init(IAssetService assets, MatchController clock)
        {
            _assets = assets;
            _clock = clock;
        }

        /// <summary>
        /// Starts a projectile for <paramref name="characterId"/> (kind from the visual catalog). Returns the view,
        /// or null when nothing was launched (melee, missing config, prefab not loaded yet).
        /// </summary>
        public ProjectileView Launch(int characterId, Vector3 from, Transform target, Vector3 targetOffset,
            float flightSimSeconds)
        {
            if (_assets == null) return null;
            if (!_assets.TryGet(HeroVisualCatalog.Address, out HeroVisualCatalog catalog) || catalog == null) return null;

            HeroVisualEntry entry = catalog.Find(characterId);
            if (entry == null || entry.Projectile == ProjectileKind.None) return null;

            return LaunchKind(catalog, entry.Projectile, from, target, targetOffset, flightSimSeconds);
        }

        /// <summary>
        /// Skill projectile (skills §13.6): the caster's own projectile look when it has one (archer arrow,
        /// mage orb), else the MagicOrb (a melee caster's ranged skill). Same flight rules as a basic attack.
        /// The target transform may belong to a dead hero — the corpse stays, so the projectile still flies to
        /// the target's last position (✅Q5); a destroyed target falls back to the last known position.
        /// </summary>
        public ProjectileView LaunchSkill(int characterId, Vector3 from, Transform target, Vector3 targetOffset,
            float flightSimSeconds)
        {
            if (_assets == null) return null;
            if (!_assets.TryGet(HeroVisualCatalog.Address, out HeroVisualCatalog catalog) || catalog == null) return null;

            HeroVisualEntry entry = catalog.Find(characterId);
            ProjectileKind kind = SkillProjectileKind(entry != null ? entry.Projectile : ProjectileKind.None);
            return LaunchKind(catalog, kind, from, target, targetOffset, flightSimSeconds);
        }

        /// <summary>None (melee caster) -> MagicOrb, otherwise the caster's own kind. Pure.</summary>
        internal static ProjectileKind SkillProjectileKind(ProjectileKind casterKind) =>
            casterKind == ProjectileKind.None ? ProjectileKind.MagicOrb : casterKind;

        private ProjectileView LaunchKind(HeroVisualCatalog catalog, ProjectileKind kind, Vector3 from, Transform target,
            Vector3 targetOffset, float flightSimSeconds)
        {
            var reference = catalog.ProjectileRef(kind);
            if (reference == null || !reference.RuntimeKeyIsValid())
            {
                WarnOnce(kind, "no projectile prefab reference in the catalog");
                return null;
            }

            object key = reference.RuntimeKey;
            if (!_assets.TryGet(key, out GameObject prefab) || prefab == null)
            {
                _assets.Load<GameObject>(key, WarmNoop); // warm for next time; never wait
                WarnOnce(kind, "prefab not loaded yet — projectile skipped");
                return null;
            }

            _prefabs[kind] = prefab;
            if (!_pools.TryGetValue(kind, out ObjectPool<ProjectileView> pool))
            {
                pool = CreatePool(kind);
                _pools[kind] = pool;
            }

            ProjectileView view = pool.Get();
            view.Kind = kind;
            view.IsActive = true;
            _active.Add(view);
            view.Begin(this, _clock, from, target, targetOffset, flightSimSeconds);
            return view;
        }

        /// <summary>Returns every in-flight projectile to its pool (round end, hero-visuals §9).</summary>
        public void ReleaseAll()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                if (i >= _active.Count) continue;
                ProjectileView view = _active[i];
                if (view != null) view.StopFlying();
                Return(view);
            }
            _active.Clear();
        }

        internal void Return(ProjectileView view)
        {
            if (view == null) return; // destroyed (scene teardown)
            if (!view.IsActive) return; // already returned — ObjectPool collection check would throw on a double release
            view.IsActive = false;
            _active.Remove(view);
            if (_pools.TryGetValue(view.Kind, out ObjectPool<ProjectileView> pool)) pool.Release(view);
            else view.gameObject.SetActive(false);
        }

        private ObjectPool<ProjectileView> CreatePool(ProjectileKind kind)
        {
            return new ObjectPool<ProjectileView>(
                createFunc: () => CreateView(kind),
                actionOnGet: v => v.gameObject.SetActive(true),
                actionOnRelease: v => v.gameObject.SetActive(false),
                actionOnDestroy: v => { if (v != null) Destroy(v.gameObject); },
                collectionCheck: false,
                defaultCapacity: 8);
        }

        private ProjectileView CreateView(ProjectileKind kind)
        {
            GameObject go = Instantiate(_prefabs[kind], transform);
            if (!go.TryGetComponent(out ProjectileView view)) view = go.AddComponent<ProjectileView>();
            view.Kind = kind;
            return view;
        }

        private void WarnOnce(ProjectileKind kind, string reason)
        {
            if (!_warned.Add(kind)) return;
            Log.Warn($"ProjectilePool: {kind} — {reason}.");
        }
    }
}
