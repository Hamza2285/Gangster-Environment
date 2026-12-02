using System;
using System.Reflection;
using Invector;
using Invector.vCamera;
using UnityEngine;

namespace OpenworldCrime.Player
{
    /// <summary>
    /// Stops thin obstacles (poles, lamp posts, sign posts, hydrants, trunks, pedestrians) from pulling the on-foot camera
    /// into the character. Invector's camera casts rays from the head to the camera and parks the camera at the first hit,
    /// however close: a pole 0.4 m behind the player put the camera inside his torso. Here the same rays are cast, thin
    /// colliders (narrow world-bounds footprint) are looked past, and the camera rig is kept at the distance the solid world
    /// (walls, buildings, vehicles) allows. Anything solid still pulls the camera in exactly as Invector does.
    ///
    /// Runs in the same physics step right after Invector's FixedUpdate and re-targets its MovePosition (the pattern
    /// <see cref="PlayerSwimController"/> uses), so <see cref="SmoothPlayerMotion"/> still interpolates the rig normally.
    /// Lives under ///Manager/// (not a Singleton). Only acts in the free third-person camera.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)] // After Invector's camera FixedUpdate; PlayerSwimController (1001) still has the last word in water.
    public class ThirdPersonCameraThinObstacles : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("The Invector third-person camera rig (shared by every playable character).")]
        [SerializeField] private vThirdPersonCamera thirdPersonCamera;
        [Tooltip("The camera that renders (child of the rig); its lens gives the size of the probe rays.")]
        [SerializeField] private Camera viewCamera;

        [Header("Thin Obstacles")]
        [Tooltip("A collider whose world footprint (bounds X and Z) is at most this wide (m) is thin: the camera looks past it.")]
        [SerializeField, Range(0.1f, 1.5f)] private float maxThinWidth = 0.8f;
        [Tooltip("Gap kept between the camera and a thin collider it would otherwise sit in (m).")]
        [SerializeField, Range(0.05f, 0.6f)] private float thinClearance = 0.3f;
        [Tooltip("Speed (m/s) the camera moves out to / in from its free distance while a thin obstacle is ignored. Solid obstacles always pull it in at once.")]
        [SerializeField, Min(0.5f)] private float moveSpeed = 8f;

        private const int MaxHits = 16;
        private const float StepIn = 0.15f;

        private readonly RaycastHit[] hits = new RaycastHit[MaxHits];
        private readonly Collider[] overlaps = new Collider[MaxHits];
        private readonly Vector3[] corners = new Vector3[5];

        private Transform cameraPivot;                       // Invector's targetLookAt (orbit centre of this step)
        private Func<vThirdPersonCamera, float> cameraSide;  // Invector's currentSwitchRight
        private bool hooksMissing;
        private float heldDistance = -1f;                    // < 0: not overriding Invector

        private void Awake()
        {
            if (thirdPersonCamera == null || viewCamera == null)
            {
                Debug.LogError($"[{nameof(ThirdPersonCameraThinObstacles)}] Third-person camera or view camera not assigned on '{name}'.", this);
                enabled = false;
            }
        }

        private void OnDisable()
        {
            heldDistance = -1f;
        }

        private void FixedUpdate()
        {
            vThirdPersonCamera cam = thirdPersonCamera;
            if (!cam.isActiveAndEnabled || !cam.isInit || cam.isFreezed || cam.mainTarget == null || cam.currentTarget == null
                || cam.currentState == null || cam.currentState.cameraMode != TPCameraMode.FreeDirectional || !ResolveHooks(cam))
            {
                heldDistance = -1f;
                return;
            }

            vThirdPersonCameraState state = cam.currentState;
            // Zoomable states keep their own distance (none in this project's state list); scope views sit at the head.
            float wanted = state.defaultDistance;
            if (state.useZoom || wanted <= 0.05f) { heldDistance = -1f; return; }

            Vector3 pivot = cameraPivot.position;
            Vector3 direction = (state.forward * cameraPivot.forward + state.right * cameraSide(cam) * cameraPivot.right).normalized;
            float invectorDistance = cam.distance; // where Invector just sent the rig this step

            CastProbe(pivot, direction, wanted, cam.clipPlaneMargin, cam.cullingLayer, out float anyHit, out float solidHit);
            bool thinLimits = anyHit < solidHit - 0.01f;

            if (heldDistance < 0f)
            {
                if (!thinLimits || invectorDistance >= solidHit - 0.02f) return;
                // Start from where the rig is now so the camera does not jump.
                heldDistance = Mathf.Min(Vector3.Distance(cam.selfRigidbody.position, pivot), solidHit);
            }

            float goal = Mathf.Min(wanted, solidHit);
            heldDistance = Mathf.MoveTowards(heldDistance, goal, moveSpeed * Time.fixedDeltaTime);
            if (heldDistance > solidHit) heldDistance = solidHit; // walls / buildings: in at once, like Invector

            // Thin obstacle gone and Invector has caught up: hand the camera back.
            if (!thinLimits && invectorDistance >= heldDistance - 0.02f)
            {
                heldDistance = -1f;
                return;
            }

            float final = KeepOutOfThin(pivot, direction, heldDistance, invectorDistance, cam.cullingLayer);
            if (final <= invectorDistance + 0.01f) return;
            cam.selfRigidbody.MovePosition(pivot + direction * final);
        }

        // Invector's probe: rays from the orbit centre to the four corners of the near plane at the wanted camera spot
        // (plus the centre). anyHit = nearest hit of anything, solidHit = nearest hit that is not thin.
        private void CastProbe(Vector3 pivot, Vector3 direction, float length, float margin, int mask, out float anyHit, out float solidHit)
        {
            ClipPlanePoints plane = viewCamera.NearClipPlanePoints(pivot + direction * length, margin);
            corners[0] = plane.LowerLeft;
            corners[1] = plane.LowerRight;
            corners[2] = plane.UpperLeft;
            corners[3] = plane.UpperRight;
            corners[4] = pivot + direction * length;
            anyHit = length;
            solidHit = length;
            for (int c = 0; c < corners.Length; c++)
            {
                int count = Physics.RaycastNonAlloc(pivot, corners[c] - pivot, hits, length, mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    float d = hits[i].distance;
                    if (d < anyHit) anyHit = d;
                    if (d < solidHit && !IsThin(hits[i].collider)) solidHit = d;
                }
            }
        }

        // The camera must not sit inside a pole or a pedestrian either: step it towards the player until clear.
        private float KeepOutOfThin(Vector3 pivot, Vector3 direction, float distance, float floor, int mask)
        {
            while (distance > floor)
            {
                int count = Physics.OverlapSphereNonAlloc(pivot + direction * distance, thinClearance, overlaps, mask, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int i = 0; i < count && !blocked; i++) blocked = IsThin(overlaps[i]);
                if (!blocked) return distance;
                distance -= StepIn;
            }
            return floor;
        }

        private bool IsThin(Collider collider)
        {
            Vector3 size = collider.bounds.size;
            return size.x <= maxThinWidth && size.z <= maxThinWidth;
        }

        private bool ResolveHooks(vThirdPersonCamera cam)
        {
            if (hooksMissing) return false;
            if (cameraPivot != null && cameraSide != null) return true;
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            if (cameraPivot == null)
            {
                FieldInfo pivot = typeof(vThirdPersonCamera).GetField("_lookAtTarget", flags);
                cameraPivot = pivot != null ? pivot.GetValue(cam) as Transform : null;
            }
            if (cameraSide == null)
            {
                PropertyInfo side = typeof(vThirdPersonCamera).GetProperty("currentSwitchRight", flags);
                MethodInfo getter = side != null ? side.GetGetMethod(true) : null;
                if (getter != null) cameraSide = (Func<vThirdPersonCamera, float>)Delegate.CreateDelegate(typeof(Func<vThirdPersonCamera, float>), getter);
            }
            if (cameraPivot != null && cameraSide != null) return true;
            if (cameraSide == null)
            {
                hooksMissing = true;
                Debug.LogWarning($"[{nameof(ThirdPersonCameraThinObstacles)}] Invector camera members not found (Invector updated?): thin obstacles " +
                                 "pull the camera in again.", this);
            }
            return false; // pivot not created yet: try again next step
        }
    }
}
