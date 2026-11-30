using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Obstacle marker (map-terrain §5.1) — no data. The editor map exporter takes the obstacle's footprint from the
    /// ONE collider on the same GameObject or a child (Box → polygon, vertical Capsule / Sphere → circle).
    /// Put it on the obstacle prefab root; the footprint collider is what the sim sees, the visuals are decoration.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapObstacle : MonoBehaviour
    {
    }
}
