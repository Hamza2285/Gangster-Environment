#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Invector.vCharacterController;
using Invector.vShooter;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Editor-only QA helper for a player model swap (PlayerModelReplacement): portrait shots, then walk / run / sprint, jump,
    /// crouch, punch, pistol aim, a car and a bike ride (seated figure shots), ragdoll and get-up, swimming and a switch to
    /// the other character and back, each with a screenshot and a line in the report. Added at run time only; not part of any
    /// scene or build.
    /// </summary>
    public class PlayerModelTestRunner : MonoBehaviour
    {
        public string outputFolder = "Captures/JasonSwap";
        public Vector3 home = new Vector3(520f, 27.72f, 203.5f);
        public Vector3 swimSpot = new Vector3(259.09f, 24.6f, 281f);
        public GameObject bikePrefab;
        public bool Done { get; private set; }
        public string Report => report.ToString();

        private readonly StringBuilder report = new StringBuilder();
        private GameObject player;
        private vThirdPersonController controller;
        private vShooterMeleeInput input;
        private PlayerVehicleInteraction vehicles;
        private InvectorGamePlayer game;
        private Animator animator;
        private Vector3 driveInput;
        private bool drive, sprint;

        private string[] steps = new string[0];

        /// <summary>Runs the named steps (portraits, locomotion, punch, pistol, car, bike, ragdoll, swim, switch); none = all.</summary>
        public static PlayerModelTestRunner Begin(GameObject player, GameObject bikePrefab, params string[] steps)
        {
            var runner = new GameObject(nameof(PlayerModelTestRunner)).AddComponent<PlayerModelTestRunner>();
            runner.player = player;
            runner.bikePrefab = bikePrefab;
            runner.steps = steps ?? new string[0];
            return runner;
        }

        // Started here rather than in Begin so fields set right after Begin (outputFolder) are used.
        private void Start() => StartCoroutine(Run());

        // After Invector read the real input, so the scripted input wins.
        private void Update()
        {
            if (!drive || controller == null) return;
            controller.input = driveInput;
            controller.isSprinting = sprint;
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(outputFolder);
            Bind(player);
            yield return Step("portraits", Portraits());
            yield return Step("locomotion", Locomotion());
            yield return Step("punch", Punch());
            yield return Step("pistol", Pistol());
            yield return Step("car", Ride(false));
            yield return Step("bike", Ride(true));
            yield return Step("ragdoll", Ragdoll());
            yield return Step("swim", Swim());
            yield return Step("switch", SwitchAndBack());
            File.WriteAllText(Path.Combine(outputFolder, "test_report.txt"), report.ToString());
            Done = true;
        }

        private IEnumerator Step(string name, IEnumerator body)
        {
            if (steps.Length > 0 && System.Array.IndexOf(steps, name) < 0) yield break;
            Log("== " + name);
            while (true)
            {
                object current;
                try
                {
                    if (!body.MoveNext()) break;
                    current = body.Current;
                }
                catch (System.Exception e)
                {
                    Log(name + " FAILED with " + e.GetType().Name + ": " + e.Message);
                    break;
                }
                yield return current;
            }
            drive = false;
            sprint = false;
            if (controller != null) { controller.input = Vector3.zero; controller.isSprinting = false; }
        }

        private void Bind(GameObject p)
        {
            player = p;
            controller = p.GetComponent<vThirdPersonController>();
            input = p.GetComponent<vShooterMeleeInput>();
            vehicles = p.GetComponent<PlayerVehicleInteraction>();
            game = p.GetComponent<InvectorGamePlayer>();
            animator = p.GetComponent<Animator>();
        }

        private IEnumerator Portraits()
        {
            game.Teleport(home, 90f);
            yield return Settle(1.5f);
            Transform t = player.transform;
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Vector3 chest = t.position + Vector3.up * 0.95f;
            Shot("front", chest + t.forward * 3.4f + Vector3.up * 0.1f, chest, 35f);
            Shot("side", chest + t.right * 3.4f + Vector3.up * 0.1f, chest, 35f);
            Shot("back", chest - t.forward * 3.4f + Vector3.up * 0.1f, chest, 35f);
            Vector3 face = head.position + Vector3.up * 0.08f;
            Shot("face", face + t.forward * 0.75f, face, 30f);
            Shot("face_three_quarter", face + (t.forward + t.right * 0.7f).normalized * 0.8f, face, 30f);
            int triangles = 0, parts = 0;
            var names = new List<string>();
            foreach (SkinnedMeshRenderer r in player.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!r.enabled || r.transform.IsChildOf(animator.GetBoneTransform(HumanBodyBones.Hips))) continue;
                parts++;
                for (int sub = 0; sub < r.sharedMesh.subMeshCount; sub++) triangles += (int)r.sharedMesh.GetIndexCount(sub) / 3;
                names.Add(r.name);
            }
            float crown = 0f;
            foreach (SkinnedMeshRenderer r in player.GetComponentsInChildren<SkinnedMeshRenderer>(false)) crown = Mathf.Max(crown, r.bounds.max.y);
            Log($"visible body parts {parts} ({string.Join(", ", names)}), {triangles} triangles; head bone {head.position.y - t.position.y:F2} m above the feet, render bounds top {crown - t.position.y:F2} m");
        }

        private IEnumerator Locomotion()
        {
            game.Teleport(home, 90f);
            yield return Settle(1f);
            input.lockMoveInput = true;
            float[] amounts = { 0.5f, 1f, 1f };
            string[] gaits = { "walk", "run", "sprint" };
            for (int i = 0; i < gaits.Length; i++)
            {
                game.Teleport(home, 90f);
                yield return Settle(0.4f);
                drive = true;
                sprint = gaits[i] == "sprint";
                driveInput = Vector3.forward * amounts[i];
                Vector3 from = player.transform.position;
                float start = Time.time;
                yield return Settle(1.6f);
                float speed = Flat(player.transform.position - from).magnitude / Mathf.Max(0.01f, Time.time - start);
                ShotMain(gaits[i]);
                Log($"{gaits[i]}: {speed:F2} m/s, grounded {controller.isGrounded}");
                drive = false;
                driveInput = Vector3.zero;
                yield return Settle(0.6f);
            }
            game.Teleport(home, 90f);
            yield return Settle(0.6f);
            float y0 = player.transform.position.y, peak = y0;
            controller.Jump();
            float end = Time.time + 1.4f;
            bool shot = false;
            while (Time.time < end)
            {
                peak = Mathf.Max(peak, player.transform.position.y);
                if (!shot && Time.time > end - 1.0f) { ShotMain("jump"); shot = true; }
                yield return null;
            }
            Log($"jump: peak {peak - y0:F2} m, grounded after {controller.isGrounded}");
            controller.Crouch();
            yield return Settle(1.2f);
            ShotMain("crouch");
            Shot("crouch_side", player.transform.position + player.transform.right * 3f + Vector3.up * 0.8f, player.transform.position + Vector3.up * 0.6f, 35f);
            Log($"crouch: isCrouching {controller.isCrouching}");
            controller.Crouch();
            yield return Settle(0.8f);
            input.lockMoveInput = false;
        }

        private IEnumerator Punch()
        {
            game.Teleport(home, 90f);
            player.GetComponent<PlayerWeaponController>().Unarm(true);
            yield return Settle(1f);
            Transform t = player.transform;
            for (int attack = 0; attack < 2; attack++)
            {
                if (attack == 0) input.TriggerWeakAttack(); else input.TriggerStrongAttack();
                for (int i = 0; i < 4; i++)
                {
                    yield return Settle(0.12f);
                    Vector3 c = t.position + t.forward * 0.4f + Vector3.up * 1.2f;
                    Shot($"punch{attack}_{i}_side", t.position + t.right * 2.6f + t.forward * 0.6f + Vector3.up * 1.2f, c, 40f);
                    Shot($"punch{attack}_{i}_front", c + t.forward * 2.6f + t.right * 0.4f, c, 40f);
                }
                Log($"punch {(attack == 0 ? "weak" : "strong")}: attacking {input.isAttacking}");
                yield return Settle(1f);
            }
            yield return Settle(1f);
        }

        private IEnumerator Pistol()
        {
            var arsenal = player.GetComponent<OpenworldCrime.Weapons.PlayerArsenal>();
            var weapons = player.GetComponent<PlayerWeaponController>();
            var shooter = player.GetComponent<vShooterManager>();
            OpenworldCrime.Weapons.WeaponDefinition pistol = arsenal.Catalog.FindById("pistol");
            game.Teleport(home, 90f);
            weapons.EquipWeapon(pistol);
            yield return Settle(1.6f);
            shooter.alwaysAiming = true;
            yield return Settle(2f);
            ShotMain("pistol_aim");
            Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            vShooterWeapon gun = shooter.CurrentWeapon;
            Log($"pistol: in hand {(gun != null ? Vector3.Distance(gun.transform.position, hand.position).ToString("F2") + " m from the wrist" : "none")}, " +
                $"aim error {(gun != null ? Vector3.Angle(gun.muzzle.forward, Camera.main.transform.forward).ToString("F1") : "-")} deg");
            if (gun != null)
            {
                gun.Shoot(gun.muzzle.position, gun.muzzle.position + gun.muzzle.forward * 30f, controller.transform);
                yield return null;
                Transform t = player.transform;
                Shot("pistol_fire_side", t.position + t.right * 2.4f + t.forward * 0.8f + Vector3.up * 1.4f, hand.position + t.forward * 0.2f, 40f);
            }
            shooter.alwaysAiming = false;
            yield return Settle(0.6f);
            weapons.Unarm(true);
            yield return Settle(0.6f);
        }

        private IEnumerator Ride(bool bike)
        {
            RCCVehicleAdapter vehicle = FindVehicle(bike);
            if (vehicle == null && bike && bikePrefab != null)
            {
                GameObject spawned = Instantiate(bikePrefab, home + Vector3.forward * 6f + Vector3.up * 0.3f, Quaternion.Euler(0f, 90f, 0f));
                vehicle = spawned.GetComponentInChildren<RCCVehicleAdapter>();
                yield return Settle(1f);
            }
            if (vehicle == null) { Log((bike ? "bike" : "car") + ": none found"); yield break; }
            Transform enter = vehicle.GetEnterPoint();
            game.Teleport(enter.position, enter.eulerAngles.y);
            yield return Settle(0.8f);
            bool requested = vehicles.RequestEnter(vehicle);
            float end = Time.time + 12f;
            while (vehicles.State != VehicleInteractionState.InVehicle && Time.time < end) yield return null;
            yield return Settle(1.5f);
            Log($"{(bike ? "bike" : "car")} '{vehicle.name}': requested {requested}, state {vehicles.State}");
            GameObject dummy = GetDummy(vehicle);
            if (dummy != null)
            {
                Transform car = vehicle.transform;
                Vector3 seat = dummy.transform.position + Vector3.up * 0.5f;
                Vector3 side = Flat(seat - car.position);
                if (side.sqrMagnitude < 0.01f || bike) side = car.right;
                side = Vector3.ProjectOnPlane(side, car.forward).normalized;
                Shot(bike ? "bike_rider" : "car_seat", seat + side * (bike ? 2.6f : 2.2f) + car.forward * 0.6f + Vector3.up * 0.35f, seat, 40f);
                int shown = 0;
                var names = new List<string>();
                foreach (SkinnedMeshRenderer r in dummy.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                    if (r.enabled) { shown++; if (names.Count < 20) names.Add(r.name); }
                Log($"  seated figure: {shown} shown parts ({string.Join(", ", names)})");
            }
            ShotMain(bike ? "bike_camera" : "car_camera");
            vehicles.RequestExit();
            end = Time.time + 10f;
            while (vehicles.State != VehicleInteractionState.OnFoot && Time.time < end) yield return null;
            yield return Settle(1f);
            Log($"  exit: state {vehicles.State}, model shown {CountShown(player)} parts");
            ShotMain(bike ? "bike_exit" : "car_exit");
        }

        private IEnumerator Ragdoll()
        {
            game.Teleport(home, 90f);
            yield return Settle(1f);
            var ragdoll = player.GetComponent<vRagdoll>();
            ragdoll.ActivateRagdoll();
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 side = player.transform.right;
            float[] times = { 0.3f, 0.6f, 1.2f, 2.5f };
            float waited = 0f;
            for (int i = 0; i < times.Length; i++)
            {
                yield return Settle(times[i] - waited);
                waited = times[i];
                Shot($"ragdoll_{i}", hips.position + side * 3f + Vector3.up * 1.2f, hips.position, 40f);
            }
            float limbs = MaxLimbGap();
            Log($"ragdoll: active {ragdoll.isActive}, largest gap between a body and its joint anchor {limbs:F3} m");
            float end = Time.time + 12f;
            while ((ragdoll.isActive || !controller.isGrounded) && Time.time < end) yield return null;
            yield return Settle(2f);
            Log($"get up: ragdoll active {ragdoll.isActive}, grounded {controller.isGrounded}, animator {animator.enabled}");
            ShotMain("ragdoll_getup");
        }

        private IEnumerator Swim()
        {
            game.Teleport(swimSpot, 0f);
            yield return Settle(3f);
            var swim = player.GetComponent<PlayerSwimController>();
            ShotMain("swim");
            Log($"swim: swimming {(swim != null ? swim.IsSwimming.ToString() : "no swim controller")}, y {player.transform.position.y:F2}");
            drive = true;
            driveInput = Vector3.forward;
            yield return Settle(1.5f);
            ShotMain("swim_moving");
            drive = false;
            game.Teleport(home, 90f);
            yield return Settle(2f);
        }

        private IEnumerator SwitchAndBack()
        {
            CharacterSwitcher switcher = CharacterSwitcher.Instance;
            if (switcher == null) { Log("switch: no CharacterSwitcher"); yield break; }
            MethodInfo switchTo = typeof(CharacterSwitcher).GetMethod("SwitchTo", BindingFlags.Instance | BindingFlags.NonPublic);
            int jason = System.Array.IndexOf(switcher.characters, player.GetComponent<PlayableCharacter>());
            int other = jason == 0 ? 1 : 0;
            yield return switcher.StartCoroutine((IEnumerator)switchTo.Invoke(switcher, new object[] { other }));
            float end = Time.time + 20f;
            while (switcher.Busy && Time.time < end) yield return null;
            yield return Settle(1.5f);
            PlayableCharacter now = switcher.Current;
            Log($"switch: now playing {(now != null ? now.id : "nobody")}");
            ShotMain("switch_other");
            yield return switcher.StartCoroutine((IEnumerator)switchTo.Invoke(switcher, new object[] { jason }));
            end = Time.time + 20f;
            while (switcher.Busy && Time.time < end) yield return null;
            yield return Settle(2f);
            now = switcher.Current;
            Log($"switch back: now playing {(now != null ? now.id : "nobody")}, model shown {CountShown(player)} parts, avatar {animator.avatar.name}");
            ShotMain("switch_back");
        }

        // ------------------------------------------------------------------ helpers

        private RCCVehicleAdapter FindVehicle(bool bike)
        {
            RCCVehicleAdapter best = null;
            float bestDistance = float.MaxValue;
            foreach (RCCVehicleAdapter v in FindObjectsByType<RCCVehicleAdapter>(FindObjectsSortMode.None))
            {
                GameObject dummy = GetDummy(v);
                bool isBike = dummy != null && dummy.GetComponentInChildren<BikeRiderVisual>(true) != null;
                if (isBike != bike || !v.CanEnter) continue;
                float d = (v.transform.position - home).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = v; }
            }
            return best;
        }

        private static GameObject GetDummy(Component vehicle)
        {
            FieldInfo field = vehicle.GetType().GetField("driverDummy", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return field != null ? field.GetValue(vehicle) as GameObject : null;
        }

        private float MaxLimbGap()
        {
            float max = 0f;
            foreach (CharacterJoint j in player.GetComponentsInChildren<CharacterJoint>())
            {
                if (j.connectedBody == null) continue;
                Vector3 a = j.transform.TransformPoint(j.anchor);
                Vector3 b = j.connectedBody.transform.TransformPoint(j.connectedAnchor);
                max = Mathf.Max(max, Vector3.Distance(a, b));
            }
            return max;
        }

        private static int CountShown(GameObject p)
        {
            int n = 0;
            foreach (SkinnedMeshRenderer r in p.GetComponentsInChildren<SkinnedMeshRenderer>(false)) if (r.enabled) n++;
            return n;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        private static IEnumerator Settle(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            int frames = Mathf.Max(3, Mathf.RoundToInt(seconds * 30f));
            for (int i = 0; i < frames || Time.realtimeSinceStartup < end; i++) yield return null;
        }

        private void Log(string line)
        {
            report.AppendLine(line);
            Debug.Log("[PlayerModelTest] " + line);
        }

        private void Shot(string name, Vector3 from, Vector3 lookAt, float fov)
        {
            var go = new GameObject("TestShotCam");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.03f;
            go.transform.position = from;
            go.transform.LookAt(lookAt);
            Save(cam, name);
            Destroy(go);
        }

        private void ShotMain(string name)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            RenderTexture old = cam.targetTexture;
            Save(cam, name + "_view");
            cam.targetTexture = old;
        }

        private void Save(Camera cam, string name)
        {
            const int w = 1280, h = 720;
            var rt = RenderTexture.GetTemporary(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(outputFolder, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }
    }
}
#endif
