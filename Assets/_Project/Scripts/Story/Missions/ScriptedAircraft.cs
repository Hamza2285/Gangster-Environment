using System;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// A story-only aircraft that nobody can board (a visual copy of the drivable helicopter or jet, built by the Chapter 6
    /// builder): its rotors / fans spin and its engine sounds with <see cref="Power"/>, and the mission moves it (kinematic
    /// rigidbody, so its colliders still push cars). One per aircraft (not a Singleton). Update only spins and sets the sound.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public class ScriptedAircraft : MonoBehaviour
    {
        [Serializable]
        public struct Spinner
        {
            public Transform part;
            public Vector3 axis;
            [Tooltip("Degrees per second at full power.")]
            public float degreesPerSecond;
        }

        [SerializeField] private Spinner[] spinners = new Spinner[0];
        [SerializeField] private AudioSource engineAudio;
        [SerializeField, Range(0f, 1f)] private float maxVolume = 0.9f;
        [SerializeField] private float idlePitch = 0.7f;
        [SerializeField] private float fullPitch = 1.15f;
        [Tooltip("Seconds to spool from stopped to full power.")]
        [SerializeField, Min(0.1f)] private float spoolSeconds = 3f;
        [Tooltip("Largest rotation of a spinner per frame (degrees), so fast rotors do not strobe.")]
        [SerializeField, Min(1f)] private float maxStep = 32f;

        public float Power { get; private set; }

        private float targetPower;
        private Rigidbody body;

        public Rigidbody Body => body;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            if (engineAudio != null)
            {
                engineAudio.loop = true;
                engineAudio.volume = 0f;
            }
        }

        /// <summary>Engine / rotor power to spool to (0..1).</summary>
        public void SetPower(float power, bool instant = false)
        {
            targetPower = Mathf.Clamp01(power);
            if (instant) Power = targetPower;
        }

        /// <summary>Moves it (interpolated physics move, so a car it meets is pushed).</summary>
        public void MoveTo(Vector3 position, Quaternion rotation)
        {
            body.MovePosition(position);
            body.MoveRotation(rotation);
        }

        /// <summary>Puts it somewhere at once (no sweep).</summary>
        public void Place(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
        }

        private void Update()
        {
            Power = Mathf.MoveTowards(Power, targetPower, Time.deltaTime / spoolSeconds);
            float spin = Power * Power * Time.deltaTime;
            if (spin > 0f)
                foreach (Spinner s in spinners)
                    if (s.part != null) s.part.Rotate(s.axis, Mathf.Min(s.degreesPerSecond * spin, maxStep), Space.Self);
            if (engineAudio == null) return;
            if (Power > 0.01f && !engineAudio.isPlaying) engineAudio.Play();
            else if (Power <= 0.01f && engineAudio.isPlaying) engineAudio.Stop();
            engineAudio.volume = maxVolume * Mathf.SmoothStep(0f, 1f, Power);
            engineAudio.pitch = Mathf.Lerp(idlePitch, fullPitch, Power);
        }

#if UNITY_EDITOR
        public void EditorSetup(Spinner[] parts, AudioSource audioSource)
        {
            spinners = parts;
            engineAudio = audioSource;
        }
#endif
    }
}
