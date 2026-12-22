using System;
using UnityEngine;

namespace OpenworldCrime.Player
{
    /// <summary>
    /// The clothes of a playable character's current model: the catalog the clothing store sells for that character, and for
    /// each item which meshes take its colour design. The designs are named by Resources path,
    /// never referenced, so opening this asset does not load their textures; <see cref="WardrobeLook"/> loads only what is
    /// worn or tried on. Profiles live in Resources/<see cref="ResourceFolder"/>; <see cref="CharacterWardrobeInstaller"/>
    /// hands each one to the PlayableCharacter whose id matches. Built by Tools/OpenworldCrime/Characters/Set Up Jason Wardrobe.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Characters/Character Wardrobe Profile", fileName = "Wardrobe_")]
    public class CharacterWardrobeProfile : ScriptableObject
    {
        public const string ResourceFolder = "Characters/Wardrobes";

        [Serializable]
        public class Design
        {
            [Tooltip("Catalog item id this design belongs to.")]
            public string itemId;
            [Tooltip("Resources path of the material with the item's colour and normal map. Empty: the meshes keep their own material.")]
            public string materialResource;
            [Tooltip("Meshes that take the material (the garment, not the skin pieces shown with it).")]
            public string[] meshes = new string[0];
        }

        [Tooltip("What the clothing store sells to this character. Its character id says whose clothes these are.")]
        [SerializeField] private ClothingCatalog catalog;
        [SerializeField] private Design[] designs = new Design[0];

        public ClothingCatalog Catalog => catalog;
        public Design[] Designs => designs;
        public string CharacterId => catalog != null ? catalog.characterId : null;

#if UNITY_EDITOR
        public void EditorSetup(ClothingCatalog clothes, Design[] all)
        {
            catalog = clothes;
            designs = all;
        }
#endif
    }
}
