using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Environment
{
    /// <summary>
    /// Opens the way onto the hills at the edge of the city. The "Mountain Side Road Fence" colliders (built into the scene by
    /// EnvironmentColliderBuilder) closed off the whole hill side of the coast road, also where no fence is drawn, so they felt
    /// like an invisible wall. They are switched off when the city scene loads; the scene and the drawn fence are not changed.
    /// The hills have their own ground collision, and behind them are the beach and the sea. The end of the map is the outer
    /// wall of <see cref="WorldBoundary"/>.
    /// </summary>
    public static class HillAccess
    {
        private const string CollidersRoot = "Environment Colliders";
        private const string FencePath = "Mountain Side Road Fence";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != CollidersRoot) continue;
                Transform fence = root.transform.Find(FencePath);
                if (fence == null) Debug.LogWarning($"[{nameof(HillAccess)}] '{CollidersRoot}/{FencePath}' not found: the hills may be fenced off.", root);
                else foreach (Collider part in fence.GetComponentsInChildren<Collider>(true)) part.enabled = false;
            }
        }
    }
}
