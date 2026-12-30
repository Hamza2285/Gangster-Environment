using UnityEngine;

namespace OpenworldCrime.Shops
{
    /// <summary>
    /// What a garage (<see cref="GarageRepairShop"/>) needs to paint cars: the colour panel, the spray mist and the hiss. A prefab
    /// in Resources, made by the garage the first time a car is painted there.
    /// </summary>
    [DisallowMultipleComponent]
    public class GaragePaintKit : MonoBehaviour
    {
        public const string PrefabResource = "Shops/GaragePaintKit";

        [SerializeField] private ParticleSystem mist;
        [SerializeField] private AudioSource hiss;
        [SerializeField] private PaintShopView viewPrefab;

        public PaintShopView View { get; private set; }

        private void Awake()
        {
            if (viewPrefab == null) { Debug.LogError($"[{nameof(GaragePaintKit)}] No colour panel on '{name}'.", this); return; }
            View = Instantiate(viewPrefab, transform);
            View.name = viewPrefab.name;
            View.Hide();
        }

        /// <summary>One coat: a burst of mist and the hiss, at the car.</summary>
        public void Spray(Vector3 at)
        {
            transform.position = at;
            if (mist != null) mist.Play();
            if (hiss != null) hiss.Play();
        }

#if UNITY_EDITOR
        public void EditorSetup(ParticleSystem sprayMist, AudioSource sprayAudio, PaintShopView panel)
        {
            mist = sprayMist;
            hiss = sprayAudio;
            viewPrefab = panel;
        }
#endif
    }
}
