using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenworldCrime.Racing;
using OpenworldCrime.Shops;
using OpenworldCrime.Story.Missions;
using OpenworldCrime.UI;
using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace OpenworldCrime.EditorTools.Story
{
    /// <summary>
    /// Builds everything Chapter 5 "The Showroom" needs (menu Tools > OpenworldCrime > Story > Build Chapter 5 Mission (The Showroom);
    /// re-runnable, overwrites its own assets only). Needs the Chapter 2 and 4 builds (mission NPCs, markers, HUD, Emelio).
    /// Reads the open gameplay scene for the race start; nothing in the scene is changed or saved.
    /// - the four showroom-only cars (N20, N11, N14, N19): display copies (renderers and paint only) for the showroom's bays, and
    ///   taken out of the traffic, prewarmed and race-opponent pools of Resources/NewCarModelSet so they never drive or park
    ///   in the city;
    /// - the showroom catalog (which bay sells which drivable car) and the dealer (BUY button) in Resources/Shops;
    /// - the drive-in paint shop (Resources/Shops/PaintSprayShop: bay marker, sign, map blip, mist, hiss, colour panel);
    /// - data Assets/_Project/Data/Story/Missions/Chapter5_ShowroomRace.asset and Resources/Story/ShowroomRaceMission.prefab,
    ///   which StoryFinaleAddons puts under ///Manager/// at run time.
    /// </summary>
    public static class ShowroomRaceMissionBuilder
    {
        private const string ArtFolder = "Assets/_Project/Art/Shops";
        private const string AudioFolder = "Assets/_Project/Audio/Shops";
        private const string MaterialFolder = "Assets/_Project/Materials/Shops";
        private const string PrefabFolder = "Assets/_Project/Prefabs/Shops";
        private const string DisplayFolder = PrefabFolder + "/Display";
        private const string ResourcesShops = "Assets/_Project/Resources/Shops";
        private const string DataFolder = "Assets/_Project/Data/Story/Missions";
        private const string DataPath = DataFolder + "/Chapter5_ShowroomRace.asset";
        private const string CatalogPath = "Assets/_Project/Data/Shops/ShowroomCatalog.asset";
        private const string MissionPrefabPath = "Assets/_Project/Resources/" + ShowroomRaceMission.ResourcePath + ".prefab";
        private const string DealerPrefabPath = "Assets/_Project/Resources/" + ShowroomDealer.PrefabResource + ".prefab";
        private const string PaintShopPrefabPath = "Assets/_Project/Resources/" + PaintSprayShop.PrefabResource + ".prefab";
        private const string StoryPrefabs = "Assets/_Project/Prefabs/Story/Missions";
        private const string HudPath = StoryPrefabs + "/MissionHud.prefab";
        private const string ObjectiveMarkerPath = StoryPrefabs + "/MissionMarker_Objective.prefab";
        private const string MeetingMarkerPath = StoryPrefabs + "/MissionMarker_RoyalAces.prefab";
        private const string EmelioPath = StoryPrefabs + "/MissionNpc_Emelio.prefab";
        private const string Chapter4DataPath = DataFolder + "/Chapter4_Delivery.asset";
        private const string NewModels = "Assets/_Project/Prefabs/Vehicles/Drivable/NewModels/";
        private const string OldDrivables = "Assets/_Project/Prefabs/Vehicles/Drivable/";
        private const string CarModelSetPath = "Assets/_Project/Resources/NewCarModelSet.asset";
        private const string RaceStartName = "Race Start - Downtown Dash";

        private static readonly Color Magenta = new Color(0.95f, 0.25f, 0.65f, 1f);
        private static readonly Color PanelDark = new Color(0.06f, 0.06f, 0.08f, 0.92f);

        // The drive-in bay in front of the blue garage by the Wolf club (forecourt off the east-west road), the car facing the shutter.
        private static readonly Vector3 PaintBay = new Vector3(596f, 27.7f, -318f);
        private const float PaintBayYaw = 180f;
        private static readonly Vector3 ShowroomDoor = new Vector3(745f, 28.9f, -423f);

        /// <summary>The showroom-only cars (never in traffic, parked or racing): file name in NewModels, the bay they take.</summary>
        private struct Exclusive
        {
            public string model, bay, name, carClass, drive, colour;
            public int price;
            public float top, zeroTo, speed, accel, handling, braking;
        }

        private static readonly Exclusive[] Exclusives =
        {
            new Exclusive { model = "Drivable_N20_Hyper", bay = "Talenter (Display)", name = "Aurex Phantom", carClass = "Hyper", drive = "AWD", colour = "Black",
                price = 1250000, top = 405f, zeroTo = 2.4f, speed = 98f, accel = 96f, handling = 84f, braking = 88f },
            new Exclusive { model = "Drivable_N11_Hyper", bay = "WMB (Display)", name = "Strada Furia", carClass = "Hyper", drive = "RWD", colour = "RaceRed",
                price = 890000, top = 390f, zeroTo = 2.6f, speed = 95f, accel = 93f, handling = 86f, braking = 85f },
            new Exclusive { model = "Drivable_N14_Hyper", bay = "Khodge2 (Display)", name = "Kaizen Raiden", carClass = "Hyper", drive = "AWD", colour = "ElectricBlue",
                price = 760000, top = 375f, zeroTo = 2.7f, speed = 92f, accel = 94f, handling = 88f, braking = 86f },
            new Exclusive { model = "Drivable_N19_Supercar", bay = "Car3 (Display)", name = "Velluto SR", carClass = "Super", drive = "RWD", colour = "Yellow",
                price = 420000, top = 340f, zeroTo = 3.0f, speed = 88f, accel = 87f, handling = 90f, braking = 84f },
        };

        /// <summary>The bays that keep their own model and card, and the drivable car each sells.</summary>
        private static readonly string[,] KeptBays =
        {
            { "GWagon (Display)", "Drivable_GWagon" },
            { "LandSover (Display)", "Drivable_LandSover" },
            { "Car1 (Display)", "Drivable_Car1" },
        };

        [MenuItem("Tools/OpenworldCrime/Story/Build Chapter 5 Mission (The Showroom)")]
        public static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            var log = new StringBuilder("[ShowroomRaceMissionBuilder]\n");
            foreach (string folder in new[] { ArtFolder, AudioFolder, MaterialFolder, PrefabFolder, DisplayFolder, ResourcesShops, DataFolder, "Assets/_Project/Data/Shops", "Assets/_Project/Resources/Story" })
                ProceduralArt.EnsureFolder(folder);

            ShowroomCatalog catalog = Catalog(log);
            RemoveExclusivesFromCity(log);
            ShowroomBuyView buyView = BuyView(log);
            GameObject dealerRoot = new GameObject("ShowroomDealer");
            try
            {
                dealerRoot.AddComponent<ShowroomDealer>().EditorSetup(catalog, buyView);
                PrefabUtility.SaveAsPrefabAsset(dealerRoot, DealerPrefabPath);
                log.AppendLine("  " + DealerPrefabPath);
            }
            finally { Object.DestroyImmediate(dealerRoot); }

            PaintShopView paintView = PaintView(log);
            PaintShop(paintView, log);

            ShowroomRaceMissionData data = Data(catalog, log);
            var root = new GameObject("Showroom Race Mission");
            try
            {
                root.AddComponent<ShowroomRaceMission>().EditorSetup(data);
                PrefabUtility.SaveAsPrefabAsset(root, MissionPrefabPath);
                log.AppendLine("  " + MissionPrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        // ---------------------------------------------------------------- the showroom's cars

        private static ShowroomCatalog Catalog(StringBuilder log)
        {
            var entries = new List<ShowroomCatalog.Entry>();
            foreach (Exclusive x in Exclusives)
            {
                var drivable = AssetDatabase.LoadAssetAtPath<GameObject>(NewModels + x.model + ".prefab");
                if (drivable == null) { log.AppendLine("  missing " + x.model); continue; }
                entries.Add(new ShowroomCatalog.Entry
                {
                    bayName = x.bay, displayName = x.name, carClass = x.carClass, drive = x.drive, price = x.price,
                    topSpeed = x.top, zeroToHundred = x.zeroTo, speedRating = x.speed, acceleration = x.accel, handling = x.handling, braking = x.braking,
                    drivablePrefab = drivable, displayPrefab = DisplayCopy(drivable, log), colourIndex = PaintIndex(drivable, x.colour), exclusive = true,
                });
            }
            for (int i = 0; i < KeptBays.GetLength(0); i++)
            {
                var drivable = AssetDatabase.LoadAssetAtPath<GameObject>(OldDrivables + KeptBays[i, 1] + ".prefab");
                if (drivable == null) { log.AppendLine("  missing " + KeptBays[i, 1]); continue; }
                entries.Add(new ShowroomCatalog.Entry { bayName = KeptBays[i, 0], displayName = KeptBays[i, 1].Replace("Drivable_", ""), drivablePrefab = drivable, colourIndex = -1 });
            }
            var catalog = AssetDatabase.LoadAssetAtPath<ShowroomCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ShowroomCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.EditorSetup(entries.ToArray());
            EditorUtility.SetDirty(catalog);
            log.AppendLine($"  {CatalogPath}: {entries.Count} cars, {Exclusives.Length} showroom-only");
            return catalog;
        }

        // A turntable copy of a drivable car: its renderers and its paint, nothing that drives, collides or sounds.
        private static GameObject DisplayCopy(GameObject drivable, StringBuilder log)
        {
            string path = DisplayFolder + "/Display_" + drivable.name.Replace("Drivable_", "") + ".prefab";
            GameObject copy = Object.Instantiate(drivable);
            try
            {
                copy.name = Path.GetFileNameWithoutExtension(path);
                copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                for (int pass = 0; pass < 6; pass++)
                {
                    bool removedAny = false;
                    foreach (Component c in copy.GetComponentsInChildren<Component>(true))
                    {
                        if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer || c is LODGroup || c is VehiclePaintVariants) continue;
                        if (!CanRemove(c)) continue;
                        Object.DestroyImmediate(c);
                        removedAny = true;
                    }
                    if (!removedAny) break;
                }
                foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
                {
                    // Off-by-default parts (wreck shells, brake glow) stay off.
                    r.shadowCastingMode = ShadowCastingMode.On;
                }
                var paint = copy.GetComponent<VehiclePaintVariants>();
                if (paint != null)
                {
                    var so = new SerializedObject(paint);
                    SerializedProperty pick = so.FindProperty("pickOnEnable");
                    if (pick != null) pick.boolValue = false;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                PrefabUtility.SaveAsPrefabAsset(copy, path);
                log.AppendLine("  " + path);
            }
            finally { Object.DestroyImmediate(copy); }
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        // Not while another component on the same object still needs it ([RequireComponent]); the next pass gets it.
        private static bool CanRemove(Component c)
        {
            foreach (Component other in c.GetComponents<Component>())
            {
                if (other == null || other == c) continue;
                foreach (object a in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    var req = (RequireComponent)a;
                    foreach (System.Type t in new[] { req.m_Type0, req.m_Type1, req.m_Type2 })
                        if (t != null && t.IsAssignableFrom(c.GetType())) return false;
                }
            }
            return true;
        }

        // The showroom-only cars never drive, park or race in the city.
        private static void RemoveExclusivesFromCity(StringBuilder log)
        {
            var set = AssetDatabase.LoadAssetAtPath<NewCarModelSet>(CarModelSetPath);
            if (set == null) { log.AppendLine("  missing " + CarModelSetPath); return; }
            int before = set.traffic.Length + set.prewarmed.Length + set.raceOpponents.Length;
            var traffic = new List<NewCarModelSet.TrafficCar>();
            foreach (var t in set.traffic) if (t.prefab == null || !IsExclusive(t.prefab.name)) traffic.Add(t);
            set.traffic = traffic.ToArray();
            set.prewarmed = Keep(set.prewarmed);
            set.raceOpponents = Keep(set.raceOpponents);
            var placed = new List<NewCarModelSet.PlacedReplacement>();
            foreach (var p in set.placed) if (p.newPrefab == null || !IsExclusive(p.newPrefab.name)) placed.Add(p);
            set.placed = placed.ToArray();
            EditorUtility.SetDirty(set);
            int after = set.traffic.Length + set.prewarmed.Length + set.raceOpponents.Length;
            log.AppendLine($"  {CarModelSetPath}: {before - after} showroom-only entries taken out of traffic / prewarmed / race opponents");
            foreach (string id in new[] { "introCar", "introMiaCar", "taxiServiceCar" })
            {
                var so = new SerializedObject(set);
                Object o = so.FindProperty(id) != null ? so.FindProperty(id).objectReferenceValue : null;
                if (o != null && IsExclusive(o.name)) log.AppendLine("  WARNING: " + id + " is a showroom-only car (" + o.name + ")");
            }
        }

        private static RCCVehicleAdapter[] Keep(RCCVehicleAdapter[] cars)
        {
            var kept = new List<RCCVehicleAdapter>();
            foreach (var c in cars) if (c == null || !IsExclusive(c.name)) kept.Add(c);
            return kept.ToArray();
        }

        // Traffic_N11_Hyper, Drivable_N11_Hyper, ... (the model code after the prefix).
        private static bool IsExclusive(string prefabName)
        {
            foreach (Exclusive x in Exclusives)
                if (prefabName.EndsWith(x.model.Replace("Drivable_", "_")) || prefabName == x.model) return true;
            return false;
        }

        private static int PaintIndex(GameObject car, string colour)
        {
            var paint = car != null ? car.GetComponent<VehiclePaintVariants>() : null;
            if (paint == null) return -1;
            SerializedProperty names = new SerializedObject(paint).FindProperty("colourNames");
            for (int i = 0; names != null && i < names.arraySize; i++)
                if (names.GetArrayElementAtIndex(i).stringValue == colour) return i;
            return -1;
        }

        // ---------------------------------------------------------------- UI

        private static GameObject Canvas(string name, int order)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return go;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Text Label(string name, Transform parent, Vector2 position, Vector2 size, int fontSize, TextAnchor align, string text)
        {
            RectTransform rect = Rect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, size);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = fontSize;
            label.fontStyle = FontStyle.Bold;
            label.alignment = align;
            label.color = Color.white;
            label.text = text;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(2f, -2f);
            return label;
        }

        private static Sprite IconSprite(string file, System.Func<float, float, float> glyph, Color disc)
        {
            string path = ArtFolder + "/" + file + ".png";
            ProceduralArt.Icon(path, glyph, disc);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static Sprite SoftBox()
        {
            string path = ArtFolder + "/PanelRound.png";
            ProceduralArt.SaveTexture(path, 64, 64, (u, v) =>
            {
                float dx = Mathf.Max(0f, Mathf.Abs(u - 0.5f) * 64f - 20f), dy = Mathf.Max(0f, Mathf.Abs(v - 0.5f) * 64f - 20f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(12f - d));
            }, sprite: true, maxSize: 64);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer != null && importer.spriteBorder != new Vector4(24f, 24f, 24f, 24f))
            {
                importer.spriteBorder = new Vector4(24f, 24f, 24f, 24f);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // The BUY button under the showroom's info card (right side): car icon, "BUY <car>", the price or who pays.
        private static ShowroomBuyView BuyView(StringBuilder log)
        {
            string path = PrefabFolder + "/ShowroomBuyView.prefab";
            GameObject root = Canvas("ShowroomBuyView", 40);
            try
            {
                Sprite box = SoftBox();
                RectTransform panel = Rect("Buy Button", root.transform, new Vector2(1f, 0.5f), new Vector2(1f, 1f), new Vector2(-40f, -258f), new Vector2(460f, 112f));
                var image = panel.gameObject.AddComponent<Image>();
                image.sprite = box;
                image.type = Image.Type.Sliced;
                image.color = Magenta;
                var button = panel.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                RectTransform iconRect = Rect("Icon", panel, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(84f, 84f));
                var icon = iconRect.gameObject.AddComponent<Image>();
                icon.sprite = IconSprite("Icon_BuyCar", CarGlyph, new Color(0.1f, 0.1f, 0.12f, 0.9f));
                icon.raycastTarget = false;
                Text title = Label("Title", panel, new Vector2(48f, 18f), new Vector2(330f, 40f), 30, TextAnchor.MiddleLeft, "BUY");
                Text price = Label("Price", panel, new Vector2(48f, -22f), new Vector2(330f, 34f), 24, TextAnchor.MiddleLeft, "$0");
                price.color = new Color(1f, 0.92f, 0.6f, 1f);
                root.AddComponent<ShowroomBuyView>().EditorSetup(panel.gameObject, button, image, title, price);
                panel.gameObject.SetActive(false);
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                log.AppendLine("  " + path);
                return prefab.GetComponent<ShowroomBuyView>();
            }
            finally { Object.DestroyImmediate(root); }
        }

        // The colour panel (bottom middle): one round swatch per paint colour, the current one ringed, and a close button.
        private static PaintShopView PaintView(StringBuilder log)
        {
            string path = PrefabFolder + "/PaintShopView.prefab";
            GameObject root = Canvas("PaintShopView", 40);
            try
            {
                Sprite box = SoftBox();
                RectTransform panel = Rect("Panel", root.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(760f, 440f));
                var background = panel.gameObject.AddComponent<Image>();
                background.sprite = box;
                background.type = Image.Type.Sliced;
                background.color = PanelDark;
                Text title = Label("Title", panel, new Vector2(0f, 180f), new Vector2(600f, 50f), 36, TextAnchor.MiddleCenter, "PAINT & SPRAY");
                title.color = Magenta;
                Text price = Label("Price", panel, new Vector2(-170f, 136f), new Vector2(300f, 34f), 24, TextAnchor.MiddleLeft, "$500 A COAT");
                Text current = Label("Colour", panel, new Vector2(170f, 136f), new Vector2(300f, 34f), 24, TextAnchor.MiddleRight, "NOW:");
                RectTransform area = Rect("Swatches", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -34f), new Vector2(660f, 280f));

                Sprite dot = IconSprite("Swatch", (x, y) => 0f, Color.white);
                RectTransform swatchRect = Rect("Swatch", area, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(78f, 78f));
                var swatchImage = swatchRect.gameObject.AddComponent<Image>();
                swatchImage.sprite = dot;
                var swatch = swatchRect.gameObject.AddComponent<Button>();
                swatch.targetGraphic = swatchImage;
                RectTransform ring = Rect("Current", swatchRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(96f, 96f));
                var ringImage = ring.gameObject.AddComponent<Image>();
                ringImage.sprite = RingSprite();
                ringImage.color = new Color(1f, 0.86f, 0.3f, 1f);
                ringImage.raycastTarget = false;
                ring.gameObject.SetActive(false);

                RectTransform closeRect = Rect("Close", panel, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-30f, -30f), new Vector2(76f, 76f));
                var closeImage = closeRect.gameObject.AddComponent<Image>();
                closeImage.sprite = IconSprite("Icon_Close", CrossGlyph, new Color(0.55f, 0.1f, 0.12f, 0.95f));
                var close = closeRect.gameObject.AddComponent<Button>();
                close.targetGraphic = closeImage;

                root.AddComponent<PaintShopView>().EditorSetup(panel.gameObject, background, title, price, current, close, swatch, area);
                panel.gameObject.SetActive(false);
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                log.AppendLine("  " + path);
                return prefab.GetComponent<PaintShopView>();
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static Sprite RingSprite()
        {
            string path = ArtFolder + "/SwatchRing.png";
            ProceduralArt.SaveTexture(path, 128, 128, (u, v) =>
            {
                float x = u * 2f - 1f, y = v * 2f - 1f;
                float r = Mathf.Sqrt(x * x + y * y);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(1f - Mathf.Abs(r - 0.9f) / 0.07f));
            }, sprite: true, maxSize: 128);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // ---------------------------------------------------------------- the paint shop

        private static void PaintShop(PaintShopView view, StringBuilder log)
        {
            Sprite blipIcon = PackageDropMissionBuilder.Glyph("Blip_PaintShop", SprayGlyph);
            GameObject marker = PackageDropMissionBuilder.Marker("ShopMarker_PaintSpray", blipIcon, 30f, 1.6f, Magenta, "M_PaintSpray_", log);
            var root = new GameObject("Paint & Spray");
            try
            {
                root.transform.SetPositionAndRotation(PaintBay, Quaternion.Euler(0f, PaintBayYaw, 0f));
                var open = new GameObject("Open");
                open.transform.SetParent(root.transform, false);
                if (marker != null)
                {
                    var m = (GameObject)PrefabUtility.InstantiatePrefab(marker);
                    m.transform.SetParent(open.transform, false);
                    m.name = "Bay Marker";
                }
                Sign(open.transform);

                // The mist the spray leaves (one burst per coat).
                var mistGo = new GameObject("Spray Mist");
                mistGo.transform.SetParent(root.transform, false);
                mistGo.transform.localPosition = new Vector3(0f, 1.2f, 0f);
                var mist = mistGo.AddComponent<ParticleSystem>();
                mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = mist.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 1.2f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.6f, 0.85f, 0.35f), new Color(0.85f, 0.85f, 0.95f, 0.3f));
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 40;
                var emission = mist.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 22), new ParticleSystem.Burst(0.5f, 12) });
                var shape = mist.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(3f, 1f, 5f);
                var colour = mist.colorOverLifetime;
                colour.enabled = true;
                var fade = new Gradient();
                fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
                colour.color = fade;
                var psRenderer = mistGo.GetComponent<ParticleSystemRenderer>();
                Texture2D soft = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtFolder + "/MistDot.png") ?? ProceduralArt.SoftDot(ArtFolder + "/MistDot.png");
                psRenderer.sharedMaterial = ProceduralArt.Particle(MaterialFolder + "/M_PaintMist.mat", Color.white, soft, false);
                psRenderer.shadowCastingMode = ShadowCastingMode.Off;

                var audioGo = new GameObject("Spray Audio");
                audioGo.transform.SetParent(root.transform, false);
                var audio = audioGo.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                audio.clip = Hiss(AudioFolder + "/PaintSprayHiss.wav");
                audio.spatialBlend = 0.6f;
                audio.volume = 0.7f;

                root.AddComponent<PaintSprayShop>().EditorSetup(open, mist, audio, view);
                PrefabUtility.SaveAsPrefabAsset(root, PaintShopPrefabPath);
                log.AppendLine("  " + PaintShopPrefabPath + " at " + PaintBay);
            }
            finally { Object.DestroyImmediate(root); }
        }

        // "PAINT & SPRAY" board over the shutter (the garage wall 6.5 m behind the bay), readable from the forecourt.
        private static void Sign(Transform parent)
        {
            var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Sign Board";
            Object.DestroyImmediate(board.GetComponent<Collider>());
            board.transform.SetParent(parent, false);
            // Local space: the car faces the shutter (local +z), so the wall is ahead.
            board.transform.localPosition = new Vector3(0f, 4.6f, 6.2f);
            board.transform.localScale = new Vector3(6.4f, 1.3f, 0.12f);
            var mr = board.GetComponent<MeshRenderer>();
            mr.sharedMaterial = ProceduralArt.Lit(MaterialFolder + "/M_PaintSign.mat", new Color(0.08f, 0.08f, 0.1f, 1f), null, 0.5f);
            mr.shadowCastingMode = ShadowCastingMode.Off;

            var textGo = new GameObject("Sign Text");
            textGo.transform.SetParent(parent, false);
            textGo.transform.localPosition = new Vector3(0f, 4.6f, 6.12f);
            // TextMesh reads along its local +x seen from -z: turned to face back towards the bay.
            textGo.transform.localRotation = Quaternion.identity;
            var text = textGo.AddComponent<TextMesh>();
            text.text = "PAINT & SPRAY";
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 96;
            text.characterSize = 0.075f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontStyle = FontStyle.Bold;
            text.color = Magenta;
            textGo.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
        }

        // A soft hiss (filtered noise, rise and fall), saved as a 16-bit mono WAV asset.
        private static AudioClip Hiss(string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (existing != null) return existing;
            const int rate = 22050;
            int samples = (int)(rate * 1.6f);
            var rng = new System.Random(5);
            var data = new short[samples];
            float low = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float env = Mathf.Clamp01(t / 0.08f) * Mathf.Clamp01((1f - t) / 0.25f);
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                low = Mathf.Lerp(low, n, 0.35f);
                data[i] = (short)(Mathf.Clamp(n - low * 0.6f, -1f, 1f) * env * 0.5f * short.MaxValue);
            }
            string full = Path.Combine(Directory.GetParent(Application.dataPath).FullName, path);
            using (var w = new BinaryWriter(File.Create(full)))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + samples * 2);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(rate);
                w.Write(rate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(samples * 2);
                foreach (short s in data) w.Write(s);
            }
            AssetDatabase.ImportAsset(path);
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        // ---------------------------------------------------------------- data

        private static ShowroomRaceMissionData Data(ShowroomCatalog catalog, StringBuilder log)
        {
            var data = AssetDatabase.LoadAssetAtPath<ShowroomRaceMissionData>(DataPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<ShowroomRaceMissionData>();
                AssetDatabase.CreateAsset(data, DataPath);
            }
            data.emelioPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(EmelioPath);
            data.dexPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin4"));
            data.ruizPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin1"));
            data.rivalPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin2"));
            data.meetingMarkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MeetingMarkerPath);
            data.objectiveMarkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ObjectiveMarkerPath);
            data.hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPath);
            data.catalog = catalog;
            if (data.emelioPrefab == null) log.AppendLine("  missing " + EmelioPath + " (build Chapter 4 first)");
            data.reward = 15000;

            data.callerName = "DON EMELIO";
            data.callLines = new[]
            {
                L("EMELIO", "Jason. The ledgers reached the right hands. You did well."),
                L("JASON", "You said you'd find the rat."),
                L("EMELIO", "I'm looking. Tonight, I want to give you something. Royal Aces."),
            };
            data.notificationCaller = "RUIZ";
            data.notificationText = "The Don is at the Royal Aces. He has a present for you.";

            // The meeting at the Royal Aces, where Chapter 4's was.
            var ch4 = AssetDatabase.LoadAssetAtPath<DeliveryMissionData>(Chapter4DataPath);
            if (ch4 != null)
            {
                data.emelioPosition = ch4.emelioPosition; data.emelioYaw = ch4.emelioYaw;
                data.dexPosition = ch4.dexPosition; data.dexYaw = ch4.dexYaw;
                data.ruizPosition = ch4.ruizPosition; data.ruizYaw = ch4.ruizYaw;
                data.jasonStandPosition = ch4.jasonStandPosition;
                data.establishingCamera = ch4.establishingCamera;
                data.establishingLookAt = ch4.establishingLookAt;
            }
            else
            {
                log.AppendLine("  missing " + Chapter4DataPath + ": meeting at the measured defaults");
                data.emelioPosition = new Vector3(753.4f, 27.74f, 167.6f);
                data.dexPosition = new Vector3(754.0f, 27.74f, 169.8f);
                data.ruizPosition = new Vector3(751.4f, 27.74f, 160.4f);
                data.jasonStandPosition = new Vector3(753.8f, 27.74f, 164.0f);
                data.emelioYaw = Yaw(data.emelioPosition, data.jasonStandPosition);
                data.dexYaw = Yaw(data.dexPosition, data.jasonStandPosition);
                data.ruizYaw = Yaw(data.ruizPosition, data.jasonStandPosition);
                data.establishingCamera = new Vector3(742.6f, 29.9f, 157.4f);
                data.establishingLookAt = new Vector3(752.4f, 28.8f, 167.4f);
            }
            data.meetingLines = new[]
            {
                L("EMELIO", "A man who drives for me can't drive a stolen car."),
                L("EMELIO", "There's a showroom on the south side. Pick anything you like. It's paid."),
                L("JASON", "Anything?"),
                L("DEX", "Pick something slow. Makes it easier when you lose."),
                L("EMELIO", "Then get it painted. My drivers don't look like taxis."),
                L("EMELIO", "Tonight there's a race. My money is on you."),
                L("DEX", "And mine's on the other guy."),
                L("EMELIO", "Win, Jason. I don't like losing money."),
            };

            data.showroomDoor = ShowroomDoor;
            data.sponsorName = "THE DON";
            data.boughtLines = new[]
            {
                L("RUIZ", "Nice. The Don's paint shop is by the Wolf club. Tell them he sent you."),
            };
            data.paintShopPosition = PaintBay;
            data.paintedLines = new[]
            {
                L("DEX", "Pretty. The race is downtown. Try not to scratch it."),
            };

            // The race: Downtown Dash, from its start line in the open scene.
            data.raceId = "race_downtown_dash";
            RaceStartPoint start = FindRaceStart(data.raceId);
            Vector3 at = start != null ? start.Position : new Vector3(818.06f, 29.30f, -169.19f);
            float yaw = 0f;
            if (start != null && start.Race != null && start.Race.GridYaws != null && start.Race.GridYaws.Length > 0) yaw = start.Race.GridYaws[0];
            if (start == null) log.AppendLine("  '" + RaceStartName + "' not in the open scene (is the gameplay scene open?): race start at the measured default");
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            Vector3 right = facing * Vector3.right, forward = facing * Vector3.forward;
            data.raceCarPosition = Ground(at);
            data.raceCarYaw = yaw;
            data.raceJasonPosition = Ground(at + right * 2.6f);
            data.raceDexPosition = Ground(at + right * 5.4f + forward * 1.6f);
            data.raceRivalPosition = Ground(at + right * 5.0f - forward * 1.4f);
            data.raceDexYaw = Yaw(data.raceDexPosition, data.raceJasonPosition);
            data.raceRivalYaw = Yaw(data.raceRivalPosition, data.raceJasonPosition);
            data.raceEstablishingCamera = data.raceCarPosition + forward * 11f + right * 7f + Vector3.up * 2.6f;
            data.raceEstablishingLookAt = data.raceCarPosition + right * 3f + Vector3.up * 1.2f;
            data.raceLines = new[]
            {
                L("VINNIE", "That's the Don's new boy? Nice paint."),
                L("DEX", "Don't get attached to it."),
                L("JASON", "You betting against your own boss, Dex?"),
                L("DEX", "I bet on what's smart."),
                L("VINNIE", "Ten grand says you're eating my smoke."),
                L("JASON", "Keep your money. You'll need it for a tow."),
            };

            data.bossCallerName = "DON EMELIO";
            data.passedCallLines = new[]
            {
                L("EMELIO", "First place. Dex just paid me ten thousand."),
                L("JASON", "Tell him I said thanks."),
                L("EMELIO", "Rest, Jason. Soon I'll need you for something big."),
            };
            data.passedText = "The Don is proud of you. Keep the car. - R";
            EditorUtility.SetDirty(data);
            log.AppendLine($"  {DataPath}: race start {data.raceCarPosition:F1} yaw {data.raceCarYaw:F0}");
            return data;
        }

        private static RaceStartPoint FindRaceStart(string raceId)
        {
            foreach (RaceStartPoint p in Object.FindObjectsByType<RaceStartPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (p.Race != null && p.Race.RaceId == raceId) return p;
            return null;
        }

        private static Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out RaycastHit hit, 12f, ~((1 << 2) | (1 << 19)), QueryTriggerInteraction.Ignore))
                return hit.point;
            return p;
        }

        private static MissionLine L(string speaker, string line) => new MissionLine { speaker = speaker, line = line };

        private static float Yaw(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return d.sqrMagnitude < 0.0001f ? 0f : Quaternion.LookRotation(d).eulerAngles.y;
        }

        // ---------------------------------------------------------------- glyphs (u, v in -1..1)

        // A car side-on: body, cabin, two wheels.
        private static float CarGlyph(float x, float y)
        {
            float body = Box(x, y + 0.05f, 0.62f, 0.14f);
            float cabin = Box(x + 0.05f, y - 0.16f, 0.32f, 0.12f);
            float w1 = Disc(x + 0.36f, y + 0.22f, 0.13f), w2 = Disc(x - 0.36f, y + 0.22f, 0.13f);
            return Mathf.Max(Mathf.Max(body, cabin), Mathf.Max(w1, w2));
        }

        // A spray can with a puff.
        private static float SprayGlyph(float x, float y)
        {
            float can = Box(x + 0.12f, y + 0.18f, 0.2f, 0.42f);
            float cap = Box(x + 0.12f, y - 0.32f, 0.1f, 0.08f);
            float puff = Mathf.Max(Disc(x - 0.32f, y - 0.42f, 0.09f), Mathf.Max(Disc(x - 0.5f, y - 0.26f, 0.07f), Disc(x - 0.5f, y - 0.56f, 0.07f)));
            return Mathf.Max(Mathf.Max(can, cap), puff);
        }

        private static float CrossGlyph(float x, float y) =>
            Mathf.Max(ProceduralArt.Segment(x, y, new Vector2(-0.38f, -0.38f), new Vector2(0.38f, 0.38f), 0.1f),
                      ProceduralArt.Segment(x, y, new Vector2(-0.38f, 0.38f), new Vector2(0.38f, -0.38f), 0.1f));

        private static float Box(float x, float y, float hw, float hh) =>
            Mathf.Clamp01((hw - Mathf.Abs(x)) / 0.03f) * Mathf.Clamp01((hh - Mathf.Abs(y)) / 0.03f);

        private static float Disc(float x, float y, float r) => Mathf.Clamp01((r - Mathf.Sqrt(x * x + y * y)) / 0.03f);
    }
}
