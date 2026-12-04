using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.UI;
using UnityEngine;

namespace OpenworldCrime.Police
{
    /// <summary>
    /// Look of the police on the minimap and the full map while the player is wanted (added by <see cref="PoliceFieldRules"/> next to
    /// the <see cref="PoliceDispatcher"/>; not a Singleton, no Update):
    /// - Officers on foot (crews that got out, street officers who joined the chase): a solid red circle with a dark rim.
    /// - Police cars with their crew: a larger red circle whose rim flashes blue, so a car reads apart from the officers around it.
    /// The units keep showing and hiding their own <see cref="MapBlip"/> by state (shown while chasing / searching / climbing out,
    /// hidden for returning, dead, wrecked, pooled and ambient units); this restyles those blips (their Inspector fields are private,
    /// so <see cref="PoliceUnitFields"/> sets them on the live instances) and keeps every police blip hidden while the player is not
    /// wanted, including officers walking back to their car to board it, which their own rules put on the map.
    /// The blips are drawn by <see cref="MapBlipOverlay"/>: on the minimap inside the map content, under the player arrow; on the full
    /// map the overlay adds them above the player arrow, so the police icons are moved just under it there (the police gather round
    /// the player and would hide him).
    /// </summary>
    [DisallowMultipleComponent]
    public class PoliceMapMarkers : MonoBehaviour
    {
        [Header("Officers")]
        [SerializeField] private Color officerColour = new Color(0.95f, 0.1f, 0.08f, 1f);
        [SerializeField] private Color officerRim = new Color(0.07f, 0.05f, 0.05f, 0.95f);
        [Tooltip("Diameter in minimap pixels (the full map draws blips a bit larger).")]
        [SerializeField, Min(4f)] private float officerSize = 17f;

        [Header("Police Cars")]
        [SerializeField] private Color carColour = new Color(0.95f, 0.1f, 0.08f, 1f);
        [SerializeField] private Color carRim = new Color(0.07f, 0.05f, 0.05f, 0.95f);
        [Tooltip("The car's rim alternates with this colour (light bar); the red fill stays.")]
        [SerializeField] private Color carRimFlash = new Color(0.2f, 0.5f, 1f, 1f);
        [SerializeField, Min(0.05f)] private float carFlashInterval = 0.35f;
        [SerializeField, Min(4f)] private float carSize = 22f;

        [Header("Full Map")]
        [Tooltip("Path of the full map image under the GameMapUI object (where MapBlipOverlay puts the full-map icons).")]
        [SerializeField] private string fullMapPath = "Game HUD/Full Map/Map Viewport/Map";
        [Tooltip("Name of the full map's player arrow under that image.")]
        [SerializeField] private string fullMapPlayerName = "Player";

        private const int FillTextureSize = 64;
        // MapBlipOverlay names its icons "Blip " + the blip's object name; the police units are named after their prefabs.
        private const string PoliceIconPrefix = "Blip Police";

        private enum Kind { None, Officer, Car }

        private readonly Dictionary<MapBlip, Kind> kinds = new Dictionary<MapBlip, Kind>();
        private readonly HashSet<MapBlip> styled = new HashSet<MapBlip>();
        private readonly List<Transform> iconsAbovePlayer = new List<Transform>();
        private Texture2D fillTexture;
        private Sprite fillSprite;
        private Transform fullMap;
        private Transform fullMapPlayer;
        private bool settleQueued;
        private bool fullMapMissingReported;

        /// <summary>Police blips currently registered on the map (QA counter).</summary>
        public int VisibleMarkers
        {
            get
            {
                int count = 0;
                IReadOnlyList<MapBlip> blips = MapBlip.Active;
                for (int i = 0; i < blips.Count; i++) if (KindOf(blips[i]) != Kind.None) count++;
                return count;
            }
        }

        private void Awake()
        {
            fillTexture = CreateDiscTexture(FillTextureSize);
            fillSprite = Sprite.Create(fillTexture, new Rect(0f, 0f, FillTextureSize, FillTextureSize), new Vector2(0.5f, 0.5f), 100f);
            fillSprite.name = "Police Marker Fill";
        }

        private void OnEnable()
        {
            MapBlip.OnBlipAdded += HandleBlipAdded;
            WantedManager.OnWantedChanged += HandleWantedChanged;
        }

        private void OnDisable()
        {
            MapBlip.OnBlipAdded -= HandleBlipAdded;
            WantedManager.OnWantedChanged -= HandleWantedChanged;
            settleQueued = false; // its coroutine stopped with the component
        }

