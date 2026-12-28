using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Keeps the chase camera out of walls without the one-frame jumps RCC's own check caused.
    /// RCC casts a thin line from the car's pivot (at road height) to the camera and, on any hit, puts the camera right at the
    /// hit point for that frame: a lamp post, a kerb, a passing car or a pedestrian crossing that line threw the camera
    /// several metres onto the car for a single frame, which filled the screen with the dark car body (a black flash).
    /// Here RCC's check is switched off and replaced:
    /// - the line starts at the car's body height, not at the road;
    /// - thin things (posts, poles, signs) and things that move (cars, pedestrians, loose props) are looked past;
    /// - a solid wall still pulls the camera in at once, and it moves back out smoothly when the wall is gone;
    /// - the camera never ends up inside the car's own body (a wall close behind a long vehicle put it inside the cabin, a
    ///   dark screen): it rises over the roof instead and looks down at the car.
    /// Runs right after RCC's camera each frame. Added by <see cref="VehicleCameraReverseGate"/>; RCC's code is not changed.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)] // LateUpdate after RCC_Camera's (order 0).
    public class VehicleCameraOcclusion : MonoBehaviour
    {
        // The line to the camera starts this far above the car's pivot (m).
        private const float FocusHeight = 0.9f;
        // Size of the probe (m): the camera keeps this much room from a wall.
        private const float ProbeRadius = 0.25f;
        // A collider whose footprint (world bounds X and Z) is at most this wide (m) is thin: the camera looks past it.
        private const float MaxThinWidth = 0.9f;
        // The camera never comes closer to the car's body centre than this (m), and moves back out at this speed (m/s).
        private const float MinDistance = 1.2f;
        private const float OutSpeed = 7f;
        private const float CameraScanSeconds = 1f;
        // Room kept between the camera and the car's body (m); it rises out of the body at Rise Speed and settles back at
        // Settle Speed (m/s).
        private const float BodyMargin = 0.45f;
        private const float RiseSpeed = 30f;
        private const float SettleSpeed = 4f;

        private readonly RaycastHit[] hits = new RaycastHit[24];
        private RCC_Camera chaseCamera;
        private float nextScan;
        private RCC_CarControllerV3 watched;
        private float held = -1f;       // < 0: nothing in the way, RCC's distance is used
        private Bounds body;            // the car's body in its own space
        private bool hasBody;
        private float lift;             // how far the camera is raised to clear the body (m)

        private void LateUpdate()
        {
            if (chaseCamera == null)
            {
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + CameraScanSeconds;
                chaseCamera = FindFirstObjectByType<RCC_Camera>(FindObjectsInactive.Include);
                if (chaseCamera == null) return;
            }
            if (!chaseCamera.isActiveAndEnabled) { held = -1f; lift = 0f; return; }

            chaseCamera.useOcclusion = false;   // RCC's own check: see the summary

            RCC_CarControllerV3 car = chaseCamera.playerCar;
            if (car == null || chaseCamera.cameraMode != RCC_Camera.CameraMode.TPS) { held = -1f; lift = 0f; return; }
            if (car != watched) { watched = car; held = -1f; lift = 0f; MeasureBody(car); }

            Vector3 focus = car.transform.position + Vector3.up * FocusHeight;
            Vector3 toCamera = chaseCamera.transform.position - focus;
            float free = toCamera.magnitude;
            if (free < MinDistance) { held = -1f; lift = 0f; return; }
            Vector3 direction = toCamera / free;

            float allowed = free;
            int count = Physics.SphereCastNonAlloc(focus, ProbeRadius, direction, hits, free, chaseCamera.occlusionLayerMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.distance <= 0f || hit.distance >= allowed) continue;     // 0: the probe started inside it
                Collider solid = hit.collider;
                if (solid.transform.IsChildOf(car.transform)) continue;
                Rigidbody body = solid.attachedRigidbody;
                if (body != null && !body.isKinematic) continue;                 // moves: cars, pedestrians, loose props
                Vector3 size = solid.bounds.size;
                if (Mathf.Max(size.x, size.z) <= MaxThinWidth) continue;         // thin: posts, poles, signs
                allowed = hit.distance;
            }
            allowed = Mathf.Max(allowed, MinDistance);

            if (held < 0f && allowed >= free && lift <= 0f) return;              // nothing in the way, nothing to ease out of

            if (allowed >= free && held < 0f) { }                                // only the lift is settling
            else if (held < 0f || allowed < held) held = allowed;                // a wall pulls the camera in at once
            else held = Mathf.MoveTowards(held, allowed, OutSpeed * Time.deltaTime);
            if (held >= free - 0.01f) held = -1f;

            Vector3 position = focus + direction * (held < 0f ? free : held);

            // Out of the car's own body: up over the roof.
            float wantedLift = 0f;
            Transform carTransform = car.transform;
            if (hasBody && held >= 0f && carTransform.up.y > 0.5f)
            {
                Vector3 local = carTransform.InverseTransformPoint(position) - body.center;
                float top = body.extents.y + BodyMargin;
                if (Mathf.Abs(local.x) < body.extents.x + BodyMargin && Mathf.Abs(local.z) < body.extents.z + BodyMargin && local.y < top)
                    wantedLift = top - local.y;
            }
            lift = Mathf.MoveTowards(lift, wantedLift, (wantedLift > lift ? RiseSpeed : SettleSpeed) * Time.deltaTime);

            if (lift > 0.001f)
            {
                Vector3 raised = position + carTransform.up * lift;
                // A ceiling (garage, tunnel, bridge) stops the rise.
                if (Physics.Linecast(position, raised, out RaycastHit ceiling, chaseCamera.occlusionLayerMask, QueryTriggerInteraction.Ignore)
                    && !ceiling.collider.transform.IsChildOf(carTransform)
                    && (ceiling.collider.attachedRigidbody == null || ceiling.collider.attachedRigidbody.isKinematic))
                    raised = ceiling.point - carTransform.up * ProbeRadius;
                position = raised;
                chaseCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position, Vector3.up));
            }
            else if (held >= 0f)
            {
                chaseCamera.transform.position = position;
            }
        }

        // The car's body box in its own space, from its solid colliders (wheels and triggers left out).
        private void MeasureBody(RCC_CarControllerV3 car)
        {
            hasBody = false;
            Transform root = car.transform;
            foreach (Collider part in car.GetComponentsInChildren<Collider>())
            {
                if (part.isTrigger || part is WheelCollider) continue;
                Bounds local;
                if (part is BoxCollider box) local = new Bounds(box.center, box.size);
                else if (part is MeshCollider mesh && mesh.sharedMesh != null) local = mesh.sharedMesh.bounds;
                else continue;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    Vector3 point = root.InverseTransformPoint(part.transform.TransformPoint(corner));
                    if (!hasBody) { body = new Bounds(point, Vector3.zero); hasBody = true; }
                    else body.Encapsulate(point);
                }
            }
        }
    }
}
