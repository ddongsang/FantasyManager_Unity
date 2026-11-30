using FantasyManager.Match;
using UnityEditor;

namespace FantasyManager.Editor.Map
{
    /// <summary>
    /// Sets <see cref="MapAuthoring"/>'s serialized fields from editor code / tests (the component exposes read-only
    /// properties on purpose — it is authored data, never changed at run time).
    /// </summary>
    public static class MapAuthoringEditorUtil
    {
        public static void Configure(MapAuthoring authoring, string mapId, string displayName)
        {
            var so = new SerializedObject(authoring);
            so.FindProperty("_mapId").stringValue = mapId;
            so.FindProperty("_displayName").stringValue = displayName;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
