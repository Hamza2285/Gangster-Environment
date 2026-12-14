using OpenworldCrime.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.Club
{
    /// <summary>
    /// Bar HUD in the club (its own small canvas on the club addon; visuals only): the drink counter ("DRINKS 3/5", "DRUNK"
    /// once drunk) while any drink is counted, and short bar messages such as "Not enough cash". Follows the
    /// <see cref="DrunkManager"/> and <see cref="ClubBar"/> events.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClubBarHudView : MonoBehaviour
    {
        [SerializeField] private ClubBar bar;

        [Header("Drink counter")]
        [SerializeField] private GameObject counterPanel;
        [SerializeField] private Text counterText;
        [SerializeField] private Color soberColor = Color.white;
        [SerializeField] private Color drunkColor = new Color(1f, 0.55f, 0.95f);

        [Header("Message")]
        [SerializeField] private GameObject messagePanel;
        [SerializeField] private Text messageText;
        [SerializeField, Min(0.5f)] private float messageSeconds = 2.5f;

        private float messageTimer;

        private void Awake()
        {
            SetActive(counterPanel, false);
            SetActive(messagePanel, false);
        }

        private void OnEnable()
        {
            DrunkManager.OnDrinksChanged += HandleDrinksChanged;
            DrunkManager.OnDrunkChanged += HandleDrunkChanged;
            if (bar != null) bar.OnMessage += ShowMessage;
            Refresh();
        }

        private void OnDisable()
        {
            DrunkManager.OnDrinksChanged -= HandleDrinksChanged;
            DrunkManager.OnDrunkChanged -= HandleDrunkChanged;
            if (bar != null) bar.OnMessage -= ShowMessage;
        }

        // Per-frame only while a message is showing (auto-hide).
        private void Update()
        {
            if (messageTimer <= 0f) return;
            messageTimer -= Time.unscaledDeltaTime;
            if (messageTimer <= 0f) SetActive(messagePanel, false);
        }

        private void HandleDrinksChanged(int drinks) => Refresh();

        private void HandleDrunkChanged(bool drunk) => Refresh();

        private void Refresh()
        {
            DrunkManager manager = DrunkManager.Instance;
            int drinks = manager != null ? manager.Drinks : 0;
            bool drunk = manager != null && manager.IsDrunk;
            SetActive(counterPanel, drinks > 0 || drunk);
            if (counterText == null || manager == null) return;
            counterText.text = drunk ? "DRUNK  (" + drinks + " DRINKS)" : "DRINKS  " + drinks + "/" + manager.DrinksToGetDrunk;
            counterText.color = drunk ? drunkColor : soberColor;
        }

        private void ShowMessage(string message)
        {
            if (messageText != null) messageText.text = message;
            SetActive(messagePanel, true);
            messageTimer = messageSeconds;
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active) target.SetActive(active);
        }
    }
}
