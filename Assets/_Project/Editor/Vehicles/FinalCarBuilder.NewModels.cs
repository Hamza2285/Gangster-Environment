using System.Collections.Generic;
using System.Text;
using OpenworldCrime.Police;
using OpenworldCrime.UI;
using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// The imported car models in Assets/Fbx (Car01..Car20, left untouched) as game vehicles, through the same pipeline as the
    /// older cars (BuildDrivable / BuildTraffic / RigDrivable / RigTraffic / PedDriverBuilder):
    /// - each model is baked once into mesh assets (Assets/_Project/Meshes/Vehicles/NewModels/[id].asset): body merged by material
    ///   (readable, RCC dents it), the two front doors, the steering wheel, one wheel (tyre + rim) and the model's Distance meshes
    ///   (LOD1). The models ship with one wheel only: it is placed on all four corners, the rear axle found from the rear wheel arch.
    ///   Models whose steering wheel sits on the right get it moved to the left (the game's driver side) without mirroring the body,
    ///   so badges and liveries stay readable.
    /// - paint colour variants (copies of the model's paint material), lamps (VehicleLights on the atlas material), engine sound
    ///   groups (SUV / sports / saloon) and handling profiles per role;
    /// - the police model (Car08) as a traffic police car and a pursuit cruiser (PoliceCarUnit + crew), with red / blue light bar
    ///   panels cut from its atlas lenses; Car01 in yellow as the taxi.
    /// Prefabs: Assets/_Project/Prefabs/Vehicles/Drivable/NewModels, Traffic/NewModels, Police/PoliceCruiser_N08.
    /// Menu: Tools > OpenworldCrime > Vehicles > Build New Model Cars.
    /// </summary>
    public static partial class FinalCarBuilder
    {
        private const string NewDrivableFolder = DrivableFolder + "/NewModels";
        private const string NewTrafficFolder = TrafficFolder + "/NewModels";
        private const string NewMeshFolder = "Assets/_Project/Meshes/Vehicles/NewModels";
        private const string NewMaterialFolder = "Assets/_Project/Materials/Vehicles/NewModels";
        private const string NewCruiserPath = "Assets/_Project/Prefabs/Police/PoliceCruiser_N08.prefab";
        private const string OldCruiserPath = "Assets/_Project/Prefabs/Police/PoliceCruiser.prefab";
        private const string OldDrivableLampSource = DrivableFolder + "/Drivable_Car4.prefab";
        private const string DamageSettingsPath = "Assets/_Project/Data/Vehicles/VehicleDamageSettings.asset";
        private const string PaintSettingsPath = "Assets/_Project/Data/Vehicles/VehiclePaintSettings.asset";
        private const string RosterAssetPath = "Assets/_Project/Data/Vehicles/PedDriverRoster.asset";
        private const string EngineFolder = "Assets/_Project/Data/Vehicles/EngineSounds";
        private const float NewModelLod1Height = 0.12f;

        private enum NewRole { Saloon, Sports, SUV, Police, Taxi }

        /// <summary>How one imported model is turned into a car.</summary>
        private sealed class NewModelSpec
        {
            public string Fbx;              // under Assets/Fbx
            public NewRole Role;
            public float Length;            // body length in metres the model is scaled to
            public float Yaw;               // degrees the model is turned to face +Z
            public string DefaultColour;    // paint of the prefab itself (variants roll on top for traffic)
            public string[] DoorNames;      // door meshes when their names do not contain "door"
            public string SteeringName;     // steering wheel mesh when its name does not say so
            public (string node, string mirrorOf)[] Poses; // parts posed open in the model, closed as the mirror of their twin
            public float RearAxleZ = float.NaN; // override of the arch detection (car space, metres)
            public bool KeepWheel;          // the modelled wheel is in place even where the arch search disagrees
            public (string fbx, string node) RimDonor; // the model ships a bare tyre: this rim (of a model with the same tyre) goes in it
            public string EngineGroup => Role == NewRole.SUV ? "GroupSUV" : Role == NewRole.Sports ? "GroupSports" : "GroupSaloon";
        }

        private static CarDef NewCar(string fbx, string name, NewRole role, float length, string colour, int freq,
            float yaw = 0f, string[] doors = null, (string, string)[] poses = null, string steering = null, float rearZ = float.NaN, bool keepWheel = false,
            (string, string) rimDonor = default)
        {
            CarClass cls = role == NewRole.SUV ? CarClass.SUV : role == NewRole.Sports ? CarClass.Super : CarClass.Sedan;
            float mass = role == NewRole.SUV ? 2400f : role == NewRole.Sports ? 1650f : role == NewRole.Police ? 2000f : 1850f;
            float speed = role == NewRole.SUV ? 210f : role == NewRole.Sports ? 300f : role == NewRole.Police ? 240f : 230f;
            float torque = role == NewRole.SUV ? 540f : role == NewRole.Sports ? 720f : role == NewRole.Police ? 540f : 470f;
            float brake = role == NewRole.Sports ? 3500f : role == NewRole.SUV ? 3200f : 2900f;
            var drive = role == NewRole.Saloon || role == NewRole.Taxi ? RCC_CarControllerV3.WheelType.RWD : RCC_CarControllerV3.WheelType.AWD;
            return new CarDef(fbx, name, cls, mass, speed, torque, brake, drive, freq, 1f)
            {
                Spec = new NewModelSpec { Fbx = fbx, Role = role, Length = length, Yaw = yaw, DefaultColour = colour, DoorNames = doors, Poses = poses, SteeringName = steering, RearAxleZ = rearZ, KeepWheel = keepWheel, RimDonor = rimDonor }
            };
        }

        // Identified from renders (Captures/Fixes19/models). Lengths: the real car's length, so every model sits at the same scale.
        private static readonly CarDef[] NewCars =
        {
            NewCar("Car01/01_Optimized", "N01_Saloon",   NewRole.Saloon, 4.94f, "Silver", 3),
            NewCar("Car01/01_Optimized", "N01_Taxi",     NewRole.Taxi,   4.94f, "Yellow", 3),
            // Car02 has the "Speed Racer" tyre of Car01 / 03 / 04 / 05 but no rim in its FBX: Car01's rim, made for that tyre, goes in.
            NewCar("Car02/02",           "N02_GTRacer",  NewRole.Sports, 4.60f, "RaceRed", 1, rimDonor: ("Car01/01_Optimized", "Rim_Front_Left")),
            NewCar("Car03/03",           "N03_Roadster", NewRole.Saloon, 4.18f, "White", 2, rearZ: -1.30f),
            NewCar("Car04/04",           "N04_SUV",      NewRole.SUV,    4.97f, "Black", 3),
            NewCar("Car05/05",           "N05_GTRoadster", NewRole.Sports, 4.55f, "Gunmetal", 2),
            NewCar("Car07/07",           "N07_OffRoader", NewRole.SUV,   4.87f, "Black", 2,
                poses: new[] { ("Panel_Front_Left", "Panel_Front_Right") }),
            NewCar("Car08/08",           "N08_Police",   NewRole.Police, 5.15f, null, 3),
            NewCar("Car09/09",           "N09_Supercar", NewRole.Sports, 4.54f, "Orange", 1),
            NewCar("Car10/10",           "N10_Raptor",   NewRole.Sports, 4.52f, "Yellow", 1),
            NewCar("Car11/11",           "N11_Hyper",    NewRole.Sports, 4.98f, "Charcoal", 1),
            NewCar("Car12/12",           "N12_Hyper",    NewRole.Sports, 4.60f, "White", 1),
            NewCar("Car13/13",           "N13_Hyper",    NewRole.Sports, 4.50f, "NightBlue", 1, steering: "interior_001"),
            NewCar("Car14/14",           "N14_Hyper",    NewRole.Sports, 4.50f, "Silver", 1, doors: new[] { "d_lf", "d_rf" }),
            NewCar("Car15/15",           "N15_Hyper",    NewRole.Sports, 5.02f, "Gunmetal", 1, rearZ: -1.40f, keepWheel: true),
            NewCar("Car16/16",           "N16_Hyper",    NewRole.Sports, 4.98f, "MetallicPurple", 1, yaw: 30f),
            NewCar("Car17/17",           "N17_Convertible", NewRole.Saloon, 5.29f, "PearlWhite", 2, steering: "rr_interior_001"),
            NewCar("Car18/18",           "N18_Supercar", NewRole.Sports, 4.71f, "DeepRed", 1),
            NewCar("Car19/19",           "N19_Supercar", NewRole.Sports, 4.70f, "RaceRed", 1),
            NewCar("Car20/20",           "N20_Hyper",    NewRole.Sports, 4.54f, "ElectricBlue", 1),
        };

        private static readonly (string name, Color color, float weight)[] NewPalette =
        {
            ("Black", new Color(0.07f, 0.072f, 0.085f), 11f), ("White", new Color(0.9f, 0.91f, 0.92f), 10f),
            ("PearlWhite", new Color(0.95f, 0.93f, 0.88f), 6f), ("Silver", new Color(0.7f, 0.71f, 0.74f), 10f),
            ("Gunmetal", new Color(0.3f, 0.32f, 0.36f), 7f), ("Charcoal", new Color(0.17f, 0.17f, 0.2f), 5f),
            ("NightBlue", new Color(0.05f, 0.12f, 0.4f), 6f), ("ElectricBlue", new Color(0.03f, 0.3f, 0.9f), 4f),
            ("SkyBlue", new Color(0.26f, 0.6f, 0.95f), 3f), ("Teal", new Color(0f, 0.5f, 0.52f), 4f),
            ("DeepRed", new Color(0.62f, 0.03f, 0.06f), 5f), ("RaceRed", new Color(0.88f, 0.04f, 0.04f), 4f),
            ("Burgundy", new Color(0.4f, 0.02f, 0.09f), 4f), ("BritishGreen", new Color(0.03f, 0.32f, 0.15f), 3f),
            ("OliveGreen", new Color(0.3f, 0.36f, 0.12f), 2f), ("Yellow", new Color(1f, 0.76f, 0.02f), 3f),
            ("Orange", new Color(1f, 0.4f, 0.02f), 3f), ("Bronze", new Color(0.58f, 0.3f, 0.09f), 3f),
            ("Champagne", new Color(0.78f, 0.65f, 0.42f), 4f), ("Sand", new Color(0.82f, 0.71f, 0.5f), 2f),
            ("MetallicPurple", new Color(0.38f, 0.07f, 0.6f), 3f),
        };

        private static string NewDrivablePath(CarDef def) => $"{NewDrivableFolder}/Drivable_{def.Name}.prefab";
        private static string NewTrafficPath(CarDef def) => $"{NewTrafficFolder}/Traffic_{def.Name}.prefab";

        // ---------------------------------------------------------------------------------------------------------------
        // Build
        // ---------------------------------------------------------------------------------------------------------------
        [MenuItem("Tools/OpenworldCrime/Vehicles/Build New Model Cars")]
        public static void BuildNewModelsMenu() => Debug.Log(BuildNewModels());

        /// <summary>Builds every new-model car (or only the named ones).</summary>
        public static string BuildNewModels(string only = null)
        {
            EnsureFolder(NewDrivableFolder);
            EnsureFolder(NewTrafficFolder);
            EnsureFolder(NewMeshFolder);
            EnsureFolder(NewMaterialFolder);
            bakedModels.Clear();
            EnsureEngineGroups();
            EnsureSuperHandling();
            var settings = AssetDatabase.LoadAssetAtPath<VehicleDamageSettings>(DamageSettingsPath);
            var sb = new StringBuilder("[FinalCarBuilder] New models:\n");
            foreach (CarDef def in NewCars)
            {
                if (only != null && System.Array.IndexOf(only.Split(','), def.Name) < 0) continue;
                try
                {
                    string dPath = NewDrivablePath(def), tPath = NewTrafficPath(def);
                    string dLog = BuildDrivable(def, dPath);
                    string tLog = BuildTraffic(def, tPath, AssetDatabase.LoadAssetAtPath<RCCVehicleAdapter>(dPath));
                    RigDrivable(dPath, settings, null);
                    RigTraffic(tPath, dPath, settings, null);
                    FinishNewModel(def, dPath, false);
                    FinishNewModel(def, tPath, true);
                    PedDriverBuilder.RepatchPrefabs(def.Name);
                    string seatLog = FitNewModelDrivers(def, dPath, tPath); // the roster drivers on this model's own seat (feet, head)
                    sb.AppendLine($"  {def.Name}: {dLog} | {tLog} | {bakedModels[def.Spec.Fbx].Log}\n  {seatLog}");
                }
                catch (System.Exception e)
                {
                    sb.AppendLine($"  {def.Name}: FAILED {e.Message}\n{e.StackTrace}");
                }
            }
            if (only == null || only.Contains("N08_Police"))
            {
                try { sb.AppendLine("  " + BuildNewCruiser()); }
                catch (System.Exception e) { sb.AppendLine($"  Cruiser: FAILED {e.Message}\n{e.StackTrace}"); }
            }
            if (only == null)
            {
                try { sb.AppendLine("  " + BuildNewTaxiService()); }
                catch (System.Exception e) { sb.AppendLine($"  Taxi service: FAILED {e.Message}\n{e.StackTrace}"); }
                try { sb.AppendLine("  " + BuildModelSet()); }
                catch (System.Exception e) { sb.AppendLine($"  Model set: FAILED {e.Message}\n{e.StackTrace}"); }
            }
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        // ---------------------------------------------------------------------------------------------------------------
        // Taxi service car, model set (runtime bridge) and the scene swap
        // ---------------------------------------------------------------------------------------------------------------
        private const string NewTaxiServicePath = "Assets/_Project/Prefabs/Vehicles/Taxi_Service_N01.prefab";
        private const string OldTaxiServicePath = "Assets/_Project/Prefabs/Vehicles/Taxi_Service.prefab";
        private const string ModelSetPath = "Assets/_Project/Resources/NewCarModelSet.asset";
        private const string TaxiServiceDriver = "Ped_Man_33";

        // Older prefab -> new drivable car, for the placed scene cars (and the mapping table of the report). The taxi and the hospital
        // ambulance are not listed: they stay the older taxi and ambulance.
        private static readonly (string oldName, string newName)[] PlacedMap =
        {
            ("Drivable_Car4", "N01_Saloon"), ("Drivable_Talenter", "N03_Roadster"), ("Drivable_WMB", "N17_Convertible"),
            ("Drivable_Car5", "N04_SUV"), ("Drivable_GWagon", "N07_OffRoader"), ("Drivable_LandSover", "N04_SUV"),
            ("Drivable_Car1", "N05_GTRoadster"), ("Drivable_Car2", "N02_GTRacer"), ("Drivable_Car3", "N09_Supercar"),
            ("Drivable_Khodge2", "N10_Raptor"), ("Drivable_NewCar1", "N18_Supercar"), ("Drivable_NewCar3", "N13_Hyper"),
            ("Drivable_RCC_Jeep", "N07_OffRoader"),
        };

        /// <summary>Of each listed older model placed in the scene, every second instance gets its new counterpart (bridge).</summary>
        private const int PlacedEvery = 2;

        // The older cars, used together with the new models. Traffic frequencies as the gameplay scene's spawner had them; the
        // ambulance (not in the scene's list) joins at a low rate. The older traffic police car is left out: its PoliceLightBar has
        // no red / blue panels (NullReferenceException every frame) and it is not ours to fix; the N08 police car covers the role.
        private static readonly (string model, int frequency, bool race)[] OlderCars =
        {
            ("Car1", 2, true), ("Car2", 2, true), ("Car3", 1, true), ("Car4", 3, false), ("Car5", 2, false), ("GWagon", 2, false),
            ("Khodge2", 2, false), ("LandSover", 2, false), ("NewCar1", 2, true), ("NewCar3", 2, true), ("Talenter", 3, true),
            ("WMB", 3, false), ("Taxi", 3, false), ("Ambulance", 2, false),
        };

        /// <summary>The yellow N01 has no roof sign or livery: next to the older taxi it reads as a yellow saloon, so it is not used as a taxi.</summary>
        private static bool UsedInGame(CarDef def) => def.Spec.Role != NewRole.Taxi;

        private static RCCVehicleAdapter NewDrivable(string name) =>
            AssetDatabase.LoadAssetAtPath<RCCVehicleAdapter>($"{NewDrivableFolder}/Drivable_{name}.prefab");

        /// <summary>The TaxiService car (moved by its transform only): the yellow N01 model with a seated roster driver.</summary>
        private static string BuildNewTaxiService()
        {
            CarDef def = System.Array.Find(NewCars, d => d.Spec.Role == NewRole.Taxi);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(NewTrafficPath(def));
            var old = AssetDatabase.LoadAssetAtPath<GameObject>(OldTaxiServicePath);
            if (source == null) return "Taxi service: traffic taxi missing";
            var instance = (GameObject)Object.Instantiate(source);
            try
            {
                instance.name = "Taxi_Service_N01";
                Transform rt = instance.transform;
                foreach (string child in new[] { "BulletHitbox", "InteractionZone", "InteractionPoint", "EnterPoint", "StealPoint", "DrivableAnchor", "EngineAnchor", "HaloLight-Left", "HaloLight-Right", "BrakeLight1", "BrakeLight2", "CoG", "Center/Model/Colliders" })
                {
                    Transform t = rt.Find(child);
                    if (t != null) Object.DestroyImmediate(t.gameObject);
                }
                // Visual only: components nothing else requires go first, until only meshes and LOD groups are left.
                for (int sweep = 0; sweep < 8; sweep++)
                {
                    bool removed = false;
                    foreach (Component c in instance.GetComponentsInChildren<Component>(true))
                    {
                        if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer || c is LODGroup || IsRequired(c)) continue;
                        if (c is Rigidbody && c.GetComponentInChildren<Collider>(true) != null) continue;
                        Object.DestroyImmediate(c);
                        removed = true;
                    }
                    if (!removed) break;
                }
                // A taxi driver at the wheel (the old taxi service car had an empty seat visual): one roster civilian, fitted to
                // this model's seat like the traffic taxi's drivers.
                Transform seat = rt.Find("DriverSeat");
                Transform visual = seat != null ? seat.Find("DriverVisual") : null;
                var roster = AssetDatabase.LoadAssetAtPath<PedDriverRoster>(RosterAssetPath);
                var trafficAdapter = source.GetComponent<TrafficVehicleAdapter>();
                string driverNote = "no driver";
                if (visual != null && roster != null && trafficAdapter != null)
                {
                    int index = 0;
                    for (int i = 0; i < roster.Count; i++) if (roster.Get(i) != null && roster.Get(i).pedName == TaxiServiceDriver) index = i;
                    SerializedProperty fits = new SerializedObject(trafficAdapter).FindProperty("driverFits");
                    var fit = default(PedDriverRoster.SeatFit);
                    if (fits != null && index < fits.arraySize)
                    {
                        SerializedProperty f = fits.GetArrayElementAtIndex(index);
                        fit = new PedDriverRoster.SeatFit { drop = f.FindPropertyRelative("drop").floatValue, recline = f.FindPropertyRelative("recline").floatValue, legPose = f.FindPropertyRelative("legPose").intValue };
                    }
                    visual.gameObject.SetActive(true);
                    roster.ApplySeated(visual.gameObject, index, fit);
                    driverNote = $"driver {roster.Get(index).pedName} (leg pose {fit.legPose}, recline {fit.recline:F0}, drop {fit.drop:F2})";
                }
                PrefabUtility.SaveAsPrefabAsset(instance, NewTaxiServicePath);
                return $"Taxi service: {NewTaxiServicePath}, {driverNote}";
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [MenuItem("Tools/OpenworldCrime/Vehicles/Rebuild Car Model Set (older + new)")]
        public static void BuildModelSetMenu() { Debug.Log(BuildModelSet()); AssetDatabase.SaveAssets(); }

        private static string BuildModelSet()
        {
            EnsureFolder("Assets/_Project/Resources");
            var set = AssetDatabase.LoadAssetAtPath<NewCarModelSet>(ModelSetPath);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<NewCarModelSet>();
                AssetDatabase.CreateAsset(set, ModelSetPath);
            }
            var traffic = new List<NewCarModelSet.TrafficCar>();
            var drivable = new List<RCCVehicleAdapter>();
            var race = new List<RCCVehicleAdapter>();
            foreach (var (model, frequency, isRacer) in OlderCars)
            {
                var t = AssetDatabase.LoadAssetAtPath<GameObject>($"{TrafficFolder}/Traffic_{model}.prefab");
                if (t != null) traffic.Add(new NewCarModelSet.TrafficCar { prefab = t, frequency = frequency });
                var d = AssetDatabase.LoadAssetAtPath<RCCVehicleAdapter>($"{DrivableFolder}/Drivable_{model}.prefab");
                if (d == null) continue;
                drivable.Add(d);
                if (isRacer) race.Add(d);
            }
            foreach (CarDef def in NewCars)
            {
                if (!UsedInGame(def)) continue;
                var t = AssetDatabase.LoadAssetAtPath<GameObject>(NewTrafficPath(def));
                if (t != null) traffic.Add(new NewCarModelSet.TrafficCar { prefab = t, frequency = def.TrafficFrequency });
                RCCVehicleAdapter d = NewDrivable(def.Name);
                if (d == null || def.Spec.Role == NewRole.Police) continue;
                drivable.Add(d);
                if (def.Spec.Role == NewRole.Sports) race.Add(d);
            }
            set.traffic = traffic.ToArray();
            set.prewarmed = drivable.ToArray();
            set.raceOpponents = race.ToArray();
            set.introCar = NewDrivable("N02_GTRacer") != null ? NewDrivable("N02_GTRacer").gameObject : null;      // was Drivable_Car2
            set.introMiaCar = NewDrivable("N05_GTRoadster") != null ? NewDrivable("N05_GTRoadster").gameObject : null; // was Drivable_Car1
            set.policeCar = AssetDatabase.LoadAssetAtPath<PoliceCarUnit>(NewCruiserPath);
            set.taxiServiceCar = null;   // the scene's own taxi service car (the older taxi)
            var placed = new List<NewCarModelSet.PlacedReplacement>();
            foreach (var (oldName, newName) in PlacedMap)
                placed.Add(new NewCarModelSet.PlacedReplacement { oldPrefabName = oldName, newPrefab = NewDrivable(newName) });
            set.placed = placed.ToArray();
            set.placedEvery = PlacedEvery;
            EditorUtility.SetDirty(set);
            return $"Model set: {ModelSetPath} ({traffic.Count} traffic, {drivable.Count} drivable, {race.Count} race; older and new models)";
        }

        /// <summary>
        /// The permanent version of the bridge for the open scene: older drivable car instances replaced by the new prefabs (same
        /// parent, pose and sibling order) and the scene's car references set from the model set. Not saved here: save the scene
        /// afterwards. Run only on a scene whose owner agreed to the change.
        /// </summary>
        [MenuItem("Tools/OpenworldCrime/Vehicles/Swap Scene Cars To New Models (open scene, not saved)")]
        public static void SwapSceneCarsMenu() => Debug.Log(SwapSceneCars(false));

        public static string SwapSceneCars(bool dryRun)
        {
            var map = new Dictionary<string, RCCVehicleAdapter>();
            foreach (var (oldName, newName) in PlacedMap) map[oldName] = NewDrivable(newName);
            var sb = new StringBuilder(dryRun ? "[FinalCarBuilder] Scene cars to swap (dry run):\n" : "[FinalCarBuilder] Scene cars swapped:\n");
            // As the bridge does: of each listed model, every PlacedEvery-th instance ordered by position.
            var byModel = new Dictionary<string, List<RCCVehicleAdapter>>();
            foreach (RCCVehicleAdapter car in Object.FindObjectsByType<RCCVehicleAdapter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                // The prefab the instance was placed from (the drivable prefabs are variants, so the original source is the template).
                string sourceName = System.IO.Path.GetFileNameWithoutExtension(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(car.gameObject));
                if (string.IsNullOrEmpty(sourceName) || !map.TryGetValue(sourceName, out RCCVehicleAdapter mapped) || mapped == null) continue;
                if (!byModel.TryGetValue(sourceName, out List<RCCVehicleAdapter> list)) byModel[sourceName] = list = new List<RCCVehicleAdapter>();
                list.Add(car);
            }
            var chosen = new List<(RCCVehicleAdapter car, string sourceName)>();
            foreach (var pair in byModel)
            {
                pair.Value.Sort((a, b) =>
                {
                    int x = a.transform.position.x.CompareTo(b.transform.position.x);
                    return x != 0 ? x : a.transform.position.z.CompareTo(b.transform.position.z);
                });
                for (int i = PlacedEvery - 1; i < pair.Value.Count; i += PlacedEvery) chosen.Add((pair.Value[i], pair.Key));
            }
            foreach (var (car, sourceName) in chosen)
            {
                RCCVehicleAdapter prefab = map[sourceName];
                Transform old = car.transform;
                sb.AppendLine($"  {GetPath(old)}: {sourceName} -> {prefab.name} at {old.position:F1}");
                if (dryRun) continue;
                var replacement = (GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, old.parent);
                replacement.transform.SetPositionAndRotation(old.position, old.rotation);
                replacement.transform.SetSiblingIndex(old.GetSiblingIndex());
                replacement.SetActive(car.gameObject.activeSelf);
                Undo.RegisterCreatedObjectUndo(replacement, "Swap scene cars");
                Undo.DestroyObjectImmediate(car.gameObject);
            }
            return sb.ToString();
        }

        private static bool IsRequired(Component c)
        {
            foreach (Component other in c.GetComponents<Component>())
            {
                if (other == null || other == c) continue;
                foreach (RequireComponent req in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                    foreach (System.Type type in new[] { req.m_Type0, req.m_Type1, req.m_Type2 })
                        if (type != null && type.IsInstanceOfType(c)) return true;
            }
            return false;
        }

        private static string GetPath(Transform t) => t.parent == null ? t.name : GetPath(t.parent) + "/" + t.name;

        // Paint, lamps, police / taxi specifics on a built and rigged prefab.
        private static void FinishNewModel(CarDef def, string path, bool traffic)
        {
            NewModelSpec spec = def.Spec;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform rt = root.transform;
                Transform model = traffic ? rt.Find("Center/Model") : rt.Find("Model");
                var renderers = new List<Renderer>(model.GetComponentsInChildren<Renderer>(true));
                foreach (Transform holder in new[] { rt.Find("Wheel Models") }) if (holder != null) renderers.AddRange(holder.GetComponentsInChildren<Renderer>(true));

                // Paint: every slot of the model's paint material; the prefab shows its default colour.
                var paintSlots = new List<VehiclePaintVariants.Slot>();
                foreach (Renderer r in renderers)
                {
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i] != null && mats[i].name.EndsWith("_Paint")) paintSlots.Add(new VehiclePaintVariants.Slot { renderer = r, materialIndex = i });
                }
                var oldPaint = root.GetComponent<VehiclePaintVariants>();
                if (paintSlots.Count > 0 && spec.DefaultColour != null)
                {
                    Material source = paintSlots[0].renderer.sharedMaterials[paintSlots[0].materialIndex];
                    var variants = new List<Material>();
                    var names = new List<string>();
                    foreach (var c in NewPalette)
                    {
                        if (spec.Role == NewRole.Taxi && c.name != "Yellow") continue;
                        variants.Add(PaintVariant(source, c.name, c.color));
                        names.Add(c.name);
                    }
                    Material colour = PaintVariant(source, spec.DefaultColour, ColourOf(spec.DefaultColour));
                    foreach (var slot in paintSlots)
                    {
                        Material[] mats = slot.renderer.sharedMaterials;
                        mats[slot.materialIndex] = colour;
                        slot.renderer.sharedMaterials = mats;
                    }
                    var paint = oldPaint != null ? oldPaint : root.AddComponent<VehiclePaintVariants>();
                    paint.EditorSetup(paintSlots.ToArray(), variants.ToArray(), names.ToArray(),
                        AssetDatabase.LoadAssetAtPath<VehiclePaintSettings>(PaintSettingsPath), traffic && spec.Role != NewRole.Taxi);
                }
                else if (oldPaint != null) Object.DestroyImmediate(oldPaint);

                // Police: the atlas light bar is driven by panels, not by the shader's own pulse.
                if (spec.Role == NewRole.Police) CalmPoliceMaterials(renderers);

                WireNewLamps(root, renderers, traffic);
                if (spec.Role == NewRole.Police && traffic)
                {
                    AddLightBar(root, model);
                    // Officers drive it and it cannot be stolen, as the older police car.
                    var adapterSo = new SerializedObject(root.GetComponent<TrafficVehicleAdapter>());
                    adapterSo.FindProperty("stealable").boolValue = false;
                    adapterSo.FindProperty("policeDriver").boolValue = true;
                    adapterSo.ApplyModifiedPropertiesWithoutUndo();
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static Color ColourOf(string name)
        {
            foreach (var c in NewPalette) if (c.name == name) return c.color;
            return Color.gray;
        }

        private static Material PaintVariant(Material source, string colourName, Color color)
        {
            string path = $"{NewMaterialFolder}/Paint_{colourName}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(source) { name = "Paint_" + colourName };
                AssetDatabase.CreateAsset(material, path);
            }
            ConfigureNewModelPaint(material, colourName, color); // car paint: base coat, flake, clear coat (FinalCarBuilder.NewModelPaint)
            return material;
        }

        // ---------------------------------------------------------------------------------------------------------------
        // Lamps
        // ---------------------------------------------------------------------------------------------------------------
        private static void WireNewLamps(GameObject root, List<Renderer> renderers, bool traffic)
        {
            var lights = root.GetComponent<VehicleLights>();
            if (lights == null) lights = root.AddComponent<VehicleLights>();
            var so = new SerializedObject(lights);
            SerializedProperty slots = so.FindProperty("slots");
            slots.arraySize = 0;
            foreach (Renderer r in renderers)
            {
                // Lamps are in the atlas material's emission: the body (and its distance mesh) carries them.
                if (!r.name.StartsWith("Body")) continue;
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].name.Contains("_Details")) continue;
                    int n = slots.arraySize++;
                    SerializedProperty e = slots.GetArrayElementAtIndex(n);
                    e.FindPropertyRelative("renderer").objectReferenceValue = r;
                    e.FindPropertyRelative("materialIndex").intValue = i;
                    e.FindPropertyRelative("role").enumValueIndex = (int)VehicleLightRole.Combined;
                }
            }
            so.FindProperty("combinedShowsBrake").boolValue = !traffic;
            so.FindProperty("health").objectReferenceValue = root.GetComponent<VehicleHealth>();
            if (traffic)
            {
                so.FindProperty("trafficAI").objectReferenceValue = root.GetComponent<TSTrafficAI>();
            }
            else
            {
                so.FindProperty("rccController").objectReferenceValue = root.GetComponent<RCC_CarControllerV3>();
                so.FindProperty("drivableAdapter").objectReferenceValue = root.GetComponent<RCCVehicleAdapter>();
                Light spot = HeadlightSpot(root);
                SerializedProperty heads = so.FindProperty("realtimeHeadlights");
                heads.arraySize = 1;
                heads.GetArrayElementAtIndex(0).objectReferenceValue = spot;
            }
            // Any other real-time light (RCC's template lamps) stays off.
            SerializedProperty others = so.FindProperty("otherRealtimeLights");
            others.arraySize = 0;
            foreach (Light l in root.GetComponentsInChildren<Light>(true))
            {
                if (l.name == "HeadlightSpot" || l.GetComponentInParent<RCC_Exhaust>() != null) continue;
                int n = others.arraySize++;
                others.GetArrayElementAtIndex(n).objectReferenceValue = l;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            // Fake beams, road pool and lamp glow, with the lamp centres found from the atlas emission.
            HeadlightBeamBuilder.Attach(root);
        }

        // The real-time spot for the car the player drives, copied from an older drivable car's tuned one.
        private static Light HeadlightSpot(GameObject root)
        {
            Transform rt = root.transform;
            Transform t = rt.Find("HeadlightSpot");
            if (t == null) t = NewChild("HeadlightSpot", rt, root.layer);
            Light light = GetOrAdd<Light>(t.gameObject);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(OldDrivableLampSource);
            Transform sourceSpot = source != null ? source.transform.Find("HeadlightSpot") : null;
            if (sourceSpot != null)
            {
                EditorUtility.CopySerialized(sourceSpot.GetComponent<Light>(), light);
                var urp = sourceSpot.GetComponent("UniversalAdditionalLightData");
                if (urp != null)
                {
                    var target = t.GetComponent(urp.GetType());
                    if (target == null) target = t.gameObject.AddComponent(urp.GetType());
                    EditorUtility.CopySerialized(urp, target);
                }
            }
            else
            {
                light.type = LightType.Spot; light.intensity = 6f; light.range = 32f; light.spotAngle = 80f; light.innerSpotAngle = 45f;
                light.shadows = LightShadows.None; light.renderMode = LightRenderMode.ForcePixel;
            }
            light.enabled = false;
            Bounds body = BodyOf(rt).Lower;
            t.localPosition = new Vector3(0f, Mathf.Clamp(body.center.y + 0.15f, 0.55f, 1f), body.max.z + 0.05f);
            t.localRotation = Quaternion.Euler(4f, 0f, 0f);
            return light;
        }

        // ---------------------------------------------------------------------------------------------------------------
        // Police
        // ---------------------------------------------------------------------------------------------------------------
        private static void CalmPoliceMaterials(List<Renderer> renderers)
        {
            foreach (Renderer r in renderers)
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].IsKeywordEnabled("_POLICE_LIGHTBAR")) continue;
                    string path = $"{NewMaterialFolder}/{mats[i].name}_Calm.mat";
                    var calm = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (calm == null)
                    {
                        calm = new Material(mats[i]) { name = mats[i].name + "_Calm" };
                        AssetDatabase.CreateAsset(calm, path);
                    }
                    calm.CopyPropertiesFromMaterial(mats[i]);
                    calm.DisableKeyword("_POLICE_LIGHTBAR");
                    if (calm.HasProperty("_POLICE_LIGHTBAR")) calm.SetFloat("_POLICE_LIGHTBAR", 0f);
                    EditorUtility.SetDirty(calm);
                    mats[i] = calm;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        // Atlas lens rectangles of the police light bar (pixels of the 4096 x 2048 atlas, y from the top).
        private static readonly Rect[] LightBarLenses =
        {
            new Rect(2540f, 54f, 1496f, 112f), new Rect(2540f, 220f, 320f, 112f), new Rect(2920f, 220f, 320f, 112f)
        };

        private static bool InLens(Vector2 uv)
        {
            var p = new Vector2(uv.x * 4096f, (1f - uv.y) * 2048f);
            foreach (Rect r in LightBarLenses) if (r.Contains(p)) return true;
            return false;
        }

        // Red (left) and blue (right) glowing copies of the light bar lenses, switched by PoliceLightBar, with its two point lights.
        private static PoliceLightBar AddLightBar(GameObject root, Transform model)
        {
            Transform rt = root.transform;
            MeshFilter body = null;
            foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true)) if (mf.name == "Body") body = mf;
            if (body == null) throw new System.Exception("police body mesh not found");
            Mesh mesh = body.sharedMesh;
            Vector3[] v = mesh.vertices;
            Vector3[] nrm = mesh.normals;
            Vector2[] uv = mesh.uv;
            var red = new List<int>();
            var blue = new List<int>();
            float topY = float.NegativeInfinity;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int[] tris = mesh.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector2 c = (uv[tris[i]] + uv[tris[i + 1]] + uv[tris[i + 2]]) / 3f;
                    if (!InLens(c)) continue;
                    Vector3 p = (v[tris[i]] + v[tris[i + 1]] + v[tris[i + 2]]) / 3f;
                    // Only the roof bar (the atlas lenses may also be mapped on small lamps lower down).
                    if (p.y < 1.2f) continue;
                    topY = Mathf.Max(topY, p.y);
                    (p.x < 0f ? red : blue).AddRange(new[] { tris[i], tris[i + 1], tris[i + 2] });
                }
            }
            if (red.Count == 0 || blue.Count == 0) throw new System.Exception("light bar lenses not found in the police atlas UVs");

            Transform old = rt.Find("LightBar");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Transform bar = NewChild("LightBar", rt, root.layer);
            Renderer redPanel = LensPanel("RedPanel", bar, body.transform, mesh, v, nrm, red, LensMaterial("Red", new Color(1f, 0.08f, 0.06f)));
            Renderer bluePanel = LensPanel("BluePanel", bar, body.transform, mesh, v, nrm, blue, LensMaterial("Blue", new Color(0.1f, 0.3f, 1f)));

            var cruiser = AssetDatabase.LoadAssetAtPath<GameObject>(OldCruiserPath);
            Light[] sourceLights = cruiser != null ? cruiser.GetComponentsInChildren<Light>(true) : new Light[0];
            Light redLight = BarLight("RedLight", bar, new Vector3(-0.36f, topY + 0.1f, rt.InverseTransformPoint(redPanel.bounds.center).z), new Color(1f, 0.04f, 0.04f), sourceLights);
            Light blueLight = BarLight("BlueLight", bar, new Vector3(0.36f, topY + 0.1f, rt.InverseTransformPoint(bluePanel.bounds.center).z), new Color(0.1f, 0.3f, 1f), sourceLights);

            var lightBar = GetOrAdd<PoliceLightBar>(root);
            lightBar.redPanel = redPanel;
            lightBar.bluePanel = bluePanel;
            lightBar.redLight = redLight;
            lightBar.blueLight = blueLight;
            return lightBar;
        }

        private static Renderer LensPanel(string name, Transform parent, Transform meshSpace, Mesh source, Vector3[] v, Vector3[] n, List<int> tris, Material material)
        {
            var map = new Dictionary<int, int>();
            var verts = new List<Vector3>();
            var idx = new List<int>();
            foreach (int t in tris)
            {
                if (!map.TryGetValue(t, out int k))
                {
                    k = verts.Count;
                    map[t] = k;
                    verts.Add(parent.InverseTransformPoint(meshSpace.TransformPoint(v[t] + n[t] * 0.004f)));
                }
                idx.Add(k);
            }
            var mesh = new Mesh { name = source.name + "_" + name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(idx, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            string path = $"{NewMeshFolder}/N08_{name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.enabled = false;
            return r;
        }

        private static Material LensMaterial(string colourName, Color color)
        {
            string path = $"{NewMaterialFolder}/PoliceLens_{colourName}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "PoliceLens_" + colourName };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Light BarLight(string name, Transform parent, Vector3 rootPosition, Color color, Light[] sources)
        {
            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.transform.position = parent.root.TransformPoint(rootPosition);
            var light = go.AddComponent<Light>();
            if (sources.Length > 0) EditorUtility.CopySerialized(sources[0], light);
            else { light.type = LightType.Point; light.intensity = 6f; light.range = 14f; light.shadows = LightShadows.None; }
            light.color = color;
            light.enabled = false;
            return light;
        }

        /// <summary>
        /// The pursuit car on the police model: the traffic police car without iTS AI (ChaseDriver drives it), with siren, gun, map blip,
        /// PoliceCarUnit and a two-officer crew, as PoliceSystemBuilder.BuildCruiser + PoliceCrewSetup.SetupCruiser make the old one;
        /// tuned values (siren, gun, blip, unit) are copied from the old cruiser, which is not changed.
        /// </summary>
        private static string BuildNewCruiser()
        {
            CarDef def = System.Array.Find(NewCars, d => d.Spec.Role == NewRole.Police);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(NewTrafficPath(def));
            var old = AssetDatabase.LoadAssetAtPath<GameObject>(OldCruiserPath);
            if (source == null || old == null) return "Cruiser: traffic police car or old cruiser missing";
            var instance = (GameObject)Object.Instantiate(source);
            try
            {
                instance.name = "PoliceCruiser_N08";
                Transform rt = instance.transform;
                var trafficAdapter = instance.GetComponent<TrafficVehicleAdapter>();
                var trafficSo = new SerializedObject(trafficAdapter);
                var roster = (PedDriverRoster)trafficSo.FindProperty("driverRoster").objectReferenceValue;
                SerializedProperty fitsProperty = trafficSo.FindProperty("driverFits");
                var fits = new PedDriverRoster.SeatFit[fitsProperty.arraySize];
                for (int i = 0; i < fits.Length; i++)
                {
                    SerializedProperty fit = fitsProperty.GetArrayElementAtIndex(i);
                    fits[i] = new PedDriverRoster.SeatFit
                    {
                        drop = fit.FindPropertyRelative("drop").floatValue,
                        recline = fit.FindPropertyRelative("recline").floatValue,
                        legPose = fit.FindPropertyRelative("legPose").intValue,
                    };
                }
                Object.DestroyImmediate(trafficAdapter);
                Object.DestroyImmediate(instance.GetComponent<TSTrafficAI>());
                Component navigation = instance.GetComponent("TSNavigation");
                if (navigation != null) Object.DestroyImmediate(navigation);
                Transform driverZones = rt.Find("BulletHitbox/DriverHitZones");
                if (driverZones != null) driverZones.gameObject.SetActive(false);
                var lights = instance.GetComponent<VehicleLights>();
                if (lights != null)
                {
                    var lightsSo = new SerializedObject(lights);
                    lightsSo.FindProperty("trafficAI").objectReferenceValue = null;
                    lightsSo.ApplyModifiedPropertiesWithoutUndo();
                }

                // Siren and gun as on the old cruiser.
                Transform siren = Object.Instantiate(old.transform.Find("Siren"), rt, false);
                siren.name = "Siren";
                Bounds cabin = BodyOf(rt).Cabin;
                siren.localPosition = new Vector3(0f, cabin.max.y + 0.2f, cabin.center.z);
                Transform gun = Object.Instantiate(old.transform.Find("Gun Point"), rt, false);
                gun.name = "Gun Point";
                gun.localPosition = new Vector3(0.95f, cabin.center.y + 0.1f, cabin.center.z + 0.3f);
                var blip = GetOrAdd<MapBlip>(instance);
                EditorUtility.CopySerialized(old.GetComponent<MapBlip>(), blip);
                blip.enabled = false;

                // Crew: driver and passenger officers, the front doors swung by PoliceCarCrew.
                Transform driverSeat = rt.Find("DriverSeat");
                Transform driverVisual = driverSeat.Find("DriverVisual");
                var passengerSeat = NewChild("PassengerSeat", rt, driverSeat.gameObject.layer);
                passengerSeat.localPosition = new Vector3(-driverSeat.localPosition.x, driverSeat.localPosition.y, driverSeat.localPosition.z);
                passengerSeat.localRotation = driverSeat.localRotation;
                var passengerVisual = Object.Instantiate(driverVisual.gameObject, passengerSeat, false);
                passengerVisual.name = "PassengerVisual";
                driverVisual.gameObject.SetActive(false);
                passengerVisual.SetActive(false);
                Transform model = rt.Find("Center/Model");
                float exitZ = driverSeat.localPosition.z + 0.15f;
                var seats = new[]
                {
                    new PoliceCarCrew.Seat { anchor = driverSeat, visual = driverVisual.gameObject, door = FindDeep(model, "Door_Driver"), exitPoint = new Vector3(-1.55f, 0f, exitZ), mirrored = false },
                    new PoliceCarCrew.Seat { anchor = passengerSeat, visual = passengerVisual, door = FindDeep(model, "Door_Passenger"), exitPoint = new Vector3(1.55f, 0f, exitZ), mirrored = true },
                };
                var crew = GetOrAdd<PoliceCarCrew>(instance);
                EditorUtility.CopySerialized(old.GetComponent<PoliceCarCrew>(), crew);
                crew.EditorSetup(seats, roster, fits);
                var obstacle = GetOrAdd<NavMeshObstacle>(instance);
                PoliceCrewSetup.ConfigureObstacle(obstacle, instance);

                var unit = GetOrAdd<PoliceCarUnit>(instance);
                EditorUtility.CopySerialized(old.GetComponent<PoliceCarUnit>(), unit);
                var so = new SerializedObject(unit);
                so.FindProperty("body").objectReferenceValue = instance.GetComponent<Rigidbody>();
                so.FindProperty("simpleCar").objectReferenceValue = instance.GetComponent<TSSimpleCar>();
                so.FindProperty("health").objectReferenceValue = instance.GetComponent<VehicleHealth>();
                so.FindProperty("gun").objectReferenceValue = gun.GetComponent<PoliceSidearm>();
                so.FindProperty("lightBar").objectReferenceValue = instance.GetComponent<PoliceLightBar>();
                so.FindProperty("mapBlip").objectReferenceValue = blip;
                so.FindProperty("siren").objectReferenceValue = siren.GetComponent<AudioSource>();
                so.FindProperty("crew").objectReferenceValue = crew;
                SerializedProperty seated = so.FindProperty("seatedCrew");
                seated.arraySize = 2;
                seated.GetArrayElementAtIndex(0).objectReferenceValue = driverVisual.gameObject;
                seated.GetArrayElementAtIndex(1).objectReferenceValue = passengerVisual;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(instance, NewCruiserPath);
                return "Cruiser: " + NewCruiserPath;
            }
            finally { Object.DestroyImmediate(instance); }
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        // ---------------------------------------------------------------------------------------------------------------
        // Sound and handling groups
        // ---------------------------------------------------------------------------------------------------------------
        // One engine set per group (identical pitch and volume inside a group), copied from the tuned group of the older cars.
        private static void EnsureEngineGroups()
        {
            foreach (var (group, from) in new[] { ("GroupSUV", "Car5"), ("GroupSports", "Car1"), ("GroupSaloon", "Car4") })
            {
                string path = $"{EngineFolder}/EngineSound_{group}.asset";
                if (AssetDatabase.LoadAssetAtPath<VehicleEngineSound>(path) == null)
                    AssetDatabase.CopyAsset($"{EngineFolder}/EngineSound_{from}.asset", path);
            }
            var sports = AssetDatabase.LoadAssetAtPath<VehicleEngineSound>($"{EngineFolder}/EngineSound_GroupSports.asset");
            if (sports != null && sports.maxPitch > 1.4f) { sports.maxPitch = 1.4f; EditorUtility.SetDirty(sports); }
        }

        private const string SuperHandlingPath = HandlingFolder + "/VehicleHandling_Super.asset";

        // The fast cars: the sports profile holding each gear to a higher share of the rev range (and a softer limiter).
        private static void EnsureSuperHandling()
        {
            if (AssetDatabase.LoadAssetAtPath<VehicleHandlingProfile>(SuperHandlingPath) != null) return;
            AssetDatabase.CopyAsset(HandlingProfilePath(CarClass.Sports), SuperHandlingPath);
            var profile = AssetDatabase.LoadAssetAtPath<VehicleHandlingProfile>(SuperHandlingPath);
            var so = new SerializedObject(profile);
            SerializedProperty upshift = so.FindProperty("upshiftAtRevShare");
            upshift.floatValue = Mathf.Min(0.97f, upshift.floatValue + 0.04f);
            SerializedProperty threshold = so.FindProperty("gearShiftingThreshold");
            threshold.floatValue = Mathf.Min(0.95f, threshold.floatValue + 0.05f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(profile);
        }

        private static VehicleHandlingProfile NewModelHandling(CarDef def) =>
            def.Spec.Role == NewRole.Sports ? AssetDatabase.LoadAssetAtPath<VehicleHandlingProfile>(SuperHandlingPath) : LoadHandlingProfile(def.Class);

        // ---------------------------------------------------------------------------------------------------------------
        // Model baking
        // ---------------------------------------------------------------------------------------------------------------
        private sealed class BakedModel
        {
            public Mesh Body, Distance, Steering, DriverDoor, PassengerDoor, Wheel;
            public Material[] BodyMats, DistanceMats, SteeringMats, DriverDoorMats, PassengerDoorMats, WheelMats;
            public Vector3[] WheelCenters = new Vector3[4];   // FL, FR, RL, RR
            public bool WheelOnLeft;                           // the model's single wheel is a left one
            public bool FarDoors, FarSteering;                 // LOD1 shows these LOD0 parts (no distance twin in Body_Distance)
            public string Log;
        }

        private static readonly Dictionary<string, BakedModel> bakedModels = new Dictionary<string, BakedModel>();

        /// <summary>The baked model placed under parent (root space, wheels on y = 0, facing +Z), analysed like the older cars.</summary>
        private static ModelInfo PlaceNewModel(CarDef def, Transform parent, Transform root, int layer)
        {
            NewModelSpec spec = def.Spec;
            if (!bakedModels.TryGetValue(spec.Fbx, out BakedModel baked))
            {
                baked = BakeModel(spec, def.Name.Substring(0, 3));
                bakedModels[spec.Fbx] = baked;
            }
            var inst = new GameObject(def.Name.Substring(0, 3) + "_Model") { layer = layer }.transform;
            inst.SetParent(parent, false);
            Renderer Part(string name, Mesh mesh, Material[] mats, Vector3 position, Quaternion rotation)
            {
                if (mesh == null) return null;
                var go = new GameObject(name) { layer = layer };
                go.transform.SetParent(inst, false);
                go.transform.position = root.TransformPoint(position);
                go.transform.rotation = root.rotation * rotation;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = mats;
                return r;
            }
            Renderer body = Part("Body", baked.Body, baked.BodyMats, Vector3.zero, Quaternion.identity);
            Part("Body_Distance", baked.Distance, baked.DistanceMats, Vector3.zero, Quaternion.identity);
            Renderer steering = Part("SteeringWheel", baked.Steering, baked.SteeringMats, Vector3.zero, Quaternion.identity);
            Renderer driverDoor = Part("Door_Driver", baked.DriverDoor, baked.DriverDoorMats, Vector3.zero, Quaternion.identity);
            Renderer passengerDoor = Part("Door_Passenger", baked.PassengerDoor, baked.PassengerDoorMats, Vector3.zero, Quaternion.identity);
            string[] wheelNames = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
            for (int w = 0; w < 4; w++)
            {
                bool left = w % 2 == 0;
                Part(wheelNames[w], baked.Wheel, baked.WheelMats, baked.WheelCenters[w], left == baked.WheelOnLeft ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f));
            }

            ModelInfo info = Analyze(inst, root, null);
            info.NewModel = true;
            info.MainBody = body.GetComponent<MeshFilter>();
            info.FarExtras = new List<Renderer>();
            if (baked.FarDoors) { if (driverDoor != null) info.FarExtras.Add(driverDoor); if (passengerDoor != null) info.FarExtras.Add(passengerDoor); }
            if (baked.FarSteering && steering != null) info.FarExtras.Add(steering);
            info.DriverDoor = driverDoor;
            if (steering != null)
            {
                info.Steering = steering;
                info.SteeringCenter = RootBounds(steering, root).center;
                info.SteeringSource = "mesh";
            }
            return info;
        }

        private static BakedModel BakeModel(NewModelSpec spec, string id)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Fbx/{spec.Fbx}.fbx");
            if (source == null) throw new System.Exception($"model Assets/Fbx/{spec.Fbx}.fbx not found");
            var inst = (GameObject)Object.Instantiate(source);
            try
            {
                Transform it = inst.transform;
                it.position = Vector3.zero;
                it.rotation = Quaternion.identity;
                it.localScale = Vector3.one;
                if (spec.Poses != null)
                    foreach (var (node, mirrorOf) in spec.Poses)
                    {
                        // The twin on the other side is closed and mirrored by a negative scale: this one gets its mirror image.
                        Transform t = FindDeep(it, node), twin = FindDeep(it, mirrorOf);
                        if (t == null || twin == null) continue;
                        t.position = new Vector3(-twin.position.x, twin.position.y, twin.position.z);
                        t.rotation = Quaternion.identity;
                    }

                // Visible parts; the importer's LOD groups and *_Distance meshes are sorted out here.
                var parts = new List<MeshRenderer>();
                var distance = new List<MeshRenderer>();
                foreach (MeshRenderer r in it.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null || !r.gameObject.activeInHierarchy) continue;
                    if (r.name.ToLowerInvariant().EndsWith("_distance")) distance.Add(r); else parts.Add(r);
                }

                // The single wheel: the tallest tyre-like part, plus whatever sits inside it (rim); hubs / calipers stay on the body.
                MeshRenderer tyre = null;
                foreach (MeshRenderer r in parts)
                {
                    string n = r.name.ToLowerInvariant();
                    if (n.Contains("steer") || n.Contains("sterring") || n.Contains("strering")) continue;
                    if (!(n.Contains("tire") || n.Contains("tyre") || n.Contains("wheel") || n == "fl")) continue;
                    if (tyre == null || r.bounds.size.y > tyre.bounds.size.y) tyre = r;
                }
                if (tyre == null) throw new System.Exception("no wheel mesh in the model");
                Bounds tyreBounds = tyre.bounds;
                Bounds around = tyreBounds;
                around.Expand(new Vector3(0.15f, 0.05f, 0.05f));
                var wheelParts = new List<MeshRenderer> { tyre };
                foreach (MeshRenderer r in parts)
                    if (r != tyre && !r.name.ToLowerInvariant().StartsWith("hub") && around.Contains(r.bounds.min) && around.Contains(r.bounds.max)) wheelParts.Add(r);
                var wheelDistance = new List<MeshRenderer>();
                foreach (MeshRenderer r in distance)
                    if (around.Contains(r.bounds.min) && around.Contains(r.bounds.max)) wheelDistance.Add(r);

                // Other copies of the wheel (a model may ship its left and its right one): dropped with their parts, the one wheel
                // goes on all four corners; left on the body they stood as a second, static wheel in an arch.
                int copies = 0;
                foreach (MeshRenderer r in parts.ToArray())
                {
                    if (wheelParts.Contains(r) || !parts.Contains(r)) continue;
                    string n = r.name.ToLowerInvariant();
                    if (n.Contains("steer") || n.Contains("sterring") || n.Contains("strering")) continue;
                    if (!(n.Contains("tire") || n.Contains("tyre") || n.Contains("wheel"))) continue;
                    if (Mathf.Abs(r.bounds.size.y - tyreBounds.size.y) > 0.1f * tyreBounds.size.y) continue;
                    parts.RemoveAll(c => c.transform.IsChildOf(r.transform));
                    distance.RemoveAll(c => c.transform.IsChildOf(r.transform));
                    copies++;
                }

                // A bare tyre gets the rim of another model with the same tyre, scaled to this tyre and centred in it.
                var placedParts = new Dictionary<MeshRenderer, Matrix4x4>();
                string rimNote = "";
                if (!string.IsNullOrEmpty(spec.RimDonor.fbx))
                {
                    var donor = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Fbx/{spec.RimDonor.fbx}.fbx");
                    MeshRenderer rim = null, donorTyre = null;
                    if (donor != null)
                        foreach (MeshRenderer r in donor.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            string n = r.name.ToLowerInvariant();
                            if (r.name == spec.RimDonor.node) rim = r;
                            else if ((n.Contains("tire") || n.Contains("tyre")) && !n.EndsWith("_distance")) donorTyre = r;
                        }
                    if (rim == null || donorTyre == null) throw new System.Exception($"rim donor {spec.RimDonor.fbx}/{spec.RimDonor.node} not found");
                    Bounds donorTyreBounds = TransformBounds(donorTyre, Matrix4x4.identity);
                    float k = tyreBounds.size.y / donorTyreBounds.size.y;
                    placedParts[rim] = Matrix4x4.Translate(tyreBounds.center) * Matrix4x4.Scale(Vector3.one * k) *
                                       Matrix4x4.Translate(-donorTyreBounds.center) * rim.transform.localToWorldMatrix;
                    wheelParts.Add(rim);
                    rimNote = $", rim from {spec.RimDonor.fbx} x{k:F3}";
                }

                // Model space -> car space: yaw, then the scale that gives the real length, centred, wheels on the ground.
                Matrix4x4 yaw = Matrix4x4.Rotate(Quaternion.Euler(0f, spec.Yaw, 0f));
                var bodyParts = new List<MeshRenderer>();
                foreach (MeshRenderer r in parts) if (!wheelParts.Contains(r) && !placedParts.ContainsKey(r)) bodyParts.Add(r);
                Bounds robust = RobustBounds(bodyParts, yaw);
                float scale = spec.Length > 0f ? spec.Length / robust.size.z : 1f;
                Matrix4x4 scaled = Matrix4x4.Scale(Vector3.one * scale) * yaw;
                Vector3 tyreCenter = scaled.MultiplyPoint3x4(tyreBounds.center);   // where the wheel mesh is modelled (its pivot)
                float radius = tyreBounds.extents.y * scale; // tyres are round: the height is exact even on a turned model
                var scaledCar = new Bounds(robust.center * scale, robust.size * scale);
                // Stray parts floating away from the car (leftovers of the model's source) are dropped.
                var keepBox = scaledCar;
                keepBox.Expand(1f);
                int strays = bodyParts.RemoveAll(r => !keepBox.Contains(TransformBounds(r, scaled).center));
                distance.RemoveAll(r => !keepBox.Contains(TransformBounds(r, scaled).center));

                // Axles from the wheel arches. A few models keep their one wheel away from its arch: it is put into the front arch.
                List<(float z, float top)> arches = FindArches(bodyParts, scaled, scaledCar, radius);
                Vector3 front = tyreCenter;
                string wheelNote = "modelled";
                if (!spec.KeepWheel && arches.Count > 0 && arches[arches.Count - 1].z > scaledCar.center.z)
                {
                    var frontArch = arches[arches.Count - 1];
                    if (Mathf.Abs(frontArch.z - tyreCenter.z) > radius * 0.5f || tyreCenter.y + radius > frontArch.top + 0.02f)
                    {
                        front = new Vector3(tyreCenter.x, frontArch.top - radius - 0.06f, frontArch.z);
                        wheelNote = "moved into the front arch";
                    }
                }
                Vector3 shift = new Vector3(-robust.center.x * scale, -(front.y - radius), -robust.center.z * scale);
                Matrix4x4 toCar = Matrix4x4.Translate(shift) * scaled;
                tyreCenter += shift;
                front += shift;
                Bounds car = new Bounds(robust.center * scale + shift, robust.size * scale);

                // Front doors: per side, the front-most door panel.
                MeshRenderer leftDoor = null, rightDoor = null;
                foreach (MeshRenderer r in bodyParts)
                {
                    string n = r.name.ToLowerInvariant();
                    bool named = spec.DoorNames != null ? System.Array.IndexOf(spec.DoorNames, r.name) >= 0 : n.Contains("door") || n.Contains("panel_front");
                    if (!named) continue;
                    Bounds b = TransformBounds(r, toCar);
                    if (Mathf.Abs(b.center.x) < car.extents.x * 0.3f || b.size.z < 0.6f || b.size.z > 2.4f || b.size.y < 0.4f) continue;
                    if (b.center.z < car.center.z - car.extents.z * 0.35f) continue;
                    if (b.center.x < 0f) { if (leftDoor == null || b.center.z > TransformBounds(leftDoor, toCar).center.z) leftDoor = r; }
                    else if (rightDoor == null || b.center.z > TransformBounds(rightDoor, toCar).center.z) rightDoor = r;
                }
                var leftDoorParts = DoorParts(leftDoor, bodyParts);
                var rightDoorParts = DoorParts(rightDoor, bodyParts);

                // Steering wheel by name (meshes under a steering wheel node first); on the right it is moved to the left (the game's
                // driver side). Named wheels far from the front seats are leftovers of the model's source and are dropped.
                var steeringCandidates = new List<MeshRenderer>();
                foreach (MeshRenderer r in bodyParts)
                {
                    string n = r.name.ToLowerInvariant();
                    bool steerName = n.Contains("steer") || n.Contains("sterring") || n.Contains("strering") || n == "sw";
                    bool underSteer = r.transform.parent != null && r.transform.parent.name.ToLowerInvariant().Contains("steering_wheel");
                    if (spec.SteeringName != null ? r.name != spec.SteeringName : !steerName && !underSteer) continue;
                    Bounds b = TransformBounds(r, toCar);
                    if (b.size.x > 0.6f || b.size.y > 0.6f) continue;
                    if (underSteer) steeringCandidates.Insert(0, r); else steeringCandidates.Add(r);
                }
                MeshRenderer steering = null;
                var leftovers = new List<MeshRenderer>();
                Bounds seatDoor = leftDoor != null ? TransformBounds(leftDoor, toCar) : car;
                foreach (MeshRenderer r in steeringCandidates)
                {
                    Bounds b = TransformBounds(r, toCar);
                    bool valid = b.center.z > seatDoor.min.z - 0.3f && b.center.z < seatDoor.max.z + 0.8f && b.center.y > front.y;
                    if (valid && steering == null) steering = r;
                    else if (!valid) leftovers.Add(r);
                }
                string steeringNote = steering == null ? "none" : "left";
                if (leftovers.Count > 0) steeringNote += $" ({leftovers.Count} misplaced copy dropped)";
                Matrix4x4 steeringMatrix = toCar;
                if (steering != null && TransformBounds(steering, toCar).center.x > 0f)
                {
                    steeringMatrix = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f)) * toCar;
                    steeringNote = "moved to the left" + steeringNote.Substring(4);
                }
                bodyParts.RemoveAll(r => leftovers.Contains(r));

                var baked = new BakedModel { };
                var bodyOnly = new List<MeshRenderer>();
                foreach (MeshRenderer r in bodyParts)
                    if (r != steering && !leftDoorParts.Contains(r) && !rightDoorParts.Contains(r)) bodyOnly.Add(r);
                var distanceBody = new List<MeshRenderer>();
                foreach (MeshRenderer r in distance) if (!wheelDistance.Contains(r)) distanceBody.Add(r);
                // The distance LOD of the model only replaces the parts that have a *_Distance twin: the others (on some models the
                // whole body shell) go into it as they are, else LOD1 showed a car without them.
                bool farDoors = false, farSteering = false;
                if (distanceBody.Count > 0)
                {
                    var twinned = new HashSet<string>();
                    foreach (MeshRenderer r in distance) twinned.Add(r.name.Substring(0, r.name.Length - "_distance".Length).ToLowerInvariant());
                    foreach (MeshRenderer r in bodyOnly) if (!twinned.Contains(r.name.ToLowerInvariant())) distanceBody.Add(r);
                    farDoors = leftDoor != null && !twinned.Contains(leftDoor.name.ToLowerInvariant());
                    farSteering = steering != null && !twinned.Contains(steering.name.ToLowerInvariant());
                }

                string asset = $"{NewMeshFolder}/{id}.asset";
                AssetDatabase.DeleteAsset(asset);
                var meshes = new List<Mesh>();
                baked.Body = Bake(id + "_Body", bodyOnly, toCar, Vector3.zero, out baked.BodyMats); meshes.Add(baked.Body);
                if (distanceBody.Count > 0) { baked.Distance = Bake(id + "_Body_Distance", distanceBody, toCar, Vector3.zero, out baked.DistanceMats); meshes.Add(baked.Distance); }
                if (steering != null) { baked.Steering = Bake(id + "_Steering", new List<MeshRenderer> { steering }, steeringMatrix, Vector3.zero, out baked.SteeringMats); meshes.Add(baked.Steering); }
                if (leftDoor != null) { baked.DriverDoor = Bake(id + "_Door_Driver", leftDoorParts, toCar, Vector3.zero, out baked.DriverDoorMats); meshes.Add(baked.DriverDoor); }
                if (rightDoor != null) { baked.PassengerDoor = Bake(id + "_Door_Passenger", rightDoorParts, toCar, Vector3.zero, out baked.PassengerDoorMats); meshes.Add(baked.PassengerDoor); }
                baked.Wheel = Bake(id + "_Wheel", wheelParts, toCar, tyreCenter, out baked.WheelMats, placedParts); meshes.Add(baked.Wheel);
                AssetDatabase.CreateAsset(meshes[0], asset);
                for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], asset);
                // Only the body is dented by RCC at runtime: the other meshes need no CPU copy in builds.
                for (int i = 1; i < meshes.Count; i++)
                {
                    var so = new SerializedObject(meshes[i]);
                    so.FindProperty("m_IsReadable").boolValue = false;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // Four corners: the modelled wheel is a front one; the rear axle from the rear wheel arch.
                baked.WheelOnLeft = tyreCenter.x < 0f;
                baked.FarDoors = farDoors;
                baked.FarSteering = farSteering;
                float rearZ = !float.IsNaN(spec.RearAxleZ) ? spec.RearAxleZ
                    : arches.Count > 0 && arches[0].z < scaledCar.center.z ? arches[0].z + shift.z
                    : front.z - car.size.z * 0.6f;
                string archNote = arches.Count > 0 && arches[0].z < scaledCar.center.z ? "rear arch" : "rear axle estimated";
                float x = Mathf.Abs(front.x);
                // Each axle centred in its arch (the arch search works on 4 cm bins and the arch's opening, not its curve) and pushed
                // out to the fender line (some models keep their one wheel well inboard).
                var shell = new List<Vector3>();
                foreach (MeshRenderer r in bodyParts)
                {
                    Matrix4x4 full = toCar * r.transform.localToWorldMatrix;
                    foreach (Vector3 v in r.GetComponent<MeshFilter>().sharedMesh.vertices) shell.Add(full.MultiplyPoint3x4(v));
                }
                float halfWidth = TransformBounds(tyre, toCar).extents.x;
                float frontZ = front.z, frontX = x, rearX = x;
                string fitNote = "";
                if (!spec.KeepWheel) fitNote += CentreInArch(shell, ref frontZ, front.y, x, radius, halfWidth, "front");
                fitNote += CentreInArch(shell, ref rearZ, front.y, x, radius, halfWidth, "rear");
                fitNote += FitTrack(shell, ref frontX, frontZ, front.y, radius, halfWidth, "front");
                fitNote += FitTrack(shell, ref rearX, rearZ, front.y, radius, halfWidth, "rear");
                baked.WheelCenters[0] = new Vector3(-frontX, front.y, frontZ);
                baked.WheelCenters[1] = new Vector3(frontX, front.y, frontZ);
                baked.WheelCenters[2] = new Vector3(-rearX, front.y, rearZ);
                baked.WheelCenters[3] = new Vector3(rearX, front.y, rearZ);
                front.z = frontZ;
                if (copies > 0) fitNote += $", {copies} wheel copy dropped";
                fitNote += rimNote;
                baked.Log = $"scale {scale:F3}, L {car.size.z:F2} W {car.size.x:F2} H {car.size.y:F2}, wheel r {radius:F2} ({wheelNote}, {archNote}) front z {front.z:F2} rear z {rearZ:F2} " +
                            $"(wheelbase {front.z - rearZ:F2}), doors {(leftDoor ? leftDoor.name : "-")}/{(rightDoor ? rightDoor.name : "-")}, steering {steeringNote}, " +
                            $"lod1 {(baked.Distance != null ? "distance meshes" : "none")}{fitNote}, strays dropped {strays}, tris {Tris(baked.Body) + Tris(baked.DriverDoor) + Tris(baked.PassengerDoor) + Tris(baked.Steering) + 4 * Tris(baked.Wheel)}";
                return baked;
            }
            finally { Object.DestroyImmediate(inst); }
        }

        // The axle's z where the wheel's circle has the most room in the arch (the arch's points above the axle, on the wheel's side,
        // seen from the side); moved only when that gains at least a centimetre, at most 25 cm.
        private static string CentreInArch(List<Vector3> shell, ref float z, float y, float x, float radius, float halfWidth, string label)
        {
            float Room(float cz)
            {
                float room = float.PositiveInfinity;
                foreach (Vector3 p in shell)
                {
                    if (Mathf.Abs(p.x) < x + halfWidth * 0.3f || p.y < y - 0.02f) continue;
                    float d = new Vector2(p.y - y, p.z - cz).magnitude;
                    if (d < radius * 0.85f || d > radius + 0.6f) continue;
                    room = Mathf.Min(room, d - radius);
                }
                return room;
            }
            float start = Room(z), best = start, bestZ = z;
            if (float.IsPositiveInfinity(start)) return "";
            for (float dz = -0.25f; dz <= 0.2501f; dz += 0.01f)
            {
                float room = Room(z + dz);
                if (room > best + 1e-4f) { best = room; bestZ = z + dz; }
            }
            if (best < start + 0.01f || Mathf.Abs(bestZ - z) < 0.015f) return "";
            string note = $", {label} axle {bestZ - z:+0.00;-0.00} m into its arch (room {start:F2} -> {best:F2})";
            z = bestZ;
            return note;
        }

        // The tyre's outer face 2 cm inside the fender above it: wheels sitting well inboard (4 cm +) go out, ones sticking out go in
        // (at most 5 cm, a wide tyre may be meant to stand proud a little).
        private static string FitTrack(List<Vector3> shell, ref float x, float z, float y, float radius, float halfWidth, string label)
        {
            var sides = new List<float>();
            foreach (Vector3 p in shell)
                if (Mathf.Abs(p.z - z) < radius * 0.5f && p.y > y + radius * 0.6f && p.y < y + radius + 0.15f) sides.Add(Mathf.Abs(p.x));
            if (sides.Count < 20) return "";
            sides.Sort();
            float fender = sides[sides.Count - 1 - sides.Count / 200];
            float gap = fender - (x + halfWidth);
            float target = fender - 0.02f - halfWidth;
            if (gap > 0.04f) { string note = $", {label} track +{target - x:F2} m to the fender"; x = Mathf.Min(target, x + 0.25f); return note; }
            if (gap < -0.01f) { float moved = Mathf.Max(target, x - 0.05f); string note = $", {label} track {moved - x:F2} m under the fender"; x = moved; return note; }
            return "";
        }

        private static int Tris(Mesh m)
        {
            if (m == null) return 0;
            long n = 0;
            for (int s = 0; s < m.subMeshCount; s++) n += m.GetIndexCount(s);
            return (int)(n / 3);
        }

        private static List<MeshRenderer> DoorParts(MeshRenderer door, List<MeshRenderer> parts)
        {
            var list = new List<MeshRenderer>();
            if (door == null) return list;
            foreach (MeshRenderer r in parts) if (r == door || r.transform.IsChildOf(door.transform)) list.Add(r);
            return list;
        }

        private static Bounds TransformBounds(Renderer r, Matrix4x4 m)
        {
            Bounds local = r.GetComponent<MeshFilter>().sharedMesh.bounds;
            Matrix4x4 full = m * r.transform.localToWorldMatrix;
            var b = new Bounds(full.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                b.Encapsulate(full.MultiplyPoint3x4(c));
            }
            return b;
        }

        // The body's extent without stray vertices: 0.2 / 99.8 percentiles per axis.
        private static Bounds RobustBounds(List<MeshRenderer> parts, Matrix4x4 m)
        {
            var xs = new List<float>(); var ys = new List<float>(); var zs = new List<float>();
            foreach (MeshRenderer r in parts)
            {
                Matrix4x4 full = m * r.transform.localToWorldMatrix;
                Vector3[] v = r.GetComponent<MeshFilter>().sharedMesh.vertices;
                for (int i = 0; i < v.Length; i += 2)
                {
                    Vector3 p = full.MultiplyPoint3x4(v[i]);
                    xs.Add(p.x); ys.Add(p.y); zs.Add(p.z);
                }
            }
            xs.Sort(); ys.Sort(); zs.Sort();
            int n = xs.Count, lo = n / 500, hi = n - 1 - n / 500;
            var min = new Vector3(xs[lo], ys[lo], zs[lo]);
            var max = new Vector3(xs[hi], ys[hi], zs[hi]);
            return new Bounds((min + max) * 0.5f, max - min);
        }

        // Wheel arches along the car's flanks: runs where the lowest body point is well above the sills (short dips closed), a wheel's
        // width long, not at the car's ends. Returns the rear-most arch behind the middle and the front-most one ahead of it (each
        // may be missing); the outer 30 cm of the flank first, the outer 15 cm when that finds no rear arch.
        private static List<(float z, float top)> FindArches(List<MeshRenderer> parts, Matrix4x4 m, Bounds car, float radius)
        {
            var pts = new List<Vector3>();
            foreach (MeshRenderer r in parts)
            {
                Matrix4x4 full = m * r.transform.localToWorldMatrix;
                foreach (Vector3 v in r.GetComponent<MeshFilter>().sharedMesh.vertices) pts.Add(full.MultiplyPoint3x4(v));
            }
            List<(float z, float top)> arches = FindArches(pts, car, radius, 0.3f);
            if (arches.Count == 0 || arches[0].z > car.center.z)
            {
                List<(float z, float top)> narrow = FindArches(pts, car, radius, 0.15f);
                if (narrow.Count > 0 && narrow[0].z < car.center.z) arches.Insert(0, narrow[0]);
            }
            return arches;
        }

        private static List<(float z, float top)> FindArches(List<Vector3> pts, Bounds car, float radius, float band)
        {
            const float bin = 0.04f;
            float z0 = car.min.z;
            int count = Mathf.Max(1, Mathf.CeilToInt(car.size.z / bin));
            var lowest = new float[count];
            for (int i = 0; i < count; i++) lowest[i] = float.PositiveInfinity;
            float side = car.extents.x - band;
            foreach (Vector3 p in pts)
            {
                if (Mathf.Abs(p.x - car.center.x) < side) continue;
                int k = (int)((p.z - z0) / bin);
                if (k >= 0 && k < count && p.y < lowest[k]) lowest[k] = p.y;
            }
            var finite = new List<float>();
            foreach (float y in lowest) if (!float.IsInfinity(y)) finite.Add(y);
            var result = new List<(float z, float top)>();
            if (finite.Count == 0) return result;
            finite.Sort();
            float open = finite[finite.Count / 3] + radius * 0.6f;
            var isOpen = new bool[count];
            for (int i = 0; i < count; i++) isOpen[i] = lowest[i] > open;
            for (int i = 1; i < count; i++)
            {
                if (isOpen[i] || !isOpen[i - 1]) continue;
                int j = i;
                while (j < count && !isOpen[j]) j++;
                if (j < count && j - i <= 3) for (int k = i; k < j; k++) isOpen[k] = true;
                i = j;
            }
            (float z, float top) rear = (float.NaN, 0f), front = (float.NaN, 0f);
            for (int i = 0; i < count;)
            {
                if (!isOpen[i]) { i++; continue; }
                int j = i;
                float top = float.NegativeInfinity;
                while (j < count && isOpen[j]) { if (!float.IsInfinity(lowest[j])) top = Mathf.Max(top, lowest[j]); j++; }
                float length = (j - i) * bin;
                if (i > 0 && j < count && length > radius * 1.2f && length < radius * 4f && !float.IsInfinity(top))
                {
                    float z = z0 + (i + j) * 0.5f * bin;
                    if (z < car.center.z) { if (float.IsNaN(rear.z)) rear = (z, top); }
                    else front = (z, top);
                }
                i = j;
            }
            if (!float.IsNaN(rear.z)) result.Add(rear);
            if (!float.IsNaN(front.z)) result.Add(front);
            return result;
        }

        // One mesh from several parts, merged by material, in car space minus pivot (32-bit indices when needed).
        private static Mesh Bake(string name, List<MeshRenderer> parts, Matrix4x4 toCar, Vector3 pivot, out Material[] materials,
            Dictionary<MeshRenderer, Matrix4x4> placed = null)
        {
            var verts = new List<Vector3>(); var normals = new List<Vector3>(); var tangents = new List<Vector4>();
            var uv0 = new List<Vector2>(); var uv1 = new List<Vector2>(); var colors = new List<Color>();
            bool anyUv1 = false, anyColor = false;
            foreach (MeshRenderer r in parts)
            {
                Mesh m = r.GetComponent<MeshFilter>().sharedMesh;
                anyUv1 |= m.uv2 != null && m.uv2.Length > 0;
                anyColor |= m.colors != null && m.colors.Length > 0;
            }
            var byMaterial = new Dictionary<Material, List<int>>();
            var order = new List<Material>();
            foreach (MeshRenderer r in parts)
            {
                Mesh m = r.GetComponent<MeshFilter>().sharedMesh;
                Matrix4x4 world = placed != null && placed.TryGetValue(r, out Matrix4x4 p) ? p : r.transform.localToWorldMatrix;
                Matrix4x4 full = Matrix4x4.Translate(-pivot) * toCar * world;
                bool flip = full.determinant < 0f;
                int offset = verts.Count;
                Vector3[] v = m.vertices; Vector3[] n = m.normals; Vector4[] t = m.tangents; Vector2[] a = m.uv; Vector2[] b = m.uv2; Color[] c = m.colors;
                for (int i = 0; i < v.Length; i++)
                {
                    verts.Add(full.MultiplyPoint3x4(v[i]));
                    normals.Add(n.Length > i ? full.MultiplyVector(n[i]).normalized : Vector3.up);
                    if (t.Length > i)
                    {
                        Vector3 d = full.MultiplyVector(new Vector3(t[i].x, t[i].y, t[i].z)).normalized;
                        tangents.Add(new Vector4(d.x, d.y, d.z, flip ? -t[i].w : t[i].w));
                    }
                    else tangents.Add(new Vector4(1f, 0f, 0f, 1f));
                    uv0.Add(a.Length > i ? a[i] : Vector2.zero);
                    if (anyUv1) uv1.Add(b.Length > i ? b[i] : Vector2.zero);
                    if (anyColor) colors.Add(c.Length > i ? c[i] : Color.white);
                }
                Material[] mats = r.sharedMaterials;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    Material mat = mats.Length == 0 ? null : mats[Mathf.Min(s, mats.Length - 1)];
                    if (mat == null) continue;
                    if (!byMaterial.TryGetValue(mat, out List<int> list)) { list = new List<int>(); byMaterial[mat] = list; order.Add(mat); }
                    int[] tris = m.GetTriangles(s);
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        list.Add(tris[i] + offset);
                        list.Add(tris[i + (flip ? 2 : 1)] + offset);
                        list.Add(tris[i + (flip ? 1 : 2)] + offset);
                    }
                }
            }
            var mesh = new Mesh { name = name };
            if (verts.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uv0);
            if (anyUv1) mesh.SetUVs(1, uv1);
            if (anyColor) mesh.SetColors(colors);
            mesh.subMeshCount = order.Count;
            for (int s = 0; s < order.Count; s++) mesh.SetTriangles(byMaterial[order[s]], s);
            mesh.RecalculateBounds();
            materials = order.ToArray();
            return mesh;
        }

        // LOD0: the full model; LOD1: the model's distance meshes (with the parts that have none) and the wheels; culled when a few pixels tall.
        private static void SetupNewModelLods(LODGroup group, ModelInfo info)
        {
            var near = new List<Renderer>();
            var far = new List<Renderer>();
            Renderer distance = null;
            foreach (Renderer r in info.Renderers)
            {
                if (r == null) continue;
                if (r.name == "Body_Distance") { distance = r; continue; }
                near.Add(r);
            }
            if (distance == null)
            {
                group.SetLODs(new[] { new LOD(0.015f, near.ToArray()) });
            }
            else
            {
                far.Add(distance);
                foreach (Renderer w in info.Wheels) if (w != null) far.Add(w);
                if (info.FarExtras != null) foreach (Renderer r in info.FarExtras) if (r != null && !far.Contains(r)) far.Add(r);
                group.SetLODs(new[] { new LOD(NewModelLod1Height, near.ToArray()), new LOD(0.015f, far.ToArray()) });
            }
            group.RecalculateBounds();
        }
    }
}
