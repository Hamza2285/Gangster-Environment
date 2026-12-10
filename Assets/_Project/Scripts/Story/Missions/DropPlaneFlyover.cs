using System;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// The white plane of the package drop (visual only, no physics): flies a straight line at a steady speed and releases
    /// packages over their targets. Each drop is timed and thrown so the package falls onto its target on the water
    /// (<see cref="OnDrop"/> gives the release point and velocity; the mission drops the package). One per flight, spawned and
    /// removed by the mission. Update only while flying.
    /// </summary>
    [DisallowMultipleComponent]
    public class DropPlaneFlyover : MonoBehaviour
    {
        [SerializeField, Min(5f)] private float speed = 55f;
        [Tooltip("Engine sound (3D), played while flying.")]
        [SerializeField] private AudioSource engineAudio;
        [Tooltip("Where packages leave the plane (the cargo door). Empty = the plane's centre.")]
        [SerializeField] private Transform dropPoint;
        [Tooltip("Bank angle (deg) the plane holds through the flight, for a livelier pass.")]
        [SerializeField, Range(-30f, 30f)] private float bank = -6f;

        /// <summary>A package leaves the plane: target index, release point, release velocity.</summary>
        public event Action<int, Vector3, Vector3> OnDrop;
        /// <summary>The flight is over (the plane is at its end point).</summary>
        public event Action OnFlightOver;

        public bool IsFlying { get; private set; }

        private Vector3 from, to, direction;
        private float length, travelled;
        private Vector3[] targets = new Vector3[0];
        private float[] releaseAt = new float[0];
        private bool[] released = new bool[0];

        /// <summary>Seconds the flight from <paramref name="start"/> to <paramref name="end"/> takes.</summary>
        public float FlightSeconds(Vector3 start, Vector3 end) => Vector3.Distance(start, end) / speed;

        /// <summary>Flies from <paramref name="start"/> to <paramref name="end"/>, dropping one package over each target (water points).</summary>
        public void Fly(Vector3 start, Vector3 end, Vector3[] dropTargets)
        {
            from = start;
            to = end;
            Vector3 line = to - from;
            length = line.magnitude;
            direction = length > 0.01f ? line / length : Vector3.forward;
            travelled = 0f;
            targets = dropTargets ?? new Vector3[0];
            releaseAt = new float[targets.Length];
            released = new bool[targets.Length];
            float g = -Physics.gravity.y;
            for (int i = 0; i < targets.Length; i++)
            {
                // Released ahead of the target by half the fall (the rest of the way it is thrown), so drops never go backwards.
                float height = Mathf.Max(1f, from.y - targets[i].y);
                float fall = Mathf.Sqrt(2f * height / g);
                float along = Vector3.Dot(targets[i] - from, direction);
                releaseAt[i] = Mathf.Clamp(along - speed * fall * 0.5f, 0f, length);
            }
            transform.SetPositionAndRotation(from, Rotation());
            gameObject.SetActive(true);
            IsFlying = true;
            if (engineAudio != null) engineAudio.Play();
        }

        private Quaternion Rotation()
        {
            Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
            return Quaternion.LookRotation(flat.sqrMagnitude > 0.001f ? flat.normalized : Vector3.forward, Vector3.up) * Quaternion.Euler(0f, 0f, bank);
        }

        private void Update()
        {
            if (!IsFlying) return;
            travelled += speed * Time.deltaTime;
            transform.position = from + direction * Mathf.Min(travelled, length);
            for (int i = 0; i < targets.Length; i++)
            {
                if (released[i] || travelled < releaseAt[i]) continue;
                released[i] = true;
                Vector3 point = dropPoint != null ? dropPoint.position : transform.position;
                OnDrop?.Invoke(i, point, ReleaseVelocity(point, targets[i]));
            }
            if (travelled < length) return;
            IsFlying = false;
            if (engineAudio != null) engineAudio.Stop();
            OnFlightOver?.Invoke();
        }

        // The velocity that carries a package from the release point onto the target in its fall time.
        private static Vector3 ReleaseVelocity(Vector3 point, Vector3 target)
        {
            float g = -Physics.gravity.y;
            float fall = Mathf.Sqrt(2f * Mathf.Max(1f, point.y - target.y) / g);
            Vector3 flat = target - point;
            flat.y = 0f;
            return flat / fall;
        }

#if UNITY_EDITOR
        public void EditorSetup(AudioSource audio, Transform cargoDoor)
        {
            engineAudio = audio;
            dropPoint = cargoDoor;
        }
#endif
    }
}
