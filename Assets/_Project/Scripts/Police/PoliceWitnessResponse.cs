using System.Collections.Generic;
using OpenworldCrime.Interiors;
using OpenworldCrime.Pedestrians;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Police
{
    /// <summary>
    /// Makes street officers react to what they see and hear (added at scene load next to the <see cref="PoliceDispatcher"/>; not a
    /// Singleton). Street officers are ordinary pedestrians until the dispatcher swaps one for a <see cref="PoliceOfficerUnit"/>, and it
    /// only does that inside <see cref="PoliceDispatcher.TryWitness"/>. <see cref="WantedManager"/> skips that call for crimes against
    /// the police (they always count), so a colleague shot in front of them left every street officer strolling on.
    /// - After each crime that counted, officers who saw it (or heard the shot) are swapped in, using the dispatcher's own rules.
    /// - While the player is wanted, street officers who can see him join in.
    /// - Beyond the on-foot limit of the current stars they may join up to the limit of Witness Cap Stars, so nobody who saw it walks on.
    /// Only the player's crimes are raised by these events, and nothing happens once the wanted level is lost.
    /// Low-frequency tick, no allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public class PoliceWitnessResponse : MonoBehaviour
    {
        [Tooltip("On-foot limit (Foot Units Per Star of this many stars) for officers who saw it themselves.")]
        [SerializeField, Range(1, 5)] private int witnessCapStars = 5;
        [Tooltip("Seconds between reactions (automatic fire reports a crime per shot).")]
        [SerializeField, Min(0.05f)] private float reactionInterval = 0.3f;
        [Tooltip("Seconds between checks for street officers who can see the wanted player.")]
        [SerializeField, Min(0.2f)] private float joinInterval = 1f;

        private PoliceDispatcher dispatcher;
        private PoliceSettings settings;
        // Pedestrian -> its walker when it is a street officer, null for everybody else (pooled people, so this stays small).
        private readonly Dictionary<PedestrianDamage, PedestrianWalker> officers = new Dictionary<PedestrianDamage, PedestrianWalker>();
        private CrimeReport pending;
        private bool hasPending;
        private float nextReaction;
        private float nextJoin;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var found = FindFirstObjectByType<PoliceDispatcher>();
            if (found != null && !found.TryGetComponent<PoliceWitnessResponse>(out _)) found.gameObject.AddComponent<PoliceWitnessResponse>();
        }

        private void Awake()
        {
            dispatcher = GetComponent<PoliceDispatcher>();
            // The designer's limits: the dispatcher's own copy is widened by PoliceFieldRules for every officer who joins here.
            PoliceFieldRules rules = null;
            if (dispatcher != null && !TryGetComponent(out rules)) rules = gameObject.AddComponent<PoliceFieldRules>();
            if (rules != null && rules.AssetSettings != null) settings = rules.AssetSettings;
            else settings = dispatcher != null ? dispatcher.Settings : null;
            if (settings != null) return;
            Debug.LogWarning($"[{nameof(PoliceWitnessResponse)}] No PoliceDispatcher with settings on '{name}'.", this);
            enabled = false;
        }

        private void OnEnable() => WantedManager.OnCrimeWitnessed += HandleCrime;

        private void OnDisable()
        {
            WantedManager.OnCrimeWitnessed -= HandleCrime;
            hasPending = false;
        }

        // Handled a frame later: the victim's damage must be finished before anybody is swapped. The worst crime of the burst wins.
        private void HandleCrime(CrimeReport report)
        {
            if (report.PhonedIn) return;
            if (hasPending && report.Type == CrimeType.GunshotFired) return;
            pending = report;
            hasPending = true;
        }

        private void Update()
        {
            float now = Time.time;
            WantedManager wanted = WantedManager.Instance;
            if (wanted == null || wanted.Stars == 0 || wanted.IsBustInProgress || IsInside())
            {
                hasPending = false;
                return;
            }
            if (hasPending && now >= nextReaction)
            {
                hasPending = false;
                nextReaction = now + reactionInterval;
                React(pending, wanted);
            }
            else if (now >= nextJoin)
            {
                nextJoin = now + joinInterval;
                // The player himself is what they see here; the report only carries his position (it adds no stars).
                React(new CrimeReport(CrimeType.AimedAtOfficer, wanted.PlayerPosition, null, false), wanted);
            }
        }

        private void React(CrimeReport report, WantedManager wanted)
        {
            int cap = Mathf.Max(wanted.Stars, witnessCapStars);
            if (!HasRoom(cap) || !AnyStreetOfficerPerceives(report)) return;
            dispatcher.TryWitness(report, cap);
        }

        private bool HasRoom(int stars)
        {
            int count = 0;
            IReadOnlyList<PoliceOfficerUnit> units = PoliceOfficerUnit.Active;
            for (int i = 0; i < units.Count; i++) if (units[i].IsAlive) count++;
            return count < settings.FootUnitsFor(stars);
        }

        private bool AnyStreetOfficerPerceives(CrimeReport report)
        {
            bool gunshot = report.Type == CrimeType.GunshotFired;
            Vector3 point = report.Position;
            IReadOnlyList<PedestrianDamage> people = PedestrianDamage.Active;
            for (int i = 0; i < people.Count; i++)
            {
                PedestrianDamage person = people[i];
                if (person == null) continue;
                if (!officers.TryGetValue(person, out PedestrianWalker walker))
                {
                    walker = person.GetComponent<PedestrianWalker>();
                    if (!PoliceDispatcher.IsStreetOfficer(walker)) walker = null;
                    officers.Add(person, walker);
                }
                if (walker == null || walker.State == PedestrianWalker.Mode.Down || person.IsDead) continue;
                Vector3 eye = walker.transform.position + Vector3.up * settings.eyeHeight;
                float sqr = (eye - point).sqrMagnitude;
                if (gunshot && sqr <= settings.hearingRadius * settings.hearingRadius) return true;
                if (sqr > settings.sightRadius * settings.sightRadius) continue;
                if (!Physics.Linecast(eye, point + Vector3.up * 1.2f, settings.sightBlockers, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        private static bool IsInside() => InteriorTravelManager.Instance != null && InteriorTravelManager.Instance.IsInside;
    }
}
