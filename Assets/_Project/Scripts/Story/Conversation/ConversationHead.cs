using UnityEngine;

namespace OpenworldCrime.Story.Conversation
{
    /// <summary>
    /// A character's head during a conversation (one per character, added at run time by
    /// <see cref="ConversationPerformance"/>; not a Singleton). A listener turns head and neck toward whoever is speaking,
    /// within what a neck can do and eased, and nods now and then; the speaker's head dips on stressed syllables and drifts
    /// a little; everybody sways slightly instead of standing frozen. All of it is added in LateUpdate on top of whatever
    /// the Animator, its look IK or Invector's head tracking produced this frame, so nothing is taken away from them, and
    /// when the conversation ends the weights ease to zero and the component switches itself off.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10000)]
    public class ConversationHead : MonoBehaviour
    {
        [Header("Looking at the speaker")]
        [Tooltip("How far the head may turn from straight ahead (degrees).")]
        [SerializeField, Range(10f, 80f)] private float maxYaw = 48f;
        [SerializeField, Range(5f, 45f)] private float maxPitch = 22f;
        [Tooltip("The head covers this share of the angle to the speaker (the eyes do the rest).")]
        [SerializeField, Range(0.3f, 1f)] private float headShare = 0.85f;
        [Tooltip("Seconds the turn takes to settle.")]
        [SerializeField, Min(0.05f)] private float turnSeconds = 0.28f;
        [Tooltip("Share of the turn the neck takes (the rest is the head).")]
        [SerializeField, Range(0f, 0.6f)] private float neckShare = 0.3f;

        [Header("Speaking")]
        [Tooltip("Chin dip on a stressed syllable (degrees).")]
        [SerializeField, Range(0f, 8f)] private float syllableNodDegrees = 2.6f;
        [Tooltip("Small nod as a line starts (degrees).")]
        [SerializeField, Range(0f, 8f)] private float lineNodDegrees = 3f;
        [Tooltip("Drift of the head while talking (degrees).")]
        [SerializeField, Range(0f, 6f)] private float speakSwayDegrees = 2.2f;
        [Tooltip("Extra emphasis on faces whose mouth cannot move, so the speech still reads.")]
        [SerializeField, Range(1f, 3f)] private float noMouthBoost = 1.7f;

        [Header("Listening / idle")]
        [SerializeField, Range(0f, 4f)] private float idleSwayDegrees = 0.9f;
        [SerializeField, Range(0f, 8f)] private float listenNodDegrees = 2.4f;
        [SerializeField] private Vector2 listenNodEverySeconds = new Vector2(3.5f, 7.5f);

        private struct Guarded
        {
            public Transform bone;
            public Quaternion animated, written;
            public bool wrote;
        }

        private Animator animator;
        private Guarded head, neck;
        private Quaternion faceLocal = Quaternion.identity;
        private bool bound, engaged, speaking;
        private ConversationFace face;
        private Transform lookTarget;
        private float lookGoal, lookWeight;
        private float yaw, pitch, yawVelocity, pitchVelocity;
        private float engage, speakBlend;
        private float emphasisSlow;
        private float nodPhase = -1f, nodDegrees, nodSeconds, nextListenNodAt;
        private float seed, clock;

        /// <summary>Degrees the head is turned / tipped toward its look target right now (for tests / logs).</summary>
        public float LookYaw => yaw;
        public float LookPitch => pitch;
        /// <summary>0..1: how much of the motion is on (eases in at the start of a conversation, out at the end).</summary>
        public float Engagement => engage;

        private void Awake() => seed = Random.value * 100f;

        /// <summary>Finds the head and neck again (the model was swapped). Cheap when nothing changed.</summary>
        public void Bind(Animator characterAnimator)
        {
            Transform headBone = characterAnimator != null && characterAnimator.isHuman ? characterAnimator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (bound && characterAnimator == animator && headBone == head.bone) return;
            Restore(ref head);
            Restore(ref neck);
            animator = characterAnimator;
            head = new Guarded { bone = headBone };
            neck = new Guarded { bone = headBone != null ? characterAnimator.GetBoneTransform(HumanBodyBones.Neck) : null };
            faceLocal = HeadFrame.FaceRotationLocal(animator, headBone);
            bound = headBone != null;
        }

