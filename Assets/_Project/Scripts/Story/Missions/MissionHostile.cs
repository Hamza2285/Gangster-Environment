using System;
using Invector;
using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.AI;

namespace OpenworldCrime.Story.Missions
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// A hostile story mission character: a hit target or one of his armed guards (per instance, never a Singleton; spawned and
    /// removed by the mission). Humanoid body with an Animator (Idle / Talk / Listen / Sit, a Locomotion blend on "Speed", Death,
    /// and an upper-body pistol layer), Invector health (vHealthController on the root, so the player's guns and fists hurt it like
    /// any enemy; a head hitbox multiplies the damage) and vehicle hits (<see cref="IVehicleImpactReceiver"/>).
    /// - Calm: plays its activity (standing, talking, sitting) and looks at the player when he is close.
    /// - Alerted (<see cref="Alert"/>: shot at, hurt, the group was attacked): a target runs away from the player for a while;
    ///   a guard draws his pistol, closes in on the NavMesh until he has a clear line and is in range, and shoots at the player
    ///   (one hitscan shot per interval with a hit chance by distance; the shot is shown by the <see cref="PoliceSidearm"/>).
    /// - Dead: the death clip plays, colliders go off, <see cref="OnDied"/> is raised. The body stays until the mission removes it.
    /// Movement uses the pedestrians' panic NavMesh (kept loaded while it runs); without NavMesh it stands its ground.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class MissionHostile : MonoBehaviour, IVehicleImpactReceiver
    {
        public enum Role { Target, Guard }
        public enum Activity { Stand, Talk, Listen, Sit }
        private enum State { Calm, Fleeing, Fighting, Dead }

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int LocomotionId = Animator.StringToHash("Locomotion");
        private static readonly int DeathId = Animator.StringToHash("Death");
        private static readonly int ShootId = Animator.StringToHash("Shoot");

        [Header("References")]
        [SerializeField] private Animator animator;
        [SerializeField] private vHealthController health;
        [SerializeField] private Collider aliveCollider;
        [Tooltip("Head hitbox (damage multiplied there). Off with the body.")]
        [SerializeField] private Collider headCollider;
        [SerializeField] private NavMeshAgent agent;
        [Tooltip("Guards only: the pistol (shot visuals and sound).")]
        [SerializeField] private PoliceSidearm sidearm;
        [Tooltip("Guards only: the pistol model in the right hand, shown while fighting.")]
        [SerializeField] private GameObject weaponModel;

        [Header("Animation")]
        [Tooltip("Index of the Animator layer with the pistol aim / shot (its weight is set here).")]
        [SerializeField, Min(0)] private int armsLayer = 1;
        [SerializeField, Min(0.05f)] private float fadeSeconds = 0.25f;
        [Tooltip("Locomotion blend values for walking and running (the blend's thresholds are the clip speeds).")]
        [SerializeField, Min(0.1f)] private float walkSpeed = 1.6f;
        [SerializeField, Min(0.5f)] private float runSpeed = 4.6f;

        [Header("Fighting (guards)")]
        [SerializeField, Min(5f)] private float fireRange = 38f;
        [Tooltip("He stops moving in at this distance when he has a clear shot.")]
        [SerializeField, Min(2f)] private float standDistance = 13f;
        [SerializeField] private Vector2 shotInterval = new Vector2(0.7f, 1.3f);
        [Tooltip("Seconds between noticing the player and the first shot.")]
        [SerializeField, Min(0f)] private float reactionSeconds = 0.8f;
        [SerializeField, Range(0f, 1f)] private float hitChanceNear = 0.35f;
        [SerializeField, Range(0f, 1f)] private float hitChanceFar = 0.12f;
        [Tooltip("Hit chance factor against a player moving fast (running, driving).")]
        [SerializeField, Range(0f, 1f)] private float movingTargetFactor = 0.6f;
        [SerializeField] private Vector2Int shotDamage = new Vector2Int(6, 10);
        [Tooltip("Damage to the player's car per hit while he drives.")]
        [SerializeField, Min(0f)] private float vehicleShotDamage = 6f;
        [Tooltip("Solid geometry that blocks a shot (buildings, walls).")]
        [SerializeField] private LayerMask sightBlockers = 1;

        [Header("Fleeing (targets)")]
        [Tooltip("Seconds a target keeps running once alerted; then he stops, out of breath, and only runs again when shot at.")]
        [SerializeField, Min(1f)] private float fleeSeconds = 22f;
        [Tooltip("How far ahead (m) each new flee point is picked.")]
        [SerializeField, Min(5f)] private float fleeStep = 22f;
        [Tooltip("World height of the sea surface: a flee direction whose ground dips this low (beach, quay edge) or ends " +
                 "(open water has no ground) is not taken.")]
        [SerializeField] private float seaLevel = 26f;
        [Tooltip("Ground counts as dry this far (m) above the sea surface (the beach sand at the waterline is lower).")]
        [SerializeField, Min(0f)] private float dryMargin = 1.2f;
        [Tooltip("... and the flee route keeps this far (m) from the water's edge (no running out onto a pier or a quay).")]
        [SerializeField, Min(0f)] private float shoreBuffer = 10f;

        [Header("Vehicle hits")]
        [Tooltip("Closing speed (m/s) of a car that kills; slower bumps hurt and alert.")]
        [SerializeField, Min(1f)] private float lethalCarSpeed = 7f;

        /// <summary>Raised once when this character dies.</summary>
        public event Action<MissionHostile> OnDied;
        /// <summary>Raised when this character is attacked or notices the player (the mission alerts his group). Arg: threat position.</summary>
        public event Action<MissionHostile, Vector3> OnAttacked;

        public Role CurrentRole { get; private set; }
        public bool IsDead => state == State.Dead;
        public bool IsAlerted => state == State.Fleeing || state == State.Fighting;
        /// <summary>Head (for markers / look-at); the root when the rig has none.</summary>
        public Transform Head { get; private set; }

        private State state;
        private Activity activity;
        private Transform player;
        private PlayerManager playerManager;
        private PlayerVehicleInteraction playerDriver;
        private Transform lookTarget;
        private float lookWeight;
        private float nextShot, nextPath, stateUntil, nextNavMeshKeepAlive;
        private Vector3 threat;
        private bool onNavMesh;
        private Vector3 lastPosition;
        private float speedSmoothed;
        private Transform muzzle;
        private bool valid;

        private static PedestrianSpawner spawner;

        private void Reset() => animator = GetComponent<Animator>();

        private void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            valid = animator != null && animator.avatar != null && animator.avatar.isHuman && health != null;
            if (!valid)
            {
                Debug.LogError($"[{nameof(MissionHostile)}] '{name}' needs a humanoid Animator and a vHealthController.", this);
                enabled = false;
                return;
            }
            animator.applyRootMotion = false;
            Head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (Head == null) Head = transform;
            if (agent != null) agent.enabled = false;
            if (weaponModel != null) weaponModel.SetActive(false);
            if (sidearm != null) muzzle = sidearm.Muzzle;
            animator.SetLayerWeight(armsLayer, 0f);
        }

        private void OnEnable()
        {
            if (!valid) return;
            health.onReceiveDamage.AddListener(HandleDamage);
            health.onDead.AddListener(HandleDead);
        }

        private void OnDisable()
        {
            if (health == null) return;
            health.onReceiveDamage.RemoveListener(HandleDamage);
            health.onDead.RemoveListener(HandleDead);
        }

        /// <summary>Sets what he is and what he does until something happens (called by the mission right after spawning).</summary>
        public void Setup(Role role, Activity calmActivity, int maxHealth)
        {
            CurrentRole = role;
            activity = calmActivity;
            if (maxHealth > 0)
            {
                health.maxHealth = maxHealth;
                health.ResetHealth();
            }
            state = State.Calm;
            lastPosition = transform.position;
            PlayCalm();
        }

        /// <summary>The player the hostile reacts to (looked up again by the mission after a character switch).</summary>
        public void SetPlayer(Transform playerRoot)
        {
            player = playerRoot;
            playerManager = playerRoot != null ? playerRoot.GetComponent<PlayerManager>() : null;
            playerDriver = playerRoot != null ? playerRoot.GetComponent<PlayerVehicleInteraction>() : null;
        }

        /// <summary>Something happened at <paramref name="threatPosition"/>: a target runs, a guard fights. Repeated calls refresh it.</summary>
        public void Alert(Vector3 threatPosition)
        {
            if (!valid || state == State.Dead) return;
            threat = threatPosition;
            // A guard fights; so does an armed target (Big Sal). An unarmed target runs.
            if (CurrentRole == Role.Guard || sidearm != null)
            {
                if (state != State.Fighting)
                {
                    state = State.Fighting;
                    nextShot = Time.time + reactionSeconds;
                    if (weaponModel != null) weaponModel.SetActive(true);
                    StartMoving();
                }
            }
            else
            {
                bool wasFleeing = state == State.Fleeing;
                state = State.Fleeing;
                stateUntil = Time.time + fleeSeconds;
                if (!wasFleeing) { StartMoving(); nextPath = 0f; }
            }
        }

        // ------------------------------------------------------------------ update

        private void Update()
        {
            if (state == State.Dead) return;
            switch (state)
            {
                case State.Calm: UpdateCalm(); break;
                case State.Fleeing: UpdateFleeing(); break;
                case State.Fighting: UpdateFighting(); break;
            }
            UpdateLocomotion();
        }

        private void UpdateCalm()
        {
            bool near = player != null && Flat(player.position - transform.position) < 9f;
            lookTarget = near ? player : null;
        }

        private void UpdateFleeing()
        {
            lookTarget = null;
            if (Time.time > stateUntil)
            {
                // Out of breath: he stops where he is and keeps watch.
                StopMoving();
                state = State.Calm;
                activity = Activity.Stand;
                PlayCalm();
                return;
            }
            if (player != null) threat = player.position;
            if (Time.time < nextPath) return;
            nextPath = Time.time + 2.5f;
            Vector3 away = transform.position - threat;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = transform.forward;
            away.Normalize();
            // A little sideways now and then, so he does not run straight into a wall.
            away = Quaternion.Euler(0f, UnityEngine.Random.Range(-35f, 35f), 0f) * away;
            MoveTo(transform.position + LandwardFleeDirection(away) * fleeStep, runSpeed);
        }

        private static readonly float[] FleeTurns = { 0f, 35f, -35f, 70f, -70f, 105f, -105f, 140f, -140f, 180f };

        // Away from the threat, but never toward the sea: the first direction (turning further and further from straight away)
        // with dry ground all the way to a little past the flee point. With water everywhere ahead, the one that stays dry longest.
        private Vector3 LandwardFleeDirection(Vector3 away)
        {
            Vector3 best = away;
            float bestDry = -1f;
            float reach = fleeStep + 8f;
            float sign = UnityEngine.Random.value < 0.5f ? 1f : -1f;   // which side he tries first
            foreach (float turn in FleeTurns)
            {
                Vector3 direction = Quaternion.Euler(0f, turn * sign, 0f) * away;
                float dry = DryDistance(direction, reach);
                if (dry >= reach) return direction;
                if (dry > bestDry) { bestDry = dry; best = direction; }
            }
            return best;
        }

        // How far (m) the ground stays dry land, shoreBuffer back from any water, in this direction (checked every 4 m).
        private float DryDistance(Vector3 direction, float reach)
        {
            Vector3 from = transform.position;
            Vector3 side = new Vector3(-direction.z, 0f, direction.x);
            for (float d = 4f; d <= reach; d += 4f)
            {
                Vector3 p = from + direction * d;
                if (!IsDry(p, from.y) || !IsDry(p + direction * shoreBuffer, from.y) ||
                    !IsDry(p + side * shoreBuffer, from.y) || !IsDry(p - side * shoreBuffer, from.y))
                    return d - 4f;
            }
            return reach;
        }

        // Land well above the sea surface here. Judged by the lowest surface under the point, so a pier or a jetty over the
        // water counts as water; open water has no ground under it at all. His own colliders and loose objects do not count.
        private bool IsDry(Vector3 point, float aroundY)
        {
            const int groundMask = ~((1 << 2) | (1 << 19));   // not Ignore Raycast, not vehicles
            int count = Physics.RaycastNonAlloc(new Vector3(point.x, aroundY + 25f, point.z), Vector3.down, groundHits, 60f, groundMask, QueryTriggerInteraction.Ignore);
            float lowest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = groundHits[i];
                if (hit.collider.transform.IsChildOf(transform) || hit.collider.attachedRigidbody != null) continue;
                if (hit.point.y < lowest) lowest = hit.point.y;
            }
            return !float.IsPositiveInfinity(lowest) && lowest >= seaLevel + dryMargin;
        }

        private static readonly RaycastHit[] groundHits = new RaycastHit[8];

        private void UpdateFighting()
        {
            if (player == null || playerManager == null) return;
            lookTarget = player;
            if (playerManager.CurrentState == PlayerState.Dead)
            {
                // The player is down: lower the gun and stand.
                StopMoving();
                animator.SetLayerWeight(armsLayer, Mathf.MoveTowards(animator.GetLayerWeight(armsLayer), 0f, Time.deltaTime * 3f));
                return;
            }
            animator.SetLayerWeight(armsLayer, Mathf.MoveTowards(animator.GetLayerWeight(armsLayer), 1f, Time.deltaTime * 4f));
            Vector3 aim = AimPoint();
            float distance = Flat(aim - transform.position);
            bool clear = HasLine(aim);

            if (Time.time >= nextPath)
            {
                nextPath = Time.time + 0.6f;
                if (!clear || distance > Mathf.Min(fireRange * 0.85f, standDistance + 8f)) MoveTo(player.position, distance > 20f ? runSpeed : walkSpeed * 1.6f);
                else if (distance < standDistance) StopMoving();
            }

            // Turns the body to the player while he has him in sight (the arms layer points the gun forward).
            Vector3 to = aim - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f && (!IsMoving() || clear))
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 540f * Time.deltaTime);

            if (clear && distance <= fireRange && Time.time >= nextShot)
            {
                nextShot = Time.time + UnityEngine.Random.Range(shotInterval.x, shotInterval.y);
                Shoot(aim, distance);
            }
        }

        private void LateUpdate()
        {
            // Keeps the NavMesh loaded while he moves on it (the pedestrians unload it a few seconds after their last user).
            if (onNavMesh && Time.time >= nextNavMeshKeepAlive)
            {
                nextNavMeshKeepAlive = Time.time + 3f;
                if (spawner != null) spawner.EnsurePanicNavMesh();
            }
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0) return;
            lookWeight = Mathf.MoveTowards(lookWeight, lookTarget != null ? 1f : 0f, Time.deltaTime * 2.5f);
            if (lookWeight <= 0.001f || (lookTarget == null && lookWeight <= 0f)) { animator.SetLookAtWeight(0f); return; }
            Transform target = lookTarget != null ? lookTarget : player;
            if (target == null) { animator.SetLookAtWeight(0f); return; }
            animator.SetLookAtWeight(lookWeight, 0.15f, 0.9f, 0f, 0.6f);
            animator.SetLookAtPosition(target.position + Vector3.up * 1.55f);
        }

        // ------------------------------------------------------------------ shooting

        private Vector3 AimPoint()
        {
            bool driving = playerDriver != null && playerDriver.State == VehicleInteractionState.InVehicle;
            return player.position + Vector3.up * (driving ? 1f : 1.2f);
        }

        private bool HasLine(Vector3 aim)
        {
            Vector3 from = muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.5f;
            if (Physics.Linecast(from, aim, out RaycastHit hit, sightBlockers, QueryTriggerInteraction.Ignore))
            {
                // Its own body or the player's car / body do not block.
                Transform t = hit.transform;
                if (t.IsChildOf(transform) || (player != null && (t.IsChildOf(player) || t == player))) return true;
                if (playerDriver != null && playerDriver.CurrentVehicle is Component car && car != null && t.IsChildOf(car.transform)) return true;
                return false;
            }
            return true;
        }

        private void Shoot(Vector3 aim, float distance)
        {
            if (animator.HasState(armsLayer, ShootId)) animator.CrossFadeInFixedTime(ShootId, 0.05f, armsLayer, 0f);
            float chance = Mathf.Lerp(hitChanceNear, hitChanceFar, distance / Mathf.Max(1f, fireRange));
            Vector3 playerVelocity = (player.position - lastPlayerPosition) / Mathf.Max(Time.deltaTime, 0.001f);
            lastPlayerPosition = player.position;
            if (new Vector3(playerVelocity.x, 0f, playerVelocity.z).magnitude > 5f) chance *= movingTargetFactor;
            bool hit = UnityEngine.Random.value < chance;
            Vector3 impact = aim;
            if (!hit)
            {
                Vector3 offset = UnityEngine.Random.insideUnitSphere * 1.6f;
                offset.y = Mathf.Abs(offset.y) * 0.5f;
                impact = aim + offset;
            }
            if (sidearm != null) sidearm.Fire(impact);
            if (hit) HitPlayer(impact, (aim - (muzzle != null ? muzzle.position : transform.position)).normalized);
        }

        private Vector3 lastPlayerPosition;

        private void HitPlayer(Vector3 impact, Vector3 direction)
        {
            float damage = UnityEngine.Random.Range(shotDamage.x, shotDamage.y + 1);
            if (playerDriver != null && playerDriver.State == VehicleInteractionState.InVehicle && playerDriver.CurrentVehicle is Component car && car != null)
            {
                var carHealth = car.GetComponent<VehicleHealth>();
                if (carHealth != null) carHealth.ApplyDamage(vehicleShotDamage, transform);
                damage *= 0.35f;
            }
            int amount = Mathf.RoundToInt(damage);
            if (amount <= 0 || playerManager == null || playerManager.Controller == null) return;
            playerManager.Controller.TakeDamage(new vDamage
            {
                damageValue = amount,
                sender = transform,
                hitPosition = impact,
                force = direction * 2f,
                damageType = "MissionShot",
                hitReaction = false
            });
        }

        // ------------------------------------------------------------------ moving

        private void StartMoving()
        {
            animator.CrossFadeInFixedTime(LocomotionId, fadeSeconds, 0);
            if (agent == null) return;
            if (spawner == null) spawner = FindFirstObjectByType<PedestrianSpawner>();
            if (spawner != null) spawner.EnsurePanicNavMesh();
            if (!agent.enabled)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                {
                    agent.enabled = true;
                    agent.Warp(hit.position);
                }
            }
            onNavMesh = agent.enabled && agent.isOnNavMesh;
            nextNavMeshKeepAlive = Time.time + 3f;
        }

        private void MoveTo(Vector3 destination, float speed)
        {
            if (!onNavMesh || agent == null || !agent.isOnNavMesh) return;
            if (NavMesh.SamplePosition(destination, out NavMeshHit hit, 8f, NavMesh.AllAreas)) destination = hit.position;
            agent.speed = speed;
            agent.isStopped = false;
            agent.SetDestination(destination);
        }

        private void StopMoving()
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh) { agent.isStopped = true; agent.ResetPath(); }
        }

        private bool IsMoving() => agent != null && agent.enabled && agent.isOnNavMesh && !agent.isStopped && agent.velocity.sqrMagnitude > 0.2f;

        private void UpdateLocomotion()
        {
            if (state == State.Calm) { lastPosition = transform.position; return; }
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 moved = transform.position - lastPosition;
            lastPosition = transform.position;
            float speed = new Vector3(moved.x, 0f, moved.z).magnitude / dt;
            speedSmoothed = Mathf.Lerp(speedSmoothed, speed, 1f - Mathf.Exp(-dt * 8f));
            animator.SetFloat(SpeedId, speedSmoothed);
        }

        // ------------------------------------------------------------------ damage

        private void HandleDamage(vDamage damage)
        {
            if (state == State.Dead) return;
            Vector3 from = damage != null && damage.sender != null ? damage.sender.position : (player != null ? player.position : transform.position);
            Alert(from);
            OnAttacked?.Invoke(this, from);
        }

        private void HandleDead(GameObject _) => Die();

        public void ReceiveVehicleImpact(VehicleImpact impact)
        {
            if (state == State.Dead) return;
            if (impact.ClosingSpeed >= lethalCarSpeed)
            {
                health.TakeDamage(new vDamage { damageValue = health.maxHealth * 2f, sender = impact.Vehicle, hitPosition = impact.Point, damageType = "Vehicle" });
            }
            else if (impact.ClosingSpeed > 2f)
            {
                health.TakeDamage(new vDamage { damageValue = 20f, sender = impact.Vehicle, hitPosition = impact.Point, damageType = "Vehicle" });
            }
        }

        private void Die()
        {
            if (state == State.Dead) return;
            state = State.Dead;
            lookTarget = null;
            StopMoving();
            if (agent != null) agent.enabled = false;
            onNavMesh = false;
            if (aliveCollider != null) aliveCollider.enabled = false;
            if (headCollider != null) headCollider.enabled = false;
            animator.SetLayerWeight(armsLayer, 0f);
            if (weaponModel != null) weaponModel.SetActive(false);
            animator.CrossFadeInFixedTime(DeathId, 0.12f, 0);
            OnDied?.Invoke(this);
        }

        // ------------------------------------------------------------------ helpers

        private void PlayCalm()
        {
            string stateName = activity == Activity.Talk ? MissionNpc.TalkState
                : activity == Activity.Listen ? MissionNpc.ListenState
                : activity == Activity.Sit ? MissionNpc.SitState : MissionNpc.IdleState;
            int hash = Animator.StringToHash(stateName);
            if (animator.HasState(0, hash)) animator.CrossFadeInFixedTime(hash, fadeSeconds, 0, UnityEngine.Random.value * 0.3f);
            animator.SetFloat(SpeedId, 0f);
        }

        private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

#if UNITY_EDITOR
        public void EditorSetup(Animator bodyAnimator, vHealthController bodyHealth, Collider body, Collider head, NavMeshAgent navAgent,
            PoliceSidearm gun, GameObject gunModel, LayerMask blockers)
        {
            animator = bodyAnimator;
            health = bodyHealth;
            aliveCollider = body;
            headCollider = head;
            agent = navAgent;
            sidearm = gun;
            weaponModel = gunModel;
            sightBlockers = blockers;
        }
#endif
    }
}
