using System.IO;
using System.Reflection;
using System.Text;
using Invector.vCamera;
using OpenworldCrime.Environment;
using UnityEngine;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Dev-only: puts the played character into deep water, then pitches the third-person camera down and up through
    /// Invector's own RotateCamera (like a drag on the screen) and logs per rendered frame what the eye sees: the camera rig and
    /// the rendered view height against the swim clamp, the view pitch and the underwater pass state. Writes a CSV and removes
    /// itself. Added at runtime only.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public class SwimCameraProbe : MonoBehaviour
    {
        public Vector3 spot = new Vector3(259.09f, 24.6f, 281f);
        public float settleSeconds = 3f;
        public float downSeconds = 2.5f;
        public float upSeconds = 5f;
        public float rotateInput = 1f;
        public string outputPath = "Captures/Fixes10/swimcam.csv";

        private vThirdPersonCamera tp;
        private Camera cam;
        private UnderwaterView underwater;
        private WaterManager water;
        private FieldInfo passOnField;
        private float startTime;
        private int steps;
        private float lastViewY, lastPitch;
        private readonly StringBuilder csv = new StringBuilder("t,phase,steps,rigY,viewY,dViewY,pitch,dPitch,minY,passOn,underwater,viewLocalY\n");

        private void Start()
        {
            tp = FindAnyObjectByType<vThirdPersonCamera>();
            underwater = FindAnyObjectByType<UnderwaterView>();
            water = FindAnyObjectByType<WaterManager>();
            passOnField = typeof(UnderwaterView).GetField("passOn", BindingFlags.NonPublic | BindingFlags.Instance);
            var body = GetComponent<Rigidbody>();
            body.position = spot;
            transform.position = spot;
            body.linearVelocity = Vector3.zero;
            startTime = Time.time;
        }

        private void FixedUpdate()
        {
            steps++;
            float t = Time.time - startTime;
            if (tp == null) return;
            if (t > settleSeconds && t < settleSeconds + downSeconds) tp.RotateCamera(0f, -rotateInput); // drag down: look down
            else if (t >= settleSeconds + downSeconds && t < settleSeconds + downSeconds + upSeconds) tp.RotateCamera(0f, rotateInput);
        }

        private void LateUpdate()
        {
            if (cam == null) cam = Camera.main;
            if (cam == null || tp == null) return;
            float t = Time.time - startTime;
            string phase = t <= settleSeconds ? "settle" : t < settleSeconds + downSeconds ? "down" : t < settleSeconds + downSeconds + upSeconds ? "up" : "hold";
            float viewY = cam.transform.position.y;
            float pitch = Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x);
            float surface = 0f;
            if (water != null) water.TryGetSurface(cam.transform.position, out surface);
            bool passOn = underwater != null && passOnField != null && (bool)passOnField.GetValue(underwater);
            csv.AppendLine(string.Join(",", t.ToString("F3"), phase, steps, tp.transform.position.y.ToString("F4"), viewY.ToString("F4"),
                (viewY - lastViewY).ToString("F4"), pitch.ToString("F2"), (pitch - lastPitch).ToString("F2"), (surface + 0.3f).ToString("F3"),
                passOn ? 1 : 0, underwater != null && underwater.IsCameraUnderwater ? 1 : 0, cam.transform.localPosition.y.ToString("F4")));
            lastViewY = viewY;
            lastPitch = pitch;
            steps = 0;
            if (t > settleSeconds + downSeconds + upSeconds + 1.5f)
            {
                string dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outputPath, csv.ToString());
                Debug.Log("[SwimCameraProbe] wrote " + outputPath);
                Destroy(this);
            }
        }
    }
}
