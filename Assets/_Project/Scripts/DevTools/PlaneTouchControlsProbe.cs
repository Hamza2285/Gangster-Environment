using System.Collections;
using System.Collections.Generic;
using System.Text;
using OpenworldCrime.Controls;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.EventSystems;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Dev probe (play mode only, added by hand / MCP, never saved in a scene): presses each on-screen plane control the way a
    /// finger does - an EventSystem raycast at the control's screen centre, pointer down / up on what the raycast hits - and
    /// logs how the plane responds, on the runway and in the air. Switches to touch controls and seats the played character.
    /// Start: PlaneTouchControlsProbe.Begin(); read <see cref="Log"/> once <see cref="Done"/>.
    /// </summary>
    public class PlaneTouchControlsProbe : MonoBehaviour
    {
        private const string Layout = "Touch Controls/PlaneControls/Plane Touch Layout/";
        public static Vector3 RunwayStart = new Vector3(-705f, 27.75f, -440f);

        public bool Done { get; private set; }
        public string Log => log.ToString();
        public string ShotFolder = "";

        private readonly StringBuilder log = new StringBuilder();
        private PlaneController plane;

        public static PlaneTouchControlsProbe Begin(string shotFolder) =>
            new GameObject("PlaneTouchControlsProbe").AddComponent<PlaneTouchControlsProbe>().With(shotFolder);

        private PlaneTouchControlsProbe With(string folder) { ShotFolder = folder; return this; }

        private float Yaw => plane.transform.eulerAngles.y;
        private float Bank => Mathf.DeltaAngle(0f, plane.transform.eulerAngles.z);
        private float Pitch => -Mathf.DeltaAngle(0f, plane.transform.eulerAngles.x);

        private IEnumerator Start()
        {
            FindFirstObjectByType<ControlsModeManager>().SetMobile(true);
            GameObject player = GameObject.FindWithTag("Player");
            var interaction = player.GetComponent<PlayerVehicleInteraction>();
            plane = FindFirstObjectByType<PlaneController>();
            log.AppendLine("enter: " + interaction.EnterInstant(plane));
            yield return new WaitForSeconds(1f);
            plane.PlaceAt(RunwayStart, 0f);
            yield return new WaitForSeconds(1f);
            Shot("plane_runway_idle");

            // ----- runway
            log.AppendLine("== RUNWAY ==");
            yield return Hold("Thrust", 1f, "THRUST");
            log.AppendLine($"  THRUST 1 s: throttle 0 -> {plane.Throttle01:F2}");
            yield return new WaitForSeconds(2f);
            log.AppendLine($"  2 s later: speed {plane.CurrentSpeed:F1} m/s, {plane.transform.position.z - RunwayStart.z:F0} m rolled");
            float v0 = plane.CurrentSpeed;
            float thr0 = plane.Throttle01;
            yield return Hold("Brake", 1.5f, "BRAKE");
            log.AppendLine($"  BRAKE 1.5 s: speed {v0:F1} -> {plane.CurrentSpeed:F1} m/s, throttle {thr0:F2} -> {plane.Throttle01:F2}");
            yield return Hold("Brake", 3f, null);
            log.AppendLine($"  BRAKE 3 s more: speed {plane.CurrentSpeed:F1} m/s (stopped: {plane.CurrentSpeed < 0.3f})");
            foreach (string control in new[] { "Turn Left", "Turn Right", "Glide Left", "Glide Right" })
            {
                // Taxi speed first (a short THRUST, then let it roll), then the control alone.
                plane.PlaceAt(RunwayStart, 0f);
                yield return new WaitForSeconds(0.3f);
                yield return Hold("Thrust", 0.4f, null);
                yield return new WaitForSeconds(2.5f);
                float yaw0 = Yaw;
                yield return Hold(control, 1.5f, control.ToUpperInvariant());
                log.AppendLine($"  {control.ToUpperInvariant()} 1.5 s at {plane.CurrentSpeed:F1} m/s: heading change {Mathf.DeltaAngle(yaw0, Yaw):F1} deg (negative = left)");
                yield return Hold("Brake", 3f, null);
            }

            // ----- take-off with the touch controls only
            plane.PlaceAt(RunwayStart, 0f);
            yield return new WaitForSeconds(0.5f);
            Press("Thrust", true);
            float t = 0f;
            while (plane.CurrentSpeed < 40f && t < 25f) { t += Time.deltaTime; yield return null; }
            log.AppendLine($"== TAKE-OFF == THRUST held: {plane.CurrentSpeed:F1} m/s after {t:F1} s, {plane.transform.position.z - RunwayStart.z:F0} m down the runway");
            Press("Pitch Up", true);
            Shot("plane_ground_pitch_up");
            t = 0f;
            while (plane.IsGrounded && t < 8f) { t += Time.deltaTime; yield return null; }
            float liftOff = t;
            yield return new WaitForSeconds(3f);
            Press("Pitch Up", false);
            Press("Thrust", false);
            log.AppendLine($"  PITCH UP held: airborne {!plane.IsGrounded} after {liftOff:F1} s; 3 s later height {plane.HeightAboveGround:F0} m, pitch {Pitch:F0} deg, speed {plane.CurrentSpeed:F1} m/s");
            Shot("plane_takeoff");

            // ----- in the air
            log.AppendLine("== AIR ==");
            plane.PlaceAt(RunwayStart + new Vector3(0f, 250f, 300f), 0f, 60f);
            yield return new WaitForSeconds(2f);
            yield return AirTest("Glide Left", "GLIDE LEFT");
            yield return AirTest("Glide Right", "GLIDE RIGHT");
            yield return AirTest("Turn Left", "TURN LEFT");
            yield return AirTest("Turn Right", "TURN RIGHT");
            thr0 = plane.Throttle01;
            yield return Hold("Brake", 1.5f, "BRAKE");
            log.AppendLine($"  BRAKE 1.5 s in the air: throttle {thr0:F2} -> {plane.Throttle01:F2}, speed {plane.CurrentSpeed:F1}");
            thr0 = plane.Throttle01;
            yield return Hold("Thrust", 1.5f, "THRUST");
            log.AppendLine($"  THRUST 1.5 s in the air: throttle {thr0:F2} -> {plane.Throttle01:F2}");
            yield return PitchAirTest("Pitch Up", "PITCH UP");
            yield return PitchAirTest("Pitch Down", "PITCH DOWN");
            Done = true;
        }

        private IEnumerator AirTest(string control, string label)
        {
            plane.PlaceAt(RunwayStart + new Vector3(0f, 250f, 300f), 0f, 60f);
            yield return new WaitForSeconds(1.5f);
            float yaw0 = Yaw;
            Press(control, true);
            yield return new WaitForSeconds(2f);
            float bank = Bank;
            Shot("plane_air_" + label.Replace(' ', '_').ToLowerInvariant());
            Press(control, false);
            log.AppendLine($"  {label} 2 s: bank {bank:F1} deg (+ = left wing down), heading change {Mathf.DeltaAngle(yaw0, Yaw):F1} deg");
        }

        private IEnumerator PitchAirTest(string control, string label)
        {
            plane.PlaceAt(RunwayStart + new Vector3(0f, 250f, 300f), 0f, 60f);
            yield return new WaitForSeconds(1.5f);
            float p0 = Pitch, y0 = plane.transform.position.y;
            Press(control, true);
            yield return new WaitForSeconds(2f);
            Shot("plane_air_" + label.Replace(' ', '_').ToLowerInvariant());
            float p1 = Pitch, y1 = plane.transform.position.y;
            Press(control, false);
            log.AppendLine($"  {label} 2 s: pitch {p0:F1} -> {p1:F1} deg (+ = nose up), altitude change {y1 - y0:F1} m");
        }

        private IEnumerator Hold(string control, float seconds, string label)
        {
            Press(control, true);
            if (label != null) Shot("plane_ground_" + label.Replace(' ', '_').ToLowerInvariant());
            yield return new WaitForSeconds(seconds);
            Press(control, false);
            yield return null;
        }

        // Like a finger: the topmost UI under the control's centre gets the pointer event.
        private void Press(string control, bool down)
        {
            GameObject button = GameObject.Find(Layout + control);
            if (button == null)
            {
                log.AppendLine("  !! control not found / not shown: " + control);
                return;
            }
            EventSystem events = EventSystem.current;
            var corners = new Vector3[4];
            ((RectTransform)button.transform).GetWorldCorners(corners);
            var pointer = new PointerEventData(events) { position = (corners[0] + corners[2]) * 0.5f, pointerId = control.GetHashCode() & 0xFF };
            var hits = new List<RaycastResult>();
            events.RaycastAll(pointer, hits);
            GameObject target = hits.Count > 0 ? hits[0].gameObject : null;
            if (down && (target == null || !target.transform.IsChildOf(button.transform)))
                log.AppendLine($"  !! {control}: the finger lands on '{(target != null ? target.name : "nothing")}', not the button");
            if (down) ExecuteEvents.ExecuteHierarchy(target != null ? target : button, pointer, ExecuteEvents.pointerDownHandler);
            else ExecuteEvents.ExecuteHierarchy(target != null ? target : button, pointer, ExecuteEvents.pointerUpHandler);
        }

        private void Shot(string name)
        {
            if (!string.IsNullOrEmpty(ShotFolder)) ScreenCapture.CaptureScreenshot(ShotFolder + "/" + name + ".png");
        }
    }
}
