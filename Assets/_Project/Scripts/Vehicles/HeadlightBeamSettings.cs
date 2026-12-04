using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Shape, distances and budget of the fake headlights (<see cref="VehicleHeadlightBeams"/>) and the tuning of the player car's
    /// real-time headlight spot. Configuration only, never changed at runtime. The look (colours, intensities, softness) is on
    /// the material (shader OpenworldCrime/Vehicles/Headlight Beam). Cars without their own reference use the copy in
    /// Resources (<see cref="ResourceName"/>), so the older car prefabs need no edit.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Vehicles/Headlight Beam Settings", fileName = "HeadlightBeamSettings")]
    public class HeadlightBeamSettings : ScriptableObject
    {
        /// <summary>Resources path of the shared settings.</summary>
        public const string ResourceName = "HeadlightBeamSettings";

        [Header("Material")]
        [Tooltip("One material for every car (shader OpenworldCrime/Vehicles/Headlight Beam).")]
        [SerializeField] private Material material;

        [Header("Beam")]
        [SerializeField, Min(1f)] private float beamLength = 9f;
        [SerializeField, Min(0.01f)] private float beamStartRadius = 0.1f;
        [SerializeField, Min(0.1f)] private float beamEndRadius = 1.6f;
        [Tooltip("Degrees the beams point down.")]
        [SerializeField, Range(0f, 10f)] private float beamDownTilt = 2.5f;
        [Tooltip("Degrees each beam turns outward.")]
        [SerializeField, Range(0f, 10f)] private float beamOutwardYaw = 2f;
        [Tooltip("Sides of each cone (2 triangles per side).")]
        [SerializeField, Range(6, 16)] private int beamSides = 10;

        [Header("Road Pool")]
        [Tooltip("Metres in front of the lamps where the pool starts.")]
        [SerializeField, Min(0f)] private float poolStart = 0.3f;
        [SerializeField, Min(1f)] private float poolLength = 13f;
        [Tooltip("Width at the far end (it narrows toward the car in the shader).")]
        [SerializeField, Min(0.5f)] private float poolWidth = 5.5f;
        [Tooltip("Height above the ground (the shader also lifts it toward the camera).")]
        [SerializeField, Min(0f)] private float poolHeight = 0.03f;

        [Header("Lamp Glow")]
        [Tooltip("Metres in front of the lamp centre (keeps it out of the lens geometry).")]
        [SerializeField, Min(0f)] private float glowForward = 0.05f;

        [Header("Distance And Budget")]
        [Tooltip("Beams and the road pool show within this distance (m) of the camera; beyond it only the lamp glows (fades out over the last 30%).")]
        [SerializeField, Min(5f)] private float beamDistance = 55f;
        [Tooltip("Lamp glows show within this distance (m) of the camera (fades out over the last 25%).")]
        [SerializeField, Min(10f)] private float glowDistance = 170f;
        [Tooltip("Most cars that show beams and pools at once (overdraw cap). Cars on screen and nearest win the slots.")]
        [SerializeField, Range(1, 40)] private int maxBeamCars = 10;
        [Tooltip("Seconds between distance checks per car.")]
        [SerializeField, Range(0.05f, 1f)] private float checkInterval = 0.25f;

        [Header("Auto Lamp Placement (cars without custom lamps)")]
        [Tooltip("Lamp centres sit at this share of the headlight geometry's half width.")]
        [SerializeField, Range(0.3f, 1f)] private float lampSpread = 0.78f;
        [Tooltip("For one combined lamp material (lamp area unknown): share of the body's half width.")]
        [SerializeField, Range(0.3f, 1f)] private float combinedLampSpread = 0.72f;
        [Tooltip("For one combined lamp material: lamp height as a share of the body height, clamped to Combined Height Range.")]
        [SerializeField, Range(0.1f, 0.8f)] private float combinedLampHeight = 0.4f;
        [SerializeField] private Vector2 combinedHeightRange = new Vector2(0.5f, 0.9f);

        [Header("Player Car Real-time Spot")]
        [Tooltip("Retune the HeadlightSpot of the player's car (the only real-time headlight) with the values below.")]
        [SerializeField] private bool tuneRealtimeSpot = true;
        [SerializeField, Min(1f)] private float spotRange = 40f;
        [SerializeField, Range(10f, 120f)] private float spotAngle = 74f;
        [Tooltip("Inner cone angle: small against Spot Angle gives a soft edge instead of a hard circle.")]
        [SerializeField, Range(1f, 120f)] private float spotInnerAngle = 24f;
        [SerializeField, Min(0f)] private float spotIntensity = 6.5f;
        [SerializeField] private Color spotColor = new Color(1f, 0.95f, 0.86f);
        [Tooltip("Degrees the spot points down.")]
        [SerializeField, Range(0f, 15f)] private float spotDownTilt = 5f;

        public Material Material => material;
        public float BeamLength => beamLength;
        public float BeamStartRadius => beamStartRadius;
        public float BeamEndRadius => beamEndRadius;
        public float BeamDownTilt => beamDownTilt;
        public float BeamOutwardYaw => beamOutwardYaw;
        public int BeamSides => beamSides;
        public float PoolStart => poolStart;
        public float PoolLength => poolLength;
        public float PoolWidth => poolWidth;
        public float PoolHeight => poolHeight;
        public float GlowForward => glowForward;
        public float BeamDistance => beamDistance;
        public float GlowDistance => Mathf.Max(glowDistance, beamDistance);
        public int MaxBeamCars => maxBeamCars;
        public float CheckInterval => checkInterval;
        public float LampSpread => lampSpread;
        public float CombinedLampSpread => combinedLampSpread;
        public float CombinedLampHeight => combinedLampHeight;
        public Vector2 CombinedHeightRange => combinedHeightRange;
        public bool TuneRealtimeSpot => tuneRealtimeSpot;

        private static readonly int FadeId = Shader.PropertyToID("_HeadlightBeamFade");

        /// <summary>Hands the distance fades to the shader (global, so no material asset is changed).</summary>
        public void ApplyShaderGlobals()
        {
            Shader.SetGlobalVector(FadeId, new Vector4(beamDistance * 0.7f, beamDistance, GlowDistance * 0.75f, GlowDistance));
        }

        /// <summary>Applies the real-time spot tuning to a headlight spot (a scene instance, never an asset).</summary>
        public void TuneSpot(Light spot)
        {
            if (!tuneRealtimeSpot || spot == null || spot.type != LightType.Spot) return;
            spot.range = spotRange;
            spot.spotAngle = spotAngle;
            spot.innerSpotAngle = Mathf.Min(spotInnerAngle, spotAngle - 1f);
            spot.intensity = spotIntensity;
            spot.color = spotColor;
            spot.shadows = LightShadows.None;
            Vector3 euler = spot.transform.localEulerAngles;
            spot.transform.localRotation = Quaternion.Euler(spotDownTilt, euler.y, euler.z);
        }
    }
}
