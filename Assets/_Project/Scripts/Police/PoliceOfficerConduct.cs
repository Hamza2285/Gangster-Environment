using OpenworldCrime.Pedestrians;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.AI;

namespace OpenworldCrime.Police
{
    /// <summary>
    /// Keeps an officer's body in line with his feet and stops him standing about (added to each pooled officer by
    /// <see cref="PoliceFieldRules"/>; per-instance). Runs after <see cref="PoliceOfficerUnit"/> each frame and corrects the move it
    /// just ordered; the unit still decides where he goes, when he shoots and when he leaves.
    /// - Gun out: the unit walks him to a spot beside the suspect while turning him to face the suspect, and his animator only has
    ///   forward locomotion, so he slid sideways. He now faces the way he walks (the gun stays on the suspect); while shooting
    ///   (Engage) he only walks when that way is roughly towards the suspect, otherwise he stands and fires.
    /// - No shot from his spot beside the suspect (a wall in between): the unit left him standing there. He now heads for the
    ///   suspect himself until he has a line of fire. The same when a shot of his was called off at the muzzle.
    /// - Setting off in a new direction he turns first, then runs (no running backwards for the first steps).
    /// - Leaving after the wanted level is lost he walks off briskly (Leave Speed), so he is out of view sooner.
    /// - Police cars do not knock their own officers down (they only bump into them).
    /// His own way to the suspect is a path worked out here and handed to the agent (never a second path request: the unit asks
    /// for its path every Officer Repath Interval, and a request on top of a pending one leaves the agent without any).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public class PoliceOfficerConduct : MonoBehaviour
    {
        [Tooltip("Shooting, he only walks when his way is within this angle (degrees) of the suspect; otherwise he stands and fires.")]
        [SerializeField, Range(5f, 90f)] private float advanceAngle = 45f;
        [Tooltip("Degrees per second his body turns to the way he walks.")]
        [SerializeField, Min(30f)] private float turnSpeed = 420f;
        [Tooltip("Facing more than this angle (degrees) away from where he is about to run, he turns on the spot first.")]
        [SerializeField, Range(30f, 170f)] private float turnFirstAngle = 60f;
        [Tooltip("This close (m) to his spot beside the suspect without a shot, he goes for the suspect himself.")]
        [SerializeField, Min(0.2f)] private float arriveDistance = 1.5f;
        [Tooltip("Seconds he keeps closing in after a shot of his was called off (the unit saw a line, the muzzle had none).")]
        [SerializeField, Min(0.1f)] private float noShotSeconds = 1.5f;
        [Tooltip("Walking speed (m/s) while he closes in after a called-off shot, and how near (m) the suspect he stops.")]
        [SerializeField, Min(0.5f)] private float closeInSpeed = 2.2f;
        [SerializeField, Min(0.5f)] private float closeInStopDistance = 2.5f;
        [Tooltip("He goes back to the unit's own spots once the suspect has moved this far (m) from where he started closing in.")]
        [SerializeField, Min(2f)] private float closeInResetDistance = 15f;
        [Tooltip("Shortest time (s) between two paths of his own to the suspect.")]
        [SerializeField, Min(0.05f)] private float ownPathInterval = 0.25f;
        [Tooltip("Speed (m/s) of an officer walking away after the wanted level is lost.")]
        [SerializeField, Min(0.5f)] private float leaveSpeed = 2.6f;

        private static readonly int SpeedId = Animator.StringToHash("Speed");

        private PoliceOfficerUnit unit;
        private NavMeshAgent agent;
        private PedestrianDamage damage;
        private Quaternion heading;
        private bool steering;
        private bool closingIn;
        private float noShotUntil;
        private Vector3 closeInSuspect;
        private Animator animator;
        private NavMeshPath ownPath;
        private Vector3 ownPathEnd;
        private Vector3 ownPathSuspect;
        private float nextOwnPath;

        private void Awake()
        {
            unit = GetComponent<PoliceOfficerUnit>();
            agent = GetComponent<NavMeshAgent>();
            damage = GetComponent<PedestrianDamage>();
            animator = GetComponent<Animator>();
            if (unit == null || agent == null)
            {
                Debug.LogWarning($"[{nameof(PoliceOfficerConduct)}] '{name}' has no PoliceOfficerUnit with a NavMeshAgent.", this);
                enabled = false;
                return;
            }
            if (damage != null) damage.VehicleImpactFilter = AllowVehicleImpact;
            ownPath = new NavMeshPath();
        }

        private void OnDestroy()
        {
            if (damage != null) damage.VehicleImpactFilter = null;
        }

        private void OnDisable()
        {
            steering = false;
            closingIn = false;
            noShotUntil = 0f;
        }

        /// <summary>His last shot was called off for want of a clear line from the muzzle (<see cref="PoliceFieldRules"/>).</summary>
        public void NoteShotCalledOff() => noShotUntil = Time.time + noShotSeconds;

        // A police car driven by the police never runs an officer over; one the player drives does.
        private static bool AllowVehicleImpact(VehicleImpact impact)
        {
            if (impact.Vehicle == null || !impact.Vehicle.TryGetComponent<PoliceCarUnit>(out _)) return true;
            WantedManager wanted = WantedManager.Instance;
            return wanted != null && wanted.PlayerInVehicle && wanted.PlayerTarget == impact.Vehicle;
        }

        private void Update()
        {
            bool wasSteering = steering;
            steering = false;
            if (!unit.IsStanding || !agent.enabled || !agent.isOnNavMesh)
            {
                closingIn = false;
                return;
            }
            PoliceOfficerUnit.UnitState state = unit.State;
            if (state == PoliceOfficerUnit.UnitState.Return && agent.speed < leaveSpeed) agent.speed = leaveSpeed;
            WantedManager wanted = WantedManager.Instance;
            bool engaging = state == PoliceOfficerUnit.UnitState.Engage && wanted != null;
            // Once he had to go round for a shot he keeps going for the suspect himself, until the suspect is somewhere else.
            if (closingIn && (!engaging || (wanted.PlayerTarget.position - closeInSuspect).sqrMagnitude > closeInResetDistance * closeInResetDistance))
                closingIn = false;

            if (agent.updateRotation)
            {
                // Running somewhere, facing along his path. Engaging, that is his spot beside the suspect: no shot from there
                // either, and he goes for the suspect.
                if (engaging)
                {
                    Vector3 suspect = wanted.PlayerTarget.position;
                    if (!closingIn && !agent.pathPending && agent.hasPath && agent.remainingDistance < arriveDistance)
                    {
                        closingIn = true;
                        closeInSuspect = suspect;
                    }
                    if (closingIn) HeadFor(suspect);
                }
                TurnBeforeRunning();
                return;
            }
            // From here on the unit moves him while facing the suspect (it turns the agent's own rotation off for that).
            if ((state != PoliceOfficerUnit.UnitState.Pursue && !engaging) || wanted == null) return;
            Vector3 target = wanted.PlayerTarget.position;
            bool noShot = engaging && Time.time < noShotUntil;
            if (noShot)
            {
                WalkToSuspect(target, wasSteering);
                return;
            }
            if (agent.isStopped) return;
            if (agent.pathPending || !agent.hasPath)
            {
                // Between two paths: keeps the heading he had.
                if (wasSteering) Steer(heading, true);
                return;
            }
            Vector3 position = transform.position;
            Vector3 toSuspect = target - position;
            Vector3 way = agent.steeringTarget - position;
            toSuspect.y = 0f;
            way.y = 0f;
            if (way.sqrMagnitude < 0.04f || toSuspect.sqrMagnitude < 0.04f) return;
            if (engaging && !noShot && Vector3.Angle(way, toSuspect) > advanceAngle)
            {
                // He has his shot and his spot is off to the side: stand and fire (the unit keeps him facing the suspect).
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
                return;
            }
            Steer(Quaternion.LookRotation(way), wasSteering);
        }

        // The unit believes he has his shot and holds him where he is; the muzzle has none (low cover, a wall seen from behind).
        // He is walked along his own path to the suspect from here: the unit stops the agent and zeroes the animator's speed
        // every frame, so both are set after it.
        private void WalkToSuspect(Vector3 suspect, bool wasSteering)
        {
            HeadFor(suspect);
            Vector3 position = transform.position;
            Vector3 toSuspect = suspect - position;
            toSuspect.y = 0f;
            Vector3 way = agent.steeringTarget - position;
            way.y = 0f;
            if (agent.pathPending || !agent.hasPath || way.sqrMagnitude < 0.04f || toSuspect.sqrMagnitude < closeInStopDistance * closeInStopDistance)
            {
                if (wasSteering) Steer(heading, true);
                return;
            }
            if (agent.isStopped) agent.isStopped = false;
            agent.velocity = way.normalized * closeInSpeed;
            if (animator != null) animator.SetFloat(SpeedId, closeInSpeed);
            Steer(Quaternion.LookRotation(way), wasSteering);
        }

        private void Steer(Quaternion towards, bool wasSteering)
        {
            if (!wasSteering) heading = transform.rotation;
            heading = Quaternion.RotateTowards(heading, towards, turnSpeed * Time.deltaTime);
            transform.rotation = heading;
            steering = true;
        }

        // Puts him on his own path to the suspect whenever the unit's path (to his spot beside the suspect) is the one he is on.
        private void HeadFor(Vector3 suspect)
        {
            if (agent.pathPending || Time.time < nextOwnPath) return;
            bool onOwnPath = (agent.pathEndPosition - ownPathEnd).sqrMagnitude < 1f && (suspect - ownPathSuspect).sqrMagnitude < 4f;
            if (onOwnPath && agent.hasPath) return;
            nextOwnPath = Time.time + ownPathInterval;
            if (!NavMesh.CalculatePath(transform.position, suspect, agent.areaMask, ownPath) || ownPath.status == NavMeshPathStatus.PathInvalid) return;
            if (!agent.SetPath(ownPath)) return;
            ownPathEnd = agent.pathEndPosition;
            ownPathSuspect = suspect;
        }

        private void TurnBeforeRunning()
        {
            Vector3 wanted = agent.desiredVelocity;
            wanted.y = 0f;
            if (wanted.sqrMagnitude < 0.25f) return;
            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (Vector3.Angle(forward, wanted) <= turnFirstAngle) return;
            // On the spot: the agent only turns him while he moves, so the turn is made here.
            agent.velocity = Vector3.zero;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wanted), turnSpeed * Time.deltaTime);
        }
    }
}
