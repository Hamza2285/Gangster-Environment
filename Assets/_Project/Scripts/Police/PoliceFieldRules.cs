using System.Collections.Generic;
using Invector;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Police
{
    /// <summary>
    /// House rules for the police on the street, applied from outside the dispatcher and the units (added at scene load next to the
    /// <see cref="PoliceDispatcher"/>; one per scene, not a Singleton):
    /// - Arrivals: reinforcements come by car only (no officers appearing on foot round the player), and new cars, ambient chases
    ///   included, start farther from the camera.
    /// - Car crews: officers who were on the street already (street officers who saw the suspect) do not use up the on-foot limit
    ///   of the wanted level, so the crew of an arriving car still gets out.
    /// - Departures: returning cars and officers, parked cars and bodies are only removed farther away, out of view.
    /// - Gunfire: no shot without a clear line from the muzzle to the suspect (<see cref="PoliceSidearm.Gate"/>): the shot is called
    ///   off, it does no damage, and a miss ends on the wall it would have crossed.
    /// - Unit add-ons: <see cref="PoliceOfficerConduct"/> / <see cref="PoliceAimPose"/> on officers, <see cref="PoliceCarConduct"/> /
    ///   <see cref="PoliceCarGunAim"/> / <see cref="PoliceCarAreaAccess"/> on cruisers.
    /// - Areas off the road network (<see cref="PoliceAccessAreas"/>, e.g. the airport): cruisers drive in after the suspect, and
    ///   the extra NavMesh + links for the officers on foot there are loaded while this is enabled.
    /// - Map markers: <see cref="PoliceMapMarkers"/> is installed beside it at scene load.
    /// The dispatcher works on a runtime copy of its <see cref="PoliceSettings"/> (the asset is never changed); the distances are
    /// set on the live dispatcher and units (<see cref="PoliceUnitFields"/>) and are gone when play stops.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public class PoliceFieldRules : MonoBehaviour
    {
        private const string PoliceShotDamageType = "PoliceShot";

        [Header("Arrivals")]
        [Tooltip("Off: every reinforcement arrives in a police car and climbs out. On: Walking Reinforcements Per Star of the settings.")]
        [SerializeField] private bool reinforcementsOnFoot;
        [Tooltip("New police cars only appear out of view and at least this far (m) from the camera.")]
        [SerializeField, Min(10f)] private float spawnKeepDistance = 80f;
        [Tooltip("...and at least this share of Car Spawn Distance from the suspect in a straight line.")]
        [SerializeField, Range(0.3f, 1f)] private float straightLineShare = 0.9f;

        [Header("Car Crews")]
        [Tooltip("Officers who did not come by car (street officers who saw the suspect) are allowed on top of Foot Units Per Star, " +
                 "so they never keep the crew of an arriving car in its seats.")]
        [SerializeField] private bool crewsAlwaysGetOut = true;
        [Tooltip("Most such officers allowed on top.")]
        [SerializeField, Min(0)] private int streetOfficerAllowance = 6;

        [Header("Departures")]
        [Tooltip("Parked cars, bodies and far-off units are only removed out of view and this far (m) from the camera. Ambient " +
                 "chase cars appear no closer either.")]
        [SerializeField, Min(5f)] private float outOfSightDistance = 60f;
        [Tooltip("A police car driving off is removed once out of view and this far (m) from the camera.")]
        [SerializeField, Min(5f)] private float carLeaveDistance = 90f;
        [Tooltip("An officer walking off is removed once out of view and this far (m) from the camera.")]
        [SerializeField, Min(5f)] private float officerLeaveDistance = 45f;

        [Header("Gunfire")]
        [SerializeField] private bool requireClearLineOfFire = true;

        [SerializeField, Min(0.05f)] private float unitSetupInterval = 0.15f;

        /// <summary>Police shots shown / called off since the scene loaded (QA counters).</summary>
        public static int ShotsFired { get; private set; }
        public static int ShotsCalledOff { get; private set; }

        private static readonly RaycastHit[] hits = new RaycastHit[8];

        private PoliceDispatcher dispatcher;
        private PoliceSettings assetSettings;
        private PoliceSettings runtimeSettings;
        private readonly HashSet<int> preparedUnits = new HashSet<int>();
        private vHealthController playerHealth;
        private VehicleHealth shieldedCar;
        private int vetoFrame = -1;
        private float nextUnitSetup;
        private int allowance;
        private PoliceAccessAreas accessAreas;
        private readonly List<NavMeshDataInstance> accessNavMeshes = new List<NavMeshDataInstance>();
        private readonly List<NavMeshLinkInstance> accessLinks = new List<NavMeshLinkInstance>();

        /// <summary>The designer's settings asset (the dispatcher itself works on a runtime copy of it).</summary>
        public PoliceSettings AssetSettings => assetSettings;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var found = FindFirstObjectByType<PoliceDispatcher>();
            if (found == null) return;
            if (!found.TryGetComponent<PoliceFieldRules>(out _)) found.gameObject.AddComponent<PoliceFieldRules>();
            if (!found.TryGetComponent<PoliceMapMarkers>(out _)) found.gameObject.AddComponent<PoliceMapMarkers>();
        }

        private void Awake()
        {
            dispatcher = GetComponent<PoliceDispatcher>();
            assetSettings = dispatcher != null ? dispatcher.Settings : null;
            if (assetSettings == null)
            {
                Debug.LogWarning($"[{nameof(PoliceFieldRules)}] No PoliceDispatcher with settings on '{name}'.", this);
                enabled = false;
                return;
            }
            ApplyDispatchRules();
            accessAreas = PoliceAccessAreas.Load();
            if (accessAreas == null)
                Debug.LogWarning($"[{nameof(PoliceFieldRules)}] No {PoliceAccessAreas.ResourceName} in Resources: the police will not follow into the airport.", this);
        }

        private void ApplyDispatchRules()
        {
            if (!reinforcementsOnFoot || crewsAlwaysGetOut)
            {
                runtimeSettings = Instantiate(assetSettings);
                runtimeSettings.name = assetSettings.name + " (Runtime)";
                if (!reinforcementsOnFoot) runtimeSettings.walkingReinforcementsPerStar = new int[assetSettings.walkingReinforcementsPerStar.Length];
                if (!PoliceUnitFields.Set(dispatcher, "settings", runtimeSettings))
                {
                    Destroy(runtimeSettings);
                    runtimeSettings = null;
                }
            }
            PoliceUnitFields.Set(dispatcher, "spawnKeepDistance", spawnKeepDistance);
            PoliceUnitFields.Set(dispatcher, "straightLineShare", straightLineShare);
            PoliceUnitFields.Set(dispatcher, "outOfSightDistance", outOfSightDistance);
        }

        private void OnEnable()
        {
            PoliceSidearm.Gate = GateShot;
            LoadAccessNavMesh();
        }

        private void OnDisable()
        {
            if (PoliceSidearm.Gate == GateShot) PoliceSidearm.Gate = null;
            UnloadAccessNavMesh();
            if (playerHealth != null) playerHealth.onStartReceiveDamage.RemoveListener(HandlePlayerDamage);
            playerHealth = null;
            ReleaseShield();
        }

        private void OnDestroy()
        {
            if (runtimeSettings == null) return;
            if (dispatcher != null) PoliceUnitFields.Set(dispatcher, "settings", assetSettings);
            Destroy(runtimeSettings);
        }

        private void Update()
        {
            if (Time.time < nextUnitSetup) return;
            nextUnitSetup = Time.time + unitSetupInterval;
            PrepareUnits();
            UpdateFootLimit();
            if (playerHealth != null) return;
            WantedManager wanted = WantedManager.Instance;
            if (wanted == null || wanted.PlayerManager == null || wanted.PlayerManager.Controller == null) return;
            playerHealth = wanted.PlayerManager.Controller;
            playerHealth.onStartReceiveDamage.AddListener(HandlePlayerDamage);
        }

        // The damage of a called-off shot follows in the same frame, right after the gate: the car's shield comes off again here.
        private void LateUpdate() => ReleaseShield();

        // Foot Units Per Star of the runtime copy = the asset's, plus the officers on the street who did not come by car.
        private void UpdateFootLimit()
        {
            if (runtimeSettings == null || !crewsAlwaysGetOut) return;
            int walkers = 0;
            IReadOnlyList<PoliceOfficerUnit> officers = PoliceOfficerUnit.Active;
            for (int i = 0; i < officers.Count; i++) if (officers[i].IsAlive && officers[i].HomeCar == null) walkers++;
            walkers = Mathf.Min(walkers, streetOfficerAllowance);
            if (walkers == allowance) return;
            allowance = walkers;
            int[] limits = runtimeSettings.footUnitsPerStar;
            int[] authored = assetSettings.footUnitsPerStar;
            for (int stars = 1; stars < limits.Length && stars < authored.Length; stars++) limits[stars] = authored[stars] + allowance;
        }

        private void PrepareUnits()
        {
            IReadOnlyList<PoliceOfficerUnit> officers = PoliceOfficerUnit.Active;
            for (int i = 0; i < officers.Count; i++)
            {
                PoliceOfficerUnit officer = officers[i];
                if (!preparedUnits.Add(officer.GetInstanceID())) continue;
                PoliceUnitFields.Set(officer, "recallKeepDistance", officerLeaveDistance);
                if (!officer.TryGetComponent<PoliceAimPose>(out _)) officer.gameObject.AddComponent<PoliceAimPose>();
                if (!officer.TryGetComponent<PoliceOfficerConduct>(out _)) officer.gameObject.AddComponent<PoliceOfficerConduct>();
            }
            IReadOnlyList<PoliceCarUnit> cars = PoliceCarUnit.Active;
            for (int i = 0; i < cars.Count; i++)
            {
                PoliceCarUnit car = cars[i];
                if (!preparedUnits.Add(car.GetInstanceID())) continue;
                PoliceUnitFields.Set(car, "recallKeepDistance", carLeaveDistance);
                if (!car.TryGetComponent<PoliceCarGunAim>(out _)) car.gameObject.AddComponent<PoliceCarGunAim>();
                if (!car.TryGetComponent(out PoliceCarConduct conduct)) conduct = car.gameObject.AddComponent<PoliceCarConduct>();
                conduct.Initialise(dispatcher);
                if (accessAreas == null) continue;
                if (!car.TryGetComponent(out PoliceCarAreaAccess access)) access = car.gameObject.AddComponent<PoliceCarAreaAccess>();
                access.Initialise(accessAreas);
            }
        }

        // The officers on foot need NavMesh in the access areas; it is kept loaded with the police rules (small, airport only).
        private void LoadAccessNavMesh()
        {
            if (accessAreas == null || accessNavMeshes.Count > 0) return;
            foreach (NavMeshData data in accessAreas.ExtraNavMeshes)
            {
                if (data == null) continue;
                NavMeshDataInstance instance = NavMesh.AddNavMeshData(data);
                if (instance.valid) accessNavMeshes.Add(instance);
            }
            foreach (PoliceAccessAreas.Link link in accessAreas.NavMeshLinks)
            {
                var linkData = new NavMeshLinkData
                {
                    startPosition = link.start,
                    endPosition = link.end,
                    width = link.width,
                    bidirectional = true,
                    costModifier = -1f,
                    area = 0,
                    agentTypeID = 0
                };
                NavMeshLinkInstance instance = NavMesh.AddLink(linkData);
                if (NavMesh.IsLinkValid(instance)) accessLinks.Add(instance);
            }
        }

        private void UnloadAccessNavMesh()
        {
            foreach (NavMeshDataInstance instance in accessNavMeshes) instance.Remove();
            foreach (NavMeshLinkInstance instance in accessLinks) NavMesh.RemoveLink(instance);
            accessNavMeshes.Clear();
            accessLinks.Clear();
        }

        // ---------------------------------------------------------------------------------------------------------------
        // Gunfire
        // ---------------------------------------------------------------------------------------------------------------

        private bool GateShot(PoliceSidearm gun, Vector3 from, ref Vector3 impact)
        {
            WantedManager wanted = WantedManager.Instance;
            bool calledOff = gun.Suppressed;
            if (!calledOff && requireClearLineOfFire && wanted != null && wanted.Player != null)
            {
                Transform shooter = gun.transform.root;
                Transform target = wanted.PlayerTarget;
                Vector3 aimPoint = target.position + Vector3.up * (wanted.PlayerInVehicle ? 1f : 1.2f);
                LayerMask blockers = assetSettings.sightBlockers;
                calledOff = IsBlocked(from, aimPoint, blockers, shooter, target, out _);
                // A miss lands beside the suspect, possibly behind a wall he stands next to: the tracer ends on that wall.
                if (!calledOff && IsBlocked(from, impact, blockers, shooter, target, out Vector3 wall)) impact = wall;
            }
            if (!calledOff)
            {
                // A real shot: its damage must not fall under the veto of a shot called off earlier in this frame.
                vetoFrame = -1;
                ReleaseShield();
                ShotsFired++;
                return true;
            }
            ShotsCalledOff++;
            VetoDamage(wanted);
            // An officer on foot who thought he had a shot goes and gets one.
            if (!gun.Suppressed)
            {
                PoliceOfficerConduct officer = gun.GetComponentInParent<PoliceOfficerConduct>();
                if (officer != null) officer.NoteShotCalledOff();
            }
            return false;
        }

        // World geometry on the line: anything solid that is not a moving body (cars, the suspect; an officer fires over the car
        // he stands behind) and belongs neither to the shooter nor to the suspect. Checked both ways: building shells are
        // one-sided meshes, which a ray leaving them from the inside does not hit.
        private static bool IsBlocked(Vector3 from, Vector3 to, LayerMask blockers, Transform shooter, Transform target, out Vector3 point)
        {
            return FirstHit(from, to, blockers, shooter, target, out point) || FirstHit(to, from, blockers, shooter, target, out _);
        }

        private static bool FirstHit(Vector3 from, Vector3 to, LayerMask blockers, Transform shooter, Transform target, out Vector3 point)
        {
            point = to;
            Vector3 line = to - from;
            float length = line.magnitude;
            if (length < 0.05f) return false;
            int count = Physics.RaycastNonAlloc(from, line / length, hits, length, blockers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Transform hit = hits[i].transform;
                if (hits[i].distance >= nearest || hits[i].rigidbody != null || hit.IsChildOf(shooter) || hit.IsChildOf(target)) continue;
                nearest = hits[i].distance;
                point = hits[i].point;
            }
            return nearest < float.MaxValue;
        }

        private void VetoDamage(WantedManager wanted)
        {
            vetoFrame = Time.frameCount;
            if (wanted == null || shieldedCar != null || wanted.PlayerVehicle == null) return;
            VehicleHealth car = wanted.PlayerVehicle.transform.GetComponent<VehicleHealth>();
            if (car == null || car.Invulnerable) return;
            car.Invulnerable = true;
            shieldedCar = car;
        }

        private void ReleaseShield()
        {
            if (shieldedCar != null) shieldedCar.Invulnerable = false;
            shieldedCar = null;
        }

        private void HandlePlayerDamage(vDamage damage)
        {
            if (damage != null && Time.frameCount == vetoFrame && damage.damageType == PoliceShotDamageType) damage.damageValue = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ShotsFired = 0;
            ShotsCalledOff = 0;
        }
    }
}
