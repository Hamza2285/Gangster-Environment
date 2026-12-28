using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// A non-playable character in a story scene (a plain humanoid model with an Animator, no controller). Plays Animator
    /// states, walks between anchors, looks at things (head IK), puts its hands on things (hand IK, e.g. cuffed hands on the
    /// table) and leans its upper body in or back. Driven only by <see cref="StoryCue"/>s from the <see cref="StoryDirector"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class StoryActor : StoryCueTarget
    {
        [Header("Animation")]
        [SerializeField] private Animator animator;
        [SerializeField] private string idleState = "Idle";
        [SerializeField] private string walkState = "Walk";
        [SerializeField, Min(0f)] private float defaultFadeSeconds = 0.3f;

        [Header("Walking")]
        [SerializeField, Min(0.1f)] private float walkSpeed = 1.15f;
        [SerializeField, Min(30f)] private float turnDegreesPerSecond = 300f;
        [Tooltip("Looping footsteps while walking (optional).")]
        [SerializeField] private AudioSource footsteps;

        [Header("Look / lean / hands")]
        [SerializeField, Range(0f, 1f)] private float lookBodyWeight = 0.15f;
        [SerializeField, Range(0f, 1f)] private float lookHeadWeight = 0.85f;
        [SerializeField, Min(0f)] private float maxLeanDegrees = 22f;
        [Tooltip("Seconds to blend look / lean / hand changes.")]
        [SerializeField, Min(0.05f)] private float blendSeconds = 0.5f;
        [Tooltip("Hand IK rotation (palms down on the table). Applied to both hands, mirrored for the left.")]
        [SerializeField] private Vector3 handEuler = new Vector3(0f, 0f, 0f);
        [SerializeField, Range(0f, 1f)] private float handRotationWeight = 0f;
        [Tooltip("Wrists sit this far above a hand target (so palms rest on a surface instead of sinking into it).")]
        [SerializeField] private float handHeight = 0.03f;

        private Transform head, spine, chest, rightHand;
        private Transform lookTarget;
        private float lookWeight, lookWeightGoal, lookWeightMax = 1f;
        private float lean, leanGoal;
        private Transform handsTarget;
        private bool rightHandOnly;
        private float handSpread = 0.22f;
        private float handWeight, handWeightGoal;
        private readonly List<Transform> path = new List<Transform>();
        private int pathIndex = -1;
        private float pathSpeed;

        public override Transform FocusPoint => head != null ? head : transform;
        public Transform RightHand => rightHand != null ? rightHand : transform;
        public bool IsWalking => pathIndex >= 0;
        /// <summary>True while a LookAt cue holds the head on something (the scene's own direction; nothing else should turn it).</summary>
        public bool HasAuthoredLook => lookTarget != null && lookWeightGoal > 0f;

        private void Reset() => animator = GetComponent<Animator>();

        private void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                Debug.LogError($"[{nameof(StoryActor)}] '{name}' needs a humanoid Animator.", this);
                enabled = false;
                return;
            }
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        }

        public override void Handle(StoryCue cue, StoryDirector director)
        {
            if (!enabled) return;
            switch (cue.action)
            {
                case StoryCueAction.PlayAnimation:
                    Play(cue.anchor, cue.duration > 0f ? cue.duration : defaultFadeSeconds);
                    break;
                case StoryCueAction.LookAt:
                    lookTarget = director.Resolve(cue.anchor);
                    lookWeightMax = cue.value > 0f ? Mathf.Clamp01(cue.value) : 1f;
                    lookWeightGoal = lookTarget != null ? 1f : 0f;
                    break;
                case StoryCueAction.ClearLookAt:
                    lookWeightGoal = 0f;
                    break;
                case StoryCueAction.Lean:
                    leanGoal = Mathf.Clamp(cue.value, -1f, 1f);
                    break;
                case StoryCueAction.HandsOn:
                case StoryCueAction.RightHandOn:
                    handsTarget = director.Resolve(cue.anchor);
                    rightHandOnly = cue.action == StoryCueAction.RightHandOn;
                    if (cue.value > 0f) handSpread = cue.value;
                    handWeightGoal = handsTarget != null ? 1f : 0f;
                    break;
                case StoryCueAction.ReleaseHands:
                    handWeightGoal = 0f;
                    break;
                case StoryCueAction.WalkTo:
                    StartWalk(cue.anchor, cue.value > 0f ? cue.value : walkSpeed, director);
                    break;
                case StoryCueAction.PlaceAt:
                    Transform at = director.Resolve(cue.anchor);
                    if (at != null) { StopWalk(); transform.SetPositionAndRotation(at.position, at.rotation); }
                    break;
                case StoryCueAction.Show:
                case StoryCueAction.Hide:
                    foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = cue.action == StoryCueAction.Show;
                    break;
            }
        }

        public override void Settle()
        {
            // Blends land at once (the opening pose is set before the first frame; nothing visibly drifts into place).
            lookWeight = lookWeightGoal * lookWeightMax;
            lean = leanGoal;
            handWeight = handWeightGoal;
            if (pathIndex < 0) return;
            Transform last = path[path.Count - 1];
            transform.SetPositionAndRotation(last.position, last.rotation);
            StopWalk();
            Play(idleState, 0.1f);
        }

        private void Play(string state, float fade)
        {
            if (string.IsNullOrEmpty(state)) return;
            int hash = Animator.StringToHash(state);
            if (!animator.HasState(0, hash))
            {
                Debug.LogWarning($"[{nameof(StoryActor)}] '{name}' has no Animator state '{state}'.", this);
                return;
            }
            animator.CrossFadeInFixedTime(hash, fade, 0);
        }

        private void StartWalk(string anchors, float speed, StoryDirector director)
        {
            path.Clear();
            foreach (string part in anchors.Split(','))
            {
                Transform t = director.Resolve(part.Trim());
                if (t != null) path.Add(t);
            }
            if (path.Count == 0) return;
            pathIndex = 0;
            pathSpeed = speed;
            Play(walkState, 0.25f);
            if (footsteps != null && !footsteps.isPlaying) footsteps.Play();
        }

        private void StopWalk()
        {
            pathIndex = -1;
            if (footsteps != null) footsteps.Stop();
        }

        private void Update()
        {
            float step = Time.deltaTime / blendSeconds;
            lookWeight = Mathf.MoveTowards(lookWeight, lookWeightGoal * lookWeightMax, step);
            lean = Mathf.MoveTowards(lean, leanGoal, step);
            handWeight = Mathf.MoveTowards(handWeight, handWeightGoal, step);
            if (pathIndex >= 0) Walk();
        }

        private void Walk()
        {
            Transform goal = path[pathIndex];
            Vector3 to = goal.position - transform.position;
            to.y = 0f;
            float distance = to.magnitude;
            float move = pathSpeed * Time.deltaTime;
            if (distance <= move)
            {
                transform.position = new Vector3(goal.position.x, transform.position.y, goal.position.z);
                pathIndex++;
                if (pathIndex >= path.Count)
                {
                    StopWalk();
                    Play(idleState, 0.35f);
                    finalTurn = goal;
                }
                return;
            }
            transform.position += to / distance * move;
            Quaternion face = Quaternion.LookRotation(to / distance, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, face, turnDegreesPerSecond * Time.deltaTime);
        }

        private Transform finalTurn;

        private void LateUpdate()
        {
            if (finalTurn != null)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, finalTurn.rotation, turnDegreesPerSecond * 0.6f * Time.deltaTime);
                if (Quaternion.Angle(transform.rotation, finalTurn.rotation) < 0.5f) finalTurn = null;
            }
            if (Mathf.Abs(lean) > 0.001f)
            {
                float degrees = Smooth(Mathf.Abs(lean)) * Mathf.Sign(lean) * maxLeanDegrees * 0.5f;
                Quaternion bend = Quaternion.AngleAxis(degrees, transform.right);
                if (spine != null) spine.rotation = bend * spine.rotation;
                if (chest != null) chest.rotation = bend * chest.rotation;
            }
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (lookTarget != null && lookWeight > 0.001f)
            {
                animator.SetLookAtWeight(Smooth(lookWeight), lookBodyWeight, lookHeadWeight, 0f, 0.6f);
                animator.SetLookAtPosition(lookTarget.position);
            }
            else animator.SetLookAtWeight(0f);

            float w = handsTarget != null ? Smooth(handWeight) : 0f;
            Vector3 side = handsTarget != null ? handsTarget.right * (handSpread * 0.5f) : Vector3.zero;
            Quaternion baseRotation = handsTarget != null ? handsTarget.rotation : Quaternion.identity;
            SetHand(AvatarIKGoal.RightHand, w, rightHandOnly ? (handsTarget != null ? handsTarget.position : Vector3.zero) : (handsTarget != null ? handsTarget.position + side : Vector3.zero), baseRotation * Quaternion.Euler(handEuler));
            Vector3 leftEuler = new Vector3(handEuler.x, -handEuler.y, -handEuler.z);
            SetHand(AvatarIKGoal.LeftHand, rightHandOnly ? 0f : w, handsTarget != null ? handsTarget.position - side : Vector3.zero, baseRotation * Quaternion.Euler(leftEuler));
        }

        private void SetHand(AvatarIKGoal goal, float weight, Vector3 position, Quaternion rotation)
        {
            animator.SetIKPositionWeight(goal, weight);
            animator.SetIKRotationWeight(goal, weight * handRotationWeight);
            if (weight <= 0f) return;
            animator.SetIKPosition(goal, position + Vector3.up * handHeight);
            animator.SetIKRotation(goal, rotation);
        }
    }
}
