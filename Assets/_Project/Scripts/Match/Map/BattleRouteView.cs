using System;
using System.Collections.Generic;
using FantasyManager.Combat;
using FantasyManager.Core;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Battle route display (map-terrain §7.4, ✅design Q5/J4/K5). Attached at runtime by MatchLauncher (no scene
    /// placement). Reads HeroCombatant.RouteActive / RouteIndex every frame — read-only, no events, so there is nothing
    /// to unsubscribe. Shows ALLIES only (registered Team0 heroes), ALIVE only, at 40 % alpha (TODO(Q10)): the line runs
    /// from the hero's CURRENT position through the remaining points; passed markers are gone; everything disappears
    /// when RouteActive turns false, when a hero dies, and whenever the match is not in RoundInProgress (round end /
    /// TacticEdit — the edit overlay takes over there).
    ///
    /// Shape cost: the polyline is recomputed only when a hero's RouteIndex changes (RoutePathPreview, the sim's own
    /// search); per frame only the first vertex follows the hero and passed corners drop (RouteTrail, K5).
    /// </summary>
    public sealed class BattleRouteView : MonoBehaviour
    {
        private sealed class Entry
        {
            public HeroCombatant Hero;
            public Color Color;
            public int CachedIndex = -1;   // RouteIndex the cached shape was computed for; -1 = none
            public readonly RouteTrail Trail = new();
        }

        private readonly List<Entry> _entries = new(5);
        private readonly List<SimVec2> _goals = new(RoutePoints.Capacity);
        private readonly List<SimVec2> _shape = new(8);
        private readonly List<SimVec2> _line = new(8);

        private MatchController _controller;
        private RouteOverlay _overlay;
        private RoutePathPreview _preview;
        private bool _drawn;

        /// <summary>
        /// <paramref name="material"/> null (the Inspector slot was left empty) = Warn once, draw nothing.
        /// </summary>
        public void Init(MatchController controller, Material material, Func<SimVec2, Vector3> simToWorld)
        {
            _controller = controller;
            if (material == null)
            {
                Log.Warn("BattleRouteView: no route material assigned (MatchLauncher _routeMaterial) — battle route lines are not drawn.");
                return;
            }
            _overlay = RouteOverlay.Create("BattleRouteOverlay", material, simToWorld);
        }

        /// <summary>An ally to show (class colour, alpha is applied here).</summary>
        public void Register(HeroCombatant hero, Color classColor)
        {
            if (hero == null) return;
            _entries.Add(new Entry { Hero = hero, Color = classColor });
        }

        private void Update()
        {
            if (_controller == null || _overlay == null) return;

            if (_controller.State != MatchState.RoundInProgress)
            {
                if (_drawn) ClearAll();
                return;
            }

            _overlay.BeginDraw();
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                HeroCombatant c = e.Hero;
                if (c == null || !c.IsAlive || !c.RouteActive)
                {
                    e.CachedIndex = -1;
                    continue;
                }

                if (e.CachedIndex != c.RouteIndex) Recompute(e);

                Color color = RouteStyle.WithAlpha(e.Color, RouteStyle.BattleAlpha);
                e.Trail.Write(c.Position, _line);
                _overlay.DrawLine(_line, color, RouteStyle.BattleWidth);
                for (int k = c.RouteIndex; k < c.RouteCount; k++) _overlay.DrawMarker(c.RoutePoint(k), k + 1, color);
            }
            _overlay.EndDraw();
            _drawn = true;
        }

        private void Recompute(Entry e)
        {
            HeroCombatant c = e.Hero;
            _goals.Clear();
            for (int k = c.RouteIndex; k < c.RouteCount; k++) _goals.Add(c.RoutePoint(k));

            _preview ??= new RoutePathPreview(_controller.Map);
            _preview.Build(c.Position, _goals, 0, c.TeamId, _shape);
            e.Trail.Reset(_shape);
            e.CachedIndex = c.RouteIndex;
        }

        // Round end / TacticEdit entry / match end: every battle line and marker goes; cached shapes are dropped so the
        // next round (RouteIndex back at 0) is recomputed from the new positions.
        private void ClearAll()
        {
            _overlay.Clear();
            for (int i = 0; i < _entries.Count; i++) _entries[i].CachedIndex = -1;
            _drawn = false;
        }
    }
}
