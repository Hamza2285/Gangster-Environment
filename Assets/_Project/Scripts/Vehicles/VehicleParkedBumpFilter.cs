using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Stops a character who walks or runs into a still RCC car from "crashing" it. RCC treats every contact above its fixed
    /// 5 m/s relative speed as a crash (crash sound, mesh dent, wheel damage) whoever moved, so a sprinting player banging into a
    /// parked car played a crash. While this car is slower than Moving Speed the character layers are taken out of RCC's
    /// damage filter; once it moves they are put back, so running someone over (or a moving car hitting anything) is unchanged.
    /// - Decided in FixedUpdate, before the physics step whose collisions RCC reacts to, from the car's own velocity before
    ///   the hit (the solver has already changed it by OnCollisionEnter).
    /// - Only the character bits are touched; whatever else the filter holds stays as authored, and the original filter is
    ///   restored when this component is disabled.
    /// It also turns RCC's wheel damage off (see Rcc Wheel Damage): hits must not leave the car steering by itself.
    /// Added at runtime by RCCVehicleAdapter (like the other contact helpers), so every drivable RCC car and bike has it.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleParkedBumpFilter : MonoBehaviour
    {
        [Tooltip("Layers of characters on foot (player, enemies / pedestrians, ragdoll body parts).")]
        [SerializeField] private LayerMask characterLayers = (1 << 9) | (1 << 10) | (1 << 15);
        [Tooltip("From this speed (km/h) the car counts as moving: its hits on characters crash as usual.")]
        [SerializeField, Min(0f)] private float movingSpeedKmh = 8f;
        [Tooltip("RCC's wheel damage: every hit near a wheel adds a random, lasting toe angle to it, which RCC adds to the wheel's " +
                 "steer angle - the car then steered itself after crashes (1-4 deg/s with the steering centred, more with every hit). " +
                 "Off: the car goes where it is steered after a hit. Body dents, crash sounds and health are unaffected.")]
        [SerializeField] private bool rccWheelDamage = false;

        private RCC_CarControllerV3 rcc;
        private Rigidbody body;
        private int originalFilter;
        private bool parkedApplied;
        private bool valid;

        private void Awake()
        {
            rcc = GetComponent<RCC_CarControllerV3>();
            body = GetComponent<Rigidbody>();
            valid = rcc != null && body != null;
            if (!valid) Debug.LogWarning($"[{nameof(VehicleParkedBumpFilter)}] '{name}' has no RCC_CarControllerV3; nothing to filter.", this);
            else if (!rccWheelDamage) rcc.useWheelDamage = false;
        }

        private void OnEnable()
        {
            if (!valid) return;
            originalFilter = rcc.damageFilter.value;
            parkedApplied = false;
            UpdateFilter();
        }

        private void OnDisable()
        {
            if (!valid) return;
            rcc.damageFilter = originalFilter;
            parkedApplied = false;
        }

        private void FixedUpdate()
        {
            if (valid) UpdateFilter();
        }

        private void UpdateFilter()
        {
            float limit = movingSpeedKmh / 3.6f;
            bool parked = body.isKinematic || body.linearVelocity.sqrMagnitude < limit * limit;
            if (parked == parkedApplied) return;
            parkedApplied = parked;
            rcc.damageFilter = parked ? originalFilter & ~characterLayers.value : originalFilter;
        }
    }
}
