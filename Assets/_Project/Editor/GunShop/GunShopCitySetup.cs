using System.Collections.Generic;
using System.Text;
using Invector;
using Invector.vCamera;
using Invector.vCharacterController;
using Invector.vItemManager;
using Invector.vShooter;
using OpenworldCrime.Controls;
using OpenworldCrime.Economy;
using OpenworldCrime.Interiors;
using OpenworldCrime.Player;
using OpenworldCrime.Range;
using OpenworldCrime.Shop;
using OpenworldCrime.UI;
using OpenworldCrime.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.EditorTools
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// Sets up the gun shop feature in the open city scene: player components (PlayerArsenal, catalog wheel), managers
    /// (Save, Money, Interior Travel, Weapon Shop) under ///Manager///, HUD additions (money, weapon icon, interaction
    /// prompt, 8-group weapon wheel, fader, shop menu, range HUD) and the map blip adapter. Re-running replaces what it built.
    /// </summary>
    public static class GunShopCitySetup
    {
        private const string PlayerPrefabPath = "Assets/_Project/Prefabs/Characters/Player_Jason.prefab";
        private const string ManagerRootName = "///Manager///";
        private static readonly Color Panel = new Color(0.05f, 0.05f, 0.08f, 0.82f);
        private static readonly Color Accent = new Color(0.85f, 0.12f, 0.16f, 0.95f);

        private static Font font;
        private static Sprite panelSprite, discSprite;

        [MenuItem("Tools/OpenworldCrime/Gun Shop/Setup City Scene (player, managers, UI)")]
        public static void SetupMenu() => Debug.Log(Setup());

        public static string Setup()
        {
            var log = new StringBuilder("[GunShopCitySetup]\n");
            var catalog = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(WeaponBuilder.CatalogPath);
            if (catalog == null) return "Build the weapons first (Tools/OpenworldCrime/Weapons/Build Weapons From Catalog).";

            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            panelSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            discSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

            SetupPlayerPrefab(catalog, log);
            log.AppendLine(EnsureInteriorCameraState());

            var scene = EditorSceneManager.GetActiveScene();
            GameObject managerRoot = FindRoot(scene, ManagerRootName);
            GameObject playerGo = FindRoot(scene, "Player_Jason");
            GameObject gameplayUi = FindRoot(scene, "Gameplay UI");
            GameObject touch = FindRoot(scene, "Touch Controls");
            if (managerRoot == null || playerGo == null || gameplayUi == null) return log.Append("Scene needs ///Manager///, Player_Jason and Gameplay UI.").ToString();

            var player = playerGo.GetComponent<PlayerManager>();
            var camera = playerGo.GetComponentInChildren<vThirdPersonCamera>(true);
            var playerCamera = camera != null ? camera.GetComponentInChildren<Camera>(true) : null;

            // Managers
            GetOrAddManager<SaveManager>(managerRoot, "SaveManager");
            GetOrAddManager<MoneyManager>(managerRoot, "MoneyManager");

            // UI
            Transform uiRoot = gameplayUi.transform;
            Remove(uiRoot, "HUD/Money");
            Remove(uiRoot, "HUD/WeaponInfo/WeaponIcon");
            Remove(uiRoot, "InteractPrompt");
            Remove(uiRoot, "ScreenFader");
            Remove(uiRoot, "WeaponShop");
            Remove(uiRoot, "RangeHud");
            Remove(uiRoot, "MapBlips");

            Text money = NewText("Money", uiRoot.Find("HUD"), "$0", 44, TextAnchor.MiddleRight, new Color(0.45f, 1f, 0.45f));
            Place(money.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-34, -212), new Vector2(420, 64)); // under the weapon box (the map's day / night buttons own the top-right corner)
            money.rectTransform.pivot = new Vector2(1, 1);
            money.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);

            var weaponInfo = (RectTransform)uiRoot.Find("HUD/WeaponInfo");
            Image weaponIcon = NewImage("WeaponIcon", weaponInfo, null, Color.white);
            Place(weaponIcon.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(-12, 0), new Vector2(170, 85));
            weaponIcon.rectTransform.pivot = new Vector2(1, 0.5f);
            weaponIcon.preserveAspect = true;
            weaponIcon.enabled = false;

            // Interaction prompt; on touch screens the panel itself is the interact button.
            Image prompt = NewImage("InteractPrompt", uiRoot, panelSprite, new Color(0, 0, 0, 0.7f));
            Place(prompt.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 260), new Vector2(560, 74));
            prompt.raycastTarget = true;
            Text promptText = NewText("Text", prompt.transform, "", 30, TextAnchor.MiddleCenter, Color.white);
            Stretch(promptText.rectTransform);
            var promptButton = prompt.gameObject.AddComponent<VirtualButton>();
            var promptSo = new SerializedObject(promptButton);
            promptSo.FindProperty("buttonName").stringValue = "M_Interact";
            promptSo.FindProperty("targetGraphic").objectReferenceValue = prompt;
            promptSo.ApplyModifiedPropertiesWithoutUndo();
            prompt.gameObject.SetActive(false);

            WeaponWheelView wheel = RebuildWheel(uiRoot.Find("WeaponWheel"), WheelGroupCount(catalog));

            ScreenFader fader = BuildFader(uiRoot);
            WeaponShopController shopController = GetOrAddManager<WeaponShopController>(managerRoot, "WeaponShopController");
            GameObject shopPanel = BuildShop(uiRoot, shopController);
            BuildRangeHud(uiRoot);

            var blipGo = new GameObject("MapBlips", typeof(RectTransform));
            blipGo.transform.SetParent(uiRoot, false);
            var overlay = blipGo.AddComponent<MapBlipOverlay>();
            SetRef(overlay, "discSprite", discSprite);

            // Travel manager
            InteriorTravelManager travel = GetOrAddManager<InteriorTravelManager>(managerRoot, "InteriorTravelManager");
            var travelSo = new SerializedObject(travel);
            travelSo.FindProperty("playerManager").objectReferenceValue = player;
            travelSo.FindProperty("gamePlayer").objectReferenceValue = playerGo.GetComponent<InvectorGamePlayer>();
            travelSo.FindProperty("weaponController").objectReferenceValue = playerGo.GetComponent<PlayerWeaponController>();
            travelSo.FindProperty("shooterInput").objectReferenceValue = playerGo.GetComponent<vShooterMeleeInput>();
            travelSo.FindProperty("thirdPersonCamera").objectReferenceValue = camera;
            travelSo.FindProperty("fader").objectReferenceValue = fader;
            var doorAudio = travel.GetComponent<AudioSource>();
            if (doorAudio == null) doorAudio = travel.gameObject.AddComponent<AudioSource>();
            doorAudio.playOnAwake = false;
            doorAudio.spatialBlend = 0f;
            doorAudio.clip = FindClip("door", "Door");
            travelSo.FindProperty("doorAudio").objectReferenceValue = doorAudio;
            var sun = FindSun(scene);
            var disable = travelSo.FindProperty("disableWhileInside");
            disable.arraySize = sun != null ? 1 : 0;
            if (sun != null) disable.GetArrayElementAtIndex(0).objectReferenceValue = sun;
            GameObject dayNightButtons = FindDayNightControls(scene);
            var hide = travelSo.FindProperty("hideWhileInside");
            hide.arraySize = dayNightButtons != null ? 1 : 0;
            if (dayNightButtons != null) hide.GetArrayElementAtIndex(0).objectReferenceValue = dayNightButtons;
            travelSo.ApplyModifiedPropertiesWithoutUndo();
            log.AppendLine("  InteriorTravelManager: sun disabled indoors = " + (sun != null ? sun.name : "none") + ", hidden indoors = " + (dayNightButtons != null ? dayNightButtons.name : "none"));

            // Shop controller
            var shopSo = new SerializedObject(shopController);
            shopSo.FindProperty("playerManager").objectReferenceValue = player;
            shopSo.FindProperty("arsenal").objectReferenceValue = playerGo.GetComponent<PlayerArsenal>();
            shopSo.FindProperty("weaponController").objectReferenceValue = playerGo.GetComponent<PlayerWeaponController>();
            shopSo.FindProperty("gamePlayer").objectReferenceValue = playerGo.GetComponent<InvectorGamePlayer>();
            shopSo.FindProperty("thirdPersonCamera").objectReferenceValue = camera;
            shopSo.FindProperty("playerCamera").objectReferenceValue = playerCamera;
            shopSo.ApplyModifiedPropertiesWithoutUndo();

            // UIManager wiring
            var uiManager = managerRoot.GetComponentInChildren<UIManager>(true);
            var uiSo = new SerializedObject(uiManager);
            uiSo.FindProperty("moneyText").objectReferenceValue = money;
            uiSo.FindProperty("weaponIcon").objectReferenceValue = weaponIcon;
            uiSo.FindProperty("interactionController").objectReferenceValue = playerGo.GetComponent<PlayerInteractionController>();
            uiSo.FindProperty("interactPromptPanel").objectReferenceValue = prompt.gameObject;
            uiSo.FindProperty("interactPromptText").objectReferenceValue = promptText;
            uiSo.FindProperty("weaponShopPanel").objectReferenceValue = shopPanel;
            uiSo.FindProperty("weaponWheelView").objectReferenceValue = wheel;
            var hidden = new List<Object>();
            if (touch != null) hidden.Add(touch);
            Transform invectorUi = playerGo.transform.Find("Invector Components/UI");
            if (invectorUi != null) hidden.Add(invectorUi.gameObject);
            Transform aimCanvas = playerGo.transform.Find("Invector Components/AimCanvas");
            if (aimCanvas != null) hidden.Add(aimCanvas.gameObject);
            var hiddenProp = uiSo.FindProperty("hiddenDuringMenus");
            hiddenProp.arraySize = hidden.Count;
            for (int i = 0; i < hidden.Count; i++) hiddenProp.GetArrayElementAtIndex(i).objectReferenceValue = hidden[i];
            uiSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            log.AppendLine("  managers, HUD, wheel (8 groups), prompt, fader, shop menu, range HUD and map blips set up. Save the scene.");
            return log.ToString();
        }

        private const string CameraStatesPath = "Assets/_Project/Data/Camera/OWC_ShooterMelee_CameraStates.asset";

        /// <summary>Adds the closer "Interior" camera state (a copy of Default) used indoors when not aiming.</summary>
        public static string EnsureInteriorCameraState()
        {
            var list = AssetDatabase.LoadAssetAtPath<vThirdPersonCameraListData>(CameraStatesPath);
            if (list == null) return "  camera states asset missing";
            vThirdPersonCameraState source = list.tpCameraStates.Find(s => s.Name == "Default");
            if (source == null) return "  no Default camera state";
            vThirdPersonCameraState state = list.tpCameraStates.Find(s => s.Name == InteriorTravelManager.InteriorCameraState);
            if (state == null)
            {
                state = JsonUtility.FromJson<vThirdPersonCameraState>(JsonUtility.ToJson(source));
                list.tpCameraStates.Add(state);
            }
            // Rooms are 2.7 m (corridor) to 3.6 m (range) high: near the Default height, kept close for the 1.75 m corridor.
            state.Name = InteriorTravelManager.InteriorCameraState;
            state.height = 1.55f;
            state.right = 0.3f;
            state.defaultDistance = 1.9f;
            state.minDistance = 0.5f;
            state.maxDistance = 2.4f;
            EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssets();
            return "  camera state 'Interior' (h 1.55, dist 1.9) in OWC_ShooterMelee_CameraStates";
        }

        // ---------------------------------------------------------------- player

        private static void SetupPlayerPrefab(WeaponCatalog catalog, StringBuilder log)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var arsenal = root.GetComponent<PlayerArsenal>();
                if (arsenal == null) arsenal = root.AddComponent<PlayerArsenal>();
                SetRef(arsenal, "catalog", catalog);
                SetRef(arsenal, "itemManager", root.GetComponent<vItemManager>());
                SetRef(arsenal, "shooterManager", root.GetComponent<vShooterManager>());

                var weapons = root.GetComponent<PlayerWeaponController>();
                var so = new SerializedObject(weapons);
                so.FindProperty("arsenal").objectReferenceValue = arsenal;
                SerializedProperty keys = so.FindProperty("slotKeys");
                keys.arraySize = 8;
                for (int i = 0; i < 8; i++)
                {
                    SerializedProperty key = keys.GetArrayElementAtIndex(i);
                    key.FindPropertyRelative("keyboard").stringValue = "Alpha" + (i + 1);
                }
                so.ApplyModifiedPropertiesWithoutUndo();

                // Interact: E on keyboard, the on-screen prompt (M_Interact) on touch.
                var interaction = root.GetComponent<PlayerInteractionController>();
                var iso = new SerializedObject(interaction);
                iso.FindProperty("interactInput").FindPropertyRelative("mobile").stringValue = "M_Interact";
                iso.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                log.AppendLine("  Player_Jason prefab: PlayerArsenal, catalog wheel (1-8 keys), interact on M_Interact");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ---------------------------------------------------------------- wheel

        /// <summary>Wheel groups as PlayerWeaponController builds them: Unarmed plus every category the catalog sells.</summary>
        private static int WheelGroupCount(WeaponCatalog catalog)
        {
            int count = 0;
            var buffer = new List<WeaponDefinition>();
            foreach (WeaponCategory category in System.Enum.GetValues(typeof(WeaponCategory)))
            {
                catalog.GetCategory(category, buffer);
                if (category == WeaponCategory.Unarmed || buffer.Count > 0) count++;
            }
            return count;
        }

        private static WeaponWheelView RebuildWheel(Transform wheelRoot, int count)
        {
            var view = wheelRoot.GetComponent<WeaponWheelView>();
            for (int i = wheelRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = wheelRoot.GetChild(i);
                if (child.name.StartsWith("Slot")) Object.DestroyImmediate(child.gameObject);
            }
            ((RectTransform)wheelRoot).sizeDelta = new Vector2(860, 860);
            var so = new SerializedObject(view);
            SerializedProperty slots = so.FindProperty("slots");
            slots.arraySize = count;
            const float radius = 300f;
            for (int i = 0; i < count; i++)
            {
                float angle = i * 360f / count * Mathf.Deg2Rad;
                Image slot = NewImage("Slot" + i, wheelRoot, discSprite, new Color(0, 0, 0, 0.6f));
                Place(slot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius, new Vector2(210, 210));
                slot.transform.SetSiblingIndex(i);
                Image icon = NewImage("Icon", slot.transform, null, Color.white);
                Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 22), new Vector2(170, 85));
                icon.preserveAspect = true;
                icon.enabled = false;
                Text label = NewText("Label", slot.transform, "", 22, TextAnchor.LowerCenter, Color.white);
                Place(label.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 26), new Vector2(-30, 70));
                label.rectTransform.pivot = new Vector2(0.5f, 0);
                SerializedProperty entry = slots.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("background").objectReferenceValue = slot;
                entry.FindPropertyRelative("label").objectReferenceValue = label;
                entry.FindPropertyRelative("icon").objectReferenceValue = icon;
            }
            so.FindProperty("markerRadius").floatValue = 110f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        // ---------------------------------------------------------------- fader

        private static ScreenFader BuildFader(Transform uiRoot)
        {
            var go = new GameObject("ScreenFader", typeof(RectTransform));
            go.transform.SetParent(uiRoot, false);
            Stretch((RectTransform)go.transform);
            var canvas = go.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 2000;
            Image black = NewImage("Black", go.transform, null, Color.black);
            Stretch(black.rectTransform);
            black.raycastTarget = true;
            Text caption = NewText("Caption", black.transform, "", 64, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.35f));
            Stretch(caption.rectTransform);
            black.gameObject.SetActive(false);
            var fader = go.AddComponent<ScreenFader>();
            SetRef(fader, "image", black);
            SetRef(fader, "caption", caption);
            return fader;
        }

        // ---------------------------------------------------------------- shop menu

        /// <summary>
        /// Rebuilds only the gun shop menu, the range HUD and the sniper scope overlay in the open city scene and wires
        /// them (UIManager, SniperScopeView), leaving the rest of the city setup alone.
        /// </summary>
        [MenuItem("Tools/OpenworldCrime/Gun Shop/Rebuild Shop, Range, Scope And Wheel UI (city scene)")]
        public static void RebuildUiMenu() => Debug.Log(RebuildUi());

        public static string RebuildUi()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            panelSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            discSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            var scene = EditorSceneManager.GetActiveScene();
            GameObject managerRoot = FindRoot(scene, ManagerRootName);
            GameObject playerGo = FindRoot(scene, "Player_Jason");
            GameObject gameplayUi = FindRoot(scene, "Gameplay UI");
            if (managerRoot == null || playerGo == null || gameplayUi == null) return "[GunShopCitySetup] Scene needs ///Manager///, Player_Jason and Gameplay UI.";
            WeaponShopController shopController = managerRoot.GetComponentInChildren<WeaponShopController>(true);
            UIManager uiManager = managerRoot.GetComponentInChildren<UIManager>(true);
            if (shopController == null || uiManager == null) return "[GunShopCitySetup] Run the full city setup first (no WeaponShopController / UIManager).";

            Transform uiRoot = gameplayUi.transform;
            Remove(uiRoot, "WeaponShop");
            Remove(uiRoot, "RangeHud");
            Remove(uiRoot, "SniperScope");
            GameObject shopPanel = BuildShop(uiRoot, shopController);
            BuildRangeHud(uiRoot);
            BuildScopeOverlay(uiRoot, playerGo);
            var catalog = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(WeaponBuilder.CatalogPath);
            Transform wheelRoot = uiRoot.Find("WeaponWheel");
            if (catalog != null && wheelRoot != null) RebuildWheel(wheelRoot, WheelGroupCount(catalog));
            SetRef(uiManager, "weaponShopPanel", shopPanel);
            // Invector's throwable HUD stayed on screen over the shop: hide its canvases with the rest of the HUD.
            foreach (string path in new[] { "Invector Components/ThrowManager/ThrowManager-Standalone/Canvas", "Invector Components/ThrowManager/ThrowManager-Inventory_Item/Canvas" })
            {
                Transform canvasTransform = playerGo.transform.Find(path);
                if (canvasTransform != null) AddHiddenDuringMenus(uiManager, canvasTransform.gameObject);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            return "[GunShopCitySetup] shop menu, range HUD (Quit button), sniper scope overlay and weapon wheel rebuilt. Save the scene.";
        }

        private static GameObject BuildShop(Transform uiRoot, WeaponShopController controller)
        {
            var root = new GameObject("WeaponShop", typeof(RectTransform));
            root.transform.SetParent(uiRoot, false);
            Stretch((RectTransform)root.transform);
            var canvas = root.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 900;
            root.AddComponent<GraphicRaycaster>();

            SetRef(root.AddComponent<WeaponShopView>(), "controller", controller); // builds the menu itself when it first opens
            root.SetActive(false);
            return root;
        }

        private static void AddHiddenDuringMenus(UIManager uiManager, GameObject target)
        {
            var so = new SerializedObject(uiManager);
            SerializedProperty list = so.FindProperty("hiddenDuringMenus");
            for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == target) return;
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = target;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- sniper scope

        private const string ScopeMaskPath = "Assets/_Project/Art/UI/SniperScopeMask.png";

        /// <summary>
        /// Full-screen GTA-style scope overlay (first child of the gameplay UI so the HUD stays on top): a square black mask
        /// with a soft round lens, black side bars for any aspect ratio, and a duplex reticle (thin centre lines, thick outer
        /// posts) centred on the screen - the scope camera's bore axis.
        /// </summary>
        private static void BuildScopeOverlay(Transform uiRoot, GameObject playerGo)
        {
            var root = new GameObject("SniperScope", typeof(RectTransform));
            root.transform.SetParent(uiRoot, false);
            root.transform.SetSiblingIndex(0);
            Stretch((RectTransform)root.transform);

            var overlay = new GameObject("Overlay", typeof(RectTransform));
            overlay.transform.SetParent(root.transform, false);
            Stretch((RectTransform)overlay.transform);
            Image mask = NewImage("Mask", overlay.transform, GetScopeMaskSprite(), Color.white);
            mask.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            mask.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            mask.rectTransform.sizeDelta = Vector2.zero;
            var fitter = mask.gameObject.AddComponent<AspectRatioFitter>(); // keeps the lens round on every screen shape
            fitter.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
            fitter.aspectRatio = 1f;
            Image left = NewImage("LeftBar", mask.transform, null, Color.black);
            Place(left.rectTransform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 0), new Vector2(4000, 0));
            left.rectTransform.pivot = new Vector2(1, 0.5f);
            Image right = NewImage("RightBar", mask.transform, null, Color.black);
            Place(right.rectTransform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-1, 0), new Vector2(4000, 0));
            right.rectTransform.pivot = new Vector2(0, 0.5f);

            // Reticle in lens units (fractions of the mask): thin full lines + thick posts on the outer part of each arm.
            var line = new Color(0f, 0f, 0f, 0.9f);
            ReticleBar(mask.transform, "Horizontal", new Vector2(0.03f, 0.5f), new Vector2(0.97f, 0.5f), 3f, line, true);
            ReticleBar(mask.transform, "Vertical", new Vector2(0.5f, 0.03f), new Vector2(0.5f, 0.97f), 3f, line, false);
            ReticleBar(mask.transform, "PostLeft", new Vector2(0.03f, 0.5f), new Vector2(0.27f, 0.5f), 12f, line, true);
            ReticleBar(mask.transform, "PostRight", new Vector2(0.73f, 0.5f), new Vector2(0.97f, 0.5f), 12f, line, true);
            ReticleBar(mask.transform, "PostBottom", new Vector2(0.5f, 0.03f), new Vector2(0.5f, 0.27f), 12f, line, false);
            ReticleBar(mask.transform, "PostTop", new Vector2(0.5f, 0.73f), new Vector2(0.5f, 0.97f), 12f, line, false);
            Image dot = NewImage("CentreDot", mask.transform, null, new Color(0.9f, 0.1f, 0.1f, 0.9f));
            Place(dot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(5, 5));

            var view = root.AddComponent<SniperScopeView>();
            var so = new SerializedObject(view);
            so.FindProperty("shooterManager").objectReferenceValue = playerGo.GetComponent<vShooterManager>();
            so.FindProperty("shooterInput").objectReferenceValue = playerGo.GetComponent<vShooterMeleeInput>();
            var aimCanvas = playerGo.GetComponentInChildren<vControlAimCanvas>(true);
            so.FindProperty("scopeCamera").objectReferenceValue = aimCanvas != null ? aimCanvas.scopeBackgroundCamera : null;
            so.FindProperty("overlay").objectReferenceValue = overlay;
            so.ApplyModifiedPropertiesWithoutUndo();
            overlay.SetActive(false);
        }

        private static void ReticleBar(Transform parent, string name, Vector2 from, Vector2 to, float thickness, Color color, bool horizontal)
        {
            Image bar = NewImage(name, parent, null, color);
            bar.rectTransform.anchorMin = from;
            bar.rectTransform.anchorMax = to;
            bar.rectTransform.sizeDelta = horizontal ? new Vector2(0f, thickness) : new Vector2(thickness, 0f);
            bar.rectTransform.anchoredPosition = Vector2.zero;
        }

        // Black square with a soft-edged transparent round lens (generated once, 1024 px).
        private static Sprite GetScopeMaskSprite()
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ScopeMaskPath);
            if (sprite != null) return sprite;
            if (System.IO.File.Exists(ScopeMaskPath)) return ImportScopeMaskSprite();
            const int size = 1024;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = r < 0.80f ? 0f
                        : r < 0.955f ? Mathf.SmoothStep(0f, 0.6f, (r - 0.80f) / 0.155f)
                        : r < 0.975f ? Mathf.Lerp(0.6f, 1f, (r - 0.955f) / 0.02f)
                        : 1f;
                    pixels[y * size + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Art/UI")) AssetDatabase.CreateFolder("Assets/_Project/Art", "UI");
            System.IO.File.WriteAllBytes(ScopeMaskPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(ScopeMaskPath);
            return ImportScopeMaskSprite();
        }

        // Single sprite (the project's default sprite mode is Multiple, which yields no sprite for a plain texture).
        private static Sprite ImportScopeMaskSprite()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(ScopeMaskPath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ScopeMaskPath);
            if (sprite == null) Debug.LogError("[GunShopCitySetup] Could not import the sniper scope mask sprite at " + ScopeMaskPath);
            return sprite;
        }

        // ---------------------------------------------------------------- range HUD

        private static void BuildRangeHud(Transform uiRoot)
        {
            var root = new GameObject("RangeHud", typeof(RectTransform));
            root.transform.SetParent(uiRoot, false);
            Stretch((RectTransform)root.transform);

            Image running = NewImage("Running", root.transform, panelSprite, new Color(0, 0, 0, 0.65f));
            Place(running.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(620, 80));
            running.rectTransform.pivot = new Vector2(0.5f, 1);
            Text timer = NewText("Timer", running.transform, "", 36, TextAnchor.MiddleLeft, Color.white);
            Place(timer.rectTransform, new Vector2(0, 0), new Vector2(0.5f, 1), new Vector2(30, 0), Vector2.zero);
            timer.rectTransform.pivot = new Vector2(0, 0.5f);
            Text score = NewText("Score", running.transform, "", 36, TextAnchor.MiddleRight, new Color(1f, 0.85f, 0.35f));
            Place(score.rectTransform, new Vector2(0.5f, 0), new Vector2(1, 1), new Vector2(-30, 0), Vector2.zero);
            score.rectTransform.pivot = new Vector2(1, 0.5f);

            Button quit = NewButton("Quit", running.transform, "QUIT", 28, Accent);
            Place((RectTransform)quit.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(16, 0), new Vector2(150, 70));
            ((RectTransform)quit.transform).pivot = new Vector2(0, 0.5f);

            Text countdown = NewText("Countdown", root.transform, "", 170, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.35f));
            Place(countdown.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(600, 260));
            countdown.gameObject.AddComponent<Outline>().effectColor = Color.black;

            Image result = NewImage("Result", root.transform, panelSprite, new Color(0.04f, 0.04f, 0.06f, 0.9f));
            Place(result.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 60), new Vector2(700, 400));
            Text resultTitle = NewText("Title", result.transform, "", 64, TextAnchor.UpperCenter, new Color(1f, 0.8f, 0.2f));
            Place(resultTitle.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -30), new Vector2(0, 90));
            resultTitle.rectTransform.pivot = new Vector2(0.5f, 1);
            resultTitle.fontStyle = FontStyle.Bold;
            Text resultBody = NewText("Body", result.transform, "", 34, TextAnchor.UpperCenter, Color.white);
            Place(resultBody.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, -60), new Vector2(-60, -150));
            resultBody.lineSpacing = 1.15f;

            var view = root.AddComponent<RangeHudView>();
            var so = new SerializedObject(view);
            so.FindProperty("runningPanel").objectReferenceValue = running.gameObject;
            so.FindProperty("timerText").objectReferenceValue = timer;
            so.FindProperty("scoreText").objectReferenceValue = score;
            so.FindProperty("countdownText").objectReferenceValue = countdown;
            so.FindProperty("quitButton").objectReferenceValue = quit;
            so.FindProperty("resultPanel").objectReferenceValue = result.gameObject;
            so.FindProperty("resultTitle").objectReferenceValue = resultTitle;
            so.FindProperty("resultBody").objectReferenceValue = resultBody;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- helpers

        private static T GetOrAddManager<T>(GameObject managerRoot, string name) where T : Component
        {
            Transform t = managerRoot.transform.Find(name);
            GameObject go = t != null ? t.gameObject : new GameObject(name);
            go.transform.SetParent(managerRoot.transform, false);
            T component = go.GetComponent<T>();
            return component != null ? component : go.AddComponent<T>();
        }

        private static Light FindSun(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var controller = root.GetComponentInChildren<CityDayNightController>(true);
                if (controller != null && controller.sun != null) return controller.sun;
            }
            return null;
        }

        private static GameObject FindDayNightControls(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var controller = root.GetComponentInChildren<CityDayNightController>(true);
                if (controller != null && controller.controls != null) return controller.controls;
            }
            return null;
        }

        private static AudioClip FindClip(params string[] names)
        {
            foreach (string n in names)
                foreach (string guid in AssetDatabase.FindAssets(n + " t:AudioClip"))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (path.Contains("Invector") || path.Contains("_Project") || path.Contains("RealisticCarController")) return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                }
            return null;
        }

        private static GameObject FindRoot(UnityEngine.SceneManagement.Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects()) if (root.name == name) return root;
            return null;
        }

        private static void Remove(Transform root, string path)
        {
            Transform t = root.Find(path);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }

        private static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static Image NewImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        internal static Text NewText(string name, Transform parent, string text, int size, TextAnchor anchor, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = text;
            t.fontSize = size;
            t.alignment = anchor;
            t.color = color;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private static Button NewButton(string name, Transform parent, string label, int size, Color color)
        {
            Image image = NewImage(name, parent, panelSprite, color);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            colors.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            button.colors = colors;
            Text text = NewText("Label", image.transform, label, size, TextAnchor.MiddleCenter, Color.white);
            Stretch(text.rectTransform);
            text.fontStyle = FontStyle.Bold;
            return button;
        }

        internal static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
