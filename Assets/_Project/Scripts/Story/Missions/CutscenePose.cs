using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// A clip played over a humanoid's own animation during a cutscene (added at run time to Jason or a mission NPC, one per
    /// character; their Animator Controller is not touched): the pistol aiming pose, a run. Optionally a pistol is put
    /// in the right hand and the upper body turns so that its barrel points at somebody. Hands up needs no
    /// clip: the arms are raised over whatever he plays. <see cref="Stop"/> blends it out and
    /// takes the pistol away. The graph is evaluated by hand in LateUpdate, like <c>PlayerFreeFall</c>'s pose, because the
    /// player's Animator runs with physics.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1200)] // after the Animator, Invector and the other pose scripts
    public class CutscenePose : MonoBehaviour
    {
        private const float MaxAimYaw = 40f;

        private Animator animator;
        private PlayableGraph graph;
        private AnimationPlayableOutput output;
        private AnimationClipPlayable baseClip, upperClip;
        private float baseLength, baseTime;
        private bool stopping;
        private float weight, blendSeconds = 0.25f;

        private GameObject prop;
        private Transform barrel, aimAt, chest, shoulder, hand;

        private bool handsUp;
        private float handsWeight;

        /// <summary>The pose component of a character (added when missing); null when it has no humanoid Animator.</summary>
        public static CutscenePose On(Transform character)
        {
            if (character == null) return null;
            Animator animator = character.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman) return null;
            CutscenePose pose = animator.GetComponent<CutscenePose>();
            if (pose == null) pose = animator.gameObject.AddComponent<CutscenePose>();
            pose.animator = animator;
            return pose;
        }

        /// <summary>Plays <paramref name="clip"/> in a loop.</summary>
        public void Loop(AnimationClip clip, float blend = 0.2f)
        {
            if (!Build(clip, null)) return;
            blendSeconds = Mathf.Max(0.01f, blend);
        }

        /// <summary>Both hands up beside the head, over his own animation (until <see cref="Stop"/>).</summary>
        public void HandsUp()
        {
            handsUp = enabled = true;
        }

        /// <summary>
        /// Stands aiming a pistol at <paramref name="target"/>: <paramref name="arms"/> on the upper body, <paramref name="legs"/> on
        /// the rest, <paramref name="pistol"/> (model only, barrel along its +Z) in the right hand.
        /// </summary>
        public void AimPistol(AnimationClip arms, AnimationClip legs, GameObject pistol, Transform target, float blend = 0.2f)
        {
            if (arms == null || !Build(legs != null ? legs : arms, arms)) return;
            blendSeconds = Mathf.Max(0.01f, blend);
            aimAt = target;
            chest = animator.GetBoneTransform(HumanBodyBones.Spine);
            shoulder = animator.GetBoneTransform(HumanBodyBones.Head);
            hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (pistol == null) return;
            Transform holder = PistolHolder();
            if (holder == null) return;
            prop = Instantiate(pistol, holder.position, holder.rotation);
            prop.name = "Cutscene Pistol";
            prop.transform.SetParent(holder, true);
            barrel = prop.transform;
        }

        /// <summary>Back to his own animation.</summary>
        public void Stop(bool instant = false)
        {
            if (prop != null) Destroy(prop);
            prop = null;
            barrel = aimAt = shoulder = hand = null;
            stopping = true;
            handsUp = false;
            if (!instant) return;
            handsWeight = 0f;
            DestroyGraph();
        }

        // The place in the hand where Invector puts a pistol (on the player's rig); the hand itself on anybody else.
        private Transform PistolHolder()
        {
            foreach (Transform t in animator.GetComponentsInChildren<Transform>(true))
                if (t.name == "defaultHandler" && t.parent != null && t.parent.name == "RightHandlers") return t;
            return animator.GetBoneTransform(HumanBodyBones.RightHand);
        }

        private bool Build(AnimationClip main, AnimationClip upper)
        {
            if (animator == null || main == null) return false;
            float keep = weight;
            if (prop != null) Destroy(prop);
            prop = null;
            barrel = aimAt = null;
            DestroyGraph();
            graph = PlayableGraph.Create(name + " Cutscene Pose");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            output = AnimationPlayableOutput.Create(graph, "Cutscene Pose", animator);
            baseClip = AnimationClipPlayable.Create(graph, main);
            baseClip.SetApplyFootIK(false);
            baseLength = Mathf.Max(0.01f, main.length);
            baseTime = 0f;
            if (upper != null)
            {
                upperClip = AnimationClipPlayable.Create(graph, upper);
                upperClip.SetApplyFootIK(false);
                var mixer = AnimationLayerMixerPlayable.Create(graph, 2);
                graph.Connect(baseClip, 0, mixer, 0);
                graph.Connect(upperClip, 0, mixer, 1);
                mixer.SetInputWeight(0, 1f);
                mixer.SetInputWeight(1, 1f);
                mixer.SetLayerMaskFromAvatarMask(1, UpperBody());
                output.SetSourcePlayable(mixer);
            }
            else output.SetSourcePlayable(baseClip);
            weight = keep;
            output.SetWeight(weight);
            graph.Play();
            stopping = false;
            enabled = true;
            return true;
        }

        private static AvatarMask UpperBody()
        {
            var mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var part = (AvatarMaskBodyPart)i;
                mask.SetHumanoidBodyPartActive(part, part == AvatarMaskBodyPart.Body || part == AvatarMaskBodyPart.Head
                    || part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm
                    || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers);
            }
            return mask;
        }

        private void LateUpdate()
        {
            PlayClip();
            handsWeight = Mathf.MoveTowards(handsWeight, handsUp ? 1f : 0f, Time.deltaTime / HandsSeconds);
            if (handsWeight <= 0f) return;
            RaiseArm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 1f);
            RaiseArm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -1f);
        }

        private const float HandsSeconds = 0.5f;

        // The upper arm out and a little up, the forearm straight up; trembling a little.
        private void RaiseArm(HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end, float side)
        {
            Transform arm = animator.GetBoneTransform(upper), fore = animator.GetBoneTransform(lower), hand = animator.GetBoneTransform(end);
            if (arm == null || fore == null || hand == null) return;
            float k = Mathf.SmoothStep(0f, 1f, handsWeight), tremble = Mathf.Sin(Time.time * 7f + side) * 0.03f;
            Transform body = animator.transform;
            Point(arm, fore, body.right * (side * 0.85f) + body.up * (0.12f + tremble) + body.forward * 0.35f, k);
            Point(fore, hand, body.up + body.right * (side * (0.12f + tremble)) + body.forward * 0.18f, k);
        }

        private static void Point(Transform bone, Transform next, Vector3 direction, float amount)
        {
            Quaternion turn = Quaternion.FromToRotation(next.position - bone.position, direction);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, amount) * bone.rotation;
        }

        private void PlayClip()
        {
            if (!graph.IsValid()) return;
            weight = Mathf.MoveTowards(weight, stopping ? 0f : 1f, Time.deltaTime / blendSeconds);
            if (stopping && weight <= 0f) { DestroyGraph(); return; }
            baseTime += Time.deltaTime;
            baseClip.SetTime(Mathf.Repeat(baseTime, baseLength));
            output.SetWeight(weight);
            graph.Evaluate(0f);
            AimBarrel();
        }

        // The upper body turns left/right (around straight up, so he stays upright and the pose keeps its own height) until his
        // sight line, eyes over the pistol in his hands, points at the target. (The pistol model's own axis is not used: held in
        // the hand it does not run along the barrel.)
        private void AimBarrel()
        {
            Transform eyes = shoulder;
            if (aimAt == null || chest == null || eyes == null || hand == null) return;
            for (int pass = 0; pass < 2; pass++)
            {
                Vector3 sight = Vector3.ProjectOnPlane(hand.position - eyes.position, Vector3.up);
                Vector3 want = Vector3.ProjectOnPlane(aimAt.position - eyes.position, Vector3.up);
                if (sight.sqrMagnitude < 0.0004f || want.sqrMagnitude < 0.05f) return;
                float yaw = Vector3.SignedAngle(sight, want, Vector3.up);
                chest.rotation = Quaternion.AngleAxis(Mathf.Clamp(yaw, -MaxAimYaw, MaxAimYaw) * weight, Vector3.up) * chest.rotation;
            }
        }

        private void DestroyGraph()
        {
            if (graph.IsValid()) graph.Destroy();
            weight = 0f;
        }

        private void OnDisable()
        {
            Stop(true);
        }
    }
}
