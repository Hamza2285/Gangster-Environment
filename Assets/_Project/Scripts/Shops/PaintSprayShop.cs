using System;
using System.Collections;
using OpenworldCrime.Economy;
using OpenworldCrime.Player;
using OpenworldCrime.Story;
using OpenworldCrime.Story.Missions;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Shops
{
    /// <summary>
    /// A drive-in paint shop (one per spot, not a Singleton): drive a car into the bay and stop, pick a colour on the touch
    /// panel, the shutter goes dark for a moment and the car comes back in the new colour (<see cref="VehiclePaintVariants"/>).
    /// Costs <see cref="price"/> (nothing while a <see cref="Sponsor"/> pays, e.g. Don Emelio in Chapter 5). Shut, with no
    /// marker or map blip, until the story opens it: Chapter 5 sends Jason here; open for good after (<see cref="IsOpen"/>).
    /// Raises <see cref="OnCarPainted"/>. Update only checks the player's car while the shop is open.
    /// </summary>
    [DisallowMultipleComponent]
    public class PaintSprayShop : MonoBehaviour
    {
        public const string PrefabResource = "Shops/PaintSprayShop";

        [Header("Shop")]
        [SerializeField, Min(0)] private int price = 500;
        [Tooltip("The car is in the bay within this distance (m) of the shop's position.")]
        [SerializeField, Min(1f)] private float bayRadius = 4.2f;
        [Tooltip("And slower than this (m/s).")]
        [SerializeField, Min(0.2f)] private float maxSpeed = 1.5f;
        [Tooltip("Seconds behind the dark screen while the car is sprayed.")]
        [SerializeField, Min(0.2f)] private float spraySeconds = 1.6f;

        [Header("Story lock")]
        [Tooltip("Open once this story mission is done...")]
        [SerializeField] private string storyMissionId = "chapter5_showroom_race";
        [Tooltip("...or has reached this checkpoint (the paint step).")]
        [SerializeField] private int openFromCheckpoint = 3;

        [Header("Parts")]
        [Tooltip("Marker, sign and map blip: shown only while the shop is open.")]
        [SerializeField] private GameObject openVisuals;
        [Tooltip("Spray mist played behind the dark screen.")]
        [SerializeField] private ParticleSystem sprayMist;
        [SerializeField] private AudioSource sprayAudio;
        [SerializeField] private PaintShopView viewPrefab;

        /// <summary>A car got a new colour: the car and the colour index.</summary>
        public static event Action<RCCVehicleAdapter, int> OnCarPainted;
        private static event Action OnRefresh;

        /// <summary>Who pays for the next paint job (null: the player pays). Set and cleared by the story.</summary>
        public static string Sponsor { get; private set; }

        public static void SetSponsor(string who) => Sponsor = string.IsNullOrEmpty(who) ? null : who;

        /// <summary>The story changed (a checkpoint): every paint shop checks whether it is open now.</summary>
        public static void RefreshAll() => OnRefresh?.Invoke();

        public bool IsOpen => StoryProgress.IsMissionDone(storyMissionId) || StoryProgress.GetMissionCheckpoint(storyMissionId) >= openFromCheckpoint;
        public Vector3 BayPosition => transform.position;
        public float BayYaw => transform.eulerAngles.y;

        private PaintShopView view;
        private RCCVehicleAdapter carInBay;
        private bool painting;
        private Transform interactionOwner;
        private PlayerVehicleInteraction interaction;

        private void Awake()
        {
            if (viewPrefab != null)
            {
                view = Instantiate(viewPrefab, transform);
                view.name = viewPrefab.name;
                view.Hide();
                view.OnColourChosen += HandleColourChosen;
                view.OnClosed += HandleClosed;
            }
            else Debug.LogError($"[{nameof(PaintSprayShop)}] No colour panel on '{name}'.", this);
        }

        private void OnEnable()
        {
            OnRefresh += Apply;
            StoryProgress.OnMissionCompleted += HandleMissionCompleted;
            Apply();
        }

        private void OnDisable()
        {
            OnRefresh -= Apply;
            StoryProgress.OnMissionCompleted -= HandleMissionCompleted;
            PlayerVehicleInteraction.SetExitLock(this, false);
        }

        private void OnDestroy()
        {
            if (view == null) return;
            view.OnColourChosen -= HandleColourChosen;
            view.OnClosed -= HandleClosed;
        }

        private void HandleMissionCompleted(string missionId) => Apply();

        private void Apply()
        {
            bool open = IsOpen;
            if (openVisuals != null && openVisuals.activeSelf != open) openVisuals.SetActive(open);
            if (!open && view != null) view.Hide();
        }

        private void Update()
        {
            if (painting || view == null || openVisuals != null && !openVisuals.activeSelf) return;
            RCCVehicleAdapter car = PlayerCarInBay();
            if (car != carInBay)
            {
                carInBay = car;
                var paint = car != null ? car.GetComponent<VehiclePaintVariants>() : null;
                if (paint != null && paint.Count > 1) view.Show(paint, Sponsor != null ? "PAID BY " + Sponsor : "$" + price.ToString("N0") + " A COAT");
                else
                {
                    view.Hide();
                    if (car != null) MissionHud.ShowNotice("PAINT & SPRAY", "We can't paint this one.", 3f);
                }
            }
        }

        // The car the player drives, stopped in the bay (null otherwise).
        private RCCVehicleAdapter PlayerCarInBay()
        {
            if (GamePlayer.MenuOpen) return null;
            IGamePlayer player = GamePlayer.Current;
            if (player == null) return null;
            if (interactionOwner != player.transform)
            {
                interactionOwner = player.transform;
                interaction = interactionOwner.GetComponent<PlayerVehicleInteraction>();
            }
            if (interaction == null || interaction.State != VehicleInteractionState.InVehicle) return null;
            if (!(interaction.CurrentVehicle is RCCVehicleAdapter car) || car.UsesQuickMount) return null;
            Vector3 d = car.transform.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > bayRadius * bayRadius) return null;
            // Once the panel is up it stays while the car is still in the bay (rolling a little does not close it).
            if (car != carInBay && car.CurrentSpeed > maxSpeed) return null;
            return car;
        }

        private void HandleClosed()
        {
            view.Hide();
        }

        private void HandleColourChosen(int index)
        {
            if (painting || carInBay == null) return;
            if (Sponsor == null)
            {
                MoneyManager money = MoneyManager.Instance;
                if (money == null || !money.TrySpend(price))
                {
                    MissionHud.ShowNotice("PAINT & SPRAY", "A coat is $" + price.ToString("N0") + ". Come back with the money.", 3f);
                    return;
                }
            }
            StartCoroutine(Spray(carInBay, index));
        }

        private IEnumerator Spray(RCCVehicleAdapter car, int index)
        {
            painting = true;
            view.Hide();
            PlayerVehicleInteraction.SetExitLock(this, true, "Wait for the paint to dry");
            MissionHud.Fade(1f, 0.4f);
            if (sprayAudio != null) sprayAudio.Play();
            yield return new WaitForSeconds(0.45f);
            if (sprayMist != null)
            {
                sprayMist.transform.position = car.transform.position + Vector3.up * 1.2f;
                sprayMist.Play();
            }
            var paint = car != null ? car.GetComponent<VehiclePaintVariants>() : null;
            if (paint != null) paint.ApplyVariant(index);
            yield return new WaitForSeconds(spraySeconds);
            MissionHud.Fade(0f, 0.6f);
            PlayerVehicleInteraction.SetExitLock(this, false);
            if (car != null)
            {
                MissionHud.ShowNotice("PAINT & SPRAY", "Fresh coat. Looks fast.", 3f);
                OnCarPainted?.Invoke(car, index);
            }
            yield return new WaitForSeconds(0.6f);
            painting = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnCarPainted = null;
            OnRefresh = null;
            Sponsor = null;
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject visuals, ParticleSystem mist, AudioSource audioSource, PaintShopView panel)
        {
            openVisuals = visuals;
            sprayMist = mist;
            sprayAudio = audioSource;
            viewPrefab = panel;
        }
#endif
    }
}