        /// <summary>In a conversation (the motion eases in) or out of it (eases out, then the component switches off).</summary>
        public void SetEngaged(bool on)
        {
            engaged = on;
            if (on)
            {
                if (!enabled) nextListenNodAt = Time.unscaledTime + Random.Range(1.5f, listenNodEverySeconds.y);
                enabled = true;
            }
            else
            {
                speaking = false;
                lookGoal = 0f;
            }
        }

        /// <summary>Turns toward <paramref name="target"/> with <paramref name="weight"/> 0..1 (null or 0: looks where the animation looks).</summary>
        public void LookAt(Transform target, float weight)
        {
            if (target != null && weight > 0f)
            {
                lookTarget = target;
                lookGoal = Mathf.Clamp01(weight);
            }
            else lookGoal = 0f;
        }

        /// <summary>This character starts / stops a line. <paramref name="speakingFace"/> gives the emphasis of its speech.</summary>
        public void SetSpeaking(bool on, ConversationFace speakingFace)
        {
            face = speakingFace;
            if (on && bound)
            {
                // A small nod into the line (not every time, so it never looks like a tic).
                if (Random.value < 0.6f) StartNod(lineNodDegrees * Random.Range(0.6f, 1f), 0.55f);
                enabled = true;
            }
            speaking = on;
        }

        private void StartNod(float degrees, float seconds)
        {
            nodPhase = 0f;
            nodDegrees = degrees;
            nodSeconds = seconds;
        }

        private void OnDisable()
        {
            Restore(ref head);
            Restore(ref neck);
            yaw = pitch = yawVelocity = pitchVelocity = 0f;
            engage = speakBlend = lookWeight = 0f;
            nodPhase = -1f;
        }

