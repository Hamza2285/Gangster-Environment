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

        private static readonly Dictionary<System.Type, FieldInfo> DummyFields = new Dictionary<System.Type, FieldInfo>();

        private readonly List<Watch> watches = new List<Watch>();
        private readonly Dictionary<PlayerVehicleInteraction, CharacterModelCopy> copies = new Dictionary<PlayerVehicleInteraction, CharacterModelCopy>();
        private readonly List<SkinnedMeshRenderer> buffer = new List<SkinnedMeshRenderer>(64);
        private readonly List<Renderer> hiddenDummyParts = new List<Renderer>();
        private CharacterModelCopy shownCopy;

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
            Transform model = CharacterModelCopy.FindModel(player, out Transform hips);
            if (model == null) return;

            if (CharacterModelCopy.WearsSameModel(model, hips, dummy.transform))
            {
                CharacterModelCopy.CopyLook(model, dummy.transform);
                return;
            }

            CharacterModelCopy copy = GetCopy(player, model, hips);
            if (copy == null) return;
            copy.PlaceIn(model, dummy.transform);
            CharacterModelCopy.CopyLook(model, copy.Root);
            if (!copy.HasShownPart())
            {
                // Nothing of the character could be copied: keep the vehicle's own driver figure rather than an empty seat.
                Debug.LogWarning($"[{nameof(SeatedDriverLook)}] No clothing / body meshes copied from '{model.name}'; the seat keeps its default driver.", this);
                copy.Root.gameObject.SetActive(false);
                copy.Root.SetParent(transform, false);
                if (copy.Parts.Count == 0)
                {
                    copies.Remove(player); // built empty: not kept, the next seat tries again
                    Destroy(copy.Root.gameObject);
                }
                return;
            }
            // The dummy's own figure goes; the copy (inside it) shows instead.
            dummy.GetComponentsInChildren(true, buffer);
            foreach (SkinnedMeshRenderer r in buffer)
            {
                if (!r.enabled || copy.Parts.Contains(r)) continue;
                r.enabled = false;
                hiddenDummyParts.Add(r);
            }
            copy.Root.gameObject.SetActive(true);
            shownCopy = copy;
        }

        private void HandleExited()
        {
            foreach (Renderer r in hiddenDummyParts) if (r != null) r.enabled = true;
            hiddenDummyParts.Clear();
            if (shownCopy == null) return;
            if (shownCopy.Root != null)
            {
                shownCopy.Root.gameObject.SetActive(false);
                shownCopy.Root.SetParent(transform, false); // kept here, safe from the vehicle being destroyed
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

        // ------------------------------------------------------------------ copy of another model

        private CharacterModelCopy GetCopy(PlayerVehicleInteraction player, Transform model, Transform hips)
        {
            if (copies.TryGetValue(player, out CharacterModelCopy existing) && existing.Root != null) return existing;
            CharacterModelCopy copy = CharacterModelCopy.Build(model, hips, transform);
            copies[player] = copy;
            return copy;
        }

#if UNITY_EDITOR
        public void EditorSetPlayers(PlayerVehicleInteraction[] value) => players = value;
#endif
    }
}
