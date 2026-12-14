using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// A render-only copy of a character's model (bones as plain transforms plus its clothing / body skinned meshes; no
    /// scripts, colliders or physics), and the helpers that dress and pose such a copy. Used for the figures that stand in for
    /// the player while seated: the car / helicopter / plane / boat driver (<see cref="SeatedDriverLook"/>) and the bike rider
    /// (<see cref="BikeRiderVisual"/>), when the character wears a model the vehicle's own figure was not built from.
    /// </summary>
    public sealed class CharacterModelCopy
    {
        public Transform Root { get; private set; }
        public Transform Hips { get; private set; }
        public readonly Dictionary<string, Transform> Bones = new Dictionary<string, Transform>();
        public readonly List<SkinnedMeshRenderer> Parts = new List<SkinnedMeshRenderer>();

        private static readonly List<SkinnedMeshRenderer> Buffer = new List<SkinnedMeshRenderer>(64);
        private static readonly Dictionary<string, SkinnedMeshRenderer> PartsByName = new Dictionary<string, SkinnedMeshRenderer>();

        /// <summary>The character's model object (the parent of its hips bone), or null for a non-humanoid.</summary>
        public static Transform FindModel(Component character, out Transform hips)
        {
            Animator animator = character != null ? character.GetComponent<Animator>() : null;
            hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            return hips != null ? hips.parent : null;
        }

        /// <summary>The character's model shows only parts the figure has too (same name, same mesh).</summary>
        public static bool WearsSameModel(Transform model, Transform hips, Transform figure)
        {
            IndexParts(figure);
            int shown = 0;
            model.GetComponentsInChildren(true, Buffer);
            foreach (SkinnedMeshRenderer r in Buffer)
            {
                if (!IsShown(r) || !IsBodyPart(r, hips)) continue;
                shown++;
                if (!PartsByName.TryGetValue(r.name, out SkinnedMeshRenderer match) || match.sharedMesh != r.sharedMesh) return false;
            }
            return shown > 0;
        }

        /// <summary>The character's clothing parts on the figure: shown / hidden like on the character, same materials.</summary>
        public static void CopyLook(Transform model, Transform figure)
        {
            IndexParts(model);
            figure.GetComponentsInChildren(true, Buffer);
            foreach (SkinnedMeshRenderer r in Buffer)
            {
                if (!PartsByName.TryGetValue(r.name, out SkinnedMeshRenderer source)) continue;
                if (r.gameObject.activeSelf != source.gameObject.activeSelf) r.gameObject.SetActive(source.gameObject.activeSelf);
                r.enabled = source.enabled;
                if (IsShown(source)) r.sharedMaterials = source.sharedMaterials;
            }
        }

        /// <summary>A part counts as worn by its own switches (the character itself may be switched off while seated).</summary>
        public static bool IsShown(SkinnedMeshRenderer r) => r.gameObject.activeSelf && r.enabled;

        /// <summary>Clothing / body meshes sit beside the skeleton; anything inside it is carried on a bone (a holstered weapon).</summary>
        public static bool IsBodyPart(SkinnedMeshRenderer r, Transform hips) => !r.transform.IsChildOf(hips);

        public bool HasShownPart()
        {
            foreach (SkinnedMeshRenderer r in Parts) if (r != null && IsShown(r)) return true;
            return false;
        }

        /// <summary>Builds a switched-off copy of <paramref name="model"/> under <paramref name="parent"/>.</summary>
        public static CharacterModelCopy Build(Transform model, Transform hips, Transform parent)
        {
            var copy = new CharacterModelCopy();
            var map = new Dictionary<Transform, Transform>();
            var root = new GameObject(model.name + " (Seated Look)");
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            copy.Root = root.transform;
            map[model] = copy.Root;
            CopyBones(model, copy.Root, map, copy);
            copy.Hips = map.TryGetValue(hips, out Transform h) ? h : null;

            model.GetComponentsInChildren(true, Buffer);
            foreach (SkinnedMeshRenderer source in Buffer)
            {
                // Clothing / body parts only: not weapons carried on the bones (e.g. a holstered bow).
                if (!IsBodyPart(source, hips) || !map.TryGetValue(source.transform, out Transform target)) continue;
                var r = target.gameObject.AddComponent<SkinnedMeshRenderer>();
                r.sharedMesh = source.sharedMesh;
                r.sharedMaterials = source.sharedMaterials;
                Transform[] sourceBones = source.bones;
                var bones = new Transform[sourceBones.Length];
                for (int i = 0; i < sourceBones.Length; i++)
                    bones[i] = sourceBones[i] != null && map.TryGetValue(sourceBones[i], out Transform b) ? b : null;
                r.bones = bones;
                r.rootBone = source.rootBone != null && map.TryGetValue(source.rootBone, out Transform rb) ? rb : copy.Hips;
                r.localBounds = source.localBounds;
                r.quality = source.quality;
                r.updateWhenOffscreen = false;
                r.shadowCastingMode = source.shadowCastingMode;
                r.receiveShadows = source.receiveShadows;
                r.lightProbeUsage = source.lightProbeUsage == UnityEngine.Rendering.LightProbeUsage.CustomProvided
                    ? UnityEngine.Rendering.LightProbeUsage.BlendProbes : source.lightProbeUsage;
                r.reflectionProbeUsage = source.reflectionProbeUsage;
                r.skinnedMotionVectors = false;
                if (source.sharedMesh != null)
                    for (int i = 0; i < source.sharedMesh.blendShapeCount; i++) r.SetBlendShapeWeight(i, source.GetBlendShapeWeight(i));
                r.enabled = source.enabled;
                target.gameObject.SetActive(source.gameObject.activeSelf);
                copy.Parts.Add(r);
            }
            return copy;
        }

        private static void CopyBones(Transform source, Transform target, Dictionary<Transform, Transform> map, CharacterModelCopy copy)
        {
            foreach (Transform child in source)
            {
                var t = new GameObject(child.name).transform;
                t.SetParent(target, false);
                t.localPosition = child.localPosition;
                t.localRotation = child.localRotation;
                t.localScale = child.localScale;
                map[child] = t;
                if (!copy.Bones.ContainsKey(child.name)) copy.Bones[child.name] = t;
                CopyBones(child, t, map, copy);
            }
        }

        /// <summary>
        /// Into <paramref name="figure"/>, at the character's size, posed like the figure: bone rotations by name (same Mixamo
        /// bone names), the hips where the figure's hips are.
        /// </summary>
        public void PlaceIn(Transform model, Transform figure)
        {
            Root.SetParent(figure, false);
            Root.localPosition = Vector3.zero;
            Root.localRotation = Quaternion.identity;
            Vector3 want = model.lossyScale, parent = figure.lossyScale;
            Root.localScale = new Vector3(want.x / Mathf.Max(parent.x, 1e-4f), want.y / Mathf.Max(parent.y, 1e-4f), want.z / Mathf.Max(parent.z, 1e-4f));
            int layer = figure.gameObject.layer;
            Transform figureHips = null;
            foreach (Transform t in figure.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("mixamorig") || t.IsChildOf(Root)) continue;
                if (Bones.TryGetValue(t.name, out Transform bone)) bone.localRotation = t.localRotation;
                if (figureHips == null && t.name == "mixamorig:Hips") figureHips = t;
            }
            if (Hips != null && figureHips != null) Hips.position = figureHips.position;
            foreach (SkinnedMeshRenderer r in Parts) r.gameObject.layer = layer;
        }

        private static void IndexParts(Transform root)
        {
            PartsByName.Clear();
            root.GetComponentsInChildren(true, Buffer);
            foreach (SkinnedMeshRenderer r in Buffer) if (!PartsByName.ContainsKey(r.name)) PartsByName[r.name] = r;
        }
    }
}
