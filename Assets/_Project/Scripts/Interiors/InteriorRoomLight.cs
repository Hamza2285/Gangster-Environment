using UnityEngine;

namespace OpenworldCrime.Interiors
{
    /// <summary>
    /// Brightens the gun shop without a re-bake or a scene change. The room's own shaders (Gangfire/*) take only the baked light,
    /// so an even extra light is handed to them through a global colour; a few small shadowless lamps do the same for the
    /// characters and the guns, which use the standard shader. Added to the interior when it loads; the colour goes back to black
    /// when the interior unloads. The picture grade itself is GunShopInteriorGrade.asset.
    /// </summary>
    [DisallowMultipleComponent]
    public class InteriorRoomLight : MonoBehaviour
    {
        // Even light on the room's surfaces (added to the baked light).
        private static readonly Color RoomLight = new Color(0.7f, 0.665f, 0.616f, 1f);

        // Lamps for characters and guns, relative to the interior's root.
        private static readonly Color LampColor = new Color(1f, 0.94f, 0.86f);
        private const float LampIntensity = 1.4f;
        private const float LampRange = 6f;
        private static readonly Vector3[] Lamps =
        {
            new Vector3(7f, 2.5f, 7.2f),    // entrance
            new Vector3(4.6f, 2.5f, 9.6f)   // between the counter, the gun wall and the island
        };

        private static readonly int RoomLightId = Shader.PropertyToID("_InteriorRoomLight");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            Shader.SetGlobalColor(RoomLightId, Color.clear);
            InteriorScene.OnInteriorLoaded -= Add;
            InteriorScene.OnInteriorLoaded += Add;
            if (InteriorScene.Current != null) Add(InteriorScene.Current);
        }

        private static void Add(InteriorScene interior)
        {
            if (interior.gameObject.scene.name != GunShopStoryLock.GunShopScene) return;
            if (interior.GetComponent<InteriorRoomLight>() == null) interior.gameObject.AddComponent<InteriorRoomLight>();
        }

        private void Awake()
        {
            foreach (Vector3 position in Lamps)
            {
                var lamp = new GameObject("Room Lamp (characters and guns)").AddComponent<Light>();
                lamp.transform.SetParent(transform, false);
                lamp.transform.localPosition = position;
                lamp.type = LightType.Point;
                lamp.color = LampColor;
                lamp.intensity = LampIntensity;
                lamp.range = LampRange;
                lamp.shadows = LightShadows.None;
            }
        }

        private void OnEnable() => Shader.SetGlobalColor(RoomLightId, RoomLight);

        private void OnDisable() => Shader.SetGlobalColor(RoomLightId, Color.clear);
    }
}