        private void LateUpdate()
        {
            if (!bound || head.bone == null || animator == null) { enabled = false; return; }
            float dt = Time.timeScale > 0f ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : 0f;
            clock += dt;

            // When the Animator did not write the bones this frame (culled, paused), last frame's result is still on them:
            // take it off first, so the motion never piles up.
            Unpile(ref head);
            Unpile(ref neck);

            engage = Mathf.MoveTowards(engage, engaged ? 1f : 0f, dt / 0.45f);
            speakBlend = Mathf.MoveTowards(speakBlend, speaking ? 1f : 0f, dt / 0.3f);
            lookWeight = Mathf.MoveTowards(lookWeight, lookTarget != null ? lookGoal : 0f, dt / 0.35f);

            Quaternion faceRotation = head.bone.rotation * faceLocal;
            Transform body = animator.transform;

            // Where the speaker is, measured from where the face points now, kept inside what a neck can do.
            float yawGoal = 0f, pitchGoal = 0f;
            if (lookTarget != null && lookWeight > 0.001f)
            {
                Vector3 to = lookTarget.position - head.bone.position;
                if (to.sqrMagnitude > 0.04f)
                {
                    Vector3 wanted = Quaternion.Inverse(body.rotation) * to;
                    Vector3 current = Quaternion.Inverse(body.rotation) * (faceRotation * Vector3.forward);
                    float wantedYaw = Mathf.Atan2(wanted.x, wanted.z) * Mathf.Rad2Deg;
                    float wantedPitch = -Mathf.Atan2(wanted.y, new Vector2(wanted.x, wanted.z).magnitude) * Mathf.Rad2Deg;
                    float currentYaw = Mathf.Atan2(current.x, current.z) * Mathf.Rad2Deg;
                    float currentPitch = -Mathf.Atan2(current.y, new Vector2(current.x, current.z).magnitude) * Mathf.Rad2Deg;
                    // Somebody behind: no owl neck, the head stays with the body.
                    if (Mathf.Abs(wantedYaw) < 115f)
                    {
                        yawGoal = (Mathf.Clamp(wantedYaw * headShare, -maxYaw, maxYaw) - currentYaw) * lookWeight;
                        pitchGoal = (Mathf.Clamp(wantedPitch * headShare, -maxPitch, maxPitch) - currentPitch) * lookWeight;
                    }
                }
            }
            // The goal is "what is still missing"; what was added last frame is not part of the animated pose it is measured from.
            yaw = Mathf.SmoothDamp(yaw, yawGoal, ref yawVelocity, turnSeconds, Mathf.Infinity, dt);
            pitch = Mathf.SmoothDamp(pitch, pitchGoal, ref pitchVelocity, turnSeconds, Mathf.Infinity, dt);

            // Speech emphasis: the chin dips when the mouth opens wider than it has been on average.
            float emphasis = face != null ? face.Emphasis : 0f;
            emphasisSlow += (emphasis - emphasisSlow) * (1f - Mathf.Exp(-2.5f * dt));
            float boost = face != null && !face.HasMouth ? noMouthBoost : 1f;
            float gesturePitch = (emphasis - emphasisSlow) * syllableNodDegrees * boost * speakBlend;

            // A nod: into a line, or now and then while listening to somebody.
            if (nodPhase < 0f && engaged && !speaking && lookWeight > 0.5f && Time.unscaledTime >= nextListenNodAt)
            {
                StartNod(listenNodDegrees * Random.Range(0.6f, 1f), 0.7f);
                nextListenNodAt = Time.unscaledTime + Random.Range(listenNodEverySeconds.x, listenNodEverySeconds.y);
            }
            if (nodPhase >= 0f)
            {
                nodPhase += dt / nodSeconds;
                if (nodPhase >= 1f) nodPhase = -1f;
                else gesturePitch += Mathf.Sin(nodPhase * Mathf.PI) * (1f - 0.35f * nodPhase) * nodDegrees;
            }

            float sway = Mathf.Lerp(idleSwayDegrees, speakSwayDegrees * boost, speakBlend);
            float t = clock * Mathf.Lerp(0.22f, 0.5f, speakBlend);
            float swayYaw = (Mathf.PerlinNoise(seed, t) - 0.5f) * 2f * sway;
            float swayPitch = (Mathf.PerlinNoise(seed + 17.3f, t * 0.8f) - 0.5f) * 1.4f * sway;
            float swayRoll = (Mathf.PerlinNoise(seed + 41.7f, t * 0.9f) - 0.5f) * 1.2f * sway;

            float totalYaw = yaw + swayYaw * engage;
            float totalPitch = pitch + (gesturePitch + swayPitch) * engage;
            float totalRoll = swayRoll * engage;

            if (!engaged && engage <= 0f && Mathf.Abs(yaw) < 0.05f && Mathf.Abs(pitch) < 0.05f && nodPhase < 0f)
            {
                enabled = false;
                return;
            }

            Quaternion turn = Quaternion.AngleAxis(totalYaw, body.up)
                              * Quaternion.AngleAxis(totalPitch, faceRotation * Vector3.right)
                              * Quaternion.AngleAxis(totalRoll, faceRotation * Vector3.forward);
            if (neck.bone != null && neckShare > 0f)
            {
                neck.bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, neckShare) * neck.bone.rotation;
                head.bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, 1f - neckShare) * head.bone.rotation;
            }
            else head.bone.rotation = turn * head.bone.rotation;
            MarkWritten(ref head);
            MarkWritten(ref neck);
        }

        private static void Unpile(ref Guarded g)
        {
            if (g.bone == null) return;
            if (g.wrote && g.bone.localRotation == g.written) g.bone.localRotation = g.animated;
            g.animated = g.bone.localRotation;
        }

        private static void MarkWritten(ref Guarded g)
        {
            if (g.bone == null) return;
            g.written = g.bone.localRotation;
            g.wrote = true;
        }

        // Hands the bone back as the Animator left it (it writes it again next frame anyway).
        private static void Restore(ref Guarded g)
        {
            if (g.bone != null && g.wrote && g.bone.localRotation == g.written) g.bone.localRotation = g.animated;
            g.wrote = false;
        }
    }
}
