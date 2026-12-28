using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// A story mission character in the city (the contact, the boat partner): a plain humanoid model with an Animator, no AI.
    /// Plays its Animator states (Idle, Talk, Listen, Sit), turns its head to someone (look IK) and can lean over and pick
    /// something up with the right hand (<see cref="ReachFor"/>: hand IK onto the object plus a forward lean of the spine).
    /// One per character (not a Singleton); driven by the mission that spawned it. Update only blends the look / reach weights.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class MissionNpc : MonoBehaviour
    {
        public const string IdleState = "Idle";
        public const string TalkState = "Talk";
        public const string ListenState = "Listen";
        public const string SitState = "Sit";

        [Header("Animation")]
        [SerializeField] private Animator animator;
        [SerializeField, Min(0f)] private float fadeSeconds = 0.3f;

        [Header("Look")]
        [SerializeField, Range(0f, 1f)] private float lookBodyWeight = 0.2f;
        [SerializeField, Range(0f, 1f)] private float lookHeadWeight = 0.9f;
        [SerializeField, Min(0.05f)] private float lookBlendSeconds = 0.4f;

        [Header("Pick Up (Reach For)")]
        [Tooltip("Seconds to lean over and get the hand onto the object.")]
        [SerializeField, Min(0.05f)] private float reachSeconds = 0.55f;
        [Tooltip("Seconds the hand stays on the object (the grab).")]
        [SerializeField, Min(0f)] private float grabSeconds = 0.2f;
        [Tooltip("Seconds to come back up with it.")]
        [SerializeField, Min(0.05f)] private float returnSeconds = 0.6f;
        [Tooltip("Forward lean of the upper body at full reach (degrees, spread over spine and chest).")]
        [SerializeField, Range(0f, 70f)] private float reachLeanDegrees = 38f;
        [Tooltip("Sideways lean toward the object at full reach (degrees).")]
        [SerializeField, Range(0f, 40f)] private float reachSideDegrees = 14f;

        private Transform head, spine, chest, rightHand;
        private Transform lookTarget;
        private float lookWeight, lookGoal;
        private Transform reachTarget;
        private Vector3 reachPoint;
        private float reachWeight;
        private float reachSide;
        private Coroutine reachRoutine;
        private bool valid;

        private static readonly List<MissionNpc> active = new List<MissionNpc>();

        /// <summary>Every mission character in the scene right now (the conversation performance picks speakers and listeners from it).</summary>
        public static IReadOnlyList<MissionNpc> Active => active;
        /// <summary>True while the last state asked for is <see cref="TalkState"/> (the mission marked this one as the speaker).</summary>
        public bool IsTalking { get; private set; }

        /// <summary>The right hand bone (a picked-up object is carried here).</summary>
        public Transform RightHand => rightHand != null ? rightHand : transform;
        /// <summary>True while a pick-up is playing.</summary>
        public bool IsReaching => reachRoutine != null;

        private void Reset() => animator = GetComponent<Animator>();

        private void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            valid = animator != null && animator.avatar != null && animator.avatar.isHuman;
            if (!valid)
            {
                Debug.LogError($"[{nameof(MissionNpc)}] '{name}' needs a humanoid Animator.", this);
                enabled = false;
                return;
            }
            animator.applyRootMotion = false;
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        }

        private void OnEnable() => active.Add(this);

        private void OnDisable()
        {
            active.Remove(this);
            IsTalking = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => active.Clear();

        /// <summary>Cross-fades to an Animator state (<see cref="IdleState"/>, <see cref="TalkState"/>, ...).</summary>
        public void Play(string state)
        {
            if (!valid || string.IsNullOrEmpty(state)) return;
            IsTalking = state == TalkState;
            int hash = Animator.StringToHash(state);
            if (!animator.HasState(0, hash))
            {
                Debug.LogWarning($"[{nameof(MissionNpc)}] '{name}' has no Animator state '{state}'.", this);
                return;
            }
            if (animator.isActiveAndEnabled) animator.CrossFadeInFixedTime(hash, fadeSeconds, 0);
        }

        /// <summary>Turns the head (and a little of the body) toward <paramref name="target"/>; null looks ahead again.</summary>
        public void LookAt(Transform target)
        {
            if (target != null) lookTarget = target;
            lookGoal = target != null ? 1f : 0f;
        }

        /// <summary>
        /// Leans over and puts the right hand on <paramref name="target"/>; <paramref name="grabbed"/> runs at the moment of the grab
        /// (e.g. the object is parented to <see cref="RightHand"/>), then he comes back up. <paramref name="done"/> runs at the end.
        /// </summary>
        public void ReachFor(Transform target, Action grabbed, Action done = null)
        {
            if (!valid || target == null) { grabbed?.Invoke(); done?.Invoke(); return; }
            if (reachRoutine != null) StopCoroutine(reachRoutine);
            reachRoutine = StartCoroutine(Reach(target, grabbed, done));
        }

        private IEnumerator Reach(Transform target, Action grabbed, Action done)
        {
            reachTarget = target;
            Vector3 local = transform.InverseTransformPoint(target.position);
            reachSide = Mathf.Clamp(local.x, -1f, 1f);
            for (float t = 0f; t < reachSeconds; t += Time.deltaTime)
            {
                reachWeight = Mathf.SmoothStep(0f, 1f, t / reachSeconds);
                yield return null;
            }
            reachWeight = 1f;
            grabbed?.Invoke();
            // From here the hand eases back from the last grab point (what it grabbed is now carried by the hand).
            reachTarget = null;
            yield return new WaitForSeconds(grabSeconds);
            for (float t = 0f; t < returnSeconds; t += Time.deltaTime)
            {
                reachWeight = 1f - Mathf.SmoothStep(0f, 1f, t / returnSeconds);
                yield return null;
            }
            reachWeight = 0f;
            reachRoutine = null;
            done?.Invoke();
        }

        private void Update()
        {
            lookWeight = Mathf.MoveTowards(lookWeight, lookGoal, Time.deltaTime / lookBlendSeconds);
        }

        // The lean is added on top of the animated pose (after the Animator has written it).
        private void LateUpdate()
        {
            if (reachWeight <= 0.001f) return;
            float k = reachWeight;
            Quaternion bend = Quaternion.AngleAxis(reachLeanDegrees * 0.5f * k, transform.right)
                              * Quaternion.AngleAxis(-reachSideDegrees * 0.5f * k * Mathf.Sign(reachSide), transform.forward);
            if (spine != null) spine.rotation = bend * spine.rotation;
            if (chest != null) chest.rotation = bend * chest.rotation;
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (lookTarget != null && lookWeight > 0.001f)
            {
                animator.SetLookAtWeight(lookWeight, lookBodyWeight, lookHeadWeight, 0f, 0.6f);
                animator.SetLookAtPosition(lookTarget.position);
            }
            else animator.SetLookAtWeight(0f);

            if (reachTarget != null) reachPoint = reachTarget.position + Vector3.up * 0.06f;
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, reachWeight);
            animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);
            if (reachWeight > 0f) animator.SetIKPosition(AvatarIKGoal.RightHand, reachPoint);
        }

#if UNITY_EDITOR
        public void EditorSetup(Animator npcAnimator) => animator = npcAnimator;
#endif
    }
}
