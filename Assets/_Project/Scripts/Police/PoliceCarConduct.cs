using System.Collections.Generic;
using OpenworldCrime.UI;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Police
{
    /// <summary>
    /// No police car drives, watches or shoots without a crew (added to each pooled cruiser by <see cref="PoliceFieldRules"/>;
    /// per-instance). <see cref="PoliceCarUnit"/> goes back to chasing once its crew is back in, gave up or died, whoever is left in
    /// the seats: with both officers shot the empty car kept driving at the suspect, firing from its window and reporting where he
    /// was. Runs after the unit each frame:
    /// - Driver's seat empty, passenger still in the car, car about to drive: he takes the wheel.
    /// - Nobody in the car and none of its officers left on foot: the car is abandoned. It is braked where it stands, lights, siren
    ///   and map blip off, and its unit is switched off, so it no longer counts as a police car on the job (the dispatcher sends
    ///   another). It goes back to the pool once it is out of view and Abandoned Keep Distance from the camera.
    /// Reads a few flags per frame; crew and out-of-view checks run at Check Interval.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public class PoliceCarConduct : MonoBehaviour
    {
        [Tooltip("An abandoned car is removed once out of view and at least this far (m) from the camera.")]
        [SerializeField, Min(10f)] private float abandonedKeepDistance = 60f;
        [SerializeField, Min(0.1f)] private float checkInterval = 0.5f;

        private PoliceCarUnit unit;
        private PoliceDispatcher dispatcher;
        private VehicleHealth health;
        private PoliceSidearm gun;
        private PoliceLightBar lightBar;
        private AudioSource siren;
        private MapBlip mapBlip;
        private float nextCheck;

        /// <summary>True while the car stands where its crew left it for good.</summary>
        public bool IsAbandoned { get; private set; }

        public void Initialise(PoliceDispatcher owner)
        {
            dispatcher = owner;
            unit = GetComponent<PoliceCarUnit>();
            health = GetComponent<VehicleHealth>();
            gun = GetComponentInChildren<PoliceSidearm>(true);
            lightBar = GetComponentInChildren<PoliceLightBar>(true);
            siren = PoliceUnitFields.Get<AudioSource>(unit, "siren");
            mapBlip = PoliceUnitFields.Get<MapBlip>(unit, "mapBlip");
            enabled = unit != null && dispatcher != null;
            if (!enabled) Debug.LogWarning($"[{nameof(PoliceCarConduct)}] '{name}' has no PoliceCarUnit or dispatcher.", this);
        }

        // The car went back to the pool (recalled, busted, retired here): its unit must be ready for the next call-out.
        private void OnDisable()
        {
            if (gun != null) gun.Suppressed = false;
            if (!IsAbandoned) return;
            IsAbandoned = false;
            if (health != null) health.OnWreckCleanup -= Retire;
            if (unit != null) unit.enabled = true;
        }

        private void Update()
        {
            if (unit == null) return;
            if (IsAbandoned)
            {
                if (Time.time < nextCheck) return;
                nextCheck = Time.time + checkInterval;
                if (dispatcher.CanVanish(transform.position, abandonedKeepDistance)) Retire();
                return;
            }
            PoliceCarUnit.UnitState state = unit.State;
            PoliceCarCrew crew = unit.Crew;
            if (state == PoliceCarUnit.UnitState.Inactive || state == PoliceCarUnit.UnitState.Wrecked || crew == null) return;

            bool driver = crew.IsOccupied(PoliceCarCrew.DriverSeat);
            bool passenger = crew.IsOccupied(PoliceCarCrew.PassengerSeat);
            if (gun != null) gun.Suppressed = !driver && !passenger;
            if (driver) return;
            if (passenger)
            {
                if (state != PoliceCarUnit.UnitState.Deployed) MovePassengerToWheel(crew);
                return;
            }
            // Parked with the seats empty: its officers may still be out on foot and come back.
            if (state == PoliceCarUnit.UnitState.Deployed)
            {
                if (Time.time < nextCheck) return;
                nextCheck = Time.time + checkInterval;
                if (HasCrewOnFoot()) return;
            }
            Abandon();
        }

        private bool HasCrewOnFoot()
        {
            IReadOnlyList<PoliceOfficerUnit> officers = PoliceOfficerUnit.Active;
            for (int i = 0; i < officers.Count; i++) if (officers[i].HomeCar == unit) return true;
            return false;
        }

        private static void MovePassengerToWheel(PoliceCarCrew crew)
        {
            int officer = crew.RosterIndexAt(PoliceCarCrew.PassengerSeat);
            crew.SetSeated(PoliceCarCrew.PassengerSeat, false);
            crew.Reserve(PoliceCarCrew.DriverSeat, officer);
            crew.SetSeated(PoliceCarCrew.DriverSeat, true);
        }

        private void Abandon()
        {
            IsAbandoned = true;
            nextCheck = Time.time + checkInterval;
            if (TryGetComponent(out ChaseDriver chase)) chase.SetStopped(true);
            PoliceLights.SetFlashing(lightBar, false);
            if (siren != null) siren.Stop();
            if (mapBlip != null) mapBlip.enabled = false;
            if (gun != null) gun.Suppressed = true;
            // Blown up later, the wreck is cleared through us (with nobody listening VehicleHealth would destroy the pooled car).
            if (health != null) health.OnWreckCleanup += Retire;
            // Off: the unit leaves PoliceCarUnit.Active, so the car is no witness, no shooter and no car on the job any more.
            unit.enabled = false;
        }

        private void Retire() => dispatcher.Release(unit); // deactivates the car: OnDisable puts the unit back in order
    }
}
