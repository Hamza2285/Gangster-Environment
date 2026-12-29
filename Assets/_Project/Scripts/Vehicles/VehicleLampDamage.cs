using System;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Crashes break a car's lamps one corner at a time (front left / right headlight, rear left / right tail light). Every car
    /// with <see cref="VehicleLights"/> on its Rigidbody object gets this at runtime (drivable RCC cars, iTS traffic, police), so
    /// no prefab needs an edit.
    /// - A hit counts from Min Impact Speed (the speed lost along the contact normal, kerbs and landings scaled down, the same
    ///   measure as the crash sound / dents / debris), on world and vehicle layers only: people bumping into a car never count.
    /// - Each whole lamp breaks with chance = hit chance (light -> hard hit) x nearness of the hit to that lamp, so a light
    ///   front bump sometimes breaks one headlight, a hard one usually both, a corner scrape only that corner's lamp, and lamps
    ///   go one by one over several small hits.
    /// - Showing it is <see cref="VehicleLights"/>' job (<see cref="VehicleLights.BreakLamps"/>); here only the glass burst and
    ///   its sound (one pooled effect per broken lamp, <see cref="VehicleEffectPool"/>).
    /// - Pooling / respawn: VehicleLights makes the lamps whole again when the car is disabled. A traffic car that is taken over
    ///   hands its broken lamps to the drivable car replacing it.
    /// Costs nothing per frame: one OnCollisionEnter (like the crash sound and the health) with an early out on slow contacts.
    /// </summary>
    [DisallowMultipleComponent]
    public class VehicleLampDamage : MonoBehaviour
    {
        private const int CornerCount = 4;
        private static readonly VehicleLampCorner[] Corners =
            { VehicleLampCorner.FrontLeft, VehicleLampCorner.FrontRight, VehicleLampCorner.RearLeft, VehicleLampCorner.RearRight };
        private static readonly ContactPoint[] contactBuffer = new ContactPoint[8];

        [Tooltip("Empty = the lights' settings (the shared Resources/VehicleLampDamageSettings).")]
        [SerializeField] private VehicleLampDamageSettings settings;
        [SerializeField] private VehicleLights lights;

        /// <summary>
        /// Raised for every hit strong enough to count, on any car (args: car, impact speed m/s, corners broken by it - may be None).
        /// Analytics / debugging; nothing in the game needs it.
        /// </summary>
        public static event Action<VehicleLampDamage, float, VehicleLampCorner> OnAnyLampHit;
        private static bool warnedMissing;

        private readonly Vector3[] cornerPositions = new Vector3[CornerCount];
        private bool cornersPlaced;
        private VehicleHealth health;
        private TrafficVehicleAdapter trafficAdapter;
        private RCC_CarControllerV3 rcc;
        private float lastHitTime = -100f;
        private float lastHitSpeed;
        private bool valid;

        /// <summary>The car's lights.</summary>
        public VehicleLights Lights => lights;

        private void Awake()
        {
            if (lights == null) lights = GetComponent<VehicleLights>();
            if (settings == null && lights != null) settings = lights.LampDamageSettings;
            valid = lights != null && settings != null;
            if (!valid)
            {
                if (!warnedMissing) Debug.LogWarning($"[{nameof(VehicleLampDamage)}] '{name}': no VehicleLights or no VehicleLampDamageSettings " +
                                 $"(Resources/{VehicleLampDamageSettings.ResourceName}). Its lamps never break.", this);
                warnedMissing = true;
                enabled = false;
                return;
            }
            health = GetComponent<VehicleHealth>();
            trafficAdapter = GetComponent<TrafficVehicleAdapter>();
            rcc = GetComponent<RCC_CarControllerV3>();
            VehicleEffectPool.Prewarm(settings.ShardEffect, settings.PrewarmCount);
        }

        private void OnEnable()
        {
            if (!valid) return;
            lastHitTime = -100f;
            lastHitSpeed = 0f;
            if (trafficAdapter != null) TrafficVehicleAdapter.OnTakenOver += HandleTakenOver;
        }

        private void OnDisable()
        {
            if (trafficAdapter != null) TrafficVehicleAdapter.OnTakenOver -= HandleTakenOver;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!valid || !enabled || collision.contactCount == 0 || lights.BrokenLamps == VehicleLampCorner.All) return;
            // The hit collider's own layer (a traffic car's root is on "Traffic AI", its body collider on "Vehicle").
            if ((settings.ImpactLayers.value & (1 << collision.collider.gameObject.layer)) == 0) return;
            if (health != null && health.IsDestroyed) return;

            float speed = VehicleCollisionAudio.GetImpactSpeed(collision, transform.up, settings.VerticalContactScale);
            if (speed < settings.MinImpactSpeed) return;
            if (Time.time - lastHitTime < settings.HitCooldown && speed < lastHitSpeed * 1.5f) return;
            lastHitTime = Time.time;
            lastHitSpeed = speed;

            int count = collision.GetContacts(contactBuffer);
            if (count <= 0) return;
            Vector3 point = Vector3.zero;
            for (int i = 0; i < count; i++) point += contactBuffer[i].point;
            point /= count;

            VehicleLampCorner broken = Hit(transform.InverseTransformPoint(point), speed);
            OnAnyLampHit?.Invoke(this, speed, broken);
        }

        /// <summary>
        /// Rolls the lamps for a hit at a car-local point with the given impact speed (m/s) and breaks the unlucky ones, with
        /// their glass bursts. Returns the corners that broke. Public so scripted crashes can use the same rules.
        /// </summary>
        public VehicleLampCorner Hit(Vector3 localPoint, float impactSpeed)
        {
            if (!valid || impactSpeed < settings.MinImpactSpeed) return VehicleLampCorner.None;
            PlaceCorners();
            float strength = Mathf.InverseLerp(settings.MinImpactSpeed, settings.HardImpactSpeed, impactSpeed);
            float chance = Mathf.Lerp(settings.LightHitChance, settings.HardHitChance, strength);
            VehicleLampCorner hit = VehicleLampCorner.None;
            for (int i = 0; i < CornerCount; i++)
            {
                if ((lights.BrokenLamps & Corners[i]) != 0) continue;
                Vector3 offset = cornerPositions[i] - localPoint;
                offset.y *= 0.5f; // bumper-height contacts still reach the lamps above them
                float nearness = 1f - Mathf.Clamp01((offset.magnitude - settings.LampInnerRadius) / settings.LampReach);
                if (nearness > 0f && UnityEngine.Random.value < chance * nearness) hit |= Corners[i];
            }
            VehicleLampCorner broken = lights.BreakLamps(hit);
            if (broken != VehicleLampCorner.None) PlayBreak(broken, strength, !RccPlaysCrash(impactSpeed));
            return broken;
        }

        // RCC's weakest hit that still plays its crash sound (its Minimum Collision Force, m/s).
        private const float RccCrashSoundSpeed = 5f;

        // An RCC car with damage on plays its own crash sound for this hit (driven or parked: Unity sends collisions to a
        // disabled controller too), so the lamp burst stays silent and the two do not stack. Cars without RCC damage
        // (iTS traffic) have no crash sound of their own: the burst plays it.
        private bool RccPlaysCrash(float impactSpeed) =>
            rcc != null && rcc.useDamage && impactSpeed >= RccCrashSoundSpeed;

        // One glass burst per broken lamp, the crash sound once (only when the car's controller does not already play it).
        private void PlayBreak(VehicleLampCorner broken, float strength, bool withSound)
        {
            bool soundPlayed = !withSound;
            for (int i = 0; i < CornerCount; i++)
            {
                if ((broken & Corners[i]) == 0) continue;
                Vector3 position = transform.TransformPoint(cornerPositions[i]);
                PooledVehicleEffect effect = VehicleEffectPool.Spawn(settings.ShardEffect, position, settings.MaxShardEffects);
                if (effect == null) continue;
                // Out of the lamp (forward for headlights, back for tail lights) and a little up and outward.
                Vector3 outward = transform.forward * (i < 2 ? 1f : -1f) + transform.right * (i % 2 == 0 ? -0.35f : 0.35f) + Vector3.up * 0.3f;
                effect.transform.rotation = Quaternion.LookRotation(outward);
                if (effect.TryGetComponent(out VehicleHitDebrisBurst burst)) burst.Play(strength);
                if (!soundPlayed)
                {
                    effect.PlayOneShot(settings.PickGlassClip(), Mathf.Lerp(0.5f, 1f, strength));   // harder hits are louder
                    soundPlayed = true;
                }
                effect.ReleaseAfter(settings.ShardLifetime);
            }
        }

        // Lamp corners in car-local space, placed once per car on its first hit: the headlight centres of the fake beams when the
        // car has them (exact for the new models), else from the lamp geometry; rear corners from the rear lamp geometry.
        // Symmetric about the car's centre line (single-sided lamp meshes still give two corners).
        private void PlaceCorners()
        {
            if (cornersPlaced) return;
            cornersPlaced = true;
            Bounds front = default, rear = default, combined = default;
            bool hasFront = false, hasRear = false, hasCombined = false;
            Matrix4x4 toCar = transform.worldToLocalMatrix;
            var slots = lights.Slots;
            for (int i = 0; i < slots.Count; i++)
            {
                Mesh mesh = VehicleLights.SharedMeshOf(slots[i].renderer);
                if (mesh == null) continue;
                Bounds b = TransformBounds(toCar * slots[i].renderer.transform.localToWorldMatrix,
                    mesh.GetSubMesh(Mathf.Min(slots[i].materialIndex, mesh.subMeshCount - 1)).bounds);
                switch (slots[i].role)
                {
                    case VehicleLightRole.Headlight: Encapsulate(ref front, ref hasFront, b); break;
                    case VehicleLightRole.Combined: Encapsulate(ref combined, ref hasCombined, b); break;
                    default: Encapsulate(ref rear, ref hasRear, b); break;
                }
            }
            if (!hasCombined) combined = new Bounds(new Vector3(0f, 0.8f, 0f), new Vector3(1.8f, 1.3f, 4.6f));
            if (!hasFront) front = combined;
            if (!hasRear) rear = combined;

            float spread = settings.LampSpread;
            Vector3 frontLamp = new Vector3(HalfWidth(front) * spread, hasFront ? front.center.y : Mathf.Clamp(combined.min.y + combined.size.y * 0.4f, 0.5f, 0.9f), front.max.z - 0.05f);
            if (TryGetComponent(out VehicleHeadlightBeams beams) && beams.TryGetLampCentres(out Vector3 left, out Vector3 right))
                frontLamp = new Vector3(Mathf.Max(Mathf.Abs(left.x), Mathf.Abs(right.x)), (left.y + right.y) * 0.5f, Mathf.Max(left.z, right.z));
            Vector3 rearLamp = new Vector3(HalfWidth(rear) * spread, hasRear ? rear.center.y : frontLamp.y, rear.min.z + 0.05f);

            cornerPositions[0] = new Vector3(-frontLamp.x, frontLamp.y, frontLamp.z);
            cornerPositions[1] = frontLamp;
            cornerPositions[2] = new Vector3(-rearLamp.x, rearLamp.y, rearLamp.z);
            cornerPositions[3] = rearLamp;
        }

        private static float HalfWidth(Bounds b) => Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x));

        private static void Encapsulate(ref Bounds total, ref bool has, Bounds b)
        {
            if (has) total.Encapsulate(b);
            else total = b;
            has = true;
        }

        private static Bounds TransformBounds(Matrix4x4 m, Bounds b)
        {
            var result = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int k = 0; k < 8; k++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f));
                result.Encapsulate(m.MultiplyPoint3x4(corner));
            }
            return result;
        }

        // The drivable twin of a taken-over traffic car keeps its broken lamps (no second burst).
        private void HandleTakenOver(TrafficVehicleAdapter traffic, RCCVehicleAdapter drivable)
        {
            if (traffic != trafficAdapter || drivable == null || lights.BrokenLamps == VehicleLampCorner.None) return;
            if (drivable.TryGetComponent(out VehicleLights target) && target != lights) target.BreakLamps(lights.BrokenLamps);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnAnyLampHit = null;
            warnedMissing = false;
        }
    }
}
