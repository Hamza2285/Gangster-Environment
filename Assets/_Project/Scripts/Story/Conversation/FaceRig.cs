using System;
using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Story.Conversation
{
    /// <summary>
    /// What a character's face can do and how to drive it, found on the character at run time (after the player models are
    /// installed, and again whenever the meshes are swapped): viseme / jaw / blink / brow blendshapes on every mesh that has
    /// them (head, teeth, eyes, lashes), or else a jaw bone with lip and eyelid bones (the Mia rig), or nothing. Plain object
    /// owned by a <see cref="ConversationFace"/>; it only writes values that changed.
    /// </summary>
    public sealed class FaceRig
    {
        private struct Shape
        {
            public SkinnedMeshRenderer renderer;
            public int index;
            public float full;      // the weight that means "fully on" for this mesh (100 on most imports)
            public float last;
        }

        private struct Bone
        {
            public Transform transform;
            public Vector3 restPosition;
            public Quaternion restRotation;
        }

        private const int VisemeCount = 15;

        // Blendshape names, in Viseme order.
        private static readonly string[] visemeNames =
        {
            "viseme_sil", "viseme_PP", "viseme_FF", "viseme_TH", "viseme_DD", "viseme_kk", "viseme_CH", "viseme_SS",
            "viseme_nn", "viseme_RR", "viseme_aa", "viseme_E", "viseme_I", "viseme_O", "viseme_U",
        };

        // What each viseme means for a face that only has a jaw and lips: how far open, how rounded, how wide.
        private static readonly Vector3[] visemeShape =
        {
            new Vector3(0f, 0f, 0f),        // Sil
            new Vector3(0f, 0f, 0f),        // PP
            new Vector3(0.1f, 0f, 0.1f),    // FF
            new Vector3(0.25f, 0f, 0f),     // TH
            new Vector3(0.3f, 0f, 0.1f),    // DD
            new Vector3(0.35f, 0f, 0f),     // KK
            new Vector3(0.25f, 0.5f, 0f),   // CH
            new Vector3(0.15f, 0f, 0.4f),   // SS
            new Vector3(0.25f, 0f, 0f),     // NN
            new Vector3(0.3f, 0.4f, 0f),    // RR
            new Vector3(1f, 0f, 0.1f),      // AA
            new Vector3(0.6f, 0f, 0.6f),    // E
            new Vector3(0.4f, 0f, 0.8f),    // I
            new Vector3(0.7f, 0.9f, 0f),    // O
            new Vector3(0.35f, 1f, 0f),     // U
        };

        private readonly List<Shape>[] visemes = new List<Shape>[VisemeCount];
        private readonly List<Shape> jawShapes = new List<Shape>();
        private readonly List<Shape> roundShapes = new List<Shape>();
        private readonly List<Shape> blinkShapes = new List<Shape>();
        private readonly List<Shape> browShapes = new List<Shape>();
        private readonly List<SkinnedMeshRenderer> scratch = new List<SkinnedMeshRenderer>();

        private Transform root, head;
        private Quaternion faceLocal = Quaternion.identity;
        private float faceUnit = 1f;
        private Bone jaw, cornerLeft, cornerRight, upperLip, lowerLip, lidLeft, lidRight;
        private bool hasVisemeShapes, hasBoneMouth, hasBoneLids;
        private bool boneMouthMoved, boneLidsMoved;

        /// <summary>The mouth can move (visemes, a jaw blendshape or a jaw bone).</summary>
        public bool HasMouth { get; private set; }
        /// <summary>The eyes can blink.</summary>
        public bool HasBlink { get; private set; }
        /// <summary>Short description for logs: "visemes", "jaw blendshape", "jaw bone" or "none".</summary>
        public string MouthKind { get; private set; } = "none";
        /// <summary>Roughly where the face is, for somebody looking at it when the body has no head bone to offer (null: unknown).</summary>
        public Transform LookAnchor { get; private set; }

        public FaceRig()
        {
            for (int i = 0; i < VisemeCount; i++) visemes[i] = new List<Shape>(2);
        }

        /// <summary>How far open (0..1) the mouth is for a viseme at full weight: the head motion's speech emphasis reads it.</summary>
        public static float Openness(Viseme viseme) => visemeShape[(int)viseme].x;

        /// <summary>
        /// Finds the face under <paramref name="characterRoot"/>. <paramref name="headBone"/> (null on a body without a
        /// skeleton to ask, where only blendshapes are looked for) and <paramref name="faceRotationLocal"/>: the face's frame
        /// in the head bone's space.
        /// </summary>
        public void Bind(Transform characterRoot, Transform headBone, Quaternion faceRotationLocal)
        {
            Release();
            root = characterRoot;
            head = headBone;
            LookAnchor = headBone;
            faceLocal = faceRotationLocal;
            for (int i = 0; i < VisemeCount; i++) visemes[i].Clear();
            jawShapes.Clear(); roundShapes.Clear(); blinkShapes.Clear(); browShapes.Clear();
            hasVisemeShapes = hasBoneMouth = hasBoneLids = false;
            jaw = cornerLeft = cornerRight = upperLip = lowerLip = lidLeft = lidRight = default;

            root.GetComponentsInChildren(true, scratch);
            foreach (SkinnedMeshRenderer renderer in scratch)
            {
                Mesh mesh = renderer.sharedMesh;
                if (mesh == null || mesh.blendShapeCount == 0) continue;
                for (int s = 0; s < mesh.blendShapeCount; s++)
                {
                    string shapeName = mesh.GetBlendShapeName(s);
                    List<Shape> list = ListFor(shapeName);
                    if (list == null) continue;
                    int frames = mesh.GetBlendShapeFrameCount(s);
                    float full = frames > 0 ? mesh.GetBlendShapeFrameWeight(s, frames - 1) : 100f;
                    list.Add(new Shape { renderer = renderer, index = s, full = full, last = renderer.GetBlendShapeWeight(s) });
                    if (LookAnchor == null && list != blinkShapes && list != browShapes) LookAnchor = HeadOf(renderer);
                }
            }
            scratch.Clear();
            for (int i = 1; i < VisemeCount; i++) hasVisemeShapes |= visemes[i].Count > 0;

            if (!hasVisemeShapes && jawShapes.Count == 0 && head != null) BindBones();

            HasMouth = hasVisemeShapes || jawShapes.Count > 0 || hasBoneMouth;
            HasBlink = blinkShapes.Count > 0 || hasBoneLids;
            MouthKind = hasVisemeShapes ? "visemes" : jawShapes.Count > 0 ? "jaw blendshape" : hasBoneMouth ? "jaw bone" : "none";
        }

        /// <summary>False once something the rig drives is gone (an outfit or model swap destroyed or replaced it): bind again.</summary>
        public bool IsValid()
        {
            if (root == null) return false;
            for (int i = 0; i < VisemeCount; i++) if (!Alive(visemes[i])) return false;
            if (!Alive(jawShapes) || !Alive(blinkShapes)) return false;
            if (hasBoneMouth && jaw.transform == null) return false;
            return true;
        }

        /// <summary>
        /// Writes the face: <paramref name="visemeWeights"/> (15, 0..1, already smoothed), <paramref name="blink"/> and
        /// <paramref name="brow"/> (0..1).
        /// </summary>
        public void Apply(float[] visemeWeights, float blink, float brow)
        {
            if (hasVisemeShapes)
            {
                for (int i = 0; i < VisemeCount; i++) Write(visemes[i], visemeWeights[i]);
            }
            else if (jawShapes.Count > 0 || hasBoneMouth)
            {
                float open = 0f, round = 0f, wide = 0f;
                for (int i = 0; i < VisemeCount; i++)
                {
                    float w = visemeWeights[i];
                    if (w <= 0.0005f) continue;
                    Vector3 shape = visemeShape[i];
                    open += shape.x * w; round += shape.y * w; wide += shape.z * w;
                }
                open = Mathf.Clamp01(open); round = Mathf.Clamp01(round); wide = Mathf.Clamp01(wide);
                if (jawShapes.Count > 0)
                {
                    Write(jawShapes, open);
                    Write(roundShapes, round);
                }
                else ApplyBoneMouth(open, round, wide);
            }
            Write(blinkShapes, blink);
            Write(browShapes, brow);
            if (hasBoneLids) ApplyBoneLids(blink);
        }

        /// <summary>Everything back to rest (weights 0, bones where the model has them).</summary>
        public void Release()
        {
            for (int i = 0; i < VisemeCount; i++) Write(visemes[i], 0f);
            Write(jawShapes, 0f);
            Write(roundShapes, 0f);
            Write(blinkShapes, 0f);
            Write(browShapes, 0f);
            if (boneMouthMoved)
            {
                Rest(jaw); Rest(cornerLeft); Rest(cornerRight); Rest(upperLip); Rest(lowerLip);
                boneMouthMoved = false;
            }
            if (boneLidsMoved)
            {
                Rest(lidLeft); Rest(lidRight);
                boneLidsMoved = false;
            }
        }

        // ------------------------------------------------------------------ blendshapes

        private List<Shape> ListFor(string shapeName)
        {
            for (int i = 0; i < VisemeCount; i++)
                if (string.Equals(shapeName, visemeNames[i], StringComparison.OrdinalIgnoreCase)) return visemes[i];
            if (string.Equals(shapeName, "jawOpen", StringComparison.OrdinalIgnoreCase)) return jawShapes;
            if (string.Equals(shapeName, "mouthFunnel", StringComparison.OrdinalIgnoreCase)) return roundShapes;
            if (shapeName.StartsWith("eyeBlink", StringComparison.OrdinalIgnoreCase)) return blinkShapes;
            if (shapeName.StartsWith("browInnerUp", StringComparison.OrdinalIgnoreCase)) return browShapes;
            return null;
        }

        // The bone a face mesh hangs from that is the head (a seated driver figure has no Animator to ask).
        private static Transform HeadOf(SkinnedMeshRenderer renderer)
        {
            foreach (Transform bone in renderer.bones)
                if (bone != null && bone.name.EndsWith("Head", StringComparison.OrdinalIgnoreCase)) return bone;
            return renderer.rootBone != null ? renderer.rootBone : renderer.transform;
        }

        private static bool Alive(List<Shape> list)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].renderer == null) return false;
            return true;
        }

        private static void Write(List<Shape> list, float value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                Shape shape = list[i];
                if (shape.renderer == null) continue;
                float weight = value * shape.full;
                if (Mathf.Abs(weight - shape.last) < 0.05f && !(weight == 0f && shape.last != 0f)) continue;
                shape.renderer.SetBlendShapeWeight(shape.index, weight);
                shape.last = weight;
                list[i] = shape;
            }
        }

        // ------------------------------------------------------------------ bones

        // The Mia rig: "Mouth" is the jaw (the lower lip bones hang from it), LipOut_l/r the corners, LipUp_m the upper lip,
        // EyeLipUp_l/r the upper eyelids. A bone called "jaw" is taken the same way on other rigs.
        private void BindBones()
        {
            Transform eyeLeft = null, eyeRight = null;
            Transform jawBone = null, mouthBone = null;
            foreach (Transform t in head.GetComponentsInChildren<Transform>(true))
            {
                if (t == head) continue;
                string n = t.name.ToLowerInvariant();
                bool left = n.EndsWith("_l") || n.EndsWith(".l") || n.Contains("left");
                bool right = n.EndsWith("_r") || n.EndsWith(".r") || n.Contains("right");
                if (n.Contains("jaw") && !n.Contains("end")) { if (jawBone == null) jawBone = t; }
                else if (n == "mouth") mouthBone = t;
                else if (n.StartsWith("lipout") || n.Contains("lipcorner") || n.Contains("mouthcorner"))
                {
                    if (left) cornerLeft = Capture(t); else if (right) cornerRight = Capture(t);
                }
                else if (n == "lipup_m" || n == "upperlip" || n == "lipupper") upperLip = Capture(t);
                else if (n == "lipdn_m" || n == "lowerlip" || n == "liplower") lowerLip = Capture(t);
                else if (n.StartsWith("eyelipup") || n.Contains("eyelidup") || n.Contains("upperlid") || n.Contains("uppereyelid"))
                {
                    if (left) lidLeft = Capture(t); else if (right) lidRight = Capture(t);
                }
                else if (n == "eye_l" || n == "lefteye") eyeLeft = t;
                else if (n == "eye_r" || n == "righteye") eyeRight = t;
            }
            if (jawBone == null) jawBone = mouthBone;
            if (jawBone != null) { jaw = Capture(jawBone); hasBoneMouth = true; }
            hasBoneLids = lidLeft.transform != null && lidRight.transform != null;
            // Offsets below are authored for a face whose eyes are 5.7 cm apart.
            faceUnit = eyeLeft != null && eyeRight != null ? Mathf.Max(0.2f, Vector3.Distance(eyeLeft.position, eyeRight.position) / 0.057f) : 1f;
        }

        private static Bone Capture(Transform t) => new Bone { transform = t, restPosition = t.localPosition, restRotation = t.localRotation };

        private static void Rest(Bone bone)
        {
            if (bone.transform != null) bone.transform.SetLocalPositionAndRotation(bone.restPosition, bone.restRotation);
        }

        private void ApplyBoneMouth(float open, float round, float wide)
        {
            Quaternion face = head.rotation * faceLocal;
            Vector3 right = face * Vector3.right, up = face * Vector3.up, forward = face * Vector3.forward;
            boneMouthMoved = true;

            // The jaw swings down about the face's side-to-side axis.
            Transform j = jaw.transform;
            Quaternion parent = j.parent != null ? j.parent.rotation : Quaternion.identity;
            Quaternion rest = parent * jaw.restRotation;
            j.localRotation = Quaternion.Inverse(parent) * (Quaternion.AngleAxis(open * 8.5f, right) * rest);

            float pull = (round * 0.005f - wide * 0.0025f) * faceUnit;     // corners toward the middle when rounded, apart when wide
            float push = round * 0.002f * faceUnit;
            OffsetCorner(cornerLeft, right, pull, forward * push);
            OffsetCorner(cornerRight, right, pull, forward * push);
            Offset(upperLip, forward * push + up * (open * 0.0008f * faceUnit));
            Offset(lowerLip, forward * push);
        }

        private void ApplyBoneLids(float blink)
        {
            Vector3 down = head.rotation * faceLocal * Vector3.down;
            boneLidsMoved = true;
            Offset(lidLeft, down * (blink * 0.0056f * faceUnit));
            Offset(lidRight, down * (blink * 0.0056f * faceUnit));
        }

        // Which side of the face a corner sits on is measured (not read off its name): "toward the middle" follows from it.
        private void OffsetCorner(Bone corner, Vector3 right, float towardMiddle, Vector3 extra)
        {
            if (corner.transform == null) return;
            float side = Mathf.Sign(Vector3.Dot(right, corner.transform.position - head.position));
            Offset(corner, right * (-side * towardMiddle) + extra);
        }

        private static void Offset(Bone bone, Vector3 worldOffset)
        {
            Transform t = bone.transform;
            if (t == null) return;
            t.localPosition = bone.restPosition + (t.parent != null ? t.parent.InverseTransformVector(worldOffset) : worldOffset);
        }
    }

    /// <summary>The direction a head faces, whatever axes its bone has: found from the avatar's T-pose.</summary>
    public static class HeadFrame
    {
        private static readonly Dictionary<string, Quaternion> restRotations = new Dictionary<string, Quaternion>();
        private static readonly List<Transform> chain = new List<Transform>();

        /// <summary>
        /// The rotation that turns the head bone's space into the face's (forward out of the face, up through the crown):
        /// head.rotation * result is the way the face points. From the avatar's T-pose, where the face looks along the
        /// character's forward; without one, from the pose the character is in now.
        /// </summary>
        public static Quaternion FaceRotationLocal(Animator animator, Transform head)
        {
            if (animator == null || head == null) return Quaternion.identity;
            Avatar avatar = animator.avatar;
            if (avatar != null && avatar.isHuman)
            {
                SkeletonBone[] skeleton = avatar.humanDescription.skeleton;
                if (skeleton != null && skeleton.Length > 0)
                {
                    restRotations.Clear();
                    for (int i = 0; i < skeleton.Length; i++) restRotations[skeleton[i].name] = skeleton[i].rotation;
                    chain.Clear();
                    for (Transform t = head; t != null && t != animator.transform; t = t.parent) chain.Add(t);
                    Quaternion rest = Quaternion.identity;
                    bool headKnown = restRotations.ContainsKey(head.name);
                    for (int i = chain.Count - 1; i >= 0; i--)
                        rest *= restRotations.TryGetValue(chain[i].name, out Quaternion q) ? q : chain[i].localRotation;
                    restRotations.Clear();
                    chain.Clear();
                    if (headKnown) return Quaternion.Inverse(rest);
                }
            }
            return Quaternion.Inverse(head.rotation) * animator.transform.rotation;
        }
    }
}
