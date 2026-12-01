using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Dev probe (play mode only, added by MCP, never saved in a scene): passenger-side / driver-side get-in camera.
    /// Runs scenarios one after another (enter, screenshots at door open / mid swing / mid slide / seated / driving, per-frame
    /// camera motion log, then exit). Log + screenshots to <see cref="folder"/>.
    /// </summary>
    [DefaultExecutionOrder(2000)] // after VehicleEntryCamera (100) and the vehicle camera placed themselves
    public class PassengerEntryCameraProbe : MonoBehaviour
    {
        public string folder = "Captures/Fixes7";
        public string parkedName = "Drivable_GWagon";
        public string driverSideName = "Drivable_Car5";
        public string wallName = "Drivable_LandSover";
        public bool runWall = true, runDriver = true;
        public string trafficFilter = "";
        public bool Done { get; private set; }
        public string Log => log.ToString();

        private readonly StringBuilder log = new StringBuilder();
        private PlayerVehicleInteraction pvi;
        private Camera playerCamera;
        private string prefix;
        private bool climbed, entered;
        private float climbTime, enteredTime, enterStartTime;
        private float maxLocalX;
        private bool slideShot;
        private bool tracking;
        private Vector3 lastPos;
        private Quaternion lastRot;
        private bool hasLast;
        private Camera lastCam;
        private readonly List<string> frames = new List<string>();
        private float maxStepAroundEnter, maxAngleAroundEnter;

        private void Shot(string name) => ScreenCapture.CaptureScreenshot(folder + "/" + prefix + "_" + name + ".png");

        private IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            pvi = GameObject.Find("Player_Jason").GetComponent<PlayerVehicleInteraction>();
            playerCamera = Camera.main;
            pvi.OnVehicleEnterStarted += v => { enterStartTime = Time.time; Mark("EnterStarted"); };
            pvi.OnVehicleClimbStarted += v => { climbed = true; climbTime = Time.time; Mark("ClimbStarted passengerSide=" + pvi.IsEnteringFromPassengerSide); };
            pvi.OnVehicleEntered += v => { entered = true; enteredTime = Time.time; Mark("Entered"); };
            yield return new WaitForSeconds(1f);

            yield return Run("GWagon", Find(parkedName), true, false);
            if (runWall) yield return Run("Wall", Find(wallName), true, true);
            if (runDriver) yield return Run("DriverSide", Find(driverSideName), false, false);
            yield return Run("Traffic", FindTraffic(), true, false);
            File.WriteAllText(folder + "/probe_log.txt", log.ToString());
            Done = true;
        }

        private IVehicleInteractionTarget Find(string n)
        {
            var go = GameObject.Find(n);
            return go != null ? go.GetComponent<IVehicleInteractionTarget>() : null;
        }

        private IVehicleInteractionTarget FindTraffic()
        {
            TrafficVehicleAdapter best = null;
            float bestD = 2000f;
            foreach (var t in FindObjectsByType<TrafficVehicleAdapter>(FindObjectsSortMode.None))
            {
                if (!t.HasDriver || !t.CanEnter || t.GetPassengerEnterPoint() == null || !t.name.Contains(trafficFilter)) continue;
                float d = Vector3.Distance(t.transform.position, pvi.transform.position);
                if (d < bestD) { bestD = d; best = t; }
            }
            if (best != null) log.AppendLine("Traffic target " + best.name + " d=" + bestD.ToString("F0"));
            return best;
        }

        private void Mark(string s)
        {
            log.AppendLine(string.Format("  [{0:F2}] {1} {2}", Time.time, prefix, s));
        }

        private void Teleport(Vector3 p, Quaternion r)
        {
            var rb = pvi.GetComponent<Rigidbody>();
            pvi.transform.SetPositionAndRotation(p, r);
            if (rb != null) { rb.position = p; rb.rotation = r; rb.linearVelocity = Vector3.zero; }
        }

        private IEnumerator Run(string name, IVehicleInteractionTarget target, bool passenger, bool wall)
        {
            prefix = name;
            log.AppendLine("== " + name);
            if (target == null) { log.AppendLine("  no target"); yield break; }
            Transform car = target.transform;
            GameObject wallGo = null;
            if (wall)
            {
                // Building wall 1.2 m behind the rear bumper.
                Bounds b = new Bounds(car.position, Vector3.zero);
                foreach (var c in target.GetColliders()) if (c != null && !c.isTrigger) b.Encapsulate(c.bounds);
                float rear = 0f;
                foreach (var c in target.GetColliders()) if (c != null && !c.isTrigger)
                    rear = Mathf.Max(rear, Vector3.Dot(c.bounds.center - car.position, -car.forward) + c.bounds.extents.magnitude * 0.0f);
                float halfLen = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(car.forward.x), Mathf.Abs(car.forward.y), Mathf.Abs(car.forward.z))));
                wallGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wallGo.name = "Probe Wall";
                wallGo.transform.SetPositionAndRotation(car.position - car.forward * (halfLen + 1.2f + 0.5f) + Vector3.up * 4f, Quaternion.LookRotation(car.forward));
                wallGo.transform.localScale = new Vector3(14f, 10f, 1f);
                log.AppendLine("  wall at " + (halfLen + 1.2f) + " m behind centre (halfLen " + halfLen.ToString("F2") + ")");
                yield return new WaitForFixedUpdate();
            }

            Transform point = passenger ? ((IVehiclePassengerSide)target).GetPassengerEnterPoint() : target.GetEnterPoint();
            Vector3 back = -point.forward; back.y = 0f; back.Normalize();
            Vector3 start = point.position + back * 2.5f;
            Teleport(start, Quaternion.LookRotation(-back));
            if (playerCamera != null) { var tpc = FindAnyObjectByType<Invector.vCamera.vThirdPersonCamera>(); if (tpc != null) tpc.ResetAngleWithoutSmooth(); }
            yield return new WaitForSeconds(0.6f);

            climbed = entered = false; slideShot = false; maxLocalX = 0f;
            maxStepAroundEnter = maxAngleAroundEnter = 0f;
            frames.Clear();
            hasLast = false; tracking = true;
            bool ok = pvi.RequestEnter(target);
            Mark("RequestEnter=" + ok + " state=" + pvi.State);
            if (!ok) { tracking = false; if (wallGo) Destroy(wallGo); yield break; }

            float t0 = Time.time;
            bool doorShot = false, swingShot = false, swingEndShot = false, seatShot = false;
            while (!entered && Time.time - t0 < 25f)
            {
                if (!doorShot && pvi.State == VehicleInteractionState.Entering && enterStartTime > t0 && Time.time - enterStartTime > 0.9f && !climbed) { doorShot = true; Shot("1_door_open"); }
                if (climbed && !swingShot && Time.time - climbTime >= 0.3f) { swingShot = true; Shot("2_mid_swing"); LogVis("midSwing"); }
                if (climbed && !swingEndShot && Time.time - climbTime >= 0.72f) { swingEndShot = true; Shot("3_swing_end_climb_done"); LogVis("climbDone"); }
                if (climbed && passenger && !seatShot && Time.time - climbTime >= 0.85f) { seatShot = true; Shot("3b_passenger_seat"); AltShots("3b_passenger_seat"); }
                if (climbed && passenger && !slideShot && Time.time - climbTime >= 1.3f) { slideShot = true; Shot("4_mid_slide"); LogVis("midSlide"); AltShots("4_mid_slide"); }
                if (climbed && !doorShot) { doorShot = true; Shot("1_door_open_atclimb"); }
                yield return null;
            }
            if (!entered) { Mark("TIMEOUT state=" + pvi.State); tracking = false; if (wallGo) Destroy(wallGo); yield break; }
            yield return null;
            Shot("5_seated_blend_start");
            yield return new WaitForSeconds(0.5f);
            Shot("5b_seated_mid_blend");
            yield return new WaitForSeconds(1.2f);
            Shot("6_driving_view");
            yield return new WaitForSeconds(0.3f);
            tracking = false;
            log.AppendLine(string.Format("  climb->entered {0:F2}s, max cam step around Entered (+-0.3s) {1:F3} m, max angle {2:F2} deg",
                enteredTime - climbTime, maxStepAroundEnter, maxAngleAroundEnter));
            foreach (var f in frames) log.AppendLine(f);

            pvi.RequestExit();
            float te = Time.time;
            while (pvi.State != VehicleInteractionState.OnFoot && Time.time - te < 8f) yield return null;
            Mark("exit state=" + pvi.State);
            yield return new WaitForSeconds(1f);
            if (wallGo) Destroy(wallGo);
        }

        public float[] altHeights = { 0.9f, 1.2f, 1.35f, 1.5f };
        public float[] altDistances = { 4.5f, 4.5f, 4.5f, 4.5f };
        public float[] altLooks = { 0.8f, 0.95f, 1.0f, 1.0f };
        private Camera altCam;
        private RenderTexture altRt;

        // Same view as the entry camera would use with other height/distance values (no wall check), rendered offscreen.
        private void AltShots(string name)
        {
            var v = pvi.CurrentVehicle;
            if (v == null || (v as Object) == null || playerCamera == null) return;
            Transform car = v.transform, seat = v.GetDriverSeat();
            Vector3 middle = (seat.position + VehiclePassengerSide.MirrorPoint(car, seat.position)) * 0.5f;
            Vector3 behind = -car.forward; behind.y = 0f; behind.Normalize();
            if (altCam == null)
            {
                altCam = Instantiate(playerCamera.gameObject).GetComponent<Camera>();
                foreach (var b in altCam.GetComponents<Behaviour>()) if (!(b is Camera)) b.enabled = false;
                foreach (var al in altCam.GetComponents<AudioListener>()) Destroy(al);
                altCam.enabled = false;
                altRt = new RenderTexture(1280, 548, 24);
            }
            altCam.fieldOfView = playerCamera.fieldOfView;
            for (int i = 0; i < altHeights.Length; i++)
            {
                Vector3 pos = middle + behind * altDistances[i] + Vector3.up * altHeights[i];
                Vector3 focus = middle + Vector3.up * altLooks[i];
                altCam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(focus - pos));
                altCam.targetTexture = altRt;
                altCam.Render();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = altRt;
                var tex = new Texture2D(altRt.width, altRt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, altRt.width, altRt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(folder + "/" + prefix + "_" + name + "_alt_h" + altHeights[i] + "_l" + altLooks[i] + ".png", tex.EncodeToPNG());
                Destroy(tex);
            }
        }

        // Is the character's head seen from the camera (first non-player hit on the line)?
        private void LogVis(string label)
        {
            Camera cam = ActiveCam();
            Animator a = pvi.GetComponent<Animator>();
            Transform head = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.Head) : null;
            Transform hips = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (cam == null || head == null) return;
            log.AppendLine("  " + label + " cam=" + cam.name + " pos=" + cam.transform.position.ToString("F2") + " head " + Seen(cam, head.position) + " hips " + Seen(cam, hips.position)
                + " headViewport=" + cam.WorldToViewportPoint(head.position).ToString("F2"));
        }

        private string Seen(Camera cam, Vector3 p)
        {
            Vector3 o = cam.transform.position;
            var hits = Physics.RaycastAll(o, (p - o).normalized, Vector3.Distance(o, p) - 0.05f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; string what = "clear";
            foreach (var h in hits)
            {
                if (h.transform.IsChildOf(pvi.transform)) continue;
                if (h.distance < best) { best = h.distance; what = "blocked by " + h.collider.name; }
            }
            return what;
        }

        private Camera ActiveCam()
        {
            if (playerCamera != null && playerCamera.isActiveAndEnabled) return playerCamera;
            var v = pvi.CurrentVehicle;
            return v != null && (v as Object) != null ? v.GetActiveCamera() : null;
        }

        private void LateUpdate()
        {
            if (!tracking) return;
            Camera cam = ActiveCam();
            if (cam == null) return;
            Vector3 p = cam.transform.position; Quaternion r = cam.transform.rotation;
            if (hasLast)
            {
                float step = Vector3.Distance(p, lastPos), ang = Quaternion.Angle(r, lastRot);
                bool nearEnter = entered ? Time.time - enteredTime < 0.3f : (climbed && Time.time - climbTime > 0f && false);
                if (entered && Time.time - enteredTime < 0.3f || (!entered && pvi.State == VehicleInteractionState.Entering && climbed && Time.time - climbTime > 1.4f))
                {
                    maxStepAroundEnter = Mathf.Max(maxStepAroundEnter, step);
                    maxAngleAroundEnter = Mathf.Max(maxAngleAroundEnter, ang);
                }
                if (climbed || entered)
                    {
                    var v = pvi.CurrentVehicle; Transform car = v != null && (v as Object) != null ? v.transform : null;
                    string local = car != null ? car.InverseTransformPoint(p).ToString("F2") : "-";
                    string par = cam.transform.parent != null && car != null ? cam.transform.parent.name + " yawVsCar=" + Vector3.SignedAngle(car.forward, cam.transform.parent.forward, Vector3.up).ToString("F1") : "";
                    frames.Add(string.Format("    f t={0:F2} cam={1} local={2} step={3:F3} ang={4:F2} dt={5:F3}{6} {7}", Time.time - climbTime, cam.name, local, step, ang, Time.deltaTime, cam != lastCam ? " SWITCH" : "", par));
                }
                if (nearEnter) { }
            }
            lastPos = p; lastRot = r; lastCam = cam; hasLast = true;
        }
    }
}
