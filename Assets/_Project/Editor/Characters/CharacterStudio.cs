using System;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Photographs chosen parts of a character model in a scene of its own (the open scene is never touched), on a clear
    /// background. Used for the clothing store's icons and for checking clothes against the body.
    /// </summary>
    public sealed class CharacterStudio : IDisposable
    {
        private readonly Scene scene;
        private readonly Camera camera;
        public readonly GameObject Model;

        public CharacterStudio(GameObject prefab)
        {
            scene = EditorSceneManager.NewPreviewScene();
            Model = UnityEngine.Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(Model, scene);
            camera = new GameObject("Studio Camera").AddComponent<Camera>();
            SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
            camera.scene = scene;
            camera.cameraType = CameraType.Preview;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.fieldOfView = 20f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 30f;
            camera.enabled = false;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            AddLight(new Vector3(35f, 160f, 0f), 0.6f);
            AddLight(new Vector3(20f, 230f, 0f), 0.25f);
            AddLight(new Vector3(20f, 10f, 0f), 0.4f);
        }

        private void AddLight(Vector3 euler, float intensity)
        {
            var light = new GameObject("Studio Light").AddComponent<Light>();
            SceneManager.MoveGameObjectToScene(light.gameObject, scene);
            light.type = LightType.Directional;
            light.transform.eulerAngles = euler;
            light.intensity = intensity;
        }

        /// <summary>Shows only <paramref name="parts"/>; <paramref name="dressed"/> of them get <paramref name="material"/>.</summary>
        public void Show(string[] parts, string[] dressed = null, Material material = null)
        {
            foreach (SkinnedMeshRenderer r in Model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.gameObject.SetActive(Array.IndexOf(parts, r.name) >= 0);
                if (material != null && dressed != null && Array.IndexOf(dressed, r.name) >= 0) r.sharedMaterial = material;
            }
        }

        public Bounds Bounds()
        {
            bool any = false;
            var bounds = new Bounds();
            foreach (SkinnedMeshRenderer r in Model.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!any) bounds = r.bounds; else bounds.Encapsulate(r.bounds);
                any = true;
            }
            return bounds;
        }

        /// <summary>The bounds from the front, turned by <paramref name="yaw"/> degrees.</summary>
        public Texture2D Photograph(Bounds view, float yaw, int size)
        {
            float radius = Mathf.Max(view.extents.x, view.extents.y, 0.05f) * 1.08f;
            float distance = radius / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) + view.extents.z;
            Quaternion turn = Quaternion.Euler(6f, 180f + yaw, 0f);
            camera.transform.SetPositionAndRotation(view.center - turn * Vector3.forward * distance, turn);
            RenderTexture before = RenderTexture.active; // Blit changes it
            RenderTexture target = RenderTexture.GetTemporary(size * 2, size * 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture small = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = null;
            Graphics.Blit(target, small);
            RenderTexture.active = small;
            var picture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            picture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            picture.Apply();
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
            RenderTexture.ReleaseTemporary(small);
            return picture;
        }

        public void Dispose() => EditorSceneManager.ClosePreviewScene(scene);
    }
}
