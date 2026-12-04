using UnityEngine;

namespace OpenworldCrime.Police
{
    /// <summary>
    /// Turns a pursuit car's gun point towards the suspect and moves it to the window on his side, so the muzzle flash and the
    /// tracer do not come out of the passenger window (or through the car) when he is on the driver's side. Added to each cruiser by
    /// <see cref="PoliceFieldRules"/>; per-instance. The car unit still decides when to fire.
    /// </summary>
    [DisallowMultipleComponent]
    public class PoliceCarGunAim : MonoBehaviour
    {
        [Tooltip("The suspect must be this far (m) over to the other side before the gun changes windows.")]
        [SerializeField, Min(0f)] private float sideSwitchDistance = 0.75f;

        private PoliceCarUnit unit;
        private Transform muzzle;
        private Vector3 passengerPoint;
        private bool driverSide;

        private void Awake()
        {
            unit = GetComponent<PoliceCarUnit>();
            var gun = GetComponentInChildren<PoliceSidearm>(true);
            if (unit == null || gun == null || gun.Muzzle == gun.transform)
            {
                enabled = false;
                return;
            }
            muzzle = gun.Muzzle;
            passengerPoint = transform.InverseTransformPoint(muzzle.position);
        }

        private void LateUpdate()
        {
            WantedManager wanted = WantedManager.Instance;
            if (wanted == null || !wanted.IsLethal || unit.State != PoliceCarUnit.UnitState.Pursue) return;
            Vector3 target = wanted.PlayerTarget.position + Vector3.up * (wanted.PlayerInVehicle ? 1f : 1.2f);
            float side = transform.InverseTransformPoint(target).x;
            if (side < -sideSwitchDistance) driverSide = CanFireFrom(PoliceCarCrew.DriverSeat);
            else if (side > sideSwitchDistance) driverSide = !CanFireFrom(PoliceCarCrew.PassengerSeat) && CanFireFrom(PoliceCarCrew.DriverSeat);
            Vector3 point = passengerPoint;
            if (driverSide) point.x = -point.x;
            Vector3 position = transform.TransformPoint(point);
            Vector3 direction = target - position;
            if (direction.sqrMagnitude < 0.01f) return;
            muzzle.SetPositionAndRotation(position, Quaternion.LookRotation(direction, Vector3.up));
        }

        private bool CanFireFrom(int seat) => unit.Crew == null || unit.Crew.IsOccupied(seat);
    }
}
