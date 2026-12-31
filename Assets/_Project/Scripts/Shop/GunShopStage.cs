using System.Collections.Generic;
using OpenworldCrime.Weapons;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace OpenworldCrime.Shop
{
    /// <summary>
    /// The gun shown in the gun shop menu: its own small studio far from the city, with the menu's background picture, studio
    /// lights, a studio reflection and a camera that frames any gun, whatever its size, in the same part of the screen. Drawn
    /// into a picture larger than the screen, so the gun's edges stay smooth and sharp on every graphics setting. While it is
    /// open the player's camera draws nothing and the city's sun is off (it would light the gun too).
    /// </summary>
    [DisallowMultipleComponent]
    public class GunShopStage : MonoBehaviour
    {
        private const int StageLayer = 30; // unnamed, used by nothing else
        private static readonly Vector3 StagePosition = new Vector3(0f, -600f, 0f);
        private const float FieldOfView = 18f;

        // Part of the screen the gun fills (0-1, from the bottom left): right of the list, above the words and buttons.
        private static readonly Rect Area = Rect.MinMaxRect(0.31f, 0.30f, 0.965f, 0.86f);
        private const float SmallGunFill = 0.82f;

        // The gun shows its right side, barrel to the right: turned a little and with the muzzle a little up.
        private const float RestTurn = 14f, RestTilt = 5f, RestPitch = 4f;
        private const float EnterTurn = 28f, EnterSeconds = 0.35f;
        private const float SwayDegrees = 2.5f, SwaySeconds = 7f;
        private const float DragDegreesPerScreen = 260f, MaxPitch = 40f;

        private const float Supersampling = 2f;
        private const int MaxPictureHeight = 2160;
        private const int ReflectionSize = 64;

        /// <summary>What the studio camera sees (background and gun).</summary>
        public RenderTexture Picture { get; private set; }

        private Camera view;
        private Transform pivot;
        private GameObject model;
        private Cubemap reflection;
        private MaterialPropertyBlock ambient;
        private Camera playerCamera;
        private int playerCullingMask;
        private readonly List<Light> cityLights = new List<Light>();
        private Light[] studioLights;
        private float turn, pitch, shownFor;
        private Vector3 halfSize;
        private float fill = 1f;

        public static GunShopStage Create(Texture background)
        {
            var go = new GameObject("Gun Shop Stage");
            go.transform.position = StagePosition;
            go.SetActive(false);
            var stage = go.AddComponent<GunShopStage>();
            stage.Build(background);
            return stage;
        }

        public void Open(Camera camera)
        {
            gameObject.SetActive(true);
            playerCamera = camera;
            if (playerCamera != null)
            {
                playerCullingMask = playerCamera.cullingMask;
                playerCamera.cullingMask = 0;
            }
            HideCityLights();
            FitPicture();
        }

        public void Close()
        {
            if (playerCamera != null) playerCamera.cullingMask = playerCullingMask;
            playerCamera = null;
            foreach (Light cityLight in cityLights) if (cityLight != null) cityLight.enabled = true;
            cityLights.Clear();
            Show(null);
            view.targetTexture = null;
            if (Picture != null) { Picture.Release(); Destroy(Picture); Picture = null; }
            gameObject.SetActive(false);
        }

        public void Show(WeaponDefinition weapon)
        {
            if (model != null) { model.SetActive(false); Destroy(model); model = null; }
            if (weapon == null || weapon.displayPrefab == null) return;

            pivot.localRotation = Quaternion.identity;
            model = Instantiate(weapon.displayPrefab, pivot);
            // Barrel (the model's forward) to the viewer's right, right side toward the camera.
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
            var bounds = new Bounds(pivot.position, Vector3.zero);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (i == 0) bounds = renderers[i].bounds; else bounds.Encapsulate(renderers[i].bounds);
                renderers[i].gameObject.layer = StageLayer;
                renderers[i].shadowCastingMode = ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
                renderers[i].reflectionProbeUsage = ReflectionProbeUsage.Simple;
                renderers[i].lightProbeUsage = LightProbeUsage.CustomProvided; // not the city's ambient light
                renderers[i].SetPropertyBlock(ambient);
            }
            model.transform.position += pivot.position - bounds.center;
            halfSize = bounds.extents;
            fill = weapon.category == WeaponCategory.Pistol || weapon.category == WeaponCategory.Melee ? SmallGunFill : 1f;
            turn = pitch = shownFor = 0f;
            Pose();
            Frame();
        }

        /// <summary>Turns the gun with the finger or mouse (movement in screen pixels).</summary>
        public void Drag(Vector2 pixels)
        {
            float degrees = DragDegreesPerScreen / Mathf.Max(1, Screen.height);
            turn -= pixels.x * degrees;
            pitch = Mathf.Clamp(pitch + pixels.y * degrees, -MaxPitch, MaxPitch);
        }

        private void LateUpdate()
        {
            shownFor += Time.unscaledDeltaTime;
            HideCityLights(); // the day and night cycle may switch one on
            FitPicture();
            Pose();
            Frame();
        }

        private void Pose()
        {
            float enter = 1f - Mathf.SmoothStep(0f, 1f, shownFor / EnterSeconds);
            float sway = Mathf.Sin(shownFor * Mathf.PI * 2f / SwaySeconds) * SwayDegrees;
            pivot.localRotation = Quaternion.Euler(-RestPitch + pitch, 0f, 0f)
                                  * Quaternion.Euler(0f, RestTurn + turn + sway + enter * EnterTurn, 0f)
                                  * Quaternion.Euler(0f, 0f, RestTilt);
        }

        // Camera distance and side shift that put the gun, side on, in the middle of the area and make it fill it.
        private void Frame()
        {
            float tanV = Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad);
            float tanH = tanV * view.aspect;
            float tilt = RestTilt * Mathf.Deg2Rad;
            float halfWidth = halfSize.x * Mathf.Cos(tilt) + halfSize.y * Mathf.Sin(tilt);
            float halfHeight = halfSize.y * Mathf.Cos(tilt) + halfSize.x * Mathf.Sin(tilt);
            float distance = Mathf.Max(halfWidth / (Area.width * tanH), halfHeight / (Area.height * tanV)) / fill + halfSize.z;
            distance = Mathf.Max(distance, 0.4f);
            view.transform.localPosition = new Vector3(
                -(Area.center.x - 0.5f) * 2f * distance * tanH,
                -(Area.center.y - 0.5f) * 2f * distance * tanV,
                -distance);
        }

        private void FitPicture()
        {
            float scale = Mathf.Min(Supersampling, MaxPictureHeight / (float)Mathf.Max(1, Screen.height));
            int width = Mathf.Max(16, Mathf.RoundToInt(Screen.width * scale)), height = Mathf.Max(16, Mathf.RoundToInt(Screen.height * scale));
            if (Picture != null && Picture.width == width && Picture.height == height) return;
            RenderTexture old = Picture;
            Picture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "Gun Shop Picture", filterMode = FilterMode.Bilinear };
            view.targetTexture = Picture;
            view.aspect = width / (float)height;
            if (old != null) { old.Release(); Destroy(old); }
        }

        private void HideCityLights()
        {
            Light[] directional = Light.GetLights(LightType.Directional, 0);
            foreach (Light cityLight in directional)
            {
                if (cityLight == null || !cityLight.enabled || System.Array.IndexOf(studioLights, cityLight) >= 0) continue;
                cityLight.enabled = false;
                if (!cityLights.Contains(cityLight)) cityLights.Add(cityLight);
            }
        }

        private void OnDestroy()
        {
            if (Picture != null) { Picture.Release(); Destroy(Picture); }
            if (reflection != null) Destroy(reflection);
        }

        // ---------------------------------------------------------------- studio

        private void Build(Texture background)
        {
            pivot = new GameObject("Gun").transform;
            pivot.SetParent(transform, false);

            view = new GameObject("Camera").AddComponent<Camera>();
            view.transform.SetParent(transform, false);
            view.fieldOfView = FieldOfView;
            view.nearClipPlane = 0.05f;
            view.farClipPlane = 60f;
            view.cullingMask = 1 << StageLayer;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.black;
            view.depth = -50f; // before the screen's own cameras
            view.allowHDR = false;
            UniversalAdditionalCameraData data = view.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.volumeLayerMask = 0;

            if (background != null)
            {
                var canvas = new GameObject("Background", typeof(RectTransform)).AddComponent<Canvas>();
                canvas.transform.SetParent(transform, false);
                canvas.gameObject.layer = StageLayer;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = view;
                canvas.planeDistance = 50f;
                var picture = new GameObject("Picture", typeof(RectTransform)).AddComponent<RawImage>();
                picture.gameObject.layer = StageLayer;
                picture.transform.SetParent(canvas.transform, false);
                picture.texture = background;
                picture.raycastTarget = false;
                var fitter = picture.gameObject.AddComponent<AspectRatioFitter>(); // fills any screen shape
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = 16f / 9f;
            }

            studioLights = new[]
            {
                StudioLight("Key", new Vector3(38f, 28f, 0f), new Color(1f, 0.96f, 0.9f), 1.7f),
                StudioLight("Fill", new Vector3(8f, -45f, 0f), new Color(0.72f, 0.8f, 1f), 0.45f),
                StudioLight("Rim", new Vector3(35f, 165f, 0f), new Color(0.85f, 0.9f, 1f), 1.3f),
            };

            reflection = StudioReflection();
            var probe = new GameObject("Reflection").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(transform, false);
            probe.gameObject.layer = StageLayer;
            probe.mode = ReflectionProbeMode.Custom;
            probe.customBakedTexture = reflection;
            probe.size = Vector3.one * 12f;
            probe.importance = 100;

            var light = new SphericalHarmonicsL2();
            light.AddAmbientLight(new Color(0.16f, 0.17f, 0.2f));
            light.AddDirectionalLight(Vector3.up, new Color(0.9f, 0.92f, 1f), 0.25f);
            ambient = new MaterialPropertyBlock();
            ambient.CopySHCoefficientArraysFrom(new[] { light });
        }

        private Light StudioLight(string lightName, Vector3 angles, Color color, float intensity)
        {
            var studioLight = new GameObject(lightName).AddComponent<Light>();
            studioLight.transform.SetParent(transform, false);
            studioLight.transform.localRotation = Quaternion.Euler(angles);
            studioLight.type = LightType.Directional;
            studioLight.color = color;
            studioLight.intensity = intensity;
            studioLight.shadows = LightShadows.None;
            studioLight.cullingMask = 1 << StageLayer;
            return studioLight;
        }

        // A dark room with a long soft light overhead and one at each side; every blurrier level is drawn with softer edges.
        private static Cubemap StudioReflection()
        {
            var cube = new Cubemap(ReflectionSize, TextureFormat.RGBAHalf, true) { name = "Gun Shop Studio", filterMode = FilterMode.Trilinear };
            for (int mip = 0; mip < cube.mipmapCount; mip++)
            {
                int size = Mathf.Max(1, ReflectionSize >> mip);
                float soft = 0.12f + 0.75f * mip / Mathf.Max(1, cube.mipmapCount - 1);
                var pixels = new Color[size * size];
                for (int face = 0; face < 6; face++)
                {
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                            pixels[y * size + x] = StudioColor(FaceDirection(face, (x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f), soft);
                    cube.SetPixels(pixels, (CubemapFace)face, mip);
                }
            }
            cube.Apply(false, true);
            return cube;
        }

        private static Vector3 FaceDirection(int face, float u, float v)
        {
            switch (face)
            {
                case 0: return new Vector3(1f, -v, -u).normalized;
                case 1: return new Vector3(-1f, -v, u).normalized;
                case 2: return new Vector3(u, 1f, v).normalized;
                case 3: return new Vector3(u, -1f, -v).normalized;
                case 4: return new Vector3(u, -v, 1f).normalized;
                default: return new Vector3(-u, -v, -1f).normalized;
            }
        }

        private static Color StudioColor(Vector3 d, float soft)
        {
            Color room = Color.Lerp(new Color(0.03f, 0.03f, 0.035f), new Color(0.13f, 0.14f, 0.17f), d.y * 0.5f + 0.5f);
            float dim = 1f - 0.55f * soft; // the same light spread wider
            float overhead = Panel(d, new Vector3(0f, 0.8f, -0.6f), 0.86f, soft) * 1.9f * dim;
            float leftSide = Panel(d, new Vector3(-0.9f, 0.25f, -0.35f), 0.9f, soft) * 0.9f * dim;
            float rightSide = Panel(d, new Vector3(0.9f, 0.3f, -0.3f), 0.92f, soft) * 0.8f * dim;
            return room + new Color(1f, 0.97f, 0.92f) * overhead + new Color(0.75f, 0.84f, 1f) * (leftSide + rightSide);
        }

        private static float Panel(Vector3 direction, Vector3 at, float edge, float soft)
            => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge - soft, edge + soft * 0.4f, Vector3.Dot(direction, at.normalized)));
    }
}
