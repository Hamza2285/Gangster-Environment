using OpenworldCrime.Interiors;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Environment
{
    /// <summary>
    /// No rain, thunder or overcast light while the player is indoors. <see cref="WeatherManager"/> only notices interiors that
    /// become the active scene (gun shop, club); the clothes shops and the car showroom load into the city scene, so it kept
    /// raining in them. The weather is switched off as he goes in (it hands its light values back and stops its sound), the drops
    /// still in the air are removed, and it carries on where it was when he comes out. Starts by itself with the city.
    /// </summary>
    [DisallowMultipleComponent]
    public class IndoorWeatherPause : MonoBehaviour
    {
        private WeatherManager weather;
        private ParticleSystem[] particles;
        private bool paused;

        /// <summary>The player is in a shop, the showroom, the club or another interior.</summary>
        public static bool IsIndoors
        {
            get
            {
                if (ClothingStoreTravel.Instance != null && ClothingStoreTravel.Instance.Inside) return true;
                if (ShowroomTravel.Instance != null && ShowroomTravel.Instance.Inside) return true;
                return InteriorTravelManager.Instance != null && InteriorTravelManager.Instance.IsInside;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var manager = root.GetComponentInChildren<WeatherManager>(true);
                if (manager == null || manager.GetComponent<IndoorWeatherPause>() != null) continue;
                manager.gameObject.AddComponent<IndoorWeatherPause>().weather = manager;
                return;
            }
        }

        private void Update()
        {
            bool indoors = IsIndoors;
            if (indoors == paused || weather == null) return;
            if (indoors && !weather.enabled) return; // off for a reason of its own: not ours to switch on later
            paused = indoors;
            weather.enabled = !indoors;
            if (!indoors) return;
            particles ??= GetComponentsInChildren<ParticleSystem>(true);
            foreach (ParticleSystem p in particles)
                if (p != null) p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
