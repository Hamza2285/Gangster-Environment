using System.Collections;
using System.IO;
using System.Text;
using OpenworldCrime.Pedestrians;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Dev runner (play mode only, added by MCP, never saved in a scene): car health bar, speed readout and driving stunt popups.
    /// In the city: Jason drives a car past a stopped traffic car (~0.9 m gap, close call) and a pedestrian (~1 m, near miss),
    /// then shoots the traffic car (its bar). On a flat test pad far from the city: damage to his own car (bar), a straight run
    /// (speed readout) and a handbrake drift. Screenshots + a log of every stunt event to <see cref="folder"/>.
    /// </summary>
    public class DrivingHudTestRunner : MonoBehaviour
    {
        public string folder = "Captures/Fixes8";
        public string carName = "Drivable_Khodge2";
        public Vector3 padCentre = new Vector3(-1600f, 400f, 600f);
        public bool runCity = true, runPad = true;
        public bool Done { get; private set; }

        private readonly StringBuilder log = new StringBuilder();
        private RCC_CarControllerV3 rcc;
        private Rigidbody body;
        private PlayerVehicleInteraction pvi;
        private float throttle, brake, steer, handbrake, holdKmh = -1f;
        private bool sampling;
        private TrafficVehicleAdapter pickedTraffic;
        private PedestrianDamage pickedPed;
        private float nextSample;

        private void Shot(string name) => ScreenCapture.CaptureScreenshot(folder + "/" + name + ".png");
        private void Log(string s) => log.AppendLine(string.Format("[{0:F2}] {1}", Time.time, s));

        private void OnEnable()
        {
            PlayerDrivingStunts.OnDriftProgress += p => Log("drift progress " + p);
            PlayerDrivingStunts.OnStuntScored += (t, p, v) => Log("SCORED " + t + " points=" + p + " value=" + v.ToString("F2"));
            PlayerDrivingStunts.OnDriftLost += () => Log("drift lost");
        }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            yield return new WaitForSeconds(4f); // the police dispatcher is not ready in the first moments (car theft report)
            pvi =GameObject.Find("Player_Jason").GetComponent<PlayerVehicleInteraction>();
            GameObject carGo = GameObject.Find(carName);
            var vehicle = carGo.GetComponent<IVehicleController>();
            rcc = carGo.GetComponent<RCC_CarControllerV3>();
            body = carGo.GetComponent<Rigidbody>();
            var health = carGo.GetComponent<VehicleHealth>();

            // Picked (and spawners stopped) before getting in: the pools empty the street around a driving player.
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                string n = mb.GetType().Name;
                if (n == "TSTrafficSpawner" || n == "PedestrianSpawner" || n == "TrafficSimulationLOD") { mb.enabled = false; Log("disabled " + n); }
            }
            foreach (var t in TrafficVehicleAdapter.ActiveCars) if (t != null && !t.IsWrecked && !t.IsPolice) { pickedTraffic = t; break; }
            foreach (var pd in PedestrianDamage.Active) if (pd != null && !pd.IsDead && !pd.IsSeated && !pd.IsDown) { pickedPed = pd; break; }
            if (pickedTraffic != null)
                foreach (var b in pickedTraffic.GetComponentsInChildren<Behaviour>())
                {
                    string n = b.GetType().Name;
                    if (n.StartsWith("TS") || n == "TrafficSimulationLOD" || n == "TrafficVehicleDriver") { b.enabled = false; Log("traffic: disabled " + n); }
                }
            if (pickedPed != null)
                foreach (var b in pickedPed.GetComponentsInChildren<Behaviour>())
                    if (b is UnityEngine.AI.NavMeshAgent || b.GetType().Name == "PedestrianWalker") b.enabled = false;
            Log("enter=" + pvi.EnterInstant(vehicle) + " state=" + pvi.State);
            yield return new WaitForSeconds(1.5f);
            rcc.externalController = true;
            rcc.SetCanControl(true);
            rcc.StartEngine(true);
            var assist = carGo.GetComponent<VehicleDriftAssist>();
            if (assist != null) assist.ActiveWhenScripted = true;

            if (runCity) yield return City();
            if (runPad) yield return Pad(health);

            rcc.externalController = false;
            File.WriteAllText(folder + "/driving_hud_log.txt", log.ToString());
            Done = true;
        }

        private IEnumerator City()
        {
            TrafficVehicleAdapter traffic = pickedTraffic;
            PedestrianDamage ped = pickedPed;
            Log("traffic cars=" + TrafficVehicleAdapter.ActiveCars.Count + " peds=" + PedestrianDamage.Active.Count);

            MakePad();
            Vector3 f = Vector3.forward, r = Vector3.right;
            Vector3 start = padCentre - f * 250f;
            Place(start + Vector3.up * 0.6f, Quaternion.LookRotation(f));
            if (traffic == null) yield break;
            var trb = traffic.GetComponent<Rigidbody>();
            trb.isKinematic = true;
            Vector3 tp = start + f * 90f + r * (1.0f + 1.0f + 0.9f) + Vector3.up * 0.05f;
            trb.position = tp; trb.rotation = Quaternion.LookRotation(f);
            traffic.transform.SetPositionAndRotation(tp, Quaternion.LookRotation(f));
            Physics.SyncTransforms();
            Log("traffic " + traffic.name + " at " + tp);
            if (ped != null)
            {
                foreach (var bh in ped.GetComponentsInChildren<Behaviour>())
                    if (bh is UnityEngine.AI.NavMeshAgent || bh.GetType().Name == "PedestrianWalker") bh.enabled = false;
                var prb = ped.GetComponent<Rigidbody>();
                Vector3 pp = start + f * 170f - r * (1.0f + 1.05f + 0.3f);
                if (prb != null) prb.position = pp;
                ped.transform.position = pp;
                if (!ped.gameObject.activeSelf) ped.gameObject.SetActive(true);
                Log("ped " + ped.name + " at " + pp + " active=" + ped.isActiveAndEnabled + " inList=" + System.Linq.Enumerable.Contains(PedestrianDamage.Active, ped));
            }
            yield return new WaitForSeconds(0.5f);

            holdKmh = 72f;
            float tc = Time.time;
            bool ccShot = false, nmShot = false;
            var stunts = pvi.GetComponent<PlayerDrivingStunts>();
            var clearanceMethod = typeof(PlayerDrivingStunts).GetMethod("CarClearance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var boxField = typeof(PlayerDrivingStunts).GetField("localBox", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            float minClear = float.MaxValue;
            while (Time.time - tc < 14f)
            {
                float along = Vector3.Dot(rcc.transform.position - start, f);
                if (along > 70f && along < 110f && stunts != null)
                {
                    Bounds box = (Bounds)boxField.GetValue(stunts);
                    float c = (float)clearanceMethod.Invoke(stunts, new object[] { traffic.GetColliders(), rcc.transform.TransformPoint(box.center) });
                    if (c < minClear || Time.frameCount % 10 == 0) { minClear = Mathf.Min(minClear, c); Log("  dist=" + Vector3.Distance(rcc.transform.position, traffic.transform.position).ToString("F1") + " colliderPos=" + traffic.GetColliders()[0].bounds.center + " centre=" + rcc.transform.TransformPoint(box.center) + " " + "  clearance " + c.ToString("F2") + " stuntsEnabled=" + stunts.enabled + " kmh=" + (body.linearVelocity.magnitude * 3.6f).ToString("F0") + " trafficActive=" + traffic.isActiveAndEnabled); }
                }
                if (!ccShot && along > 95f) { ccShot = true; yield return new WaitForSeconds(0.7f); Shot("13_close_call_popup"); }
                if (!nmShot && along > 175f) { nmShot = true; yield return new WaitForSeconds(0.6f); Shot("14_near_miss_popup"); break; }
                yield return null;
            }
            if (ped != null) Log("ped inList=" + System.Linq.Enumerable.Contains(PedestrianDamage.Active, ped) + " now at " + ped.transform.position + " dead=" + ped.IsDead + " down=" + ped.IsDown + " active=" + ped.isActiveAndEnabled);
            Log("traffic now at " + traffic.transform.position);
            Log("city run done along=" + Vector3.Dot(rcc.transform.position - start, f).ToString("F0") + " kmh=" + (body.linearVelocity.magnitude * 3.6f).ToString("F0"));

            holdKmh = 0f;
            yield return new WaitForSeconds(2.5f);
            holdKmh = -1f; throttle = 0f; brake = 0f; handbrake = 1f;
            Vector3 bp = rcc.transform.position + Flat(rcc.transform.forward) * 9f + Vector3.up * 0.05f;
            trb.position = bp; traffic.transform.position = bp;
            yield return new WaitForSeconds(0.4f);
            var th = traffic.GetComponent<VehicleHealth>();
            th.ApplyDamage(300f, pvi.transform);
            yield return new WaitForSeconds(0.3f);
            Shot("17_traffic_car_bar_hit");
            th.ApplyDamage(300f, pvi.transform);
            yield return new WaitForSeconds(0.7f);
            Shot("18_traffic_car_bar_second_hit");
            Log("traffic health " + th.CurrentHealth + "/" + th.MaxHealth);
            handbrake = 0f;
            trb.position = bp + Vector3.right * 40f; traffic.transform.position = bp + Vector3.right * 40f;
        }

        private GameObject padObject;

        private void MakePad()
        {
            if (padObject != null) return;
            padObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            padObject.name = "Test Pad";
            padObject.transform.position = padCentre - Vector3.up * 0.5f;
            padObject.transform.localScale = new Vector3(1200f, 1f, 1200f);
        }

        private IEnumerator Pad(VehicleHealth health)
        {
            MakePad();
            Place(padCentre + Vector3.up * 0.6f, Quaternion.identity);
            yield return new WaitForSeconds(1f);

            health.ApplyDamage(220f, null);
            yield return new WaitForSeconds(0.25f);
            Shot("10_own_car_bar_hit");
            yield return new WaitForSeconds(0.9f);
            health.ApplyDamage(260f, null);
            yield return new WaitForSeconds(0.5f);
            Shot("11_own_car_bar_second_hit");
            Log("own car health " + health.CurrentHealth + "/" + health.MaxHealth);

            holdKmh = 70f;
            float t0 = Time.time;
            while (Time.time - t0 < 5f) yield return null;
            Shot("12_speed_readout_driving");
            Log("speed " + (body.linearVelocity.magnitude * 3.6f).ToString("F0"));

            // Drift: speed up, flick with the handbrake, then hold a turn on the throttle.
            holdKmh = 90f;
            t0 = Time.time;
            while (Time.time - t0 < 3f) yield return null;
            holdKmh = -1f; throttle = 0.6f; steer = 1f; handbrake = 1f;
            sampling = true;
            yield return new WaitForSeconds(0.9f);
            handbrake = 0f; throttle = 1f; steer = 0.7f;
            t0 = Time.time;
            bool driftShot = false;
            while (Time.time - t0 < 3f)
            {
                if (!driftShot && Time.time - t0 > 1.0f) { driftShot = true; Shot("15_drift_running"); }
                yield return null;
            }
            steer = 0f; throttle = 0.4f;
            yield return new WaitForSeconds(0.9f);
            sampling = false;
            Shot("16_drift_result");
            yield return new WaitForSeconds(1.5f);
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }

        private static bool PathClear(Vector3 from, Vector3 dir, float length)
        {
            return !Physics.BoxCast(from + Vector3.up * 1.2f, new Vector3(1.1f, 0.5f, 0.5f), dir, Quaternion.LookRotation(dir), length, ~0, QueryTriggerInteraction.Ignore);
        }

        private static Vector3 Ground(Vector3 p)
        {
            return Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : p;
        }

        private void Place(Vector3 p, Quaternion r)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = p;
            body.rotation = r;
            rcc.transform.SetPositionAndRotation(p, r);
        }

        private void FixedUpdate()
        {
            if (!sampling || body == null || Time.time < nextSample) return;
            nextSample = Time.time + 0.2f;
            Vector3 v = body.linearVelocity; v.y = 0f;
            Vector3 f = rcc.transform.forward; f.y = 0f;
            int grounded = 0;
            foreach (var w in rcc.GetComponentsInChildren<WheelCollider>()) if (w.isGrounded) grounded++;
            Log("  sample kmh=" + (v.magnitude * 3.6f).ToString("F0") + " angle=" + Vector3.Angle(f, v).ToString("F1") + " grounded=" + grounded);
        }

        private void Update()
        {
            if (rcc == null || !rcc.externalController) return;
            float t = throttle, b = brake;
            if (holdKmh >= 0f)
            {
                float v = Vector3.Dot(body.linearVelocity, rcc.transform.forward) * 3.6f;
                t = Mathf.Clamp01((holdKmh - v) / 6f);
                b = Mathf.Clamp01((v - holdKmh - 4f) / 12f);
            }
            rcc.throttleInput = t;
            rcc.brakeInput = b;
            rcc.steerInput = steer;
            rcc.handbrakeInput = handbrake;
        }
    }
}
