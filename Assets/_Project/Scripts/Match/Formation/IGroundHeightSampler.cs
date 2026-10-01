namespace FantasyManager.Match
{
    /// <summary>
    /// Height-correction seam (meta-ui spec §7.5). Presets store 2D sim
    /// coordinates only; world height is sampled from the actual map at
    /// placement time, so a layout edited on the flat lobby stage lands
    /// correctly on any map. View-only — the sim stays 2D.
    /// v1 = FlatGround; v3 = TerrainGround (downward raycast against terrain).
    /// </summary>
    public interface IGroundHeightSampler
    {
        float SampleHeight(float worldX, float worldZ);
    }
}
