using System.Collections.Generic;
using Invector.vCamera;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenworldCrime.Player
{
    /// <summary>
    /// Safety net for the on-foot camera: when it ends up closer than <see cref="hideDistance"/> to the played character's
    /// body (tight corners, crowds, anything that still pulls Invector's camera in), the character and everything it carries
    /// (weapons, attachments) are not drawn by the view camera, so the screen never shows the inside of the mesh. They are
    /// drawn again once the camera is back past <see cref="showDistance"/>.
    ///
    /// Only the view camera skips them (Renderer.forceRenderingOff is set just for that camera's render and cleared right
    /// after), so other cameras keep drawing the character: the sniper scope, and <see cref="PlayerSunShadow"/>'s mask camera
    /// (his ground shadow stays). No material, layer or shadow-casting setting is touched, so this never fights the systems
    /// that own those. Follows whichever character the Invector camera is on (Jason / Mia). Not applied while the
    /// Invector camera is off or frozen (seats, taxi rides, vehicle entry, cutscenes) or in a vehicle.
    /// Lives under ///Manager/// (not a Singleton).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerCameraProximityHider : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("The Invector third-person camera rig (its current target is the played character).")]
        [SerializeField] private vThirdPersonCamera thirdPersonCamera;
        [Tooltip("The camera the player sees through (Main Camera under the rig). Only this camera stops drawing the character.")]
        [SerializeField] private Camera viewCamera;

        [Header("Distances (camera to the body's centre line, m)")]
        [Tooltip("Closer than this: the character is hidden from the view camera.")]
        [SerializeField, Range(0.2f, 1.5f)] private float hideDistance = 0.7f;
        [Tooltip("Further than this: the character is shown again (larger than Hide Distance so it does not flicker).")]
        [SerializeField, Range(0.3f, 2f)] private float showDistance = 0.9f;
        [Tooltip("Bottom of the body line above the feet (m).")]
        [SerializeField, Min(0f)] private float bodyBottom = 0.3f;
        [Tooltip("Top of the body line above the head bone (m).")]
        [SerializeField, Min(0f)] private float aboveHead = 0.12f;

        [Header("Renderers")]
        [Tooltip("While hidden, the character's renderers are collected again this often (s) to catch weapons drawn meanwhile.")]
        [SerializeField, Min(0.1f)] private float rescanInterval = 0.5f;

        private readonly List<Renderer> scan = new List<Renderer>();
        private readonly List<Renderer> hiddenThisFrame = new List<Renderer>();

        private Transform character;
        private Transform head;
        private PlayerVehicleInteraction vehicle;
        private bool hidden;
        private float nextScan;

        /// <summary>True while the played character is hidden from the view camera.</summary>
        public bool IsHidden => hidden;

        private void Awake()
        {
            if (thirdPersonCamera == null || viewCamera == null)
            {
                Debug.LogError($"[{nameof(PlayerCameraProximityHider)}] Third-person camera or view camera not assigned on '{name}'.", this);
                enabled = false;
            }
            if (showDistance < hideDistance) showDistance = hideDistance;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += HandleEndCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= HandleEndCameraRendering;
            ShowRenderers();
            hidden = false;
        }

        private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera != viewCamera) return;
            UpdateHiddenState();
            if (!hidden) return;

            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + rescanInterval;
                character.GetComponentsInChildren(false, scan);
            }
            for (int i = 0; i < scan.Count; i++)
            {
                Renderer part = scan[i];
                if (part == null || part.forceRenderingOff) continue; // already off by someone else: leave it to them
                part.forceRenderingOff = true;
                hiddenThisFrame.Add(part);
            }
        }

        private void HandleEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera == viewCamera) ShowRenderers();
        }

        private void ShowRenderers()
        {
            for (int i = 0; i < hiddenThisFrame.Count; i++)
                if (hiddenThisFrame[i] != null) hiddenThisFrame[i].forceRenderingOff = false;
            hiddenThisFrame.Clear();
        }

        private void UpdateHiddenState()
        {
            Transform target = thirdPersonCamera.currentTarget;
            if (target != character) BindCharacter(target);

            bool applies = character != null && character.gameObject.activeInHierarchy && thirdPersonCamera.isActiveAndEnabled
                           && !thirdPersonCamera.isFreezed && (vehicle == null || vehicle.State == VehicleInteractionState.OnFoot);
            if (!applies)
            {
                hidden = false;
                return;
            }

            Vector3 feet = character.position;
            Vector3 up = character.up;
            Vector3 bottom = feet + up * bodyBottom;
            Vector3 top = head != null ? head.position + up * aboveHead : feet + up * 1.75f;
            float distance = DistanceToSegment(viewCamera.transform.position, bottom, top);

            bool wasHidden = hidden;
            hidden = hidden ? distance < showDistance : distance < hideDistance;
            if (hidden && !wasHidden) nextScan = 0f; // collect the renderers now
        }

        private void BindCharacter(Transform target)
        {
            ShowRenderers();
            scan.Clear();
            hidden = false;
            character = target;
            head = null;
            vehicle = null;
            if (character == null) return;
            var animator = character.GetComponent<Animator>();
            if (animator != null && animator.isHuman) head = animator.GetBoneTransform(HumanBodyBones.Head);
            vehicle = character.GetComponent<PlayerVehicleInteraction>();
            if (animator != null && animator.isHuman) WholeBodyBounds(animator);
        }

        // Some garments of the fitted models (the trousers, the feet and the shoes) came with culling bounds just around
        // themselves, hung on a leg bone, in the rest pose: walking or turning the camera, a part could leave its own box and
        // the camera stopped drawing it for a moment. Every skinned part of the played character gets one box for the whole
        // body, on the hips (only culling uses it: the skinning is untouched).
        private static void WholeBodyBounds(Animator animator)
        {
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (hips == null) return;
            var whole = new Bounds(new Vector3(0f, 0.15f, 0f), new Vector3(2.2f, 2.4f, 2.2f));
            foreach (var part in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (part.rootBone == hips && part.localBounds.size.x >= 1.8f) continue;
                part.rootBone = hips;
                part.localBounds = whole;
            }
        }

        private static float DistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lengthSq = ab.sqrMagnitude;
            float t = lengthSq > 0.0001f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / lengthSq) : 0f;
            return Vector3.Distance(point, a + ab * t);
        }
    }
}
