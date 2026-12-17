using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Player
{
    /// <summary>
    /// Re-skins a playable Invector character with another Mixamo-rigged model at load, without touching its prefab.
    /// The character keeps its own skeleton objects (so every Invector component, ragdoll body, hit box, foot trigger and
    /// weapon holder on the bones keeps working and keeps its references); the bones take the new model's lengths, the old
    /// body / clothing meshes are removed and the new model's worn meshes are bound to the same bones, and the Animator gets
    /// the new humanoid avatar. Both rigs must use the same bone names (Mixamo "mixamorig:").
    /// Installed by GameplayRuntimeAddons before any Start runs; the component stays on the character as a marker so the swap
    /// happens once. A prefab that was already re-skinned in the editor (JasonModelSetup bakes Player_Jason) carries the marker,
    /// so the run-time install skips it.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerModelReplacement : MonoBehaviour
    {
        private const string MeshGroupName = "Model Meshes";

        [SerializeField] private PlayerModelProfile profile;
        [SerializeField] private int partCount;

        public PlayerModelProfile Profile => profile;

        /// <summary>Swaps <paramref name="player"/>'s model for the profile's. Returns false when nothing was changed.
        /// <paramref name="immediate"/> is for editor use (baking a prefab): objects are destroyed at once and the temporary
        /// copy is built in the player's own scene.</summary>
        public static bool Install(GameObject player, PlayerModelProfile profile, bool immediate = false)
        {
            if (player == null || profile == null) return false;
            if (!profile.IsValid)
            {
                Debug.LogWarning($"[{nameof(PlayerModelReplacement)}] Profile '{profile.name}' has no model or no valid humanoid avatar; '{player.name}' keeps its model.", profile);
                return false;
            }
            var existing = player.GetComponent<PlayerModelReplacement>();
            if (existing != null && existing.profile == profile) return false;

            var animator = player.GetComponent<Animator>();
            Transform hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (hips == null || hips.parent == null)
            {
                Debug.LogWarning($"[{nameof(PlayerModelReplacement)}] '{player.name}' has no humanoid Animator with a hips bone; model not swapped.", player);
                return false;
            }
            Transform modelRoot = hips.parent;

            // Its arm / hand corrections were made for the old model; switching it off puts the arm bones back to rest first.
            if (profile.DisableBoneProportions)
                foreach (CharacterBoneProportions proportions in player.GetComponentsInChildren<CharacterBoneProportions>(true))
                    proportions.enabled = false;

            // The new model, built under a switched-off holder so nothing on it runs.
            var holder = new GameObject("Model Swap (temp)");
            holder.SetActive(false);
            if (holder.scene != player.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(holder, player.scene);
            GameObject source = Instantiate(profile.Model, holder.transform, false);
            Transform sourceHips = FindChild(source.transform, hips.name);
            if (sourceHips == null)
            {
                Debug.LogWarning($"[{nameof(PlayerModelReplacement)}] '{profile.Model.name}' has no '{hips.name}' bone; '{player.name}' keeps its model.", profile);
                Kill(holder, immediate);
                return false;
            }

            Dictionary<string, Transform> bones = MatchSkeleton(hips, sourceHips);
            SkinnedMeshRenderer template = RemoveOldMeshes(modelRoot, hips, immediate);
            int parts = MoveMeshes(source.transform, sourceHips, modelRoot, bones, template, profile);
            Kill(holder, immediate);

            animator.avatar = profile.Avatar;
            animator.Rebind();
            if (player.activeInHierarchy || immediate) RefitJoints(player);

            if (existing == null) existing = player.AddComponent<PlayerModelReplacement>();
            existing.profile = profile;
            existing.partCount = parts;
            return true;
        }

        // The character's bones take the new model's local positions and scales (rotations are the pose, written by the
        // Animator); bones only the new model has are added. Returns every bone of the character by name.
        private static Dictionary<string, Transform> MatchSkeleton(Transform hips, Transform sourceHips)
        {
            var bones = new Dictionary<string, Transform>();
            foreach (Transform t in hips.GetComponentsInChildren<Transform>(true))
                if (!bones.ContainsKey(t.name)) bones[t.name] = t;

            var pending = new List<Transform> { sourceHips };
            for (int i = 0; i < pending.Count; i++)
            {
                Transform s = pending[i];
                if (!bones.TryGetValue(s.name, out Transform bone))
                {
                    if (s.parent == null || !bones.TryGetValue(s.parent.name, out Transform parent)) continue;
                    bone = new GameObject(s.name).transform;
                    bone.SetParent(parent, false);
                    bone.gameObject.layer = parent.gameObject.layer;
                    bone.localRotation = s.localRotation;
                    bones[s.name] = bone;
                }
                bone.localPosition = s.localPosition;
                bone.localScale = s.localScale;
                foreach (Transform child in s)
                    if (child.GetComponent<Renderer>() == null) pending.Add(child);
            }
            return bones;
        }

        // Body / clothing meshes sit beside the skeleton; anything under the hips is carried on a bone (a holstered weapon)
        // and stays. Returns one of the removed meshes, whose render settings the new parts copy.
        private static SkinnedMeshRenderer RemoveOldMeshes(Transform modelRoot, Transform hips, bool immediate)
        {
            SkinnedMeshRenderer template = null;
            var old = new List<GameObject>();
            foreach (SkinnedMeshRenderer r in modelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.transform.IsChildOf(hips)) continue;
                if (template == null || (!template.gameObject.activeSelf && r.gameObject.activeSelf)) template = r;
                old.Add(r.gameObject);
            }
            // Detached and switched off now (clothing scripts look parts up by name), destroyed at the end of the frame.
            foreach (GameObject go in old)
            {
                if (go == null) continue;
                go.SetActive(false);
                if (immediate) { DestroyImmediate(go); continue; }
                go.transform.SetParent(null, false);
                Destroy(go);
            }
            // Empty groups the meshes sat in (Jason's "Meshes").
            for (int i = modelRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = modelRoot.GetChild(i);
                if (child != hips && child.childCount == 0 && child.GetComponents<Component>().Length == 1) Kill(child.gameObject, immediate);
            }
            return template;
        }

        // The new model's worn skinned meshes and its wardrobe parts (hidden until worn), bound to the character's bones.
        // Returns how many worn ones were moved.
        private static int MoveMeshes(Transform source, Transform sourceHips, Transform modelRoot, Dictionary<string, Transform> bones,
                                      SkinnedMeshRenderer template, PlayerModelProfile profile)
        {
            var group = new GameObject(MeshGroupName).transform;
            if (group.gameObject.scene != modelRoot.gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(group.gameObject, modelRoot.gameObject.scene);
            group.SetParent(modelRoot, false);
            int layer = template != null ? template.gameObject.layer : modelRoot.gameObject.layer;
            group.gameObject.layer = layer;

            int moved = 0;
            foreach (SkinnedMeshRenderer r in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                bool worn = r.gameObject.activeSelf;
                if ((!worn && !profile.IsWardrobePart(r.name)) || r.sharedMesh == null || r.transform.IsChildOf(sourceHips)) continue;
                Transform[] sourceBones = r.bones;
                var mapped = new Transform[sourceBones.Length];
                bool complete = true;
                for (int i = 0; i < sourceBones.Length; i++)
                {
                    if (sourceBones[i] == null) continue;
                    if (!bones.TryGetValue(sourceBones[i].name, out mapped[i])) complete = false;
                }
                if (!complete) Debug.LogWarning($"[{nameof(PlayerModelReplacement)}] '{r.name}' uses bones the character does not have; it may deform wrongly.", r);

                r.bones = mapped;
                r.rootBone = r.rootBone != null && bones.TryGetValue(r.rootBone.name, out Transform root) ? root : bones[sourceHips.name];
                if (template != null)
                {
                    r.shadowCastingMode = template.shadowCastingMode;
                    r.receiveShadows = template.receiveShadows;
                    r.lightProbeUsage = template.lightProbeUsage;
                    r.reflectionProbeUsage = template.reflectionProbeUsage;
                    r.updateWhenOffscreen = template.updateWhenOffscreen;
                    r.skinnedMotionVectors = template.skinnedMotionVectors;
                    r.quality = template.quality;
                }
                r.enabled = true;
                r.transform.SetParent(group, false);
                r.transform.localPosition = Vector3.zero;
                r.transform.localRotation = Quaternion.identity;
                r.transform.localScale = Vector3.one;
                r.gameObject.layer = layer;
                if (worn) moved++;
            }
            if (moved == 0) Debug.LogWarning($"[{nameof(PlayerModelReplacement)}] '{source.name}' has no active skinned meshes to wear.", source);
            return moved;
        }

        // Ragdoll joints were anchored on the old bone lengths; re-anchoring them on the new skeleton keeps the limbs together.
        private static void RefitJoints(GameObject player)
        {
            foreach (CharacterJoint joint in player.GetComponentsInChildren<CharacterJoint>(true))
            {
                Rigidbody body = joint.connectedBody;
                if (body == null) continue;
                // Written out too, so a baked prefab stores the fitted anchor.
                joint.connectedAnchor = body.transform.InverseTransformPoint(joint.transform.TransformPoint(joint.anchor));
                joint.autoConfigureConnectedAnchor = true;
                joint.connectedBody = null;
                joint.connectedBody = body;
            }
        }

        private static void Kill(Object o, bool immediate)
        {
            if (immediate) DestroyImmediate(o);
            else Destroy(o);
        }

        private static Transform FindChild(Transform parent, string childName)
        {
            foreach (Transform child in parent)
            {
                if (child.name == childName) return child;
                Transform found = FindChild(child, childName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
