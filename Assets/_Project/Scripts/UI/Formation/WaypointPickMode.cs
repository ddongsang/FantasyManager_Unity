namespace FantasyManager.UI
{
    /// <summary>
    /// The waypoint "경로 찍기" mode (map-terrain §7.2) — pure state + the texts that depend on the point count, so the
    /// rules are unit-tested without a panel. FormationScreen owns one instance and the wiring (popup button, field
    /// clicks, Esc / right click, toast); the points themselves live in <see cref="FormationDraft"/>.
    /// <list type="bullet">
    /// <item>Begin: 2 points already = delete both and start from ① (the button then read "지우고 다시 찍기"); 1 point =
    ///   continue at ② (✅K3); 0 = from ①.</item>
    /// <item>Place: each ground press adds a point; the mode ends by itself when the hero has 2 (no 완료 button).</item>
    /// <item>The mode is per hero (<see cref="HeroId"/>) and ends on Esc / right click / another pawn / the hero leaving
    ///   the lineup (the screen calls <see cref="End"/>).</item>
    /// </list>
    /// </summary>
    public sealed class WaypointPickMode
    {
        public const string PickLabel = "경로 찍기";
        public const string RepickLabel = "지우고 다시 찍기";

        public bool Active { get; private set; }

        /// <summary>The hero being routed (null while not active).</summary>
        public string HeroId { get; private set; }

        /// <summary>The popup button text for a hero holding <paramref name="pointCount"/> points (2 = "지우고 다시 찍기").</summary>
        public static string ButtonLabel(int pointCount) =>
            pointCount >= FormationDraft.MaxWaypoints ? RepickLabel : PickLabel;

        /// <summary>
        /// The `field-hint` line while the mode is on (§7.2 L2, replaces the old toast): "…①을 …" / "…②를 …" (number =
        /// existing points + 1; clamped to ①..②) + how to leave. <paramref name="touch"/> = no Esc / right click, so the
        /// text names the tap instead. TODO(spec §7.2): provisional touch wording.
        /// </summary>
        public static string Hint(int pointCount, bool touch)
        {
            string head = pointCount <= 0
                ? "땅을 눌러 경유 지점 ①을 찍으세요"
                : "땅을 눌러 경유 지점 ②를 찍으세요";
            return touch ? head + " · 다른 영웅 탭 = 끝내기" : head + " · Esc/우클릭 = 끝내기";
        }

        /// <summary>
        /// Starts the mode for <paramref name="heroId"/>. A hero with 2 points loses both first (delete, §7.2). false =
        /// hero not in the draft (mode stays off). <paramref name="changedDraft"/> = the delete happened.
        /// </summary>
        public bool Begin(FormationDraft draft, string heroId, out bool changedDraft)
        {
            changedDraft = false;
            End();
            if (draft == null || string.IsNullOrEmpty(heroId) || !draft.Contains(heroId)) return false;

            if (draft.WaypointCountOf(heroId) >= FormationDraft.MaxWaypoints)
            {
                changedDraft = draft.ClearWaypoints(heroId);
            }
            Active = true;
            HeroId = heroId;
            return true;
        }

        /// <summary>
        /// A ground press while active: appends (<paramref name="x"/>, <paramref name="y"/>) — already snapped by the
        /// caller. The mode ends when the hero now holds 2 points. false = not active / hero gone / full (no change).
        /// </summary>
        public bool Place(FormationDraft draft, float x, float y)
        {
            if (!Active || draft == null || !draft.AddWaypoint(HeroId, x, y)) return false;
            if (draft.WaypointCountOf(HeroId) >= FormationDraft.MaxWaypoints) End();
            return true;
        }

        public void End()
        {
            Active = false;
            HeroId = null;
        }
    }
}
