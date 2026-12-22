using UnityEngine;

namespace OpenworldCrime.Player
{
    /// <summary>
    /// Which model a playable character wears in game, used by <see cref="PlayerModelReplacement"/> to re-skin the character
    /// at load without editing its prefab. The model is an outfit prefab of a Mixamo-rigged humanoid FBX: only the parts that
    /// should be worn are active in it. Profiles live in Resources/<see cref="ResourceFolder"/> and are picked up by
    /// GameplayRuntimeAddons for every PlayableCharacter whose id matches.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Characters/Player Model Profile", fileName = "PlayerModel_")]
    public class PlayerModelProfile : ScriptableObject
    {
        public const string ResourceFolder = "Characters/PlayerModels";

        [Tooltip("PlayableCharacter id this model is for (\"jason\").")]
        [SerializeField] private string characterId = "jason";

        [Tooltip("Outfit prefab of the new model. Its active skinned meshes are worn; inactive ones are ignored unless listed in Wardrobe Parts.")]
        [SerializeField] private GameObject model;

        [Tooltip("Humanoid avatar created from the new model. Replaces the character's avatar so the animation fits the new skeleton.")]
        [SerializeField] private Avatar avatar;

        [Tooltip("Switches off CharacterBoneProportions on the character: its arm and hand corrections were made for the old model.")]
        [SerializeField] private bool disableBoneProportions = true;

        [Tooltip("Parts that are switched off in the outfit prefab but kept on the character, hidden, for the clothing store to switch on.")]
        [SerializeField] private string[] wardrobeParts = new string[0];

        public string CharacterId => characterId;
        public GameObject Model => model;
        public Avatar Avatar => avatar;
        public bool DisableBoneProportions => disableBoneProportions;

        public bool IsWardrobePart(string part) => System.Array.IndexOf(wardrobeParts, part) >= 0;

        public bool IsValid => model != null && avatar != null && avatar.isValid && avatar.isHuman && !string.IsNullOrEmpty(characterId);

#if UNITY_EDITOR
        public void EditorSetup(string id, GameObject outfitModel, Avatar humanAvatar, string[] hiddenParts)
        {
            characterId = id;
            model = outfitModel;
            avatar = humanAvatar;
            wardrobeParts = hiddenParts;
        }
#endif
    }
}
