#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using OpenworldCrime.Player;
using Invector.vShooter;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Editor-only QA helper for a character's clothes: goes into the clothing store, buys one item of every garment type
    /// through the real menu (picture of each, from front, back and side), tries every design on and checks its meshes and
    /// textures, puts a full outfit together and shows it in the street, in a car and in a boat. Added at run time only; not
    /// part of any scene or build. Buys with test money: back PlayerPrefs up first.
    /// </summary>
    public class WardrobeTestRunner : MonoBehaviour
    {
        public string outputFolder = "Captures/FinalCharacter";
        [Tooltip("Hospital plaza: no traffic.")]
        public Vector3 street = new Vector3(45.5f, 27.74f, -355.5f);
        [Tooltip("The port, where a boat can be boarded from the dock.")]
        public Vector3 dock = new Vector3(-246.98f, 28.1f, -847.85f);
        public Vector3 dockedBoat = new Vector3(-248.23f, 25.9f, -850.31f);
        public float dockedBoatYaw = 111.8f;
        public GameObject boatPrefab, bikePrefab;
        public string[] gunIds = { "pistol", "ak47" };
        public string[] fullOutfit = { "tops_jacket_moto", "bottoms_chino_khaki", "shoes_boot_6", "caps_racing", "glasses_square_gold" };
        public bool Done { get; private set; }
        public string Report => report.ToString();

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private readonly StringBuilder report = new StringBuilder();
        private string[] steps;
        private GameObject player;
        private PlayerWardrobe wardrobe;
        private WardrobeLook look;
        private ClothingStoreMenu menu;

        /// <summary>Runs the named steps (shop, designs, outfit, street, guns, rain, car, bike, boat); none = all.</summary>
        public static WardrobeTestRunner Begin(GameObject player, GameObject boatPrefab, params string[] steps)
        {
            var runner = new GameObject(nameof(WardrobeTestRunner)).AddComponent<WardrobeTestRunner>();
            runner.player = player;
            runner.boatPrefab = boatPrefab;
            runner.steps = steps ?? new string[0];
            return runner;
        }

        private void Start() => StartCoroutine(Run());

        private bool Wants(string step) => steps.Length == 0 || System.Array.IndexOf(steps, step) >= 0;

        private IEnumerator Run()
        {
            Directory.CreateDirectory(outputFolder);
            wardrobe = player.GetComponent<PlayerWardrobe>();
            look = player.GetComponent<WardrobeLook>();
            if (wardrobe == null || look == null) { Log("FAIL: no PlayerWardrobe / WardrobeLook on the player"); Done = true; yield break; }
            Log($"start: {Worn()}; cash {wardrobe.Cash}; designs in memory {look.LoadedDesigns}");

            if (Wants("shop") || Wants("designs") || Wants("outfit"))
            {
                yield return EnterStore();
                if (menu != null)
                {
                    if (Wants("shop")) yield return BuyOneOfEach();
                    if (Wants("designs")) yield return TryEveryDesign();
                    if (Wants("outfit")) yield return BuyOutfit();
                    yield return LeaveStore();
                }
            }
            if (Wants("street")) yield return Street();
            if (Wants("guns")) foreach (string id in gunIds) yield return Gun(id);
            if (Wants("rain")) yield return Rain();
            if (Wants("car")) yield return Ride(FindCar(), "outfit_car");
            if (Wants("bike") && bikePrefab != null)
            {
                GameObject bike = Instantiate(bikePrefab, street + Vector3.forward * 6f + Vector3.up * 0.3f, Quaternion.Euler(0f, 90f, 0f));
                yield return Settle(1f);
                yield return Ride(bike.GetComponentInChildren<RCCVehicleAdapter>(), "outfit_bike");
            }
            if (Wants("boat")) yield return Boat();
            File.WriteAllText(Path.Combine(outputFolder, "wardrobe_report.txt"), report.ToString());
            Done = true;
        }

        private IEnumerator EnterStore()
        {
            ClothingStoreTravel travel = ClothingStoreTravel.Instance;
            var door = FindFirstObjectByType<ClothingStoreEntrance>(FindObjectsInactive.Include);
            Log($"store: catalog '{(travel != null && travel.CurrentCatalog != null ? travel.CurrentCatalog.name : "none")}', door {(door != null ? door.name : "none")}");
            if (travel == null) yield break;
            travel.Enter(door);
            float end = Time.realtimeSinceStartup + 40f;
            while ((!travel.Inside || travel.Busy) && Time.realtimeSinceStartup < end) yield return null;
            yield return Settle(1f);
            if (!travel.Inside || ClothingStoreMenu.Instance == null) { Log("FAIL: the store did not open"); yield break; }
            ClothingStoreMenu.Instance.Open();
            while (!ClothingStoreMenu.IsOpen && Time.realtimeSinceStartup < end) yield return null;
            yield return Settle(1.5f);
            menu = ClothingStoreMenu.Instance;
            wardrobe.AddCash(300000);
            CallMenu("UpdateCash");
        }

        private IEnumerator LeaveStore()
        {
            menu.Close();
            while (ClothingStoreMenu.IsOpen) yield return null;
            yield return Settle(0.8f);
            ClothingStoreTravel travel = ClothingStoreTravel.Instance;
            travel.Exit();
            float end = Time.realtimeSinceStartup + 40f;
            while ((travel.Inside || travel.Busy) && Time.realtimeSinceStartup < end) yield return null;
            yield return Settle(1f);
            Log($"left the store wearing {Worn()}; designs in memory {look.LoadedDesigns}");
        }

        // The first design of every garment (one per texture folder): tried on, bought, checked, photographed; then back to the
        // category's first item.
        private IEnumerator BuyOneOfEach()
        {
            ClothingCatalog catalog = menu.catalog;
            for (int c = 0; c < catalog.categories.Length; c++)
            {
                ClothingCatalog.Category category = catalog.categories[c];
                CallMenu("ShowCategory", c, false);
                yield return Settle(0.4f);
                string lastGarment = null;
                for (int i = 0; i < category.items.Length; i++)
                {
                    ClothingCatalog.Item item = category.items[i];
                    string garment = item.parts.Length > 0 ? item.parts[0] : null;
                    if (garment == null || garment == lastGarment || item.id == "tops_bare") continue;
                    lastGarment = garment;
                    CallMenu("SelectItem", i);
                    yield return Settle(0.3f);
                    int before = wardrobe.Cash;
                    bool owned = wardrobe.Owns(item);
                    CallMenu("BuyOrWear");
                    yield return Settle(0.3f);
                    bool paid = owned ? wardrobe.Cash == before : wardrobe.Cash == before - item.price;
                    bool worn = wardrobe.EquippedId(category.id) == item.id, right = Check(item, out string problem);
                    Log($"{(worn && paid && right ? "PASS" : "FAIL")} buy {item.id}: worn {worn}, paid {before - wardrobe.Cash}, look {(right ? "ok" : problem)}");
                    ThreeViews("item_" + item.id, category.focus);
                    if (i == 1 || item.id == "tops_hoodie_kings" || item.id == "shoes_boot_1")
                    {
                        yield return Settle(1.2f);
                        ScreenCapture.CaptureScreenshot(Path.Combine(outputFolder, "shop_menu_" + item.id + ".png"));
                        yield return Settle(0.3f);
                    }
                }
                CallMenu("SelectItem", 0);
                CallMenu("BuyOrWear");
                yield return Settle(0.2f);
            }
        }

        private IEnumerator TryEveryDesign()
        {
            ClothingCatalog catalog = menu.catalog;
            int tried = 0, failed = 0, mostLoaded = 0;
            for (int c = 0; c < catalog.categories.Length; c++)
            {
                CallMenu("ShowCategory", c, false);
                for (int i = 0; i < catalog.categories[c].items.Length; i++)
                {
                    ClothingCatalog.Item item = catalog.categories[c].items[i];
                    CallMenu("SelectItem", i);
                    yield return null;
                    yield return null;
                    tried++;
                    mostLoaded = Mathf.Max(mostLoaded, look.LoadedDesigns);
                    if (Check(item, out string problem)) continue;
                    failed++;
                    Log($"FAIL design {item.id}: {problem}");
                }
            }
            CallMenu("ShowCategory", 0, false);
            yield return null;
            Log($"{(failed == 0 ? "PASS" : "FAIL")} tried on {tried} items, {failed} wrong; at most {mostLoaded} designs in memory");
        }

        private IEnumerator BuyOutfit()
        {
            ClothingCatalog catalog = menu.catalog;
            foreach (string id in fullOutfit)
                for (int c = 0; c < catalog.categories.Length; c++)
                    for (int i = 0; i < catalog.categories[c].items.Length; i++)
                    {
                        if (catalog.categories[c].items[i].id != id) continue;
                        CallMenu("ShowCategory", c, false);
                        CallMenu("SelectItem", i);
                        yield return null;
                        CallMenu("BuyOrWear");
                        yield return Settle(0.2f);
                    }
            yield return Settle(1f);
            ScreenCapture.CaptureScreenshot(Path.Combine(outputFolder, "shop_menu_full_outfit.png"));
            yield return Settle(0.3f);
            Log($"outfit: {Worn()}; saved '{PlayerPrefs.GetString("Wardrobe.Equipped")}'");
        }

        private IEnumerator Street()
        {
            player.GetComponent<InvectorGamePlayer>().Teleport(street, 90f);
            yield return Settle(2f);
            foreach (ClothingCatalog.Category category in wardrobe.catalog.categories)
            {
                ClothingCatalog.Item item = wardrobe.catalog.FindItem(category, wardrobe.EquippedId(category.id));
                bool ok = Check(item, out string problem);
                Log($"{(ok ? "PASS" : "FAIL")} street {category.id}: {item?.id} {problem}");
            }
            ThreeViews("street_outfit", ClothingCatalog.Focus.Body);
        }

        private IEnumerator Gun(string id)
        {
            var weapons = player.GetComponent<PlayerWeaponController>();
            var shooter = player.GetComponent<vShooterManager>();
            var arsenal = player.GetComponent<OpenworldCrime.Weapons.PlayerArsenal>();
            OpenworldCrime.Weapons.WeaponDefinition definition = arsenal.Catalog.FindById(id);
            if (definition == null) { Log("FAIL gun: no weapon " + id); yield break; }
            if (!arsenal.OwnsWeapon(definition)) arsenal.GrantWeapon(definition);
            yield return Settle(0.5f);
            player.GetComponent<InvectorGamePlayer>().Teleport(street, 90f);
            weapons.EquipWeapon(definition);
            yield return Settle(2f);
            shooter.alwaysAiming = true;
            yield return Settle(2f);
            var animator = player.GetComponent<Animator>();
            Transform right = animator.GetBoneTransform(HumanBodyBones.RightHand), left = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            vShooterWeapon gun = shooter.CurrentWeapon;
            Vector3 at = player.transform.position + Vector3.up * 1.3f;
            Shot(id + "_aim_side", at + player.transform.right * 2.4f + player.transform.forward * 0.8f, at + player.transform.forward * 0.3f, 40f);
            Shot(id + "_aim_front", at - player.transform.right * 1.2f + player.transform.forward * 2.2f, at, 40f);
            if (gun == null) Log($"FAIL {id}: nothing in the hand");
            else
            {
                float grip = Vector3.Distance(gun.transform.position, right.position);
                float support = gun.handIKTarget != null ? Vector3.Distance(gun.handIKTarget.position, left.position) : -1f;
                Log($"{(weapons.GetCurrentWeaponDefinition() == definition && grip < 0.25f && support < 0.25f ? "PASS" : "FAIL")} {id} '{gun.name}': {grip:F2} m from the right wrist, left wrist {support:F2} m from its grip");
            }
            shooter.alwaysAiming = false;
            yield return Settle(0.5f);
            weapons.Unarm(true);
            yield return Settle(1f);
        }

        // The wet look must follow a change of clothes and dry off again, leaving the normal materials.
        private IEnumerator Rain()
        {
            var weather = FindFirstObjectByType<OpenworldCrime.Environment.WeatherManager>();
            if (weather == null) { Log("rain: no WeatherManager"); yield break; }
            player.GetComponent<InvectorGamePlayer>().Teleport(street, 90f);
            weather.StartRain(1f, 600f);
            float end = Time.realtimeSinceStartup + 60f;
            while (CountWet() == 0 && Time.realtimeSinceStartup < end) yield return null;
            yield return Settle(8f);
            int wet = CountWet();
            ThreeViews("rain_wet_look", ClothingCatalog.Focus.Body);
            ClothingCatalog.Category tops = wardrobe.catalog.categories[0];
            string before = wardrobe.EquippedId(tops.id);
            ClothingCatalog.Item bare = System.Array.Find(tops.items, item => item.id == "tops_bare") ?? tops.items[0];
            wardrobe.BuyOrWear(tops, bare);
            yield return Settle(2f);
            bool bareOk = Check(bare, out string bareProblem);
            int wetBare = CountWet();
            ThreeViews("rain_wet_look_bare", ClothingCatalog.Focus.Body);
            wardrobe.BuyOrWear(tops, wardrobe.catalog.FindItem(tops, before));
            yield return Settle(1f);
            bool backOk = Check(wardrobe.catalog.FindItem(tops, before), out string backProblem);
            weather.StopRain();
            end = Time.realtimeSinceStartup + 150f;
            while (CountWet() > 0 && Time.realtimeSinceStartup < end) yield return null;
            Log($"{(wet > 0 && wetBare > 0 && bareOk && backOk && CountWet() == 0 ? "PASS" : "FAIL")} rain: {wet} wet parts, after taking the top off {wetBare} {bareProblem}, top back on {(backOk ? "ok" : backProblem)}, {CountWet()} still wet after drying");
        }

        private int CountWet()
        {
            int n = 0;
            foreach (SkinnedMeshRenderer r in BodyMeshes()) if (r.sharedMaterial != null && r.sharedMaterial.name.EndsWith("(Wet)")) n++;
            return n;
        }

        private IEnumerator Boat()
        {
            if (boatPrefab == null) { Log("boat: no prefab"); yield break; }
            GameObject spawned = Instantiate(boatPrefab, dockedBoat, Quaternion.Euler(0f, dockedBoatYaw, 0f));
            spawned.GetComponent<BoatController>().SetWater(FindFirstObjectByType<OpenworldCrime.Environment.WaterManager>());
            player.GetComponent<InvectorGamePlayer>().Teleport(dock, dockedBoatYaw - 90f);
            yield return Settle(4f);
            yield return Ride(spawned.GetComponentInChildren<IVehicleController>() as Component, "outfit_boat");
        }

        private Component FindCar()
        {
            RCCVehicleAdapter best = null;
            float bestDistance = float.MaxValue;
            foreach (RCCVehicleAdapter v in FindObjectsByType<RCCVehicleAdapter>(FindObjectsSortMode.None))
            {
                GameObject dummy = Dummy(v);
                if (dummy == null || !v.CanEnter || dummy.GetComponentInChildren<BikeRiderVisual>(true) != null) continue;
                float d = (v.transform.position - player.transform.position).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = v; }
            }
            return best;
        }

        private IEnumerator Ride(Component target, string shot)
        {
            if (!(target is IVehicleController vehicle)) { Log($"FAIL {shot}: no vehicle"); yield break; }
            var seat = player.GetComponent<PlayerVehicleInteraction>();
            Transform enter = vehicle.GetEnterPoint();
            if (target is RCCVehicleAdapter) player.GetComponent<InvectorGamePlayer>().Teleport(enter.position, enter.eulerAngles.y);
            yield return Settle(0.8f);
            bool requested = seat.RequestEnter(vehicle);
            float end = Time.time + 12f;
            while (seat.State != VehicleInteractionState.InVehicle && Time.time < end) yield return null;
            yield return Settle(1.5f);
            GameObject dummy = Dummy(target);
            var shown = new Dictionary<string, SkinnedMeshRenderer>();
            if (dummy != null)
                foreach (SkinnedMeshRenderer r in dummy.GetComponentsInChildren<SkinnedMeshRenderer>(false)) if (r.enabled) shown[r.name] = r;
            int missing = 0, different = 0, worn = 0;
            foreach (SkinnedMeshRenderer r in BodyMeshes())
            {
                worn++;
                if (!shown.TryGetValue(r.name, out SkinnedMeshRenderer copy)) missing++;
                else if (copy.sharedMaterial != r.sharedMaterial) different++;
            }
            bool ok = seat.State == VehicleInteractionState.InVehicle && worn > 0 && missing == 0 && different == 0;
            Log($"{(ok ? "PASS" : "FAIL")} {shot} '{target.name}': requested {requested}, {seat.State}; {worn} worn parts, {shown.Count} on the seat figure, {missing} missing, {different} in another material");
            if (dummy != null)
            {
                Transform head = FindDeep(dummy.transform, "Head");
                Vector3 at = head != null ? head.position - Vector3.up * 0.15f : dummy.transform.position + Vector3.up * 0.55f;
                Transform car = target.transform;
                Vector3 side = Vector3.ProjectOnPlane(at - car.position, car.forward);
                side.y = 0f;
                side = side.sqrMagnitude > 0.02f ? side.normalized : car.right;
                Shot(shot + "_side", at + side * 1.5f + car.forward * 0.5f + Vector3.up * 0.15f, at, 45f);
                Shot(shot + "_front", at + car.forward * 1.9f + side * 0.3f + Vector3.up * 0.45f, at, 40f);
            }
            seat.RequestExit();
            end = Time.time + 10f;
            while (seat.State != VehicleInteractionState.OnFoot && Time.time < end) yield return null;
            yield return Settle(0.5f);
            Log($"  out: {seat.State}");
        }

        // ------------------------------------------------------------------ checks

        // Every part of the item shows, the garment wears the item's own material and its colour texture is there.
        private bool Check(ClothingCatalog.Item item, out string problem)
        {
            problem = "";
            if (item == null) { problem = "no item"; return false; }
            CharacterWardrobeProfile.Design design = null;
            foreach (CharacterWardrobeProfile.Design d in look.Profile.Designs) if (d.itemId == item.id) design = d;
            foreach (string part in item.parts)
            {
                SkinnedMeshRenderer mesh = null;
                foreach (SkinnedMeshRenderer r in player.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name == part) mesh = r;
                if (mesh == null) { problem = $"no mesh {part}"; return false; }
                if (!mesh.gameObject.activeSelf || !mesh.enabled) { problem = $"{part} hidden"; return false; }
                if (mesh.sharedMaterial == null) { problem = $"{part} has no material"; return false; }
                if (design == null || System.Array.IndexOf(design.meshes, part) < 0) continue;
                string material = mesh.sharedMaterial.name;
                if (material != item.id && material != item.id + " (Wet)") { problem = $"{part} wears {material}"; return false; }
                if (mesh.sharedMaterial.GetTexture(BaseMapId) == null) { problem = $"{part} has no colour texture"; return false; }
            }
            return true;
        }

        private List<SkinnedMeshRenderer> BodyMeshes()
        {
            var list = new List<SkinnedMeshRenderer>();
            Transform model = CharacterModelCopy.FindModel(player.transform, out Transform hips);
            if (model != null)
                foreach (SkinnedMeshRenderer r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (CharacterModelCopy.IsShown(r) && CharacterModelCopy.IsBodyPart(r, hips)) list.Add(r);
            return list;
        }

        private string Worn()
        {
            var text = new StringBuilder();
            foreach (ClothingCatalog.Category category in wardrobe.catalog.categories) text.Append(wardrobe.EquippedId(category.id)).Append(' ');
            return text.ToString().Trim();
        }

        private static Transform FindDeep(Transform root, string ending)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.EndsWith(ending, System.StringComparison.Ordinal) && t.GetComponent<Renderer>() == null) return t;
            return null;
        }

        private static GameObject Dummy(Component vehicle)
        {
            FieldInfo field = vehicle.GetType().GetField("driverDummy", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return field != null ? field.GetValue(vehicle) as GameObject : null;
        }

        private void CallMenu(string method, params object[] arguments) =>
            typeof(ClothingStoreMenu).GetMethod(method, Private).Invoke(menu, arguments);

        private static IEnumerator Settle(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            int frames = Mathf.Max(3, Mathf.RoundToInt(seconds * 30f));
            for (int i = 0; i < frames || Time.realtimeSinceStartup < end; i++) yield return null;
        }

        private void Log(string line)
        {
            report.AppendLine(line);
            Debug.Log("[WardrobeTest] " + line);
        }

        // ------------------------------------------------------------------ pictures

        private void ThreeViews(string name, ClothingCatalog.Focus focus)
        {
            float height = 0.95f, distance = 3.3f;
            switch (focus)
            {
                case ClothingCatalog.Focus.Head: height = 1.62f; distance = 1.1f; break;
                case ClothingCatalog.Focus.Torso: height = 1.15f; distance = 2.1f; break;
                case ClothingCatalog.Focus.Legs: height = 0.6f; distance = 2.1f; break;
                case ClothingCatalog.Focus.Feet: height = 0.2f; distance = 1.1f; break;
            }
            Transform t = player.transform;
            Vector3 at = t.position + Vector3.up * height;
            Vector3 from = t.forward;
            Quaternion facing = t.rotation;
            float[] turns = { 0f, 180f, -90f }; // the player turns, the camera stays: no wall gets in the way
            const int w = 480, h = 640;
            var sheet = new Texture2D(w * turns.Length, h, TextureFormat.RGB24, false);
            for (int i = 0; i < turns.Length; i++)
            {
                t.rotation = facing * Quaternion.Euler(0f, turns[i], 0f);
                Texture2D view = Render(at + from * distance + Vector3.up * 0.1f, at, 35f, w, h);
                sheet.SetPixels32(i * w, 0, w, h, view.GetPixels32());
                Destroy(view);
            }
            t.rotation = facing;
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(outputFolder, name + ".png"), sheet.EncodeToPNG());
            Destroy(sheet);
        }

        private void Shot(string name, Vector3 from, Vector3 at, float fov)
        {
            Texture2D picture = Render(from, at, fov, 1280, 720);
            File.WriteAllBytes(Path.Combine(outputFolder, name + ".png"), picture.EncodeToPNG());
            Destroy(picture);
        }

        private static Texture2D Render(Vector3 from, Vector3 at, float fov, int w, int h)
        {
            var cam = new GameObject("WardrobeShotCam").AddComponent<Camera>();
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.03f;
            cam.transform.position = from;
            cam.transform.LookAt(at);
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = rt;
            var picture = new Texture2D(w, h, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            picture.Apply();
            RenderTexture.active = before;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Destroy(cam.gameObject);
            return picture;
        }
    }
}
#endif
