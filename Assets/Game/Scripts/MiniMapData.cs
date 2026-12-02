using UnityEngine;

// Baked road map (Game > Bake Road Map) and the world area it covers.
// Road map channels: R = roads (34 ground, 88 road edge, 168 road), G = building footprints, B = land outside the
// city's blocks (the airport island).
public class MiniMapData : ScriptableObject
{
    public Texture2D roadMap;
    public Vector2 worldMin;
    public float worldSize = 1f;

    [Tooltip("The full map's finished look (roads, buildings, glow), baked with the road map. Empty = built while loading.")]
    public Texture2D fullMap;
    [Tooltip("Colour at the full map's edge: the panel around it continues it.")]
    public Color fullMapEdge = Color.black;

    [System.Serializable]
    public struct Place
    {
        public string name;
        public Vector2 min, max;   // world x / z
        [Tooltip("Where the name is written on the full map (world x / z); zero = the middle of the area.")]
        public Vector2 labelAt;

        public bool Contains(Vector3 world) =>
            world.x >= min.x && world.x <= max.x && world.z >= min.y && world.z <= max.y;

        public float Area => (max.x - min.x) * (max.y - min.y);
        public Vector3 Centre => new Vector3((min.x + max.x) * 0.5f, 0f, (min.y + max.y) * 0.5f);
        public Vector3 LabelPosition => labelAt == Vector2.zero ? Centre : new Vector3(labelAt.x, 0f, labelAt.y);
    }

    [Tooltip("Named districts: their names show on the full map and in a small banner when the player drives into one.")]
    public Place[] places = new Place[0];

    // The smallest named place around a point (places may overlap: a landmark inside a district), or -1.
    public int PlaceIndexAt(Vector3 world)
    {
        int best = -1;
        float bestArea = float.MaxValue;
        if (places == null) return best;
        for (int i = 0; i < places.Length; i++)
        {
            if (!places[i].Contains(world) || places[i].Area >= bestArea) continue;
            best = i;
            bestArea = places[i].Area;
        }
        return best;
    }

    // 0..1 across the map.
    public Vector2 WorldToUV(Vector3 world)
    {
        return new Vector2((world.x - worldMin.x) / worldSize, (world.z - worldMin.y) / worldSize);
    }

    public Vector3 UVToWorld(Vector2 uv, float y = 0f)
    {
        return new Vector3(worldMin.x + uv.x * worldSize, y, worldMin.y + uv.y * worldSize);
    }
}
