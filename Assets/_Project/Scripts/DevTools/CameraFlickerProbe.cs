using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Test tool, not part of the game: records, for every frame, how bright the screen is (five small patches read back at
    /// the end of the frame) and which cameras drew to the screen and where they were, so single dark frames and camera jumps
    /// can be found and matched to their cause. Optionally drives the given RCC car through a forward / brake / reverse script.
    /// Start it with <see cref="Begin"/>; it writes a CSV and removes itself when the time is up.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public class CameraFlickerProbe : MonoBehaviour
    {
        public string outputPath;
        public float seconds = 20f;
        public RCC_CarControllerV3 car;

        private readonly StringBuilder log = new StringBuilder();
        private Texture2D patch;
        private float startTime;
        private Vector3 lastCamPos;
        private Quaternion lastCamRot;
        private string lastCams = "";
        private float pedalGo, pedalStop;
        private bool driving;

        // Pedals are written before RCC's own Update reads them, the way its input manager feeds it: RCC swaps the two in
        // reverse for its own input, so the same is done here.
        private void Update()
        {
            if (!driving || car == null) return;
            bool reversing = car.direction == -1;
            car.throttleInput = reversing ? pedalStop : pedalGo;
            car.brakeInput = reversing ? pedalGo : pedalStop;
            car.steerInput = 0f;
        }

        public static CameraFlickerProbe Begin(string outputPath, float seconds, RCC_CarControllerV3 car)
        {
            var probe = new GameObject("Camera Flicker Probe").AddComponent<CameraFlickerProbe>();
            probe.outputPath = outputPath;
            probe.seconds = seconds;
            probe.car = car;
            return probe;
        }

        private IEnumerator Start()
        {
            patch = new Texture2D(8, 8, TextureFormat.RGB24, false);
            startTime = Time.time;
            log.AppendLine("frame,t,dt,lum,lumMin,cams,camName,camMove,camTurn,gear,speed,note");
            if (car != null) StartCoroutine(Drive());
            var wait = new WaitForEndOfFrame();
            while (Time.time - startTime < seconds)
            {
                yield return wait;
                Sample();
            }
            File.WriteAllText(outputPath, log.ToString());
            if (car != null) car.externalController = false;
            Destroy(gameObject);
        }

        private void Sample()
        {
            // Five patches: centre and the middle of each quadrant.
            float sum = 0f, min = 1f;
            int w = Screen.width, h = Screen.height;
            var spots = new[] { new Vector2(0.5f, 0.5f), new Vector2(0.25f, 0.3f), new Vector2(0.75f, 0.3f), new Vector2(0.25f, 0.7f), new Vector2(0.75f, 0.7f) };
            foreach (Vector2 s in spots)
            {
                patch.ReadPixels(new Rect(Mathf.Clamp(s.x * w - 4, 0, w - 8), Mathf.Clamp(s.y * h - 4, 0, h - 8), 8, 8), 0, 0, false);
                Color32[] px = patch.GetPixels32();
                float l = 0f;
                for (int i = 0; i < px.Length; i++) l += (px[i].r * 0.2126f + px[i].g * 0.7152f + px[i].b * 0.0722f) / 255f;
                l /= px.Length;
                sum += l;
                if (l < min) min = l;
            }

            // Cameras that draw to the screen this frame, highest depth last.
            var cams = new List<Camera>();
            foreach (Camera c in Camera.allCameras) if (c.targetTexture == null) cams.Add(c);
            cams.Sort((a, b) => a.depth.CompareTo(b.depth));
            var names = new StringBuilder();
            foreach (Camera c in cams) names.Append(c.name).Append('@').Append(c.transform.parent != null ? c.transform.parent.name : "-").Append('|');
            Camera top = cams.Count > 0 ? cams[cams.Count - 1] : null;
            float move = 0f, turn = 0f;
            if (top != null)
            {
                move = Vector3.Distance(top.transform.position, lastCamPos);
                turn = Quaternion.Angle(top.transform.rotation, lastCamRot);
                lastCamPos = top.transform.position;
                lastCamRot = top.transform.rotation;
            }
            string camList = names.ToString();
            string note = camList != lastCams ? "CAMS_CHANGED" : "";
            lastCams = camList;

            var inv = CultureInfo.InvariantCulture;
            log.Append(Time.frameCount).Append(',').Append((Time.time - startTime).ToString("F3", inv)).Append(',').Append(Time.unscaledDeltaTime.ToString("F4", inv)).Append(',')
               .Append((sum / spots.Length).ToString("F3", inv)).Append(',').Append(min.ToString("F3", inv)).Append(',').Append(cams.Count).Append(',')
               .Append(top != null ? top.name : "NONE").Append(',').Append(move.ToString("F2", inv)).Append(',').Append(turn.ToString("F1", inv)).Append(',')
               .Append(car != null ? car.direction.ToString() : "").Append(',').Append(car != null ? car.speed.ToString("F0", inv) : "").Append(',').Append(note).AppendLine();
        }

        // Forward, brake to a stop, reverse, forward again, reverse again: the gear flips the chase camera reacts to.
        private IEnumerator Drive()
        {
            car.externalController = true;
            driving = true;
            yield return Hold(1f, 0f, 3.5f);
            yield return Hold(0f, 1f, 2.5f);
            yield return Hold(0f, 1f, 4f);      // held brake at a standstill: RCC shifts to reverse and backs up
            yield return Hold(1f, 0f, 4f);
            yield return Hold(0f, 1f, 5f);
            driving = false;
            car.throttleInput = 0f;
            car.brakeInput = 0f;
        }

        private IEnumerator Hold(float go, float stop, float time)
        {
            pedalGo = go;
            pedalStop = stop;
            yield return new WaitForSeconds(time);
        }
    }
}
