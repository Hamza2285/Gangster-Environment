using OpenworldCrime.Environment;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// A wrapped package that is dropped from the plane, splashes into the sea and floats there, bobbing on the surface
    /// (<see cref="WaterManager.TryGetSurface"/>), with a marker and a map blip (child objects shown only while it floats and
    /// is wanted) until it is picked up (<see cref="AttachTo"/>). One per package (not a Singleton); the mission owns them.
    /// Update only moves the package (falling or bobbing); nothing runs while carried.
    /// </summary>
    [DisallowMultipleComponent]
    public class FloatingPackage : MonoBehaviour
    {
        private enum State { Hidden, Falling, Floating, Pulled, Carried }

        [Header("Parts")]
        [Tooltip("Marker over the package and its map blip (shown while it floats and the mission wants it).")]
        [SerializeField] private GameObject marker;
        [Tooltip("Optional splash when it hits the water (plays once).")]
        [SerializeField] private ParticleSystem splash;
        [SerializeField] private AudioSource splashAudio;

        [Header("Floating")]
        [Tooltip("Height of the package's centre above the surface while floating (m).")]
        [SerializeField] private float floatHeight = 0.05f;
        [SerializeField, Min(0f)] private float bobHeight = 0.1f;
        [SerializeField, Min(0.1f)] private float bobSpeed = 1.7f;
        [SerializeField, Range(0f, 20f)] private float rockDegrees = 7f;

        [Header("Falling")]
        [Tooltip("Air drag while falling (1/s): low, so the plane's aim holds.")]
        [SerializeField, Min(0f)] private float airDrag = 0.05f;
        [SerializeField] private float tumbleDegreesPerSecond = 180f;

        private State state = State.Hidden;
        private WaterManager water;
        private Vector3 velocity;
        private Vector3 floatPoint;
        private float phase;
        private float yaw;
        private bool wanted = true;
        private Transform pullAnchor;
        [Tooltip("How fast a hooked package glides to the hand (1/s).")]
        [SerializeField, Min(0.5f)] private float pullSharpness = 7f;

        /// <summary>True while it floats on the water (can be picked up).</summary>
        public bool IsFloating => state == State.Floating;

        private void Awake()
        {
            // The marker stands on its own (upright on the water, not rocking with the package).
            if (marker != null)
            {
                marker.SetActive(false);
                marker.transform.SetParent(null, true);
            }
            phase = Random.value * 10f;
        }

        /// <summary>Released from the plane at <paramref name="from"/> with <paramref name="initialVelocity"/>: it falls to the water.</summary>
        public void Drop(WaterManager waterManager, Vector3 from, Vector3 initialVelocity)
        {
            water = waterManager;
            transform.SetParent(null, true);
            transform.position = from;
            velocity = initialVelocity;
            state = State.Falling;
            gameObject.SetActive(true);
            RefreshMarker();
        }

        /// <summary>Straight onto the water at <paramref name="point"/> (a skipped cutscene, a checkpoint).</summary>
        public void PlaceFloating(WaterManager waterManager, Vector3 point)
        {
            water = waterManager;
            transform.SetParent(null, true);
            yaw = Random.Range(0f, 360f);
            Land(point, false);
            gameObject.SetActive(true);
        }

        /// <summary>Shows / hides its marker and blip while it floats (e.g. off during a cutscene).</summary>
        public void SetWanted(bool isWanted)
        {
            wanted = isWanted;
            RefreshMarker();
        }

        /// <summary>Hooked: it glides to <paramref name="anchor"/> (beside the boat, where a hand can reach it) and follows it there.</summary>
        public void PullTo(Transform anchor)
        {
            pullAnchor = anchor;
            state = State.Pulled;
            RefreshMarker();
        }

        /// <summary>Picked up: carried by <paramref name="hand"/> (marker and blip off).</summary>
        public void AttachTo(Transform hand)
        {
            state = State.Carried;
            RefreshMarker();
            transform.SetParent(hand, true);
            transform.localPosition = Vector3.zero;
        }

        /// <summary>Gone (stowed in the boat, or the mission ended).</summary>
        public void Hide()
        {
            state = State.Hidden;
            RefreshMarker();
            if (marker != null) marker.SetActive(false);
            gameObject.SetActive(false);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (state == State.Falling)
            {
                velocity += Physics.gravity * dt;
                velocity *= Mathf.Exp(-airDrag * dt);
                transform.position += velocity * dt;
                transform.Rotate(tumbleDegreesPerSecond * dt, tumbleDegreesPerSecond * 0.6f * dt, 0f, Space.Self);
                if (water != null && water.TryGetSurface(transform.position, out float surface) && transform.position.y <= surface + floatHeight)
                {
                    yaw = transform.eulerAngles.y;
                    Land(new Vector3(transform.position.x, surface, transform.position.z), true);
                }
                else if (transform.position.y < -500f) Hide();
                return;
            }
            if (state == State.Pulled)
            {
                if (pullAnchor == null) { state = State.Floating; return; }
                float k = 1f - Mathf.Exp(-pullSharpness * dt);
                transform.position = Vector3.Lerp(transform.position, pullAnchor.position, k);
                transform.rotation = Quaternion.Slerp(transform.rotation, pullAnchor.rotation, k);
                return;
            }
            if (state != State.Floating) return;
            float t = Time.time * bobSpeed + phase;
            transform.SetPositionAndRotation(floatPoint + Vector3.up * (floatHeight + Mathf.Sin(t) * bobHeight),
                Quaternion.Euler(Mathf.Sin(t * 0.9f) * rockDegrees, yaw, Mathf.Cos(t * 0.7f) * rockDegrees));
        }

        private void Land(Vector3 point, bool splashFx)
        {
            if (water != null && water.TryGetSurface(point, out float surface)) point.y = surface;
            floatPoint = point;
            state = State.Floating;
            transform.position = point + Vector3.up * floatHeight;
            RefreshMarker();
            if (!splashFx) return;
            if (splash != null)
            {
                splash.transform.SetParent(null, true);
                splash.transform.SetPositionAndRotation(point, Quaternion.identity);
                splash.Play(true);
            }
            if (splashAudio != null) splashAudio.Play();
        }

        private void RefreshMarker()
        {
            if (marker == null) return;
            bool on = wanted && state == State.Floating;
            if (marker.activeSelf != on) marker.SetActive(on);
            if (on) marker.transform.SetPositionAndRotation(floatPoint, Quaternion.identity);
        }

        private void OnDestroy()
        {
            if (splash != null && splash.transform.parent == null) Destroy(splash.gameObject);
            if (marker != null) Destroy(marker);
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject markerRoot, ParticleSystem splashFx, AudioSource audio)
        {
            marker = markerRoot;
            splash = splashFx;
            splashAudio = audio;
        }
#endif
    }
}