        private void Start()
        {
            // The dispatcher fills its pools in Awake: restyle them now, so most blips appear in the police look straight away.
            // (Officers the pool adds later are restyled as their blip first registers.) A one-off search at scene start.
            PoliceOfficerUnit[] officers = FindObjectsByType<PoliceOfficerUnit>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < officers.Length; i++) Style(PoliceUnitFields.Get<MapBlip>(officers[i], "mapBlip"), Kind.Officer);
            PoliceCarUnit[] cars = FindObjectsByType<PoliceCarUnit>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < cars.Length; i++) Style(PoliceUnitFields.Get<MapBlip>(cars[i], "mapBlip"), Kind.Car);
        }

        private void OnDestroy()
        {
            if (fillSprite != null) Destroy(fillSprite);
            if (fillTexture != null) Destroy(fillTexture);
        }

        private void HandleBlipAdded(MapBlip blip)
        {
            Kind kind = KindOf(blip);
            if (kind == Kind.None) return;
            if (!styled.Contains(blip)) Style(blip, kind);
            // Not switched off here, inside the blip's own OnEnable, and the overlay may create the icons after this handler
            // (subscription order): both are settled a frame later.
            if (!settleQueued && isActiveAndEnabled)
            {
                settleQueued = true;
                StartCoroutine(SettleNextFrame());
            }
        }

        // Wanted level gone: every police marker goes at once (the units hide theirs as they turn back, but not all of them do).
        private void HandleWantedChanged(int stars, WantedState state)
        {
            if (stars == 0) HidePoliceBlips();
        }

        private IEnumerator SettleNextFrame()
        {
            yield return null;
            settleQueued = false;
            // Not wanted: a unit put its blip back on the map (crews walking back to board their car do).
            if (!WantedManager.IsPlayerWanted) HidePoliceBlips();
            else KeepFullMapPlayerOnTop();
        }

        private void HidePoliceBlips()
        {
            IReadOnlyList<MapBlip> blips = MapBlip.Active;
            for (int i = blips.Count - 1; i >= 0; i--)
            {
                MapBlip blip = blips[i];
                if (KindOf(blip) != Kind.None) blip.enabled = false;
            }
        }

        private void KeepFullMapPlayerOnTop()
        {
            if (!FindFullMap()) return;
            iconsAbovePlayer.Clear();
            for (int i = fullMapPlayer.GetSiblingIndex() + 1; i < fullMap.childCount; i++)
            {
                Transform child = fullMap.GetChild(i);
                if (child.name.StartsWith(PoliceIconPrefix, System.StringComparison.Ordinal)) iconsAbovePlayer.Add(child);
            }
            for (int i = 0; i < iconsAbovePlayer.Count; i++) iconsAbovePlayer[i].SetSiblingIndex(fullMapPlayer.GetSiblingIndex());
            iconsAbovePlayer.Clear();
        }

        private bool FindFullMap()
        {
            if (fullMapPlayer != null) return true;
            GameMapUI map = GameMapUI.Instance;
            fullMap = map != null ? map.transform.Find(fullMapPath) : null;
            fullMapPlayer = fullMap != null ? fullMap.Find(fullMapPlayerName) : null;
            if (fullMapPlayer != null) return true;
            if (!fullMapMissingReported && map != null)
            {
                fullMapMissingReported = true;
                Debug.LogWarning($"[{nameof(PoliceMapMarkers)}] Full map player arrow not found at '{fullMapPath}/{fullMapPlayerName}'; " +
                                 "police icons may cover it on the full map.", this);
            }
            return false;
        }

        private Kind KindOf(MapBlip blip)
        {
            if (blip == null) return Kind.None;
            if (kinds.TryGetValue(blip, out Kind kind)) return kind;
            kind = blip.GetComponentInParent<PoliceCarUnit>(true) != null ? Kind.Car
                 : blip.GetComponentInParent<PoliceOfficerUnit>(true) != null ? Kind.Officer
                 : Kind.None;
            kinds[blip] = kind;
            return kind;
        }

        // The overlay draws the background disc full size and the icon inset by 14%: background = rim, icon = red fill.
        private void Style(MapBlip blip, Kind kind)
        {
            if (blip == null || !styled.Add(blip)) return;
            kinds[blip] = kind;
            bool car = kind == Kind.Car;
            PoliceUnitFields.Set(blip, "icon", fillSprite);
            PoliceUnitFields.Set(blip, "size", car ? carSize : officerSize);
            PoliceUnitFields.Set(blip, "tracksMovement", true);
            PoliceUnitFields.Set(blip, "flashes", car);
            if (car)
            {
                PoliceUnitFields.Set(blip, "flashColour", carRimFlash);
                PoliceUnitFields.Set(blip, "flashInterval", carFlashInterval);
            }
            // Redraws a blip that is already on the map (the overlay reads the look when a blip registers).
            blip.SetColours(car ? carColour : officerColour, car ? carRim : officerRim);
        }

        // White anti-aliased disc, tinted by the blip's icon colour.
        private static Texture2D CreateDiscTexture(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Police Marker Fill",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[size * size];
            float centre = (size - 1) * 0.5f;
            float radius = size * 0.5f - 1f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre));
                    byte alpha = (byte)(Mathf.Clamp01(radius - distance + 0.5f) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
