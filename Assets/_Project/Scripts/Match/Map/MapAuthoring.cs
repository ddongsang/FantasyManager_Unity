using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Map prefab root marker + identity (map-terrain §5.1). Data only — the editor map exporter reads it to build
    /// <c>MapTable.json</c> and the runtime map loader (M5) checks it after instantiating the prefab (§6.2).
    /// Addressables address rule: <c>Maps/{MapId}</c> (see <see cref="PrefabAddress"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapAuthoring : MonoBehaviour
    {
        /// <summary>Address prefix of every map prefab (§2.1 <c>PrefabAddress</c>).</summary>
        public const string AddressPrefix = "Maps/";

        [SerializeField] private string _mapId;
        [SerializeField] private string _displayName;

        /// <summary>Stable key of the map ("Forest", "Fortress") — <c>MapData.MapId</c>.</summary>
        public string MapId => _mapId;

        /// <summary>Player-facing name ("숲속 공터") — <c>MapData.DisplayName</c>.</summary>
        public string DisplayName => _displayName;

        /// <summary>Required Addressables address of this prefab: <c>Maps/{MapId}</c>.</summary>
        public string PrefabAddress => AddressFor(_mapId);

        public static string AddressFor(string mapId) => AddressPrefix + mapId;
    }
}
