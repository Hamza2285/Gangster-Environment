#if UNITY_EDITOR
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Editor-only helper for promotional stills: renders a temporary camera into a supersampled RenderTexture (post
    /// processing, SMAA, long shadow distance, full LOD), downsamples it and writes a PNG; also builds a contact sheet.
    /// Pipeline / quality values raised for a shot are restored before <see cref="Capture"/> returns, so no asset changes.
    /// Not part of any scene or build; driven from the editor while in Play mode.
    /// </summary>
    public static class PromoRenderRunner
    {
        public static int Width = 3840;
        public static int Height = 2160;
        public static int Supersample = 2;
        public static float ShadowDistance = 220f;
        public static float LodBias = 4f;
        public static string OutputFolder = "Captures/Renders";

        /// <summary>Renders from <paramref name="position"/> looking at <paramref name="lookAt"/> and writes OutputFolder/name.png.</summary>
        public static string Capture(string name, Vector3 position, Vector3 lookAt, float fov, float roll = 0f, float far = 1500f)
        {
            var go = new GameObject("PromoRenderCamera");
            go.transform.position = position;
            go.transform.rotation = Quaternion.LookRotation(lookAt - position) * Quaternion.Euler(0f, 0f, roll);
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = far;
            Camera main = Camera.main;
            cam.cullingMask = (main != null ? main.cullingMask : ~0) & ~(1 << LayerMask.NameToLayer("UI"));
            cam.clearFlags = main != null ? main.clearFlags : CameraClearFlags.Skybox;
            cam.backgroundColor = main != null ? main.backgroundColor : Color.black;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.renderShadows = true;
            data.requiresDepthTexture = true;
            var mainData = main != null ? main.GetComponent<UniversalAdditionalCameraData>() : null;
            data.volumeLayerMask = mainData != null ? mainData.volumeLayerMask : (LayerMask)1;
            data.volumeTrigger = go.transform;
            try { return Render(cam, name); }
            finally { Object.DestroyImmediate(go); }
        }

        private static string Render(Camera cam, string name)
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float oldShadow = asset != null ? asset.shadowDistance : 0f;
            float oldScale = asset != null ? asset.renderScale : 1f;
            int oldCascades = asset != null ? asset.shadowCascadeCount : 1;
            float oldLod = QualitySettings.lodBias;
            int ss = Mathf.Max(1, Supersample);
            var big = new RenderTexture(Width * ss, Height * ss, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            var small = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            try
            {
                if (asset != null)
                {
                    asset.shadowDistance = ShadowDistance;
                    asset.renderScale = 1f;
                    asset.shadowCascadeCount = 4;
                }
                QualitySettings.lodBias = LodBias;
                big.Create();
                cam.targetTexture = big;
                cam.Render();
                cam.targetTexture = null;
                // Halve repeatedly with bilinear (a 2x2 box filter per step).
                RenderTexture src = big;
                int w = big.width, h = big.height;
                while (w > Width * 1.5f)
                {
                    w /= 2; h /= 2;
                    RenderTexture dst = w <= Width ? small : RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
                    src.filterMode = FilterMode.Bilinear;
                    Graphics.Blit(src, dst);
                    if (src != big) RenderTexture.ReleaseTemporary(src);
                    src = dst;
                }
                if (src == big) Graphics.Blit(big, small);
                RenderTexture.active = small;
                tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                Directory.CreateDirectory(OutputFolder);
                string path = Path.Combine(OutputFolder, name + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                return path;
            }
            finally
            {
                if (asset != null)
                {
                    asset.shadowDistance = oldShadow;
                    asset.renderScale = oldScale;
                    asset.shadowCascadeCount = oldCascades;
                }
                QualitySettings.lodBias = oldLod;
                RenderTexture.active = null;
                big.Release(); Object.DestroyImmediate(big);
                small.Release(); Object.DestroyImmediate(small);
                Object.DestroyImmediate(tex);
            }
        }

        /// <summary>Puts every PNG of OutputFolder (by name) on one sheet <paramref name="sheetWidth"/> wide.</summary>
        public static string ContactSheet(string fileName = "_contact_sheet.png", int sheetWidth = 1920, int columns = 4)
        {
            string[] files = Directory.GetFiles(OutputFolder, "*.png");
            System.Array.Sort(files);
            var list = new System.Collections.Generic.List<string>();
            foreach (string f in files) if (!Path.GetFileName(f).StartsWith("_")) list.Add(f);
            int pad = 6;
            int tileW = (sheetWidth - pad * (columns + 1)) / columns;
            int tileH = tileW * 9 / 16;
            int rows = Mathf.CeilToInt(list.Count / (float)columns);
            int sheetH = rows * tileH + pad * (rows + 1);
            var sheet = new Texture2D(sheetWidth, sheetH, TextureFormat.RGB24, false);
            var fill = new Color32[sheetWidth * sheetH];
            for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(18, 18, 20, 255);
            sheet.SetPixels32(fill);
            var rt = RenderTexture.GetTemporary(tileW, tileH, 0, RenderTextureFormat.ARGB32);
            var tile = new Texture2D(tileW, tileH, TextureFormat.RGB24, false);
            for (int i = 0; i < list.Count; i++)
            {
                var img = new Texture2D(2, 2);
                img.LoadImage(File.ReadAllBytes(list[i]));
                img.filterMode = FilterMode.Trilinear;
                // Mip-free downscale in two steps to avoid aliasing.
                var mid = RenderTexture.GetTemporary(tileW * 2, tileH * 2, 0, RenderTextureFormat.ARGB32);
                var mid2 = RenderTexture.GetTemporary(tileW * 4, tileH * 4, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(img, mid2);
                Graphics.Blit(mid2, mid);
                Graphics.Blit(mid, rt);
                RenderTexture.ReleaseTemporary(mid);
                RenderTexture.ReleaseTemporary(mid2);
                RenderTexture.active = rt;
                tile.ReadPixels(new Rect(0, 0, tileW, tileH), 0, 0);
                tile.Apply();
                RenderTexture.active = null;
                int col = i % columns, row = i / columns;
                int x = pad + col * (tileW + pad);
                int y = sheetH - (pad + row * (tileH + pad)) - tileH;
                sheet.SetPixels(x, y, tileW, tileH, tile.GetPixels());
                Object.DestroyImmediate(img);
            }
            sheet.Apply();
            string path = Path.Combine(OutputFolder, fileName);
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tile);
            Object.DestroyImmediate(sheet);
            return path;
        }
    }
}
#endif
