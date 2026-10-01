namespace FantasyManager.Match
{
    /// <summary>
    /// v1 flat ground (meta-ui spec §7.5) — constant height everywhere. Used
    /// by the lobby formation stage and the v1 Match map.
    /// </summary>
    public sealed class FlatGround : IGroundHeightSampler
    {
        private readonly float _y;

        public FlatGround(float y = 0f)
        {
            _y = y;
        }

        public float SampleHeight(float worldX, float worldZ) => _y;
    }
}
