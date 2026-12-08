using System.Collections.Generic;
using System.Reflection;
using OpenworldCrime.Player;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Makes the seated driver figure of cars, the helicopter and the plane look like the character actually driving.
    /// While driving the real character is hidden and the vehicle shows its static driver dummy (DriverSeat/CarPlayer,
    /// PilotVisual), which is a posed copy of Jason in his default clothes. When a character takes the seat
    /// (<see cref="PlayerVehicleInteraction.OnVehicleEntered"/>):
    /// - the dummy is the same model as the character (Jason): every clothing part is shown / hidden and uses the same materials
    ///   as on the character, matched by name (what BikeRiderVisual does for bikes);
    /// - another model (Mia), or a part the dummy does not have: the dummy's own meshes are hidden and a render-only copy of
    ///   the character's model (bones and clothing / body meshes - not weapons carried on the bones - no
    ///   scripts, colliders or physics; built once per character, then reused) is put in the dummy, posed
    ///   bone for bone like it (same Mixamo bone names, as PlayerModelSwapper poses the seated copy), wearing her current look.
    /// The copy lives inside the dummy, so it shows and hides with it (the vehicle's SetDriverVisualActive). Getting out puts the
    /// dummy back as it was and parks the copy here. Bikes are left alone: their BikeRiderVisual already does this per character.
    /// Added at run time by <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/> (the gameplay scene cannot be re-saved
    /// for now); works the same placed under ///Manager/// with its Players list filled. Event-driven, no Update.
    /// </summary>
    [DisallowMultipleComponent]
    public class SeatedDriverLook : MonoBehaviour
    {
        private const string DummyFieldName = "driverDummy";

        [Tooltip("Vehicle interaction of every playable character. Found in the scene when left empty.")]
        [SerializeField] private PlayerVehicleInteraction[] players = new PlayerVehicleInteraction[0];

        private sealed class Watch
        {
            public PlayerVehicleInteraction player;
            public System.Action<IVehicleController> entered;
            public System.Action<IVehicleController> exited;
        }

        // A render-only copy of one character's model.
        private sealed class ModelCopy
        {
            public Transform root;
            public Transform hips;
            public readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
            public readonly List<SkinnedMeshRenderer> parts = new List<SkinnedMeshRenderer>();
        }

        private static readonly Dictionary<System.Type, FieldInfo> DummyFields = new Dictionary<System.Type, FieldInfo>();

        private readonly List<Watch> watches = new List<Watch>();
        private readonly Dictionary<PlayerVehicleInteraction, ModelCopy> copies = new Dictionary<PlayerVehicleInteraction, ModelCopy>();
        private readonly Dictionary<string, SkinnedMeshRenderer> partsByName = new Dictionary<string, SkinnedMeshRenderer>();
        private readonly List<SkinnedMeshRenderer> buffer = new List<SkinnedMeshRenderer>(64);
        private readonly List<Renderer> hiddenDummyParts = new List<Renderer>();
        private ModelCopy shownCopy;

        private void Awake()
        {
            if (players == null || players.Length == 0)
                players = FindObjectsByType<PlayerVehicleInteraction>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (players.Length == 0) Debug.LogWarning($"[{nameof(SeatedDriverLook)}] No PlayerVehicleInteraction found; drivers keep the default figure.", this);
        }

        private void OnEnable()
        {
            foreach (PlayerVehicleInteraction p in players)
            {
                if (p == null) continue;
                var watch = new Watch { player = p };
                watch.entered = vehicle => HandleEntered(p, vehicle);
                watch.exited = vehicle => HandleExited();
                p.OnVehicleEntered += watch.entered;
                p.OnVehicleExited += watch.exited;
                watches.Add(watch);
            }
        }

        private void OnDisable()
        {
            foreach (Watch w in watches)
            {
                if (w.player == null) continue;
                w.player.OnVehicleEntered -= w.entered;
                w.player.OnVehicleExited -= w.exited;
            }
            watches.Clear();
            HandleExited();
        }

        private void HandleEntered(PlayerVehicleInteraction player, IVehicleController vehicle)
        {
            HandleExited(); // a previous seat never got its exit (e.g. a wreck): tidy it first
            GameObject dummy = GetDummy(vehicle);
            if (dummy == null || dummy.GetComponentInChildren<BikeRiderVisual>(true) != null) return;
            Animator animator = player.GetComponent<Animator>();
            Transform hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            Transform model = hips != null ? hips.parent : null;
            if (model == null) return;

            if (WearsSameModel(model, hips, dummy.transform))
            {
                CopyLook(model, dummy.transform);
                return;
            }

            ModelCopy copy = GetCopy(player, model, hips);
            if (copy == null) return;
            PlaceInDummy(copy, model, dummy.transform);
            CopyLook(model, copy.root);
            if (!HasShownPart(copy))
            {
                // Nothing of the character could be copied: keep the vehicle's own driver figure rather than an empty seat.
                Debug.LogWarning($"[{nameof(SeatedDriverLook)}] No clothing / body meshes copied from '{model.name}'; the seat keeps its default driver.", this);
                copy.root.gameObject.SetActive(false);
                copy.root.SetParent(transform, false);
                if (copy.parts.Count == 0)
                {
                    copies.Remove(player); // built empty: not kept, the next seat tries again
                    Destroy(copy.root.gameObject);
                }
                return;
            }
            // The dummy's own figure goes; the copy (inside it) shows instead.
            dummy.GetComponentsInChildren(true, buffer);
            foreach (SkinnedMeshRenderer r in buffer)
            {
                if (!r.enabled || copy.parts.Contains(r)) continue;
                r.enabled = false;
                hiddenDummyParts.Add(r);
            }
            copy.root.gameObject.SetActive(true);
            shownCopy = copy;
        }

        private void HandleExited()
        {
            foreach (Renderer r in hiddenDummyParts) if (r != null) r.enabled = true;
            hiddenDummyParts.Clear();
            if (shownCopy == null) return;
            if (shownCopy.root != null)
            {
                shownCopy.root.gameObject.SetActive(false);
                shownCopy.root.SetParent(transform, false); // kept here, safe from the vehicle being destroyed
            }
            shownCopy = null;
        }

        // ------------------------------------------------------------------ dummy

        private GameObject GetDummy(IVehicleController vehicle)
        {
            if (!(vehicle is Component component) || component == null) return null;
            System.Type type = component.GetType();
            if (!DummyFields.TryGetValue(type, out FieldInfo field))
            {
                for (System.Type t = type; t != null && field == null; t = t.BaseType)
                    field = t.GetField(DummyFieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (field == null || field.FieldType != typeof(GameObject))
                {
                    field = null;
                    Debug.LogWarning($"[{nameof(SeatedDriverLook)}] {type.Name} has no '{DummyFieldName}' GameObject field; its driver figure is left as it is.", component);
                }
                DummyFields[type] = field;
            }
            return field != null ? field.GetValue(component) as GameObject : null;
        }

        // Same model when every part the character shows exists in the dummy (same name) with the same mesh.
        private bool WearsSameModel(Transform model, Transform hips, Transform dummy)
        {
            IndexParts(dummy);
            int shown = 0;
            model.GetComponentsInChildren(true, buffer);
            foreach (SkinnedMeshRenderer r in buffer)
            {
                if (!IsShown(r) || !IsBodyPart(r, hips)) continue;
                shown++;
                if (!partsByName.TryGetValue(r.name, out SkinnedMeshRenderer match) || match.sharedMesh != r.sharedMesh) return false;
            }
            return shown > 0;
        }

        private void IndexParts(Transform root)
        {
            partsByName.Clear();
            root.GetComponentsInChildren(true, buffer);
            foreach (SkinnedMeshRenderer r in buffer) if (!partsByName.ContainsKey(r.name)) partsByName[r.name] = r;
        }

        // The character's clothing parts on the figure: shown / hidden like on him, same materials (wet look included).
        private void CopyLook(Transform model, Transform figure)
        {
            IndexParts(model);
            figure.GetComponentsInChildren(true, buffer);
            foreach (SkinnedMeshRenderer r in buffer)
            {
                if (!partsByName.TryGetValue(r.name, out SkinnedMeshRenderer source)) continue;
                if (r.gameObject.activeSelf != source.gameObject.activeSelf) r.gameObject.SetActive(source.gameObject.activeSelf);
                r.enabled = source.enabled;
                if (IsShown(source)) r.sharedMaterials = source.sharedMaterials;
            }
        }

        // The character's model is switched off while seated: a part counts as worn by its own switches.
        private static bool IsShown(SkinnedMeshRenderer r) => r.gameObject.activeSelf && r.enabled;

        // Clothing / body meshes sit beside the skeleton (directly under the model, or in a "Meshes" group as on Jason);
        // anything inside the skeleton is carried on a bone (a holstered weapon) and is not part of the seated look.
        private static bool IsBodyPart(SkinnedMeshRenderer r, Transform hips) => !r.transform.IsChildOf(hips);

        private static bool HasShownPart(ModelCopy copy)
        {
            foreach (SkinnedMeshRenderer r in copy.parts) if (r != null && IsShown(r)) return true;
            return false;
        }

        // ------------------------------------------------------------------ copy of another model

        private ModelCopy GetCopy(PlayerVehicleInteraction player, Transform model, Transform hips)
        {
            if (copies.TryGetValue(player, out ModelCopy existing) && existing.root != null) return existing;
            ModelCopy copy = BuildCopy(model, hips);
            copies[player] = copy;
            return copy;
        }

        // Bones (plain transforms) and skinned meshes only: nothing on the copy runs, collides or simulates.
        private ModelCopy BuildCopy(Transform model, Transform hips)
        {
            var copy = new ModelCopy();
            var map = new Dictionary<Transform, Transform>();
            var root = new GameObject(model.name + " (Seated Look)");
            root.SetActive(false);
            root.transform.SetParent(transform, false);
            copy.root = root.transform;
            map[model] = copy.root;
            CopyBones(model, copy.root, map, copy);
            copy.hips = map.TryGetValue(hips, out Transform h) ? h : null;

            model.GetComponentsInChildren(true, buffer);
            foreach (SkinnedMeshRenderer source in buffer)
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
                r.rootBone = source.rootBone != null && map.TryGetValue(source.rootBone, out Transform rb) ? rb : copy.hips;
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
                copy.parts.Add(r);
            }
            return copy;
        }

        private static void CopyBones(Transform source, Transform target, Dictionary<Transform, Transform> map, ModelCopy copy)
        {
            foreach (Transform child in source)
            {
                var t = new GameObject(child.name).transform;
                t.SetParent(target, false);
                t.localPosition = child.localPosition;
                t.localRotation = child.localRotation;
                t.localScale = child.localScale;
                map[child] = t;
                if (!copy.bones.ContainsKey(child.name)) copy.bones[child.name] = t;
                CopyBones(child, t, map, copy);
            }
        }

        // Into the dummy, at the character's size, posed like the dummy: bone rotations by name, the hips where its hips are.
        private static void PlaceInDummy(ModelCopy copy, Transform model, Transform dummy)
        {
            Transform root = copy.root;
            root.SetParent(dummy, false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            Vector3 want = model.lossyScale, parent = dummy.lossyScale;
            root.localScale = new Vector3(want.x / Mathf.Max(parent.x, 1e-4f), want.y / Mathf.Max(parent.y, 1e-4f), want.z / Mathf.Max(parent.z, 1e-4f));
            int layer = dummy.gameObject.layer;
            Transform dummyHips = null;
            foreach (Transform t in dummy.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("mixamorig")) continue;
                if (copy.bones.TryGetValue(t.name, out Transform bone)) bone.localRotation = t.localRotation;
                if (dummyHips == null && t.name == "mixamorig:Hips") dummyHips = t;
            }
            if (copy.hips != null && dummyHips != null) copy.hips.position = dummyHips.position;
            foreach (SkinnedMeshRenderer r in copy.parts) r.gameObject.layer = layer;
        }

#if UNITY_EDITOR
        public void EditorSetPlayers(PlayerVehicleInteraction[] value) => players = value;
#endif
    }
}
