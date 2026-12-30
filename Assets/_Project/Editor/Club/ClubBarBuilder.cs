using System.Text;
using OpenworldCrime.Club;
using OpenworldCrime.Gameplay;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Builds the club bar and the drunk system as prefabs in Resources, so nothing is saved into the shared club or city
    /// scenes (both are put in at runtime: <see cref="ClubAddon"/> when the club loads, GameplayRuntimeAddons for the city):
    /// - Resources/Club/ClubAddon: bartender (casual10_f, light-skinned blonde in a red jacket) behind the counter, the
    ///   "Drink $20" spot with its marker, the glass, the drink camera, the bar HUD (drink counter + messages) and the private
    ///   room dancer (Mia_Street, jean jacket and boots) that replaces the booth's swimwear dancer;
    /// - Resources/Gameplay/DrunkSystem: <see cref="DrunkManager"/>, <see cref="DrunkScreenEffect"/> (with its global volume
    ///   and profile) and <see cref="DrunkMotionEffect"/>;
    /// - the bartender's Animator controller and the glass / drink materials.
    /// Positions are in club space (the club interior root), measured from the club's collision.
    /// Menu: Tools > OpenworldCrime > Club > 6 Build Bar And Drunk System (re-running rebuilds the generated assets).
    /// </summary>
    public static class ClubBarBuilder
    {
        private const string AddonPrefabPath = "Assets/_Project/Resources/Club/ClubAddon.prefab";
        private const string DrunkPrefabPath = "Assets/_Project/Resources/Gameplay/DrunkSystem.prefab";
        private const string DrunkProfilePath = "Assets/_Project/Art/Effects/Drunk/DrunkVolumeProfile.asset";
        private const string BartenderControllerPath = ClubInteriorBuilder.AnimationFolder + "/ClubBartender.controller";
        private const string GlassMaterialPath = ClubInteriorBuilder.MaterialFolder + "/Club_DrinkGlass.mat";
        private const string DrinkMaterialPath = ClubInteriorBuilder.MaterialFolder + "/Club_DrinkLiquid.mat";
        private const string MarkerMaterialPath = ClubInteriorBuilder.MaterialFolder + "/Club_Marker.mat";
        private const string ColumnMaterialPath = ClubInteriorBuilder.MaterialFolder + "/Club_EntranceColumn.mat";
        private const string FontAssetPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        private const string DrinkClipFile = "Assets/Female PlayerT-Pose (2)@Drinking.fbx";
        private const string IdleClipFile = "Assets/Game/Player/Mia Idle.fbx";
        private const string TalkClipPath = "Assets/_Project/Animations/Story/MissionNpc_Talk.anim";

        private const string BartenderModel = "casual10_f";
        private const string PrivateDancerPrefab = "Assets/_Project/Characters/Mia/Mia_Street.prefab";
        private const string PrivateDancerController = "Assets/_Project/Animations/Club/ClubPrivateDancer.controller"; // ClubDancer with foot IK
        private static readonly string[] DanceStates = { "Arms Hip Hop Dance", "Salsa Dancing", "Snake Hip Hop Dance" };

        // Club space. Counter front edge x -13.6, top y 1.30, from z -10 to 0.5; stools at x -13.16.
        private static readonly Vector3 DrinkSpot = new Vector3(-12.95f, 0f, -2.33f);
        private const float DrinkYaw = 270f; // facing the counter (-X)
        private static readonly Vector3 CounterPoint = new Vector3(-13.85f, 1.35f, -2.2f);
        private static readonly Vector3 BartenderSpot = new Vector3(-14.8f, 0f, -2.33f);
        private const float BartenderYaw = 90f;
        // Behind the counter beside the bartender: the player's face and the glass, the bartender in profile.
        private static readonly Vector3 DrinkCamera = new Vector3(-14.7f, 1.8f, -1.0f);
        private static readonly Vector3 DrinkCameraLook = new Vector3(-13.3f, 1.45f, -2.45f);
        // On the booth floor (4.36), a step in front of the seated player's feet.
        private static readonly Vector3 BoothDancer = new Vector3(3.38f, 4.36f, -15.4f);
        // From the side of the sofa: the dancer from head to boots and the player watching her.
        private static readonly Vector3 DanceCamera = new Vector3(1.25f, 5.75f, -16.4f);
        private const float DanceLookHeight = 0.5f; // low, so her boots are above the dance buttons at the bottom of the screen
        private static readonly Vector3 DanceLight = new Vector3(2.5f, 6.0f, -16.1f);

        [MenuItem("Tools/OpenworldCrime/Club/6 Build Bar And Drunk System")]
        public static void BuildMenu() => Debug.Log(BuildAll());

        public static string BuildAll()
        {
            var log = new StringBuilder("[ClubBarBuilder]\n");
            ClubInteriorBuilder.EnsureFolder("Assets/_Project/Resources/Club");
            ClubInteriorBuilder.EnsureFolder("Assets/_Project/Resources/Gameplay");
            ClubInteriorBuilder.EnsureFolder("Assets/_Project/Art/Effects/Drunk");
            BuildDrunkSystem(log);
            BuildClubAddon(log);
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        // ---------------------------------------------------------------- drunk system

        private static void BuildDrunkSystem(StringBuilder log)
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(DrunkProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, DrunkProfilePath);
            }
            var lens = Component<LensDistortion>(profile);
            lens.intensity.Override(-0.3f);
            lens.xMultiplier.Override(1f);
            lens.yMultiplier.Override(1f);
            lens.center.Override(new Vector2(0.5f, 0.5f));
            lens.scale.Override(1.08f); // no black corners while it breathes
            var chromatic = Component<ChromaticAberration>(profile);
            chromatic.intensity.Override(0.85f);
            var color = Component<ColorAdjustments>(profile);
            color.hueShift.Override(0f);
            color.saturation.Override(12f);
            color.colorFilter.Override(new Color(1f, 0.92f, 0.84f)); // warm, boozy tint
            var vignette = Component<Vignette>(profile);
            vignette.intensity.Override(0.38f);
            vignette.smoothness.Override(0.55f);
            vignette.color.Override(new Color(0.08f, 0.02f, 0.06f));
            EditorUtility.SetDirty(profile);

            var root = new GameObject("DrunkSystem");
            root.AddComponent<DrunkManager>();
            var screen = root.AddComponent<DrunkScreenEffect>();
            root.AddComponent<DrunkMotionEffect>();
            var volumeGo = new GameObject("Drunk Volume");
            volumeGo.transform.SetParent(root.transform, false);
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 500f; // above the day / night / club grading
            volume.weight = 0f;
            volume.sharedProfile = profile;
            volume.enabled = false;
            SetRef(screen, "volume", volume);
            PrefabUtility.SaveAsPrefabAsset(root, DrunkPrefabPath);
            Object.DestroyImmediate(root);
            log.AppendLine($"  drunk system: {DrunkPrefabPath}, profile {DrunkProfilePath}");
        }

        private static T Component<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T component))
            {
                component = profile.Add<T>(false);
                component.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(component, profile);
            }
            component.active = true;
            return component;
        }

        // ---------------------------------------------------------------- club addon

        private static void BuildClubAddon(StringBuilder log)
        {
            AnimationClip drinkClip = FindClip(DrinkClipFile, "Drinking");
            AnimatorController bartenderController = BuildBartenderController(drinkClip, log);
            if (drinkClip == null || bartenderController == null) { log.AppendLine("  missing clips: club addon not built"); return; }

            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("ClubAddon");
                SceneManager.MoveGameObjectToScene(root, preview);
                var addon = root.AddComponent<ClubAddon>();

                // Bartender
                GameObject bartenderGo = NewCharacter(BartenderModel, root.transform, preview, "Bartender", BartenderSpot, BartenderYaw, bartenderController);
                var bartender = bartenderGo.AddComponent<ClubBartender>();
                SetRef(bartender, "animator", bartenderGo.GetComponent<Animator>());
                var capsule = bartenderGo.AddComponent<CapsuleCollider>();
                capsule.radius = 0.28f;
                capsule.height = 1.75f;
                capsule.center = new Vector3(0f, 0.875f, 0f);

                // Glass (counter or hand)
                Transform glass = BuildGlass(root.transform);
                Transform counter = NewPoint("Counter Point", root.transform, CounterPoint, Quaternion.identity);
                Transform view = NewPoint("Drink Camera", root.transform, DrinkCamera, Quaternion.LookRotation(DrinkCameraLook - DrinkCamera));

                // Drink spot: trigger + marker + label
                var barGo = new GameObject("Bar");
                barGo.transform.SetParent(root.transform, false);
                barGo.transform.localPosition = DrinkSpot;
                barGo.transform.localRotation = Quaternion.Euler(0f, DrinkYaw, 0f);
                barGo.layer = LayerMask.NameToLayer("Ignore Raycast");
                var box = barGo.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = new Vector3(0f, 1f, 0f);
                box.size = new Vector3(1.6f, 2f, 1.6f);
                GameObject marker = BuildMarker(barGo.transform);
                var bar = barGo.AddComponent<ClubBar>();
                var so = new SerializedObject(bar);
                so.FindProperty("bartender").objectReferenceValue = bartender;
                so.FindProperty("drinkSpot").objectReferenceValue = barGo.transform;
                so.FindProperty("drinkCamera").objectReferenceValue = view;
                so.FindProperty("glass").objectReferenceValue = glass;
                so.FindProperty("counterPoint").objectReferenceValue = counter;
                so.FindProperty("marker").objectReferenceValue = marker;
                so.FindProperty("drinkClip").objectReferenceValue = drinkClip;
                so.ApplyModifiedPropertiesWithoutUndo();

                BuildPrivateDance(root.transform);

                BuildHud(root.transform, bar);

                PrefabUtility.SaveAsPrefabAsset(root, AddonPrefabPath);
                log.AppendLine($"  club addon: {AddonPrefabPath} (bartender {BartenderModel}, private dancer {PrivateDancerPrefab})");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        private static AnimatorController BuildBartenderController(AnimationClip drinkClip, StringBuilder log)
        {
            AnimationClip idle = FindClip(IdleClipFile, "Mia_Idle");
            var talk = AssetDatabase.LoadAssetAtPath<AnimationClip>(TalkClipPath);
            if (idle == null || talk == null || drinkClip == null) return null;
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(BartenderControllerPath) != null) AssetDatabase.DeleteAsset(BartenderControllerPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(BartenderControllerPath);
            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState idleState = sm.AddState("Idle");
            idleState.motion = idle;
            AnimatorState talkState = sm.AddState("Talk");
            talkState.motion = talk;
            talkState.speed = 0.85f;
            // Serve: the talk gesture, a little quicker, while the glass is put on the counter (no serving clip in the project).
            AnimatorState serve = sm.AddState("Serve");
            serve.motion = talk;
            serve.speed = 1.15f;
            sm.defaultState = idleState;
            log.AppendLine($"  bartender controller: {BartenderControllerPath}");
            return controller;
        }

        [MenuItem("Tools/OpenworldCrime/Club/7 Update Private Dancer Only")]
        public static void UpdatePrivateDance()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(AddonPrefabPath);
            try
            {
                BuildPrivateDance(root.transform);
                PrefabUtility.SaveAsPrefabAsset(root, AddonPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // Private room dancer, her light and the camera spot (used by the scene's private dance once the addon hands them over).
        private static void BuildPrivateDance(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
                if (root.GetChild(i).name.StartsWith("Private Dance")) Object.DestroyImmediate(root.GetChild(i).gameObject);

            var source = AssetDatabase.LoadAssetAtPath<GameObject>(PrivateDancerPrefab);
            var dancer = (GameObject)PrefabUtility.InstantiatePrefab(source, root);
            dancer.name = "Private Dancer";
            dancer.transform.localPosition = BoothDancer;
            dancer.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var animator = dancer.GetComponent<Animator>();
            animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(PrivateDancerController);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            var member = dancer.AddComponent<ClubCrowdMember>();
            var mso = new SerializedObject(member);
            mso.FindProperty("animator").objectReferenceValue = animator;
            SerializedProperty states = mso.FindProperty("states");
            states.arraySize = DanceStates.Length;
            for (int i = 0; i < DanceStates.Length; i++) states.GetArrayElementAtIndex(i).stringValue = DanceStates[i];
            mso.FindProperty("switchInterval").vector2Value = new Vector2(7f, 10f);
            mso.FindProperty("speedRange").vector2Value = new Vector2(0.9f, 1.0f);
            mso.FindProperty("isDancer").boolValue = true;
            mso.ApplyModifiedPropertiesWithoutUndo();

            // A soft light on her front; a child of the dancer, so it is on only while she dances.
            var lamp = new GameObject("Dance Light").AddComponent<Light>();
            lamp.transform.SetParent(dancer.transform, false);
            lamp.transform.position = root.TransformPoint(DanceLight);
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.82f, 0.78f);
            lamp.intensity = 1.1f;
            lamp.range = 4f;
            lamp.shadows = LightShadows.None;
            dancer.SetActive(false);

            var view = new GameObject("Private Dance Camera").transform;
            view.SetParent(root, false);
            view.localPosition = DanceCamera;
            view.localRotation = Quaternion.LookRotation(BoothDancer + Vector3.up * DanceLookHeight - DanceCamera);

            var aso = new SerializedObject(root.GetComponent<ClubAddon>());
            aso.FindProperty("privateDancer").objectReferenceValue = dancer;
            aso.FindProperty("privateDanceCamera").objectReferenceValue = view;
            aso.FindProperty("privateDanceLookHeight").floatValue = DanceLookHeight;
            aso.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject NewCharacter(string model, Transform parent, Scene scene, string label, Vector3 position, float yaw, RuntimeAnimatorController controller)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(ClubInteriorBuilder.FemaleModelPath(model));
            var go = (GameObject)PrefabUtility.InstantiatePrefab(source, scene);
            go.name = label + " (" + model + ")";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var animator = go.GetComponent<Animator>();
            if (animator == null) animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            foreach (SkinnedMeshRenderer smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.shadowCastingMode = ShadowCastingMode.Off;
                smr.receiveShadows = false;
                smr.quality = SkinQuality.Bone2;
                smr.updateWhenOffscreen = false;
                smr.lightProbeUsage = LightProbeUsage.BlendProbes;
                smr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                Material[] mats = smr.sharedMaterials;
                for (int m = 0; m < mats.Length; m++) mats[m] = ClubInteriorBuilder.CharacterMaterial(mats[m]);
                smr.sharedMaterials = mats;
            }
            return go;
        }

        private static Transform BuildGlass(Transform parent)
        {
            Material glassMaterial = LitMaterial(GlassMaterialPath, new Color(0.85f, 0.92f, 1f, 0.32f), true, 0.9f);
            Material drinkMaterial = LitMaterial(DrinkMaterialPath, new Color(0.78f, 0.42f, 0.08f, 1f), false, 0.7f);
            var glass = new GameObject("Glass").transform;
            glass.SetParent(parent, false);
            glass.localPosition = CounterPoint;
            // Tumbler: 7 cm wide, 10 cm tall, with the drink inside.
            var shell = Primitive("Shell", glass, new Vector3(0f, 0f, 0f), new Vector3(0.07f, 0.05f, 0.07f), glassMaterial);
            shell.GetComponent<MeshRenderer>().sortingOrder = 1;
            Primitive("Drink", glass, new Vector3(0f, -0.012f, 0f), new Vector3(0.06f, 0.035f, 0.06f), drinkMaterial);
            glass.gameObject.SetActive(false);
            return glass;
        }

        private static GameObject Primitive(string name, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        private static Material LitMaterial(string path, Color color, bool transparent, float smoothness)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            if (transparent)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetShaderPassEnabled("ShadowCaster", false);
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // Floor ring, light column and a floating "BAR" label, like the private dance marker.
        private static GameObject BuildMarker(Transform parent)
        {
            var markerRoot = new GameObject("Marker");
            markerRoot.transform.SetParent(parent, false);
            Primitive("Marker Ring", markerRoot.transform, new Vector3(0f, 0.03f, 0f), new Vector3(1.1f, 0.01f, 1.1f), AssetDatabase.LoadAssetAtPath<Material>(MarkerMaterialPath));
            Primitive("Marker Column", markerRoot.transform, new Vector3(0f, 0.6f, 0f), new Vector3(0.9f, 0.6f, 0.9f), AssetDatabase.LoadAssetAtPath<Material>(ColumnMaterialPath));

            var label = new GameObject("Label BAR");
            label.transform.SetParent(markerRoot.transform, false);
            label.transform.localPosition = new Vector3(0f, 2.25f, 0f);
            label.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var text = label.AddComponent<TextMeshPro>();
            text.text = "BAR";
            text.fontSize = 2.6f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(1f, 0.75f, 0.35f);
            text.rectTransform.sizeDelta = new Vector2(3f, 0.6f);
            text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            label.AddComponent<OpenworldCrime.Interiors.MarkerBob>();
            return markerRoot;
        }

        // Drink counter (top centre) and the bar's message line (where the club HUD shows its messages), game panel style.
        private static void BuildHud(Transform parent, ClubBar bar)
        {
            var canvasGo = new GameObject("Bar HUD Canvas", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 44; // just under the club HUD (45)
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var hudGo = NewRect("Bar HUD", canvasGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Font font = GameButtonStyle.Font != null ? GameButtonStyle.Font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject counter = NewPanel("Drinks Panel", hudGo.transform, new Vector2(0.5f, 1f), new Vector2(0f, -46f), new Vector2(420f, 70f));
            Text counterText = NewLabel(counter.transform, font, 34, "DRINKS  1/5");
            GameObject message = NewPanel("Message Panel", hudGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 230f), new Vector2(900f, 90f));
            Text messageText = NewLabel(message.transform, font, 36, "Not enough cash");
            messageText.color = new Color(1f, 0.85f, 0.4f);

            var view = hudGo.AddComponent<ClubBarHudView>();
            var so = new SerializedObject(view);
            so.FindProperty("bar").objectReferenceValue = bar;
            so.FindProperty("counterPanel").objectReferenceValue = counter;
            so.FindProperty("counterText").objectReferenceValue = counterText;
            so.FindProperty("messagePanel").objectReferenceValue = message;
            so.FindProperty("messageText").objectReferenceValue = messageText;
            so.ApplyModifiedPropertiesWithoutUndo();
            counter.SetActive(false);
            message.SetActive(false);
        }

        private static GameObject NewPanel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            GameObject go = NewRect(name, parent, anchor, anchor, position, size);
            var image = go.AddComponent<Image>();
            image.raycastTarget = false;
            if (!GameButtonStyle.Panel(image)) image.color = new Color(0.08f, 0.02f, 0.1f, 0.8f);
            return go;
        }

        private static Text NewLabel(Transform parent, Font font, int size, string value)
        {
            GameObject go = NewRect("Label", parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.text = value;
            text.raycastTarget = false;
            GameButtonStyle.Label(text);
            return text;
        }

        private static GameObject NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return go;
        }

        // ---------------------------------------------------------------- helpers

        private static Transform NewPoint(string name, Transform parent, Vector3 localPosition, Quaternion localRotation)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPosition;
            t.localRotation = localRotation;
            return t;
        }

        private static AnimationClip FindClip(string file, string clipName)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(file))
                if (o is AnimationClip clip && clip.name == clipName) return clip;
            Debug.LogWarning($"[ClubBarBuilder] Clip '{clipName}' not found in {file}.");
            return null;
        }

        private static void SetRef(Object target, string property, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(property).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
