using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Dev probe (play mode only, added by MCP, never saved in a scene): drives each given RCC car by itself (external input:
    /// throttle, a slalom of steering, over a row of 12 cm bumps) and logs how far every wheel mesh strays from its
    /// WheelCollider pose, with side / three-quarter screenshots at rest and mid-turn. Log + screenshots to <see cref="folder"/>.
    /// </summary>
    public class NewCarWheelProbe : MonoBehaviour
    {
        public string folder = "Captures/Fixes20/play";
        public List<GameObject> cars = new List<GameObject>();
        public Vector3 origin;
        public Vector3 heading = Vector3.forward;
        public bool Done { get; private set; }
        public string Log => log.ToString();

        private readonly StringBuilder log = new StringBuilder();
        private Camera shotCamera;
        private RenderTexture shotTexture;

        private IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            var go = new GameObject("Probe Camera");
            shotCamera = go.AddComponent<Camera>();
            shotCamera.enabled = false;
            shotCamera.fieldOfView = 40f;
            shotTexture = new RenderTexture(1280, 640, 24);
            foreach (GameObject car in cars)
                if (car != null) yield return Run(car);
            File.WriteAllText(folder + "/wheel_probe_log.txt", log.ToString());
            Destroy(go);
            Done = true;
        }

        private IEnumerator Run(GameObject car)
        {
            string name = car.name;
            var rcc = car.GetComponent<RCC_CarControllerV3>();
            var body = car.GetComponent<Rigidbody>();
            Transform models = car.transform.Find("Wheel Models"), colliders = car.transform.Find("Wheel Colliders");
            if (rcc == null || body == null || models == null || colliders == null) { log.AppendLine(name + ": not an RCC car"); yield break; }
            var holders = new List<Transform>();
            var wheels = new List<WheelCollider>();
            foreach (string w in new[] { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" })
            {
                holders.Add(models.Find(w));
                wheels.Add(colliders.Find(w).GetComponent<WheelCollider>());
            }

            // Placed on the road, a row of bumps 14 m ahead.
            Vector3 dir = new Vector3(heading.x, 0f, heading.z).normalized;
            Vector3 start = origin;
            if (Physics.Raycast(start + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore)) start = hit.point;
            car.SetActive(true);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            car.transform.SetPositionAndRotation(start + Vector3.up * 0.4f, Quaternion.LookRotation(dir));
            body.position = car.transform.position;
            body.rotation = car.transform.rotation;
            var bumps = new List<GameObject>();
            for (int i = 0; i < 3; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                b.name = "Probe Bump";
                b.transform.SetPositionAndRotation(start + dir * (14f + i * 4f) + Vector3.up * 0.06f, Quaternion.LookRotation(dir));
                b.transform.localScale = new Vector3(6f, 0.12f, 0.5f);
                bumps.Add(b);
            }
            yield return new WaitForSeconds(1.5f);

            float rest = MaxOffset(holders, wheels, out string restDetail);
            Shot(car, name + "_rest_side", car.transform.right * -5.5f + Vector3.up * 0.6f, 0.4f);
            log.AppendLine($"{name}: at rest max wheel-mesh offset from collider pose {rest * 1000f:F1} mm {restDetail}");

            rcc.externalController = true;
            rcc.canControl = true;
            if (!rcc.engineRunning) rcc.StartEngine(true);
            float driveMax = 0f, t0 = Time.time, topSpeed = 0f;
            string worst = "";
            bool turnShot = false;
            while (Time.time - t0 < 6f)
            {
                float t = Time.time - t0;
                rcc.throttleInput = t < 4.5f ? 0.55f : 0f;
                rcc.brakeInput = t < 4.5f ? 0f : 1f;
                rcc.handbrakeInput = 0f;
                rcc.steerInput = t > 1.2f && t < 4.5f ? Mathf.Sin((t - 1.2f) * 2.2f) : 0f;
                yield return new WaitForFixedUpdate();
                float off = MaxOffset(holders, wheels, out string detail);
                if (off > driveMax) { driveMax = off; worst = detail; }
                topSpeed = Mathf.Max(topSpeed, body.linearVelocity.magnitude * 3.6f);
                if (!turnShot && t > 2.0f && Mathf.Abs(rcc.steerInput) > 0.7f)
                {
                    turnShot = true;
                    Shot(car, name + "_turning_34", -car.transform.forward * 4.5f - car.transform.right * 3f + Vector3.up * 1.2f, 0.4f);
                    Shot(car, name + "_turning_side", -car.transform.right * 5.5f + Vector3.up * 0.6f, 0.4f);
                }
            }
            rcc.externalController = false;
            rcc.canControl = false;
            log.AppendLine($"{name}: driving (top {topSpeed:F0} km/h, slalom, 3 bumps) max wheel-mesh offset {driveMax * 1000f:F1} mm {worst}");
            foreach (GameObject b in bumps) Destroy(b);
            yield return new WaitForSeconds(0.5f);
        }

        // Largest distance between a wheel mesh holder and its collider's world pose (and the wheel's own spin plane tilt).
        private static float MaxOffset(List<Transform> holders, List<WheelCollider> wheels, out string detail)
        {
            float max = 0f;
            detail = "";
            for (int i = 0; i < holders.Count; i++)
            {
                if (holders[i] == null || wheels[i] == null) continue;
                wheels[i].GetWorldPose(out Vector3 p, out Quaternion _);
                float d = Vector3.Distance(p, holders[i].position);
                if (d > max) { max = d; detail = $"({holders[i].name}, collider r {wheels[i].radius:F2})"; }
            }
            return max;
        }

        private void Shot(GameObject car, string name, Vector3 offset, float lookUp)
        {
            Vector3 focus = car.transform.position + Vector3.up * lookUp;
            shotCamera.transform.SetPositionAndRotation(focus + offset, Quaternion.LookRotation(-offset));
            shotCamera.targetTexture = shotTexture;
            shotCamera.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = shotTexture;
            var tex = new Texture2D(shotTexture.width, shotTexture.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, shotTexture.width, shotTexture.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(folder + "/" + name + ".png", tex.EncodeToPNG());
            Destroy(tex);
        }
    }
}
