using System.Reflection;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Stops the chase camera flicking round when the gearbox chatters between forward and reverse.
    /// RCC's camera turns to face the other way on the very frame the car's gear direction changes, and at a standstill RCC
    /// flips that direction back and forth within a few frames (brake held = reverse, its gas cut or a released pedal =
    /// forward again), so the view started to swing round, came back, and swung again.
    /// Here the camera is only told about a direction once the car has held it for Hold Seconds, so a short flip is never
    /// seen and a real change of direction still turns the view, a moment later.
    /// Runs just before RCC's camera each frame. Starts by itself once per session; RCC's code is not changed.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-200)] // LateUpdate before RCC_Camera's (order 0), after the gear change coroutines of the frame.
    public class VehicleCameraReverseGate : MonoBehaviour
    {
        // The car must hold a gear direction this long (s) before the camera follows it.
        private const float HoldSeconds = 0.4f;
        // Rolling forward faster than this (m/s) always means the view from behind, at once.
        private const float ForwardSpeed = 2f;
        // The scene camera is looked up again this often (s) until it is found.
        private const float CameraScanSeconds = 1f;

        private static readonly FieldInfo CameraDirection =
            typeof(RCC_Camera).GetField("direction", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CameraLastDirection =
            typeof(RCC_Camera).GetField("lastDirection", BindingFlags.Instance | BindingFlags.NonPublic);

        private RCC_Camera chaseCamera;
        private float nextScan;
        private RCC_CarControllerV3 watched;
        private int shown = 1;          // direction the camera is showing
        private int pending = 1;        // direction the car is in now
        private float pendingFor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (CameraDirection == null || CameraLastDirection == null)
            {
                Debug.LogWarning($"[{nameof(VehicleCameraReverseGate)}] RCC_Camera no longer has the expected direction fields; the reverse view is left to RCC.");
                return;
            }
            var host = new GameObject("Vehicle Camera Stabiliser");
            DontDestroyOnLoad(host);
            host.AddComponent<VehicleCameraReverseGate>();
            host.AddComponent<VehicleCameraOcclusion>();
        }

        private void LateUpdate()
        {
            if (chaseCamera == null)
            {
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + CameraScanSeconds;
                chaseCamera = FindFirstObjectByType<RCC_Camera>(FindObjectsInactive.Include);
                if (chaseCamera == null) return;
            }
            if (!chaseCamera.isActiveAndEnabled) { watched = null; return; }

            RCC_CarControllerV3 car = chaseCamera.playerCar;
            if (car == null) { watched = null; return; }

            int now = car.direction == -1 ? -1 : 1;
            if (car != watched)
            {
                // A car just taken: show the way it is going now.
                watched = car;
                shown = pending = now;
                pendingFor = 0f;
            }
            else
            {
                if (now != pending) { pending = now; pendingFor = 0f; }
                else pendingFor += Time.deltaTime;

                Rigidbody body = car.GetComponent<Rigidbody>();
                bool rollingForward = body != null && car.transform.InverseTransformDirection(body.linearVelocity).z > ForwardSpeed;
                if (rollingForward) shown = 1;
                else if (pending != shown && pendingFor >= HoldSeconds) shown = pending;
            }

            // RCC's camera copies the car's direction only when it sees it change. Marking the car's direction as already seen
            // and handing it the settled one makes it use ours.
            CameraLastDirection.SetValue(chaseCamera, car.direction);
            CameraDirection.SetValue(chaseCamera, shown);
        }
    }
}
