using OpenworldCrime.Player;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// The rider shown on a drivable motorbike while it is ridden (the bike's RCCVehicleAdapter Driver Dummy). The player's own
    /// character is hidden while seated, so each playable character has a copy posed on seat, grips and pegs (built by
    /// Build Drivable Bikes); when the dummy is shown, the one matching the character sitting on the seat is picked.
    /// The posed copy then takes the character's current look: every skinned mesh part (clothes from the clothing store, our
    /// outfit slots) is shown or hidden and uses the same materials as on the character, matched by name, so the rider wears
    /// what the player wears instead of the default outfit the copy was built with. When the character wears a model the
    /// posed copy was not built from (e.g. Jason's new model), the copy's own meshes are hidden and a render-only copy of the
    /// character's model (<see cref="CharacterModelCopy"/>, built once per character and kept) is posed like it instead.
    /// At night the rider gets the character's own soft light too (<see cref="CharacterNightFill"/>).
    /// Runs only when the dummy is switched on / off (OnEnable / OnDisable), never per frame.
    /// </summary>
    [DisallowMultipleComponent]
    public class BikeRiderVisual : MonoBehaviour
    {
        [System.Serializable]
        public struct Rider
        {
            [Tooltip("Name of the playable character's scene object (e.g. Player_Jason).")]
            public string characterName;
            public GameObject pose;
        }

        [SerializeField] private Rider[] riders = new Rider[0];

        private readonly System.Collections.Generic.Dictionary<string, SkinnedMeshRenderer> characterParts =
            new System.Collections.Generic.Dictionary<string, SkinnedMeshRenderer>();
        private readonly System.Collections.Generic.Dictionary<Transform, CharacterModelCopy> modelCopies =
            new System.Collections.Generic.Dictionary<Transform, CharacterModelCopy>();
        private readonly System.Collections.Generic.List<Renderer> hiddenPoseParts = new System.Collections.Generic.List<Renderer>();
        private CharacterModelCopy shownCopy;

        private void OnEnable()
        {
            Transform seated = FindSeatedCharacter();
            int pick = 0;
            for (int i = 0; i < riders.Length; i++)
            {
                if (seated != null && seated.name.StartsWith(riders[i].characterName)) pick = i;
            }
            for (int i = 0; i < riders.Length; i++)
            {
                if (riders[i].pose != null) riders[i].pose.SetActive(i == pick);
            }
            if (seated == null || pick >= riders.Length || riders[pick].pose == null) return;
            LightLikeCharacter(seated);
            GameObject pose = riders[pick].pose;
            Transform model = CharacterModelCopy.FindModel(seated, out Transform hips);
            if (model != null && !CharacterModelCopy.WearsSameModel(model, hips, pose.transform)) ShowModelCopy(model, hips, pose);
            else CopyLook(seated, pose);
        }

        private void OnDisable()
        {
            foreach (Renderer r in hiddenPoseParts) if (r != null) r.enabled = true;
            hiddenPoseParts.Clear();
            if (shownCopy != null && shownCopy.Root != null) shownCopy.Root.gameObject.SetActive(false);
            shownCopy = null;
        }

        // At night the characters carry their own soft light (CharacterNightFill). It only reaches their own meshes, which are hidden
        // while riding, so the rider went dark: he gets the same light with the same settings.
        private void LightLikeCharacter(Transform character)
        {
            var source = character.GetComponentInChildren<CharacterNightFill>(true);
            if (source == null) return;
            if (!TryGetComponent(out CharacterNightFill fill)) fill = gameObject.AddComponent<CharacterNightFill>();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(source), fill);
            fill.enabled = source.enabled;
        }

        // The character's own model, posed like the rider copy, in place of the copy's meshes.
        private void ShowModelCopy(Transform model, Transform hips, GameObject pose)
        {
            if (!modelCopies.TryGetValue(model, out CharacterModelCopy copy) || copy.Root == null)
            {
                copy = CharacterModelCopy.Build(model, hips, transform);
                modelCopies[model] = copy;
            }
            copy.PlaceIn(model, pose.transform);
            CharacterModelCopy.CopyLook(model, copy.Root);
            if (!copy.HasShownPart())
            {
                copy.Root.gameObject.SetActive(false);
                CopyLook(model, pose);
                return;
            }
            foreach (SkinnedMeshRenderer r in pose.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.enabled || copy.Parts.Contains(r)) continue;
                r.enabled = false;
                hiddenPoseParts.Add(r);
            }
            copy.Root.gameObject.SetActive(true);
            shownCopy = copy;
        }

        // Shows the same clothing parts with the same materials as the character.
        private void CopyLook(Transform character, GameObject pose)
        {
            characterParts.Clear();
            foreach (SkinnedMeshRenderer r in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (!characterParts.ContainsKey(r.name)) characterParts[r.name] = r;
            foreach (SkinnedMeshRenderer r in pose.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!characterParts.TryGetValue(r.name, out SkinnedMeshRenderer source)) continue;
                bool shown = source.gameObject.activeSelf && source.enabled;
                if (r.gameObject.activeSelf != source.gameObject.activeSelf) r.gameObject.SetActive(source.gameObject.activeSelf);
                r.enabled = source.enabled;
                if (shown) r.sharedMaterials = source.sharedMaterials;
            }
        }

        // The player is parented to the seat while he rides (PlayerVehicleInteraction), next to this dummy.
        private Transform FindSeatedCharacter()
        {
            Transform seat = transform.parent;
            if (seat == null) return null;
            for (int i = 0; i < seat.childCount; i++)
            {
                Transform child = seat.GetChild(i);
                if (child != transform && child.TryGetComponent(out PlayerVehicleInteraction _)) return child;
            }
            return null;
        }
    }
}
