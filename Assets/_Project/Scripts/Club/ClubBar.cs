using System;
using System.Collections;
using OpenworldCrime.Economy;
using OpenworldCrime.Gameplay;
using OpenworldCrime.Player;
using UnityEngine;

namespace OpenworldCrime.Club
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// The club bar's "Drink $X" spot (trigger + prompt through <see cref="PlayerInteractionController"/>, key or the touch
    /// prompt button). Paying puts the player at the counter, the <see cref="ClubBartender"/> serves a glass, the player drinks
    /// it (Humanoid drink clip on his own Animator, glass in his drinking hand) and the drink is counted by the
    /// <see cref="DrunkManager"/>. Raises <see cref="OnMessage"/> when the player cannot pay.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClubBar : MonoBehaviour, IPlayerInteractable
    {
        [Header("References")]
        [SerializeField] private ClubBartender bartender;
        [Tooltip("Where the player stands to drink; its forward faces the counter.")]
        [SerializeField] private Transform drinkSpot;
        [Tooltip("Camera framing while drinking (player and bartender).")]
        [SerializeField] private Transform drinkCamera;
        [Tooltip("The glass (inactive until served).")]
        [SerializeField] private Transform glass;
        [Tooltip("Where the served glass is put down on the counter.")]
        [SerializeField] private Transform counterPoint;
        [Tooltip("Floor marker and label, hidden while drinking.")]
        [SerializeField] private GameObject marker;

        [Header("Drink")]
        [SerializeField, Min(0)] private int price = 20;
        [Tooltip("Humanoid drinking clip played on the player.")]
        [SerializeField] private AnimationClip drinkClip;
        [Tooltip("Part of the clip played (seconds): glass at the chest, raised to the mouth, lowered again.")]
        [SerializeField, Min(0f)] private float drinkClipStart = 1.8f;
        [SerializeField, Min(0.5f)] private float drinkSeconds = 4.2f;
        [Tooltip("When the drink counts (seconds into the drink: the sip).")]
        [SerializeField, Min(0f)] private float swallowAt = 2.4f;
        [Tooltip("When the glass appears on the counter (seconds into the bartender's serve).")]
        [SerializeField, Min(0f)] private float glassOnCounterAt = 0.9f;
        [SerializeField, Min(0.05f)] private float cameraBlendSeconds = 0.5f;

        [Header("Glass in hand")]
        [Tooltip("The clip drinks with the left hand (Mixamo \"Drinking\").")]
        [SerializeField] private bool leftHand = true;
        [Tooltip("Offset of the glass from the palm centre, along the palm normal (m).")]
        [SerializeField] private float palmOffset = 0.045f;
        [Tooltip("Flip when the glass sits on the back of the hand.")]
        [SerializeField] private bool flipPalmSide;

        /// <summary>Short HUD message, e.g. "Not enough cash".</summary>
        public event Action<string> OnMessage;
        /// <summary>Raised when a drink starts (true) and has finished (false).</summary>
        public event Action<bool> OnDrinkingChanged;

        public bool IsBusy { get; private set; }
        public int Price => price;
        public string InteractionPrompt => prompt;

        private readonly PlayerClipPose pose = new PlayerClipPose();
        private string prompt;
        private string brokeMessage;
        private Transform glassHome;
        private Transform hand, indexBase, middleBase, littleBase;
        private bool glassInHand;

        private void Awake()
        {
            prompt = "Drink  $" + price;
            brokeMessage = "Not enough cash (drink $" + price + ")";
            if (bartender == null || drinkSpot == null || glass == null || counterPoint == null || drinkClip == null)
            {
                Debug.LogError($"[{nameof(ClubBar)}] Missing references on '{name}'.", this);
                enabled = false;
                return;
            }
            glassHome = glass.parent;
            glass.gameObject.SetActive(false);
        }

        public bool CanInteract(PlayerManager player) =>
            isActiveAndEnabled && !IsBusy && player != null && !player.IsInVehicle && !player.IsInputLocked && player.CurrentState != PlayerState.Dead;

        public void Interact(PlayerManager player)
        {
            if (!CanInteract(player)) return;
            MoneyManager money = MoneyManager.Instance;
            if (money == null || !money.TrySpend(price))
            {
                OnMessage?.Invoke(brokeMessage);
                return;
            }
            StartCoroutine(DrinkRoutine(player));
        }

        private IEnumerator DrinkRoutine(PlayerManager player)
        {
            float yaw = drinkSpot.eulerAngles.y;
            if (!pose.Begin(player, drinkClip, drinkClipStart, drinkSpot.position, yaw))
            {
                MoneyManager.Instance?.Add(price); // could not pose the player: give the money back
                yield break;
            }
            IsBusy = true;
            if (marker != null) marker.SetActive(false);
            OnDrinkingChanged?.Invoke(true);
            BindHand(pose.Animator);
            Transform cam = pose.GamePlayer.PlayerCamera.transform;
            if (drinkCamera != null) StartCoroutine(BlendCamera(cam, drinkCamera));

            // Served: the bartender turns to the player, the glass is put on the counter in front of him.
            bartender.Serve(drinkSpot.position);
            yield return new WaitForSeconds(glassOnCounterAt);
            PlaceGlassOnCounter();
            yield return new WaitForSeconds(Mathf.Max(0.2f, bartender.ServeSeconds - glassOnCounterAt));

            // Drinks: the clip runs, the glass follows his hand (LateUpdate), the drink counts at the sip.
            pose.Play(drinkClipStart, 1f);
            glassInHand = true;
            bool counted = false;
            for (float t = 0f; t < drinkSeconds; t += Time.deltaTime)
            {
                if (!counted && t >= swallowAt)
                {
                    counted = true;
                    if (DrunkManager.Instance != null) DrunkManager.Instance.AddDrink();
                    else Debug.LogWarning($"[{nameof(ClubBar)}] No DrunkManager in the scene: the drink is not counted.", this);
                }
                yield return null;
            }
            if (!counted && DrunkManager.Instance != null) DrunkManager.Instance.AddDrink();
            PlaceGlassOnCounter();
            Finish(yaw);
            yield return new WaitForSeconds(1.2f);
            if (!IsBusy) glass.gameObject.SetActive(false);
        }

        // The glass follows the palm after the pose is applied.
        private void LateUpdate()
        {
            if (!glassInHand || hand == null) return;
            Vector3 palm = middleBase != null ? Vector3.Lerp(hand.position, middleBase.position, 0.55f) : hand.position;
            if (indexBase == null || littleBase == null || middleBase == null)
            {
                glass.SetPositionAndRotation(palm, Quaternion.identity);
                return;
            }
            // A held glass lies along the knuckle line (little finger -> index), the palm normal points into the grip.
            Vector3 up = (indexBase.position - littleBase.position).normalized;
            Vector3 fingers = (middleBase.position - hand.position).normalized;
            Vector3 normal = Vector3.Cross(fingers, up).normalized * ((flipPalmSide ^ leftHand) ? -1f : 1f);
            glass.SetPositionAndRotation(palm + normal * palmOffset, Quaternion.LookRotation(Vector3.ProjectOnPlane(fingers, up), up));
        }

        private void PlaceGlassOnCounter()
        {
            glassInHand = false;
            glass.SetParent(glassHome, true);
            glass.SetPositionAndRotation(counterPoint.position, counterPoint.rotation);
            glass.gameObject.SetActive(true);
        }

        private void BindHand(Animator animator)
        {
            hand = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            indexBase = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            middleBase = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            littleBase = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
        }

        private IEnumerator BlendCamera(Transform cam, Transform target)
        {
            yield return null; // the pose is applied first
            Vector3 fromPosition = cam.position;
            Quaternion fromRotation = cam.rotation;
            for (float t = 0f; t < cameraBlendSeconds && pose.IsActive; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / cameraBlendSeconds);
                cam.SetPositionAndRotation(Vector3.Lerp(fromPosition, target.position, k), Quaternion.Slerp(fromRotation, target.rotation, k));
                yield return null;
            }
            if (pose.IsActive) cam.SetPositionAndRotation(target.position, target.rotation);
        }

        private void Finish(float yaw)
        {
            glassInHand = false;
            hand = indexBase = middleBase = littleBase = null;
            pose.End(yaw);
            IsBusy = false;
            if (marker != null) marker.SetActive(true);
            OnDrinkingChanged?.Invoke(false);
        }

        private void OnDisable()
        {
            if (!IsBusy) return;
            StopAllCoroutines();
            Finish(drinkSpot != null ? drinkSpot.eulerAngles.y : 0f);
            if (glass != null) glass.gameObject.SetActive(false);
        }

        private void Reset()
        {
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }
    }
}
