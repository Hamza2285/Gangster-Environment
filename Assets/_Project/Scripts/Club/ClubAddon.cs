using OpenworldCrime.Interiors;
using UnityEngine;

namespace OpenworldCrime.Club
{
    /// <summary>
    /// Root of the club addon prefab (Resources/Club/ClubAddon): the bar (bartender, "Drink" spot, glass, bar HUD) and the
    /// private dancer in her club outfit. The club scene is shared and is not re-saved, so the prefab is put into the club
    /// each time the club interior loads (<see cref="InteriorScene.OnInteriorLoaded"/>), under the interior root, and on
    /// Start it gives the scene's <see cref="ClubPrivateDance"/> its current price, length and dancer.
    /// Placing this prefab in the club scene by hand later makes the installer skip it.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClubAddon : MonoBehaviour
    {
        public const string ResourcePath = "Club/ClubAddon";
        private const string ClubSceneName = "Club_Interior";

        [Header("Private dance (replaces the club scene's saved values)")]
        [SerializeField, Min(0)] private int privateDancePrice = 200;
        [SerializeField, Min(5f)] private float privateDanceSeconds = 18f;
        [Tooltip("The dancer of the private room (inactive; shown by the private dance).")]
        [SerializeField] private GameObject privateDancer;
        [Tooltip("Camera spot of the private dance (empty: the club scene's own).")]
        [SerializeField] private Transform privateDanceCamera;
        [Tooltip("Height above the dancer's feet the camera looks at.")]
        [SerializeField, Min(0f)] private float privateDanceLookHeight = 0.8f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            InteriorScene.OnInteriorLoaded -= HandleInteriorLoaded;
            InteriorScene.OnInteriorLoaded += HandleInteriorLoaded;
        }

        private static void HandleInteriorLoaded(InteriorScene interior)
        {
            if (interior == null || interior.gameObject.scene.name != ClubSceneName) return;
            if (interior.GetComponentInChildren<ClubAddon>(true) != null) return;
            var prefab = Resources.Load<ClubAddon>(ResourcePath);
            if (prefab == null)
            {
                Debug.LogWarning($"[{nameof(ClubAddon)}] No '{ResourcePath}' prefab in Resources: the club has no bar or private dancer update.");
                return;
            }
            ClubAddon addon = Instantiate(prefab, interior.transform, false);
            addon.name = prefab.name;
        }

        // Start: every object of the club scene has run Awake by now.
        private void Start()
        {
            if (privateDancer != null) privateDancer.SetActive(false);
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                ClubPrivateDance dance = root.GetComponentInChildren<ClubPrivateDance>(true);
                if (dance == null) continue;
                dance.Configure(privateDancePrice, privateDanceSeconds, privateDancer);
                dance.ConfigureView(privateDanceCamera, privateDanceLookHeight);
                return;
            }
            Debug.LogWarning($"[{nameof(ClubAddon)}] No ClubPrivateDance in '{gameObject.scene.name}'.", this);
        }
    }
}
