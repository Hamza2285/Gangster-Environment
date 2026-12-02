using UnityEditor;
using UnityEngine;

// Game > Map Place Names: the city's named districts (world x / z rectangles). Their names are written on the full map,
// and a small banner shows the name for a few seconds when the player drives or walks into one (GameMapUI).
// Overlapping places: the smaller one wins (a landmark inside a district).
public static class MapPlacesSetup
{
    const string MapDataPath = "Assets/Game/Minimap/MiniMapData.asset";

    static MiniMapData.Place P(string name, float minX, float minZ, float maxX, float maxZ, float labelX = 0f, float labelZ = 0f) =>
        new MiniMapData.Place { name = name, min = new Vector2(minX, minZ), max = new Vector2(maxX, maxZ), labelAt = new Vector2(labelX, labelZ) };

    [MenuItem("Game/Map Place Names")]
    public static string SetUp()
    {
        var data = AssetDatabase.LoadAssetAtPath<MiniMapData>(MapDataPath);
        if (data == null) return "No map data at " + MapDataPath + " (Game > Bake Road Map first)";
        data.places = new[]
        {
            // West side of the canal, north to south.
            P("Palm Heights", -325f, 245f, 103f, 545f),
            P("Midtown", -325f, -46f, 103f, 245f),
            P("Old Town", -325f, -409f, 103f, -46f),
            P("Casino Row", -325f, -745f, 103f, -409f),
            // The canal down the middle of the city.
            P("Canal Side", 103f, -460f, 321f, 545f),
            // East side.
            P("Downtown", 321f, 63f, 648f, 545f),
            P("Neon District", 648f, 63f, 1300f, 545f, 815f, 300f),
            P("Sunset Gardens", 321f, -460f, 648f, 63f),
            P("Motor Mile", 648f, -460f, 1300f, 63f, 815f, -100f),
            P("Harbor Point", 103f, -745f, 1300f, -460f, 560f, -620f),
            // Around the city.
            P("Starline Airport", -770f, -530f, -465f, 260f),
            P("Coral Beach", -465f, -745f, -325f, 545f, -400f, -260f),
            P("North Shore", -325f, 545f, 1300f, 900f, 330f, 690f),
            P("Yacht Harbor", -465f, -950f, 400f, -745f, -120f, -790f),
        };
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        return data.places.Length + " named places on the map";
    }
}
