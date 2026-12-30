using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Dev probe (play mode only, added by MCP, never saved in a scene): carjacks traffic cars with a driver from the passenger
    /// side (and once from the driver side) and logs when the NPC driver starts to leave relative to the character being seated
    /// in the passenger seat, plus the witness / wanted reactions. Screenshots of the sequence. Log + shots to <see cref="folder"/>.
    /// </summary>
    public class CarjackTimingProbe : MonoBehaviour
    {
        public string folder = "Captures/DrivingFixes";
        public string label = "run";
        public int passengerRuns = 3;
        public bool driverSideRun = true;
        public bool switchToMiaFirst;
        public bool Done { get; private set; }
        public string Log => log.ToString();

        private readonly StringBuilder log = new StringBuilder();
        private readonly HashSet<string> usedModels = new HashSet<string>();
        private PlayerVehicleInteraction pvi;
        private float enterStarted, climbStarted, entered, thrownOut;
        private int thrownCount;

        private IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            TrafficVehicleDriver.OnDriverThrownOut += HandleThrownOut;
            if (switchToMiaFirst) yield return SwitchCharacter();
            pvi = CurrentPlayer();
            log.AppendLine($"== {label} as {pvi.name}");
            pvi.OnVehicleEnterStarted += v => enterStarted = Time.time;
            pvi.OnVehicleClimbStarted += v => climbStarted = Time.time;
            pvi.OnVehicleEntered += v => entered = Time.time;
            yield return new WaitForSeconds(1f);
            for (int i = 0; i < passengerRuns; i++) yield return Run(true, i);
            if (driverSideRun) yield return Run(false, passengerRuns);
            TrafficVehicleDriver.OnDriverThrownOut -= HandleThrownOut;
            File.AppendAllText(folder + "/carjack_timing_log.txt", log.ToString());
            Done = true;
        }

        private void HandleThrownOut(Pedestrians.PedestrianDamage ped, Vector3 at)
        {
            thrownOut = Time.time;
            thrownCount++;
        }

        private static PlayerVehicleInteraction CurrentPlayer()
        {
            CharacterSwitcher switcher = CharacterSwitcher.Instance;
            if (switcher != null && switcher.Current != null) return switcher.Current.GetComponent<PlayerVehicleInteraction>();
            return GameObject.FindWithTag("Player").GetComponent<PlayerVehicleInteraction>();
        }

        private IEnumerator SwitchCharacter()
        {
            CharacterSwitcher switcher = CharacterSwitcher.Instance;
            if (switcher == null) { log.AppendLine("no CharacterSwitcher"); yield break; }
            MethodInfo switchTo = typeof(CharacterSwitcher).GetMethod("SwitchTo", BindingFlags.Instance | BindingFlags.NonPublic);
            int current = System.Array.IndexOf(switcher.characters, switcher.Current);
            int other = current == 0 ? 1 : 0;
            yield return switcher.StartCoroutine((IEnumerator)switchTo.Invoke(switcher, new object[] { other }));
            float end = Time.time + 20f;
            while (switcher.Busy && Time.time < end) yield return null;
            yield return new WaitForSeconds(1.5f);
        }

        private TrafficVehicleAdapter FindTraffic()
        {
            TrafficVehicleAdapter best = null;
            float bestD = 400f;
            foreach (var t in FindObjectsByType<TrafficVehicleAdapter>(FindObjectsSortMode.None))
            {
                if (!t.HasDriver || !t.CanEnter || t.GetPassengerEnterPoint() == null) continue;
                string model = ModelName(t.name);
                if (usedModels.Contains(model)) continue;
                float d = Vector3.Distance(t.transform.position, pvi.transform.position);
                if (d < bestD) { bestD = d; best = t; }
            }
            if (best != null) usedModels.Add(ModelName(best.name));
            return best;
        }

        private static string ModelName(string n)
        {
            int cut = n.IndexOf('(');
            return (cut > 0 ? n.Substring(0, cut) : n).Trim();
        }

        private void Shot(string name)
        {
            ScreenCapture.CaptureScreenshot($"{folder}/{name}.png");
            SideShot(name + "_front34");
        }

        // A front three-quarter view of the cabin (both front seats through the windscreen), rendered off screen.
        private void SideShot(string name)
        {
            if (pvi.CurrentVehicle == null || (pvi.CurrentVehicle as Object) == null) return;
            Transform car = pvi.CurrentVehicle.transform;
            Transform seat = pvi.CurrentVehicle.GetDriverSeat();
            Vector3 look = seat != null ? Vector3.Lerp(seat.position, car.position, 0.5f) + Vector3.up * 0.6f : car.position + Vector3.up;
            var go = new GameObject("Probe Side Camera");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.fieldOfView = 45f;
            go.transform.position = car.position + car.forward * 4.2f + car.up * 2.4f;
            go.transform.LookAt(look);
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes($"{folder}/{name}.png", tex.EncodeToPNG());
            cam.targetTexture = null;
            Destroy(rt);
            Destroy(tex);
            Destroy(go);
        }

        // Who is visible in the car: the vehicle's player-driver dummy, the NPC's seated figure, the real character.
        private string Figures(TrafficVehicleDriver driver)
        {
            if (pvi.CurrentVehicle == null || (pvi.CurrentVehicle as Object) == null) return "no vehicle";
            var vehicle = pvi.CurrentVehicle as Component;
            var field = typeof(RCCVehicleAdapter).GetField("driverDummy", BindingFlags.Instance | BindingFlags.NonPublic);
            var adapter = vehicle.GetComponent<RCCVehicleAdapter>();
            var dummy = adapter != null && field != null ? field.GetValue(adapter) as GameObject : null;
#if UNITY_EDITOR
            GameObject npc = driver != null ? driver.EditorSeatedVisual : null;
#else
            GameObject npc = null;   // the seated figure is only exposed in the editor
#endif
            int shown = 0;
            foreach (var r in pvi.GetComponentsInChildren<SkinnedMeshRenderer>()) if (r.enabled && r.gameObject.activeInHierarchy) shown++;
            return $"player dummy {(dummy != null ? dummy.activeInHierarchy.ToString() : "none")}, NPC seated figure {(npc != null ? npc.activeInHierarchy.ToString() : "none")}, real character meshes shown {shown}";
        }

        private void Teleport(Vector3 p, Quaternion r)
        {
            var rb = pvi.GetComponent<Rigidbody>();
            pvi.transform.SetPositionAndRotation(p, r);
            if (rb != null) { rb.position = p; rb.rotation = r; rb.linearVelocity = Vector3.zero; }
        }

        private IEnumerator Run(bool passenger, int index)
        {
            TrafficVehicleAdapter target = FindTraffic();
            if (target == null) { log.AppendLine($"  run {index}: no traffic car with a driver within 400 m"); yield break; }
            string model = ModelName(target.name);
            string tag = $"{label}_{index}_{(passenger ? "passenger" : "driverside")}_{model}".Replace(' ', '_');
            Transform point = passenger ? target.GetPassengerEnterPoint() : target.GetEnterPoint();
            Vector3 back = -point.forward; back.y = 0f; back.Normalize();
            Teleport(point.position + back * 2.2f + Vector3.up * 0.1f, Quaternion.LookRotation(-back));
            yield return new WaitForSeconds(0.3f);

            enterStarted = climbStarted = entered = thrownOut = -1f;
            int stars0 = WantedManager.Instance != null ? WantedManager.Instance.Stars : -1;
            int thrown0 = thrownCount;
            float t0 = Time.time;
            bool ok = pvi.RequestEnter(target);
            for (float wait = 0f; !ok && wait < 4f; wait += 0.25f)
            {
                yield return new WaitForSeconds(0.25f);
                if (!target.CanEnter || !target.HasDriver) break;
                Teleport(point.position + back * 2.2f + Vector3.up * 0.1f, Quaternion.LookRotation(-back));
                t0 = Time.time;
                ok = pvi.RequestEnter(target);
            }
            if (!ok) { log.AppendLine($"  {tag}: RequestEnter refused (state {pvi.State}, car canEnter {target.CanEnter}, driver {target.HasDriver})"); yield break; }

            TrafficVehicleDriver driver = null;
            float leaveStart = -1f, pulledOut = -1f;
            bool fromPassenger = false;
            bool shotSeated = false, shotShove = false, shotOut = false, shotSlide = false, shotDoor = false;
            float seatedAt = -1f;
            string figuresSeated = "-";
            while (entered < 0f && Time.time - t0 < 20f)
            {
                if (driver == null && pvi.CurrentVehicle != null && (pvi.CurrentVehicle as Object) != null) driver = pvi.CurrentVehicle.GetNpcDriver();
                if (pvi.IsEnteringFromPassengerSide) fromPassenger = true;
                if (driver != null && leaveStart < 0f && driver.IsEjecting) leaveStart = Time.time;
                if (driver != null && pulledOut < 0f && driver.IsPulledOut) pulledOut = Time.time;
                // Seated in the passenger seat = climb start + the climb time (0.75 s by default).
                if (climbStarted > 0f && seatedAt < 0f && Time.time - climbStarted >= 0.75f) seatedAt = Time.time;
                if (!shotDoor && enterStarted > 0f && Time.time - enterStarted > 0.6f) { shotDoor = true; Shot(tag + "_1_door"); }
                if (!shotSeated && seatedAt > 0f && Time.time - seatedAt >= 0.15f) { shotSeated = true; Shot(tag + "_2_seated_beside_driver"); figuresSeated = Figures(driver); }
                if (!shotShove && leaveStart > 0f && Time.time - leaveStart >= 0.15f) { shotShove = true; Shot(tag + "_3_shove"); }
                if (!shotOut && pulledOut > 0f && Time.time - pulledOut >= 0.1f) { shotOut = true; Shot(tag + "_4_driver_out"); }
                if (!shotSlide && pulledOut > 0f && Time.time - pulledOut >= 0.5f) { shotSlide = true; Shot(tag + "_5_slide"); }
                yield return null;
            }
            if (entered < 0f) { log.AppendLine($"  {tag}: TIMEOUT state={pvi.State}"); yield break; }
            yield return new WaitForSeconds(0.4f);
            Shot(tag + "_6_driving");
            string figuresDriving = Figures(driver);
            yield return new WaitForSeconds(1.5f);
            int stars1 = WantedManager.Instance != null ? WantedManager.Instance.Stars : -1;
            string R(float t) => t > 0f ? (t - enterStarted).ToString("F2") + "s" : "-";
            string rel = leaveStart > 0f && seatedAt > 0f ? (leaveStart - seatedAt).ToString("+0.00;-0.00") + "s" : "-";
            log.AppendLine($"  {tag}: passengerSide={fromPassenger} | from enter start: climb {R(climbStarted)}, seated beside driver {R(seatedAt)}, " +
                           $"NPC starts leaving {R(leaveStart)} ({rel} vs seated), NPC out {R(pulledOut)}, witness event {R(thrownOut)} ({thrownCount - thrown0}x), " +
                           $"at the wheel {R(entered)} | stars {stars0}->{stars1}");
            log.AppendLine($"      seated beside driver: {figuresSeated} | driving: {figuresDriving}");

            pvi.RequestExit();
            for (float t = 0f; t < 10f && pvi.State != VehicleInteractionState.OnFoot; t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(2f);
            if (WantedManager.Instance != null) ClearWanted();
        }

        private static void ClearWanted()
        {
            MethodInfo clear = typeof(WantedManager).GetMethod("ClearWanted", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (clear != null && clear.GetParameters().Length == 0) clear.Invoke(WantedManager.Instance, null);
        }
    }
}
