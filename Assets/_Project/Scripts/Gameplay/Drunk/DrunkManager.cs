using System;
using OpenworldCrime.Player;
using OpenworldCrime.Story.Missions;
using UnityEngine;

namespace OpenworldCrime.Gameplay
{
    /// <summary>
    /// Owns how drunk the player is (global player state, one per gameplay scene under ///Manager///, installed by
    /// <see cref="GameplayRuntimeAddons"/> from the DrunkSystem prefab). Drinks bought at a bar are counted and wear off one
    /// at a time (<see cref="drinkDecaySeconds"/> after the last drink), so drinking slowly never adds up. Reaching
    /// <see cref="drinksToGetDrunk"/> makes the player drunk for <see cref="drunkSeconds"/>; every further drink restarts
    /// that timer. <see cref="Intensity"/> (0..1, eased in and out) drives the screen, camera and motion effects, which
    /// only read it. Dying, switching character, a mission start or a story cutscene sobers the player up at once.
    /// </summary>
    [DisallowMultipleComponent]
    public class DrunkManager : MonoBehaviour
    {
        [Header("Drinks")]
        [Tooltip("Drinks in a row that make the player drunk.")]
        [SerializeField, Min(1)] private int drinksToGetDrunk = 5;
        [Tooltip("One drink wears off this long after the last drink (and every interval after that).")]
        [SerializeField, Min(1f)] private float drinkDecaySeconds = 60f;

        [Header("Drunk")]
        [Tooltip("How long the drunk effect lasts after the last drink.")]
        [SerializeField, Min(1f)] private float drunkSeconds = 60f;
        [Tooltip("Seconds for the effect to build up after getting drunk.")]
        [SerializeField, Min(0.1f)] private float fadeInSeconds = 3f;
        [Tooltip("The effect eases out over the last seconds of the drunk time.")]
        [SerializeField, Min(0.1f)] private float fadeOutSeconds = 5f;

        public static DrunkManager Instance { get; private set; }

        /// <summary>Drinks currently counted (after decay). Raised on every change.</summary>
        public static event Action<int> OnDrinksChanged;
        /// <summary>Raised when the player gets drunk (true) and when it has fully worn off or was cleared (false).</summary>
        public static event Action<bool> OnDrunkChanged;

        public int Drinks { get; private set; }
        public int DrinksToGetDrunk => drinksToGetDrunk;
        public bool IsDrunk { get; private set; }
        /// <summary>0 = sober, 1 = fully drunk; eased at both ends.</summary>
        public float Intensity { get; private set; }
        public float DrunkSecondsLeft => IsDrunk ? Mathf.Max(0f, drunkTimer) : 0f;

        private float drunkTimer;
        private float decayTimer;
        private float rise;
        private PlayerHealth hookedHealth;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning($"[{nameof(DrunkManager)}] A second DrunkManager on '{name}' was removed.", this);
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnEnable()
        {
            MissionHud.OnCutscene += HandleCutscene;
            PackageDropMission.OnMissionStarted += HandlePackageDropStarted;
            HitListMission.OnMissionStarted += HandleHitListStarted;
            InvectorGamePlayer.OnPlayerActivated += HandlePlayerActivated;
            PlayableCharacter current = PlayableCharacter.Current;
            HookHealth(current != null ? current.GetComponent<PlayerHealth>() : null);
        }

        private void OnDisable()
        {
            MissionHud.OnCutscene -= HandleCutscene;
            PackageDropMission.OnMissionStarted -= HandlePackageDropStarted;
            HitListMission.OnMissionStarted -= HandleHitListStarted;
            InvectorGamePlayer.OnPlayerActivated -= HandlePlayerActivated;
            HookHealth(null);
            SoberUp();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            OnDrinksChanged = null;
            OnDrunkChanged = null;
        }

        /// <summary>Counts one drink (called by a bar after it was paid for).</summary>
        public void AddDrink()
        {
            Drinks++;
            decayTimer = drinkDecaySeconds;
            if (IsDrunk) drunkTimer = drunkSeconds;
            else if (Drinks >= drinksToGetDrunk)
            {
                IsDrunk = true;
                drunkTimer = drunkSeconds;
                rise = 0f;
                OnDrunkChanged?.Invoke(true);
            }
            OnDrinksChanged?.Invoke(Drinks);
        }

        /// <summary>Clears drinks and the drunk effect at once (death, cutscene, mission start, character switch).</summary>
        public void SoberUp()
        {
            if (!IsDrunk && Drinks == 0) return;
            bool wasDrunk = IsDrunk;
            IsDrunk = false;
            Intensity = 0f;
            rise = 0f;
            drunkTimer = 0f;
            Drinks = 0;
            if (wasDrunk) OnDrunkChanged?.Invoke(false);
            OnDrinksChanged?.Invoke(0);
        }

        // Per-frame only while drinks are counted: the drunk timer, the eased intensity and the drink decay.
        private void Update()
        {
            if (IsDrunk)
            {
                float deltaTime = Time.deltaTime;
                drunkTimer -= deltaTime;
                rise = Mathf.MoveTowards(rise, 1f, deltaTime / fadeInSeconds);
                float raw = Mathf.Min(rise, Mathf.Clamp01(drunkTimer / fadeOutSeconds));
                Intensity = Mathf.SmoothStep(0f, 1f, raw);
                if (drunkTimer <= 0f) SoberUp(); // the drink count goes with it: the player has slept it off
                return;
            }
            if (Drinks == 0) return;
            decayTimer -= Time.deltaTime;
            if (decayTimer > 0f) return;
            decayTimer = drinkDecaySeconds;
            Drinks--;
            OnDrinksChanged?.Invoke(Drinks);
        }

        private void HookHealth(PlayerHealth health)
        {
            if (hookedHealth == health) return;
            if (hookedHealth != null) hookedHealth.OnDied -= SoberUp;
            hookedHealth = health;
            if (hookedHealth != null) hookedHealth.OnDied += SoberUp;
        }

        private void HandlePlayerActivated(InvectorGamePlayer player)
        {
            SoberUp();
            HookHealth(player != null ? player.GetComponent<PlayerHealth>() : null);
        }

        private void HandleCutscene(bool on)
        {
            if (on) SoberUp();
        }

        private void HandlePackageDropStarted(PackageDropMission mission) => SoberUp();

        private void HandleHitListStarted(HitListMission mission) => SoberUp();
    }
}
