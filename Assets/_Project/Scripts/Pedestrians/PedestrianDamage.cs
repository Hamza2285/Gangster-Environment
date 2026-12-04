using System;
using System.Collections.Generic;
using System.Collections;
using Invector;
using Invector.vCharacterController;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Pedestrians
{
    /// <summary>
    /// Gives a pooled street pedestrian the same hit system as the enemy dummies:
    /// - Health and damage are Invector's (vCharacter on the root, vDamageReceiver on every ragdoll bone, vHitDamageParticle),
    ///   so the player's guns damage pedestrians exactly like enemies (headshot multiplier on the head bone).
    /// - Vehicle hits arrive through <see cref="IVehicleImpactReceiver"/> (sent by <see cref="VehicleCharacterImpact"/> on every
    ///   car) and are scaled by impact speed like EnemyVehicleImpact: slow bumps hurt a little, faster hits knock the pedestrian
    ///   down as a ragdoll thrown ahead of the car (legs swept, upper body tumbling back), survivors get back up.
    /// - Death switches to the ragdoll and pushes the hit limb with the killing damage, like EnemyDummy. A bullet that does not kill
    ///   knocks the pedestrian down along the shot (Shot Reaction), so the first hit always shows; the survivor gets up and runs.
    /// - Smooth car hits: the vehicle that knocks the body down ignores the fresh limbs for a moment (no depenetration launch, the
    ///   car keeps its momentum), the throw and lift are clamped, the flight is damped like the enemies' (EnemyVehicleImpact), and a
    ///   car touching a body already on the ground only carries it up to a share of its own speed (never adds up per contact).
    /// The walker reacts to <see cref="OnKnockedDown"/> / <see cref="OnRecovered"/> / <see cref="OnDied"/> (leaves its lane or the
    /// panic NavMesh) and calls <see cref="ResetForReuse"/> when the spawner recycles it.
    /// No Update: everything is event driven; coroutines only run while knocked down.
    /// </summary>
    [DisallowMultipleComponent]
    public class PedestrianDamage : MonoBehaviour, IVehicleImpactReceiver
    {
        [Header("References")]
        [SerializeField] private vCharacter character;
        [SerializeField] private PedestrianRagdoll ragdoll;
        [Tooltip("Root capsule used while alive (blocks the player and cars). Disabled while ragdolled.")]
        [SerializeField] private Collider aliveCollider;

        [Header("Vehicle Impact Speeds (m/s)")]
        [Tooltip("Slower hits are ignored.")]
        [SerializeField, Min(0f)] private float minimumImpactSpeed = 0.6f;
        [Tooltip("From this speed the pedestrian is knocked down (ragdoll). Slower hits only hurt and scare.")]
        [SerializeField, Min(0f)] private float ragdollImpactSpeed = 2.5f;
        [Tooltip("Speed at which damage, lift and time on the ground reach their high-impact values.")]
        [SerializeField, Min(0f)] private float highImpactSpeed = 12f;

        [Header("Vehicle Damage")]
        [Tooltip("Damage per m/s of impact speed for light bumps.")]
        [SerializeField, Min(0f)] private float lightDamagePerSpeed = 1f;
        [Tooltip("Damage per m/s of impact speed for knock-downs (ramped up to x High Impact Damage Multiplier).")]
        [SerializeField, Min(0f)] private float damageMultiplier = 5f;
        [SerializeField, Min(1f)] private float highImpactDamageMultiplier = 1.5f;

        [Header("Vehicle Throw")]
        [Tooltip("Throw velocity as a fraction of the car's impact velocity at High Impact Speed.")]
        [SerializeField, Min(0f)] private float ragdollForceMultiplier = 0.8f;
        [Tooltip("Same fraction at Ragdoll Impact Speed (below 1 the lifted body rolls onto the hood).")]
        [SerializeField, Min(0f)] private float lowSpeedForceMultiplier = 0.65f;
        [SerializeField, Min(0f)] private float maxThrowSpeed = 9f;
        [Tooltip("Upward velocity per m/s of impact speed.")]
        [SerializeField, Min(0f)] private float liftPerSpeed = 0.16f;
        [SerializeField, Min(0f)] private float minimumLift = 1.2f;
        [Tooltip("Upper limit (m/s) of the upward throw velocity, so fast hits roll the body over the hood instead of launching it.")]
        [SerializeField, Min(0f)] private float maxLift = 3.5f;
        [Tooltip("Share of the throw kept by body parts high above the hips (head, arms).")]
        [SerializeField, Range(0f, 1f)] private float upperBodyVelocityFactor = 0.7f;
        [Tooltip("Share of the throw given to the legs (the bumper sweeps them).")]
        [SerializeField, Range(0f, 2f)] private float legVelocityFactor = 1.1f;
        [SerializeField, Min(0.1f)] private float upperBodyFalloffDistance = 0.8f;
        [Tooltip("Tumble (rad/s) per m/s of impact speed.")]
        [SerializeField, Min(0f)] private float tumblePerSpeed = 0.25f;
        [SerializeField, Min(0f)] private float maxTumble = 4f;

        [Header("Flight Damping")]
        [Tooltip("Linear damping on the ragdoll right after a vehicle knock-down (air and ground friction feel; stops fast hits sending the body far).")]
        [SerializeField, Min(0f)] private float knockDownLinearDamping = 0.8f;
        [SerializeField, Min(0f)] private float knockDownAngularDamping = 1.5f;
        [Tooltip("Seconds the extra damping lasts before the ragdoll's own values are restored.")]
        [SerializeField, Min(0f)] private float knockDownDampingDuration = 2.5f;

        [Header("Body On The Ground")]
        [Tooltip("A car touching a body that is already down carries it along at most at this share of the car's speed.")]
        [SerializeField, Range(0f, 1f)] private float groundShoveSpeedShare = 0.4f;

        [Header("Head Shots")]
        [Tooltip("Bullets hitting this high (m above the feet) count as head shots.")]
        [SerializeField, Min(0f)] private float headShotHeight = 1.45f;
        [SerializeField, Min(1f)] private float headShotMultiplier = 2f;

        [Header("Shot Reaction")]
        [Tooltip("A bullet that does not kill knocks the pedestrian down (the body falls along the shot), so every hit shows at " +
                 "once; the survivor gets back up after Shot Ground Time and runs. Off: a shot survivor only runs away.")]
        [SerializeField] private bool knockDownWhenShot = true;
        [Tooltip("vDamage.damageType of bullets (Invector's vProjectileControl on the player's bullet prefab).")]
        [SerializeField] private string shotDamageType = "Projectile";
        [Tooltip("Speed (m/s) the body is pushed along the shot.")]
        [SerializeField, Min(0f)] private float shotPushSpeed = 1.2f;
        [Tooltip("Topple rate (rad/s) of the body around the hips, top falling along the shot.")]
        [SerializeField, Min(0f)] private float shotTopple = 3f;
        [Tooltip("Minimum seconds a shot survivor stays on the ground.")]
        [SerializeField, Min(0f)] private float shotGroundTime = 2f;

        [Header("Melee Reaction")]
        [Tooltip("Layers of the attackers' melee hitboxes (Invector puts them on Ignore Raycast). The solid root capsule ignores " +
                 "them, so a fist lands on the tagged hitboxes instead of bouncing off the body (Invector's recoil).")]
        [SerializeField] private LayerMask meleeHitboxLayers = 1 << 2;
        [Tooltip("Punches in a row (within Melee Combo Reset Time) that knock the person down. Earlier ones make him stagger.")]
        [SerializeField, Min(1)] private int meleeHitsToKnockDown = 3;
        [Tooltip("A melee hit at least this strong (a strong attack) counts as heavy: a big stagger, and a knock-down if it is not the first hit.")]
        [SerializeField, Min(0f)] private float heavyMeleeDamage = 18f;
        [Tooltip("A punch also knocks down once health is at or below this share of the maximum.")]
        [SerializeField, Range(0f, 1f)] private float meleeKnockDownHealth = 0.35f;
        [Tooltip("A melee hit at least this strong (the player's running punch) knocks the person down at once.")]
        [SerializeField, Min(0f)] private float knockDownMeleeDamage = 24f;
        [Tooltip("Speed (m/s) the body is thrown along such a strong hit (more than a combo knock-down).")]
        [SerializeField, Min(0f)] private float strongMeleePushSpeed = 3.2f;
        [Tooltip("Seconds without a punch after which the count starts again.")]
        [SerializeField, Min(0.1f)] private float meleeComboResetTime = 6f;
        [Tooltip("One swing touching several hitboxes of the same person within this time counts (and hurts) once.")]
        [SerializeField, Min(0f)] private float meleeMergeWindow = 0.2f;
        [Tooltip("Distance (m) a staggering person is pushed back by a punch.")]
        [SerializeField, Min(0f)] private float meleeStaggerDistance = 0.35f;
        [Tooltip("Speed (m/s) the body is pushed along the punch on a knock-down.")]
        [SerializeField, Min(0f)] private float meleePushSpeed = 1.8f;
        [Tooltip("Topple rate (rad/s) of a punched-down body.")]
        [SerializeField, Min(0f)] private float meleeTopple = 3.5f;
        [Tooltip("Minimum seconds a punched-down person stays on the ground.")]
        [SerializeField, Min(0f)] private float meleeGroundTime = 2.5f;

        [Header("Death Impulse")]
        [Tooltip("Impulse on the hit limb on death, as a multiple of the killing vDamage.force (Invector's bullet also pushes it once).")]
        [SerializeField, Min(0f)] private float deathForceMultiplier = 1f;
        [Tooltip("Impulse used when the killing damage carries no force. Applied along sender -> pedestrian.")]
        [SerializeField, Min(0f)] private float fallbackDeathImpulse = 20f;

        [Header("Recovery")]
        [Tooltip("Minimum seconds a knocked-down survivor stays on the ground.")]
        [SerializeField, Min(0f)] private float minimumGroundTime = 2.5f;
        [Tooltip("Extra ground time reached at High Impact Speed.")]
        [SerializeField, Min(0f)] private float highImpactExtraGroundTime = 1.5f;
        [Tooltip("The body has to be slower than this (m/s) before getting up.")]
        [SerializeField, Min(0f)] private float settledSpeed = 0.25f;
        [Tooltip("Safety limit: get up after this many seconds even if the body keeps moving.")]
        [SerializeField, Min(1f)] private float maxGroundTime = 10f;
        [Tooltip("Seconds during which further vehicle hits are ignored (one reaction per bump).")]
        [SerializeField, Min(0f)] private float hitCooldown = 0.35f;

        /// <summary>Raised when the pedestrian is knocked to the ground (alive). Arg: what hit it.</summary>
        public event Action<Vector3> OnKnockedDown;
        /// <summary>Raised when a knocked-down survivor is back on its feet. Arg: the threat to run from.</summary>
        public event Action<Vector3> OnRecovered;
        /// <summary>Raised once when the pedestrian dies. Arg: where the killing damage came from.</summary>
        public event Action<Vector3> OnDied;
        /// <summary>Any pedestrian (street people, police officers, riders and drivers who came out) died. Arg: who died.</summary>
        public static event Action<PedestrianDamage> OnAnyDied;

        private static readonly List<PedestrianDamage> active = new List<PedestrianDamage>();
        /// <summary>Pedestrians in the street right now (enabled; alive, down or dead), e.g. for the voice barks.</summary>
        public static IReadOnlyList<PedestrianDamage> Active => active;
        /// <summary>Raised when the pedestrian takes damage and survives (e.g. shot or bumped). Arg: damage source position.</summary>
        public event Action<Vector3> OnHurt;
        /// <summary>A punch that does not knock down: the person staggers. Arg: push (world, horizontal, metres).</summary>
        public event Action<Vector3> OnStaggered;
        /// <summary>
        /// A melee hit that did not knock the person down: (push direction, hit number in the combo, heavy). When something
        /// handles it (the hit reaction / brawler) the plain stagger + panic (OnStaggered, OnHurt) is not raised.
        /// </summary>
        public event Action<Vector3, int, bool> OnMeleeHit;
        /// <summary>A melee hit taken on a guard (no damage, no reaction): the attacker's position.</summary>
        public event Action<Vector3> OnMeleeBlocked;
        /// <summary>Asked for each melee hit: true = the hit lands on a guard (set by the brawler while it blocks).</summary>
        public Func<Transform, bool> BlockCheck;
        /// <summary>Asked for each vehicle impact: false = it does nothing to him (set by police officers for their own cars).</summary>
        public Func<VehicleImpact, bool> VehicleImpactFilter;
        /// <summary>
        /// Raised for every damage a living pedestrian takes (any pedestrian, e.g. for crime reporting). Args: the pedestrian, the
        /// Invector damage (sender, type), whether it killed him. Hits on a body that was already dead are not reported.
        /// </summary>
        public static event Action<PedestrianDamage, vDamage, bool> OnAnyDamaged;

        public bool IsDead => character == null || character.isDead;
        /// <summary>Sitting on a bench / ledge (AmbientPopulationManager).</summary>
        public bool IsSeated { get; private set; }
        /// <summary>Remaining health, 0-1.</summary>
        public float HealthFraction => character != null && character.MaxHealth > 0f ? character.currentHealth / character.MaxHealth : 0f;
        public bool IsDown => ragdoll != null && (ragdoll.IsActive || ragdoll.IsFrozen);
        /// <summary>World position of the body (ragdoll hips; they can be thrown away from the root).</summary>
        public Vector3 BodyPosition => ragdoll != null ? ragdoll.HipsPosition : transform.position;

        private vDamage lastDamage;
        private float lastVehicleHitTime = -100f;
        private bool deadBeforeHit;
        private Coroutine recoverRoutine;
        private Vector3 lastThreat;
        private bool dirty;
        private bool valid;
        private Coroutine dampingRoutine;
        private float[] baseLinearDamping = new float[0];
        private float[] baseAngularDamping = new float[0];
        private int meleeHits;
        private float lastMeleeTime = -100f;
        private Transform lastMeleeSender;
        private bool mergedMeleeHit;
        private bool blockedMeleeHit;

        private void Awake()
        {
            // The spawner adds the root capsule at runtime (before this runs: pooled people wake up when first placed).
            if (aliveCollider == null) aliveCollider = GetComponent<CapsuleCollider>();
            valid = character != null && ragdoll != null && aliveCollider != null;
            if (!valid)
            {
                Debug.LogError($"[{nameof(PedestrianDamage)}] Missing vCharacter, PedestrianRagdoll or alive collider on '{name}'. Damage is disabled.", this);
                enabled = false;
                return;
            }
            // vCharacter does not initialise itself (vThirdPersonMotor / AI normally do); caches its animator parameters.
            character.Init();
            aliveCollider.excludeLayers |= meleeHitboxLayers;
            // Subscribed for the whole lifetime (the character is a sibling component and raises nothing while pooled):
            // re-subscribing on every pool spawn / despawn allocated in UnityEvent each time.
            character.onStartReceiveDamage.AddListener(HandleStartDamage);
            character.onReceiveDamage.AddListener(HandleDamage);
            character.onDead.AddListener(HandleDead);
        }

        private void OnDestroy()
        {
            if (!valid || character == null) return;
            character.onStartReceiveDamage.RemoveListener(HandleStartDamage);
            character.onReceiveDamage.RemoveListener(HandleDamage);
            character.onDead.RemoveListener(HandleDead);
        }

        private void OnEnable()
        {
            active.Add(this);
            if (!valid) return;
            IgnoreOwnBones();
        }

        private void OnDisable()
        {
            active.Remove(this);
            if (!valid) return;
            recoverRoutine = null; // coroutines stop with the GameObject
            if (dampingRoutine != null)
            {
                dampingRoutine = null;
                SetFlightDamping(false);
            }
        }

        /// <summary>Full reset for the pool: health, ragdoll, colliders. Cheap when nothing happened to this pedestrian.</summary>
        public void ResetForReuse()
        {
            if (!valid || !dirty) return;
            dirty = false;
            if (recoverRoutine != null) StopCoroutine(recoverRoutine);
            recoverRoutine = null;
            lastDamage = null;
            lastVehicleHitTime = -100f;
            meleeHits = 0;
            blockedMeleeHit = false;
            lastMeleeTime = -100f;
            lastMeleeSender = null;
            if (dampingRoutine != null) StopCoroutine(dampingRoutine);
            dampingRoutine = null;
            SetFlightDamping(false);
            ragdoll.ResetToAnimated();
            character.ResetHealth();
            aliveCollider.enabled = true;
        }

        /// <summary>
        /// Detail level from the spawner's distance check: near the player the bone hitboxes are on (head shots) and a dead body
        /// keeps its physics bodies (cars bump it); farther away one capsule takes the bullets and a settled corpse is frozen
        /// (no physics bodies, see <see cref="PedestrianRagdoll.Freeze"/>).
        /// </summary>
        public void SetHitboxesEnabled(bool near)
        {
            if (!valid) return;
            ragdoll.SetHitboxesEnabled(near);
            if (!IsDead) return;
            if (near) ragdoll.Unfreeze();
            else if (ragdoll.IsSettled) ragdoll.Freeze();
        }

        public void ReceiveVehicleImpact(VehicleImpact impact)
        {
            if (!valid || !isActiveAndEnabled || Time.time - lastVehicleHitTime < hitCooldown) return;
            if (VehicleImpactFilter != null && !VehicleImpactFilter(impact)) return;

            Vector3 flatVelocity = impact.Velocity;
            flatVelocity.y = 0f;
            float speed = flatVelocity.magnitude;
            if (speed < minimumImpactSpeed) return;
            lastVehicleHitTime = Time.time;
            dirty = true;
            lastThreat = impact.Vehicle != null ? impact.Vehicle.position : impact.Point;

            if (IsDead || IsDown)
            {
                // Already on the ground: the car carries the body along (capped), it does not kick it again on every contact.
                ShoveRagdoll(flatVelocity * groundShoveSpeedShare);
                return;
            }

            if (speed < ragdollImpactSpeed)
            {
                character.TakeDamage(CreateDamage(impact, flatVelocity, speed * lightDamagePerSpeed, false));
                return;
            }

            float high = Mathf.InverseLerp(ragdollImpactSpeed, highImpactSpeed, speed);
            float damageValue = speed * damageMultiplier * Mathf.Lerp(1f, highImpactDamageMultiplier, high);
            KnockDown(GetThrowVelocity(flatVelocity, speed, high), GetTumble(flatVelocity, speed),
                      minimumGroundTime + highImpactExtraGroundTime * high);
            // The limbs start where the capsule was, often inside the bumper: the car ignores them for a moment.
            if (impact.Source != null) impact.Source.IgnoreCollidersTemporarily(ragdoll.Colliders);
            // Damage after the knock-down so a lethal hit finds the ragdoll already active (HandleDead keeps it).
            character.TakeDamage(CreateDamage(impact, flatVelocity, damageValue, true));
        }

        /// <summary>
        /// Knocks the pedestrian down from a scripted push (a carjacked driver shoved away from the car): ragdoll thrown with
        /// the given velocity / tumble, back up after groundTime and then running from the threat.
        /// </summary>
        public void KnockDownBy(Vector3 velocity, Vector3 tumble, float groundTime, Vector3 threat)
        {
            if (!valid || IsDead) return;
            dirty = true;
            lastThreat = threat;
            KnockDown(velocity, tumble, groundTime);
        }

        /// <summary>Solid root capsule on or off (off while a carjacked driver is pulled through the car's body).</summary>
        public void SetAliveColliderEnabled(bool on)
        {
            if (valid) aliveCollider.enabled = on;
        }

        /// <summary>A seated person's solid capsule and far hitbox end at the head (height above the root); false restores the standing body.</summary>
        public void SetSeatedBody(bool seated, float height)
        {
            IsSeated = seated;
            if (!valid) return;
            float h = seated ? height : ragdoll.FarHitboxHeight;
            if (aliveCollider is CapsuleCollider capsule)
            {
                capsule.height = h;
                capsule.center = new Vector3(0f, h * 0.5f, 0f);
            }
            ragdoll.SetFarHitboxHeight(h);
        }

        /// <summary>
        /// Caught in an explosion: thrown away from it as a ragdoll and hurt (a body on the ground is only pushed). sender: who caused
        /// the blast (carried on the damage, e.g. for crime reports), may be null.
        /// </summary>
        public void ReceiveExplosion(Vector3 center, float damageValue, float throwSpeed, Transform sender = null)
        {
            if (!valid || !isActiveAndEnabled) return;
            dirty = true;
            lastThreat = center;
            Vector3 away = BodyPosition - center;
            away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : transform.forward;
            if (IsDead || IsDown)
            {
                ShoveRagdoll(away * throwSpeed * groundShoveSpeedShare);
                return;
            }
            KnockDown(away * throwSpeed + Vector3.up * Mathf.Max(minimumLift, throwSpeed * 0.5f), Vector3.Cross(away, Vector3.up) * maxTumble * 0.5f,
                      minimumGroundTime + highImpactExtraGroundTime);
            character.TakeDamage(new vDamage
            {
                damageValue = Mathf.Round(damageValue),
                sender = sender,
                hitPosition = center,
                damageType = "Explosion",
                ignoreDefense = true,
                activeRagdoll = false, // the ragdoll is driven here, not through Invector's onActiveRagdoll
                hitReaction = false
            });
        }

        /// <summary>
        /// A melee strike resolved by the attacker (the player's running punch: by distance / angle, not by a fist hitbox). Goes
        /// through Invector's damage like any punch (crime reports, health, block check); strong enough, it knocks down.
        /// </summary>
        public void ReceiveMeleeStrike(Transform sender, float damageValue, Vector3 hitPoint)
        {
            if (!valid || !isActiveAndEnabled || IsDead) return;
            Vector3 direction = sender != null ? transform.position - sender.position : -transform.forward;
            direction.y = 0f;
            character.TakeDamage(new vDamage
            {
                damageValue = damageValue,
                sender = sender,
                receiver = transform,
                hitPosition = hitPoint,
                force = direction.normalized * damageValue * 0.5f,
                damageType = "MeleeStrike",
                activeRagdoll = false, // the knock-down is driven here
                hitReaction = false
            });
        }

        /// <summary>Kills the pedestrian at once (e.g. a traffic driver shot at the wheel falling out of the car).</summary>
        public void Kill(Transform sender, Vector3 hitPosition)
        {
            if (!valid || IsDead) return;
            dirty = true;
            character.TakeDamage(new vDamage(Mathf.CeilToInt(character.MaxHealth * 10f), true)
            {
                ignoreDefense = true,
                sender = sender,
                hitPosition = hitPosition,
                damageType = "Shot"
            });
        }

        private void KnockDown(Vector3 velocity, Vector3 tumble, float groundTime)
        {
            aliveCollider.enabled = false;
            ragdoll.Activate(Vector3.zero);
            ThrowRagdoll(velocity, tumble);
            if (knockDownDampingDuration > 0f)
            {
                if (dampingRoutine != null) StopCoroutine(dampingRoutine);
                dampingRoutine = StartCoroutine(FlightDampingRoutine());
            }
            OnKnockedDown?.Invoke(lastThreat);
            if (recoverRoutine != null) StopCoroutine(recoverRoutine);
            recoverRoutine = StartCoroutine(RecoverRoutine(groundTime));
        }

        private IEnumerator RecoverRoutine(float groundTime)
        {
            float start = Time.time;
            yield return new WaitForSeconds(groundTime);
            while (!IsDead && Time.time - start < maxGroundTime && ragdoll.HipsBody != null && ragdoll.HipsBody.linearVelocity.sqrMagnitude > settledSpeed * settledSpeed)
                yield return null;
            if (IsDead || !ragdoll.IsActive) { recoverRoutine = null; yield break; }
            ragdoll.GetUp();
            // With a get-up clip the person stands up first; whoever moves him next (flee, fight back) waits for it.
            if (ragdoll.GetUpDuration > 0f)
            {
                yield return new WaitForSeconds(ragdoll.GetUpDuration);
                ragdoll.FinishGetUp();
            }
            recoverRoutine = null;
            if (IsDead || ragdoll.IsActive) yield break;
            aliveCollider.enabled = true;
            OnRecovered?.Invoke(lastThreat);
        }

        private vDamage CreateDamage(VehicleImpact impact, Vector3 flatVelocity, float value, bool knockDown)
        {
            return new vDamage
            {
                damageValue = Mathf.Round(value),
                sender = impact.Vehicle,
                hitPosition = impact.Point,
                force = flatVelocity * ragdollForceMultiplier,
                damageType = "Vehicle",
                ignoreDefense = true,
                activeRagdoll = false, // the ragdoll is driven here, not through Invector's onActiveRagdoll
                hitReaction = !knockDown
            };
        }

        private void HandleStartDamage(vDamage damage)
        {
            dirty = true;
            deadBeforeHit = IsDead;
            lastDamage = damage;
            if (damage.sender != null) lastThreat = damage.sender.position;
            mergedMeleeHit = false;
            blockedMeleeHit = false;
            if (IsMeleeHit(damage))
            {
                if (BlockCheck != null && BlockCheck(damage.sender))
                {
                    damage.damageValue = 0;
                    blockedMeleeHit = true;
                    return;
                }
                // One swing can touch the far capsule and a bone hitbox (or two bones): it hurts once.
                if (damage.sender == lastMeleeSender && Time.time - lastMeleeTime < meleeMergeWindow)
                {
                    damage.damageValue = 0;
                    mergedMeleeHit = true;
                    return;
                }
                if (Time.time - lastMeleeTime > meleeComboResetTime) meleeHits = 0;
                lastMeleeSender = damage.sender;
                lastMeleeTime = Time.time;
            }
            // Walking people have one capsule hitbox (no bone colliders until hit): the head counts by the height of the hit.
            if (damage.damageType != "Vehicle" && damage.damageType != "Explosion" && !IsDown && damage.hitPosition.y - transform.position.y >= headShotHeight)
                damage.damageValue *= headShotMultiplier;
        }

        private void HandleDamage(vDamage damage)
        {
            if (mergedMeleeHit) return;
            if (blockedMeleeHit)
            {
                OnMeleeBlocked?.Invoke(lastThreat);
                return;
            }
            if (!deadBeforeHit) OnAnyDamaged?.Invoke(this, damage, IsDead);
            if (IsDead) return;
            if (IsMeleeHit(damage))
            {
                HandleMeleeHit(damage);
                return;
            }
            // Health is already reduced here (and onDead raised for a killing shot), so this is a survivor.
            if (knockDownWhenShot && !IsDown && damage.damageType == shotDamageType)
            {
                KnockDownFromShot(damage);
                return; // the walker leaves on OnKnockedDown and runs once back up (OnRecovered)
            }
            OnHurt?.Invoke(lastThreat);
        }

        // Invector melee (fists, bats, knives): its vMeleeManager sends the hit with itself as the sender. Bullets carry the shot
        // damage type and vehicles / explosions their own, even when the sender (the player) also has a vMeleeManager.
        private bool IsMeleeHit(vDamage damage)
        {
            if (damage.sender == null || damage.damageType == shotDamageType || damage.damageType == "Vehicle" || damage.damageType == "Explosion") return false;
            return damage.sender.GetComponent<Invector.vMelee.vMeleeManager>() != null;
        }

        // GTA style: the first punches make the person stagger back and run, a combo (or a weak person) goes down as a ragdoll
        // and gets back up later (the same knock-down path as a car bump or a shot). A body already on the ground only takes damage.
        private void HandleMeleeHit(vDamage damage)
        {
            if (IsDown) return;
            Vector3 direction = damage.sender != null ? transform.position - damage.sender.position : -transform.forward;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : -transform.forward;
            meleeHits++;
            if (damage.damageValue >= knockDownMeleeDamage)
            {
                // A running punch: down at once, thrown along the punch with a little lift.
                meleeHits = 0;
                KnockDown(direction * strongMeleePushSpeed + Vector3.up * 1.1f, Vector3.Cross(Vector3.up, direction) * meleeTopple * 1.3f, meleeGroundTime);
                return;
            }
            bool heavy = damage.damageValue >= heavyMeleeDamage;
            if (meleeHits >= meleeHitsToKnockDown || (heavy && meleeHits > 1) || character.currentHealth <= character.MaxHealth * meleeKnockDownHealth)
            {
                meleeHits = 0;
                KnockDown(direction * meleePushSpeed, Vector3.Cross(Vector3.up, direction) * meleeTopple, meleeGroundTime);
                return;
            }
            if (OnMeleeHit != null)
            {
                OnMeleeHit(direction, meleeHits, heavy);
                return;
            }
            OnStaggered?.Invoke(direction * meleeStaggerDistance);
            OnHurt?.Invoke(lastThreat);
        }

        // Without this a shot survivor only switched to the run animation, which looked exactly like the bystanders running
        // from the gunshot: the first hit read as a miss.
        private void KnockDownFromShot(vDamage damage)
        {
            Vector3 direction = damage.force;
            if (direction.sqrMagnitude < 0.0001f && damage.sender != null) direction = transform.position - damage.sender.position;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : -transform.forward;
            KnockDown(direction * shotPushSpeed, Vector3.Cross(Vector3.up, direction) * shotTopple, shotGroundTime);
        }

        private void HandleDead(GameObject deadObject)
        {
            if (recoverRoutine != null) StopCoroutine(recoverRoutine);
            recoverRoutine = null;
            aliveCollider.enabled = false;
            bool wasDown = ragdoll.IsActive;
            ragdoll.Activate(Vector3.zero);
            if (!wasDown) ApplyDeathImpulse();
            OnDied?.Invoke(lastThreat);
            OnAnyDied?.Invoke(this);
        }

        private void ApplyDeathImpulse()
        {
            if (lastDamage == null) return;
            Rigidbody limb = lastDamage.receiver != null ? lastDamage.receiver.GetComponentInParent<Rigidbody>() : null;
            if (limb == null || limb.isKinematic) limb = ragdoll.HipsBody;
            if (limb == null || limb.isKinematic) return;

            Vector3 impulse = lastDamage.force * deathForceMultiplier;
            if (lastDamage.force.sqrMagnitude < 0.0001f && lastDamage.sender != null)
            {
                Vector3 direction = transform.position - lastDamage.sender.position;
                direction.y = 0f;
                impulse = direction.normalized * fallbackDeathImpulse;
            }
            if (impulse.sqrMagnitude > 0f) limb.AddForceAtPosition(impulse, lastDamage.hitPosition, ForceMode.Impulse);
        }

        private Vector3 GetThrowVelocity(Vector3 flatVelocity, float speed, float high)
        {
            Vector3 horizontal = Vector3.ClampMagnitude(flatVelocity * Mathf.Lerp(lowSpeedForceMultiplier, ragdollForceMultiplier, high), maxThrowSpeed);
            float lift = Mathf.Min(Mathf.Max(minimumLift, speed * liftPerSpeed) * Mathf.Lerp(1f, 1.3f, high), Mathf.Max(minimumLift, maxLift));
            return horizontal + Vector3.up * lift;
        }

        private Vector3 GetTumble(Vector3 flatVelocity, float speed)
        {
            if (speed < 0.01f) return Vector3.zero;
            Vector3 axis = Vector3.Cross(flatVelocity / speed, Vector3.up);
            return axis * Mathf.Min(speed * tumblePerSpeed, maxTumble) + Vector3.up * UnityEngine.Random.Range(-1.5f, 1.5f);
        }

        // Legs get legVelocityFactor of the throw, the upper body fades to upperBodyVelocityFactor with height above the hips,
        // plus the rigid-body rotation so the whole body tumbles (same model as EnemyVehicleImpact).
        private void ThrowRagdoll(Vector3 velocity, Vector3 angularVelocity)
        {
            if (!ragdoll.IsActive) return;
            Rigidbody hips = ragdoll.HipsBody;
            Vector3 core = hips.worldCenterOfMass;
            Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
            Vector3 lift = new Vector3(0f, velocity.y, 0f);
            Rigidbody[] bodies = ragdoll.Bodies;
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody body = bodies[i];
                if (body == null || body.isKinematic) continue;
                Vector3 offset = body.worldCenterOfMass - core;
                float weight = offset.y < -0.05f
                    ? legVelocityFactor
                    : Mathf.Lerp(1f, upperBodyVelocityFactor, Mathf.Clamp01(offset.y / upperBodyFalloffDistance));
                body.AddForce(horizontal * weight + lift + Vector3.Cross(angularVelocity, offset), ForceMode.VelocityChange);
            }
        }

        // Raises each limb's velocity along the car's direction up to the wanted speed (never adds on top of what it already has).
        private void ShoveRagdoll(Vector3 wantedVelocity)
        {
            if (!ragdoll.IsActive) return;
            float wantedSpeed = wantedVelocity.magnitude;
            if (wantedSpeed < 0.01f) return;
            Vector3 direction = wantedVelocity / wantedSpeed;
            Rigidbody[] bodies = ragdoll.Bodies;
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody body = bodies[i];
                if (body == null || body.isKinematic) continue;
                float missing = wantedSpeed - Vector3.Dot(body.linearVelocity, direction);
                if (missing > 0f) body.AddForce(direction * missing, ForceMode.VelocityChange);
            }
        }

        private IEnumerator FlightDampingRoutine()
        {
            SetFlightDamping(true);
            yield return new WaitForSeconds(knockDownDampingDuration);
            SetFlightDamping(false);
            dampingRoutine = null;
        }

        private void SetFlightDamping(bool on)
        {
            Rigidbody[] bodies = ragdoll.Bodies;
            if (baseLinearDamping.Length != bodies.Length)
            {
                if (!on) return; // never changed
                baseLinearDamping = new float[bodies.Length];
                baseAngularDamping = new float[bodies.Length];
                for (int i = 0; i < bodies.Length; i++)
                {
                    if (bodies[i] == null) continue;
                    baseLinearDamping[i] = bodies[i].linearDamping;
                    baseAngularDamping[i] = bodies[i].angularDamping;
                }
            }
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody body = bodies[i];
                if (body == null) continue;
                body.linearDamping = on ? Mathf.Max(knockDownLinearDamping, baseLinearDamping[i]) : baseLinearDamping[i];
                body.angularDamping = on ? Mathf.Max(knockDownAngularDamping, baseAngularDamping[i]) : baseAngularDamping[i];
            }
        }

        // The root capsule must never touch its own limbs (trigger hitboxes while alive, solid limbs while ragdolled).
        // Ignore pairs are reset when colliders are deactivated, so this runs every time the pooled pedestrian is activated.
        private void IgnoreOwnBones()
        {
            var bones = ragdoll.Colliders;
            for (int i = 0; i < bones.Count; i++)
            {
                if (bones[i] != null) Physics.IgnoreCollision(aliveCollider, bones[i], true);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnAnyDamaged = null;
            OnAnyDied = null;
            active.Clear();
        }
    }
}
