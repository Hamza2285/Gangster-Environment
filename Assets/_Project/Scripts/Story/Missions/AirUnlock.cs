using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.Parachute;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// The air is the story's last reward: the city's helicopters (the airport's and the port's), the parachutes on the tallest
    /// roofs and the helicopters waiting on rooftop helipads are all off - not in the city, not on the map - until the last
    /// mission (Chapter 6) is passed. Its "Mission passed" is followed by three shots, one at a time, like a shop opening:
    /// HELICOPTERS, HELIPADS and PARACHUTES UNLOCKED. Ticking or unticking Chapter 6 in the Missions Manager opens or shuts them
    /// (with no shots). Installed at run time by <see cref="StoryFinaleAddons"/>; the mission's own helicopter and parachute
    /// are not touched.
    /// </summary>
    public class AirUnlock : CityStoryMission
    {
        public const string LastMissionId = "chapter6_betrayal";
        private const string PendingKey = "Story.AirUnlockShotsPending";   // passed, shots not shown yet

        private const string RooftopPadsName = "City 15 Rooftop Helipads";
        private const string RooftopHeliName = "Rooftop Helicopter";
        // Helipads (of the 15 on the roofs) that get a helicopter: spread over the city.
        private static readonly int[] PadsWithHelicopter = { 2, 3, 5, 6, 8 };
        private static readonly float[] PadYaw = { 35f, 120f, 210f, 300f, 75f };
        private static readonly string[] MissionObjects = { "Emelio's Helicopter", "Mission Parachute Pickup" };

        [SerializeField] private float shotSeconds = 4.5f;
        [Tooltip("Seconds after the mission is passed before the shots (its banners come first).")]
        [SerializeField] private float delayAfterPassed = 13f;

        public static bool IsOpen => StoryProgress.IsMissionDone(LastMissionId);

        private readonly List<GameObject> helicopters = new List<GameObject>();
        private readonly List<GameObject> parachutes = new List<GameObject>();
        private readonly List<GameObject> rooftopHelicopters = new List<GameObject>();
        private readonly List<Transform> pads = new List<Transform>();
        private bool applied, open, showing;
        private float passedAt = -999f, nextCheck;

        protected override void OnEnable()
        {
            base.OnEnable();
            StoryProgress.OnMissionCompleted += HandleMissionCompleted;
        }

        protected override void OnDisable()
        {
            StoryProgress.OnMissionCompleted -= HandleMissionCompleted;
            base.OnDisable();
            if (showing) { shots.End(); MissionHud.SetCutscene(false); showing = false; }
        }

        private void Start()
        {
            foreach (HelicopterController h in FindObjectsByType<HelicopterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (h.gameObject.scene == gameObject.scene && !IsMissionObject(h.name)) helicopters.Add(h.gameObject);
            foreach (ParachutePickup p in FindObjectsByType<ParachutePickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (p.gameObject.scene == gameObject.scene && !IsMissionObject(p.name)) parachutes.Add(p.gameObject);
            foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == RooftopPadsName && t.gameObject.scene == gameObject.scene)
                {
                    foreach (Transform pad in t) pads.Add(pad);
                    break;
                }
            Apply(IsOpen);
        }

        private void HandleMissionCompleted(string missionId)
        {
            if (missionId != LastMissionId) return;
            PlayerPrefs.SetInt(PendingKey, 1);
            PlayerPrefs.Save();
            passedAt = Time.time;
            Apply(true);
        }

        private void Update()
        {
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + 1f;
            bool now = IsOpen;
            if (!applied || now != open) Apply(now);
            if (!now && PlayerPrefs.HasKey(PendingKey)) { PlayerPrefs.DeleteKey(PendingKey); PlayerPrefs.Save(); }
            if (now && !showing && PlayerPrefs.GetInt(PendingKey, 0) == 1 && Time.time - passedAt > delayAfterPassed && CanCall())
                StartCoroutine(ShowShots());
        }

        /// <summary>A new game: no unlock shots left over from the last one.</summary>
        public static void Forget() => PlayerPrefs.DeleteKey(PendingKey);

        // ------------------------------------------------------------------ open / shut

        private void Apply(bool isOpen)
        {
            applied = true;
            open = isOpen;
            foreach (GameObject heli in helicopters) SetShown(heli, isOpen);
            foreach (GameObject chute in parachutes) SetShown(chute, isOpen);
            // On the maps (place icons are off until the story opens them).
            foreach (GameObject heli in helicopters) SetOnMap(heli, isOpen);
            foreach (GameObject chute in parachutes) SetOnMap(chute, isOpen);
            if (isOpen)
            {
                SpawnRooftopHelicopters();
                foreach (GameObject heli in rooftopHelicopters) SetOnMap(heli, true);
            }
            else
            {
                for (int i = rooftopHelicopters.Count - 1; i >= 0; i--)
                {
                    GameObject heli = rooftopHelicopters[i];
                    if (heli == null) { rooftopHelicopters.RemoveAt(i); continue; }
                    if (PlayerIsIn(heli)) continue;
                    Destroy(heli);
                    rooftopHelicopters.RemoveAt(i);
                }
            }
        }

        private void SetShown(GameObject thing, bool shown)
        {
            if (thing == null || thing.activeSelf == shown) return;
            if (!shown && PlayerIsIn(thing)) return;   // never take away the one he is flying
            thing.SetActive(shown);
        }

        private static void SetOnMap(GameObject thing, bool shown)
        {
            if (thing == null) return;
            foreach (OpenworldCrime.UI.MapBlip blip in thing.GetComponentsInChildren<OpenworldCrime.UI.MapBlip>(true)) blip.StoryUnlocked = shown;
        }

        private bool PlayerIsIn(GameObject vehicle)
        {
            if (!FindPlayer() || driver.State != VehicleInteractionState.InVehicle) return false;
            var current = driver.CurrentVehicle as Component;
            return current != null && current.gameObject == vehicle;
        }

        private void SpawnRooftopHelicopters()
        {
            if (rooftopHelicopters.Count > 0 || pads.Count == 0) return;
            var mission = FindFirstObjectByType<BetrayalMission>(FindObjectsInactive.Include);
            GameObject prefab = mission != null && mission.Data != null ? mission.Data.helicopterPrefab : null;
            if (prefab == null)
            {
                Debug.LogWarning($"[{nameof(AirUnlock)}] No helicopter prefab (Chapter 6 data): the rooftop helipads stay empty.", this);
                return;
            }
            for (int i = 0; i < PadsWithHelicopter.Length; i++)
            {
                Transform pad = FindPad(PadsWithHelicopter[i]);
                if (pad == null) continue;
                Vector3 at = PadCentre(pad);
                // Down onto the roof under the pad (its marking is a flat sheet).
                if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore)) at.y = hit.point.y;
                GameObject heli = Instantiate(prefab, at + Vector3.up * 0.15f, Quaternion.Euler(0f, PadYaw[i % PadYaw.Length], 0f));
                heli.name = RooftopHeliName + " " + PadsWithHelicopter[i];
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(heli, gameObject.scene);
                rooftopHelicopters.Add(heli);
            }
        }

        private Transform FindPad(int number)
        {
            string prefix = "Roof helipad " + number + " ";
            foreach (Transform pad in pads) if (pad != null && pad.name.StartsWith(prefix)) return pad;
            return null;
        }

        private static Vector3 PadCentre(Transform pad)
        {
            var r = pad.GetComponentInChildren<Renderer>();
            return r != null ? r.bounds.center : pad.position;
        }

        private static bool IsMissionObject(string name)
        {
            foreach (string n in MissionObjects) if (name == n) return true;
            return false;
        }

        // ------------------------------------------------------------------ the three shots

        private IEnumerator ShowShots()
        {
            showing = true;
            Vector3 me = GamePlayer.Current != null ? GamePlayer.Current.transform.position : Vector3.zero;

            GameObject heli = Nearest(helicopters, me);
            if (heli != null)
                yield return Shot("HELICOPTERS UNLOCKED", "Get in and fly - they are on your map", heli.transform.position, 20f, 7f, 2f);

            GameObject roof = Nearest(rooftopHelicopters, me);
            if (roof != null && PlayerReady())
                yield return Shot("HELIPADS UNLOCKED", "Helicopters wait on the rooftops", roof.transform.position, 26f, 12f, 1.5f);

            GameObject chute = Nearest(parachutes, me);
            if (chute != null && PlayerReady())
                yield return Shot("PARACHUTES UNLOCKED", "Grab one on the tallest roofs and jump", chute.transform.position, 9f, 3.5f, 1f);

            if (PlayerReady())
            {
                PlayerPrefs.DeleteKey(PendingKey);
                PlayerPrefs.Save();
            }
            showing = false;
        }

        private IEnumerator Shot(string title, string subtitle, Vector3 target, float distance, float height, float lookUp)
        {
            Vector3 look = target + Vector3.up * lookUp;
            Vector3 from = ShotPosition(look, distance, height);
            yield return ShowUnlockedShot(title, subtitle, from, Vector3.Lerp(from, look, 0.25f), look, shotSeconds);
        }

        // Around the target, the first place with a clear view of it.
        private static Vector3 ShotPosition(Vector3 look, float distance, float height)
        {
            const int solid = ~((1 << 2) | (1 << 8) | (1 << 9) | (1 << 15) | (1 << 19));   // not ignore-raycast, traffic, player, body parts, cars
            Vector3 first = look + new Vector3(distance, height, 0f);
            foreach (float d in new[] { distance, distance * 0.7f })
                for (int a = 0; a < 8; a++)
                {
                    Vector3 dir = Quaternion.Euler(0f, a * 45f + 20f, 0f) * Vector3.forward;
                    Vector3 p = look + dir * d + Vector3.up * height;
                    if (a == 0 && d == distance) first = p;
                    if (!Physics.Linecast(p, look, solid, QueryTriggerInteraction.Ignore) && !Physics.CheckSphere(p, 0.6f, solid, QueryTriggerInteraction.Ignore)) return p;
                }
            return first;
        }

        private static GameObject Nearest(List<GameObject> things, Vector3 to)
        {
            GameObject best = null;
            float bestDistance = float.MaxValue;
            foreach (GameObject t in things)
            {
                if (t == null || !t.activeInHierarchy) continue;
                float d = (t.transform.position - to).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = t; }
            }
            return best;
        }
    }
}
