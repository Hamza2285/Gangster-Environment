using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Dev probe (play mode only, added by MCP, never saved in a scene): drives the player's RCC car into a wall, a pole and
    /// another car (and gets it rammed) with the steering held at exactly 0, then keeps light throttle on and logs, from 0.5 s to
    /// 2.5 s after the hit, the yaw rate, heading change, front wheel steer angles and RCC's wheel damage (toe). A last pass
    /// takes several hits in a row without repair and then drives straight. Log to <see cref="folder"/>.
    /// </summary>
    public class ImpactYawProbe : MonoBehaviour
    {
        public string folder = "Captures/DrivingFixes";
        public string label = "run";
        public RCC_CarControllerV3 car;
        public RCC_CarControllerV3 obstacleCar;
        public Vector3 origin = new Vector3(-600f, 27.8f, -134f);
        public float approachKmh = 60f;
        public float throttleAfterHit = 0.5f;
        public bool Done { get; private set; }
        public string Log => log.ToString();

        private readonly StringBuilder log = new StringBuilder();
        private Rigidbody body;
        private readonly List<GameObject> spawned = new List<GameObject>();

        private IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            body = car.GetComponent<Rigidbody>();
            var assist = car.GetComponent<VehicleDriftAssist>();
            if (assist != null) assist.ActiveWhenScripted = true;
            log.AppendLine($"== {label} style={DrivingStyleSetting.Current} car={car.name} wheelDamage={car.useWheelDamage} steerHelper={car.steeringHelper}({car.steerHelperLinearVelStrength:F2}/{car.steerHelperAngularVelStrength:F2}) traction={car.tractionHelper} angDrag={car.angularDragHelper} counterSteer={car.useCounterSteering}");
            yield return Run("straight (no hit)", null, true);
            yield return Run("wall scrape 12deg (left side)", () => Wall(12f), true);
            yield return Run("wall scrape 25deg (left side)", () => Wall(25f), true);
            yield return Run("pole clip, front-left corner", () => Pole(0.85f), true);
            yield return Run("pole clip, front-right corner", () => Pole(-0.85f), true);
            yield return Run("car corner clip (front-right)", () => ParkedCar(), true);
            yield return Run("rammed in the left rear by a car", () => Ram(), true);
            // Several hits in a row, no repair in between, then a straight run.
            yield return Run("accumulated: pole clip L #1", () => Pole(0.85f), true);
            yield return Run("accumulated: pole clip R #2", () => Pole(-0.85f), false);
            yield return Run("accumulated: wall scrape #3", () => Wall(25f), false);
            yield return Run("accumulated: car clip #4", () => ParkedCar(), false);
            yield return Run("accumulated: straight after 4 hits", null, false);
            car.externalController = false;
            if (assist != null) assist.ActiveWhenScripted = false;
            File.AppendAllText(folder + "/impact_yaw_log.txt", log.ToString());
            Done = true;
        }

        // A short wall coming in from the left (+Z) side of the lane at 'angle' to the car's path: a glancing scrape.
        private GameObject Wall(float angle)
        {
            var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
            w.name = "Probe Wall";
            Quaternion rot = Quaternion.Euler(0f, 90f + angle, 0f); // long axis turned from +X towards -Z by 'angle'
            Vector3 along = rot * Vector3.forward;
            // The wall's end that meets the lane is at the car's left edge, 24 m ahead; the wall extends back out to the left.
            Vector3 contact = origin + Vector3.right * 24f + Vector3.forward * 0.6f;
            w.transform.SetPositionAndRotation(contact - along * 3f + Vector3.up * 1.5f, rot);
            w.transform.localScale = new Vector3(0.5f, 3f, 6f);
            return w;
        }

        // A lamp-post-like pole that the car's front corner clips (side + = left of the car).
        private GameObject Pole(float side)
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            p.name = "Probe Pole";
            p.transform.position = origin + Vector3.right * 24f + Vector3.forward * side + Vector3.up * 2f;
            p.transform.localScale = new Vector3(0.3f, 2f, 0.3f);
            return p;
        }

        // Another car standing just right of the lane: our front-right corner clips its rear corner.
        private GameObject ParkedCar()
        {
            if (obstacleCar == null) return null;
            Place(obstacleCar, origin + Vector3.right * 26f + Vector3.forward * -1.6f, Quaternion.Euler(0f, 90f, 0f), Vector3.zero);
            return null;
        }

        // Another car coming in from the left at 45 km/h, timed to hit our left rear quarter.
        private GameObject Ram()
        {
            if (obstacleCar == null) return null;
            Place(obstacleCar, origin + Vector3.right * 14f + Vector3.forward * 14f, Quaternion.Euler(0f, 180f, 0f), Vector3.zero);
            // Rolling free (no handbrake, which RCC holds while nobody drives it).
            obstacleCar.externalController = true;
            obstacleCar.throttleInput = 0f;
            obstacleCar.brakeInput = 0f;
            obstacleCar.handbrakeInput = 0f;
            obstacleCar.steerInput = 0f;
            return null;
        }

        private void Place(RCC_CarControllerV3 other, Vector3 pos, Quaternion rot, Vector3 velocity)
        {
            var b = other.GetComponent<Rigidbody>();
            other.gameObject.SetActive(true);
            b.isKinematic = false;
            pos.y = origin.y + 0.4f;
            other.transform.SetPositionAndRotation(pos, rot);
            b.position = pos;
            b.rotation = rot;
            b.linearVelocity = velocity;
            b.angularVelocity = Vector3.zero;
        }

        private void ParkObstacleAway()
        {
            if (obstacleCar == null) return;
            obstacleCar.externalController = false;
            Place(obstacleCar, origin + new Vector3(10f, 0f, -30f), Quaternion.identity, Vector3.zero);
        }

        private void ResetCar(bool repair)
        {
            if (repair)
            {
                foreach (var w in car.allWheelColliders)
                {
                    w.damagedToe = 0f;
                    w.damagedCamber = 0f;
                    w.damagedCaster = 0f;
                }
            }
            var health = car.GetComponent<VehicleHealth>();
            if (health != null) health.Repair();
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            Quaternion rot = Quaternion.Euler(0f, 90f, 0f); // heading +X along the runway
            car.transform.SetPositionAndRotation(origin + Vector3.up * 0.4f, rot);
            body.position = car.transform.position;
            body.rotation = rot;
        }

        private void Hold(float throttle)
        {
            car.externalController = true;
            car.canControl = true;
            car.throttleInput = throttle;
            car.brakeInput = 0f;
            car.steerInput = 0f;
            car.handbrakeInput = 0f;
            car.boostInput = 0f;
        }

        private IEnumerator Run(string name, System.Func<GameObject> setup, bool repair)
        {
            foreach (var g in spawned) if (g != null) Destroy(g);
            spawned.Clear();
            ParkObstacleAway();
            ResetCar(repair);
            Hold(0f);
            yield return new WaitForSeconds(1.2f);
            bool ram = name.Contains("rammed");
            GameObject obstacle = setup != null ? setup() : null;
            if (obstacle != null) spawned.Add(obstacle);
            yield return new WaitForFixedUpdate();

            if (!car.engineRunning) car.StartEngine(true);
            body.linearVelocity = car.transform.forward * (approachKmh / 3.6f);
            float tStart = Time.time, tHit = setup == null ? Time.time : -1f;
            Vector3 prevVelocity = body.linearVelocity;
            float hMeasure = 0f, sumYaw = 0f, maxYaw = 0f, maxSteer = 0f, sumSteerAngle = 0f;
            int samples = 0;
            bool measuring = false;
            var rammer = obstacleCar != null ? obstacleCar.GetComponent<Rigidbody>() : null;
            while (Time.time - tStart < 7f)
            {
                Hold(tHit < 0f ? 0.25f : throttleAfterHit);
                // The rammer is launched so it arrives about 1 s after we start (we cover ~17 m, it covers ~12.5 m).
                if (ram && rammer != null && Time.time - tStart < 0.05f) rammer.linearVelocity = Vector3.back * 12.5f;
                yield return new WaitForFixedUpdate();
                Vector3 v = body.linearVelocity;
                if (tHit < 0f && (v - prevVelocity).magnitude > 1.0f) tHit = Time.time;
                prevVelocity = v;
                if (tHit < 0f) continue;
                float since = Time.time - tHit;
                if (since > 2.5f) break;
                if (since < 0.5f) continue;
                if (!measuring) { measuring = true; hMeasure = car.transform.eulerAngles.y; }
                float yawDeg = Vector3.Dot(body.angularVelocity, car.transform.up) * Mathf.Rad2Deg;
                float fl = car.FrontLeftWheelCollider.wheelCollider.steerAngle, fr = car.FrontRightWheelCollider.wheelCollider.steerAngle;
                sumYaw += yawDeg;
                maxYaw = Mathf.Max(maxYaw, Mathf.Abs(yawDeg));
                maxSteer = Mathf.Max(maxSteer, Mathf.Max(Mathf.Abs(fl), Mathf.Abs(fr)));
                sumSteerAngle += (fl + fr) * 0.5f;
                samples++;
            }
            if (tHit < 0f || samples == 0)
            {
                log.AppendLine($"  {name}: no impact detected");
                yield break;
            }
            float hEnd = car.transform.eulerAngles.y;
            var toe = new StringBuilder();
            foreach (var w in car.allWheelColliders) toe.Append($"{w.name.Replace("Wheel_", "")}:{w.damagedToe:F2} ");
            log.AppendLine($"  {name}: 0.5-2.5 s after hit, steer 0, throttle {throttleAfterHit}: heading change {Mathf.DeltaAngle(hMeasure, hEnd):F1} deg, mean yaw {sumYaw / samples:F1} deg/s, max |yaw| {maxYaw:F1} deg/s, mean front steer angle {sumSteerAngle / samples:F2} deg (max |{maxSteer:F2}|), end speed {body.linearVelocity.magnitude * 3.6f:F0} km/h | toe {toe}");
        }

        private void OnDestroy()
        {
            foreach (var g in spawned) if (g != null) Destroy(g);
        }
    }
}
