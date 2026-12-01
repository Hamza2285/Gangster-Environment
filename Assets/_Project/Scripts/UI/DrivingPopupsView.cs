using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// Driving stunt popups on the HUD ("DRIFT!" with its running score, "DRIFT +340", "CLOSE CALL!", "NEAR MISS!",
    /// "AIRTIME 1.4s"). Listens to <see cref="PlayerDrivingStunts"/>'s static events; shows them with a few pooled
    /// <see cref="DrivingPopupItem"/>s (children of this object) that punch in, hold, then fade and rise, stacked under each
    /// other in the upper middle of the screen. The running drift keeps one item and updates its score; when the drift ends
    /// that item turns into the final result. LateUpdate only runs while an item is shown. A HUD widget script: it only drives
    /// its own items.
    /// </summary>
    [DisallowMultipleComponent]
    public class DrivingPopupsView : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Pooled popup items (children of this object). With all in use, the oldest one is reused.")]
        [SerializeField] private DrivingPopupItem[] items = new DrivingPopupItem[0];

        [Header("Layout")]
        [Tooltip("Gap (reference pixels) between the centres of two stacked popups.")]
        [SerializeField, Min(10f)] private float spacing = 50f;
        [Tooltip("Smoothing time (s) when popups slide into their stack place.")]
        [SerializeField, Range(0.02f, 0.4f)] private float stackSmoothTime = 0.08f;

        [Header("Timing")]
        [SerializeField, Min(0.05f)] private float punchSeconds = 0.22f;
        [Tooltip("Start scale of the punch-in (the popup shrinks from this to 1).")]
        [SerializeField, Min(1f)] private float punchScale = 1.3f;
        [SerializeField, Min(0.1f)] private float holdSeconds = 0.8f;
        [SerializeField, Min(0.05f)] private float fadeSeconds = 0.35f;
        [Tooltip("Reference pixels the popup rises while fading out.")]
        [SerializeField] private float fadeRise = 24f;

        [Header("Look")]
        [SerializeField] private Color driftColor = new Color(1f, 0.18f, 0.58f, 1f);
        [SerializeField] private Color closeCallColor = new Color(1f, 0.82f, 0.2f, 1f);
        [SerializeField] private Color nearMissColor = new Color(0.35f, 0.9f, 1f, 1f);
        [SerializeField] private Color airtimeColor = new Color(0.55f, 1f, 0.45f, 1f);

        private DrivingPopupItem driftItem;
        private int shownCount;
        private float order;

        private void Awake()
        {
            if (items.Length == 0)
                Debug.LogWarning($"[{nameof(DrivingPopupsView)}] No popup items on '{name}': driving stunt popups will not show.", this);
            for (int i = 0; i < items.Length; i++)
                if (items[i] != null) items[i].Hide();
            PlayerDrivingStunts.OnDriftProgress += HandleDriftProgress;
            PlayerDrivingStunts.OnStuntScored += HandleStuntScored;
            PlayerDrivingStunts.OnDriftLost += HandleDriftLost;
            enabled = false;
        }

        // Subscribed for the object's lifetime (the component itself switches off while nothing shows).
        private void OnDestroy()
        {
            PlayerDrivingStunts.OnDriftProgress -= HandleDriftProgress;
            PlayerDrivingStunts.OnStuntScored -= HandleStuntScored;
            PlayerDrivingStunts.OnDriftLost -= HandleDriftLost;
        }

        private void HandleDriftProgress(int score)
        {
            if (!gameObject.activeInHierarchy) return;
            if (driftItem == null || !driftItem.IsShown)
            {
                driftItem = Take();
                if (driftItem == null) return;
                driftItem.Show("DRIFT!", "+" + score, driftColor, ++order, true);
            }
            else driftItem.SetDetail("+" + score);
            enabled = true;
        }

        private void HandleDriftLost()
        {
            if (driftItem != null && driftItem.IsShown) driftItem.Finish("DRIFT LOST", "", new Color(0.75f, 0.75f, 0.78f, 1f), false);
            driftItem = null;
        }

        private void HandleStuntScored(DrivingStuntType type, int points, float value)
        {
            if (!gameObject.activeInHierarchy) return;
            if (type == DrivingStuntType.Drift)
            {
                if (driftItem != null && driftItem.IsShown) driftItem.Finish("DRIFT +" + points, AngleText(value), driftColor, true);
                else Spawn("DRIFT +" + points, AngleText(value), driftColor);
                driftItem = null;
                return;
            }
            switch (type)
            {
                case DrivingStuntType.CloseCall: Spawn("CLOSE CALL!", "+" + points, closeCallColor); break;
                case DrivingStuntType.NearMiss: Spawn("NEAR MISS!", "+" + points, nearMissColor); break;
                case DrivingStuntType.Airtime: Spawn("AIRTIME " + value.ToString("0.0") + "s", "+" + points, airtimeColor); break;
            }
        }

        private static string AngleText(float angle) => Mathf.RoundToInt(angle) + "° MAX ANGLE";

        private void Spawn(string title, string detail, Color color)
        {
            DrivingPopupItem item = Take();
            if (item == null) return;
            item.Show(title, detail, color, ++order, false);
            enabled = true;
        }

        private DrivingPopupItem Take()
        {
            DrivingPopupItem oldest = null;
            for (int i = 0; i < items.Length; i++)
            {
                DrivingPopupItem item = items[i];
                if (item == null) continue;
                if (!item.IsShown) return item;
                if (item == driftItem) continue; // the running drift keeps its item
                if (oldest == null || item.Order < oldest.Order) oldest = item;
            }
            return oldest;
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            shownCount = 0;
            for (int i = 0; i < items.Length; i++)
            {
                DrivingPopupItem item = items[i];
                if (item == null || !item.IsShown) continue;
                if (!item.Tick(dt, punchSeconds, punchScale, holdSeconds, fadeSeconds, fadeRise)) continue;
                shownCount++;
            }
            if (shownCount == 0)
            {
                enabled = false;
                return;
            }
            // Newest on top, older ones slide down under it.
            for (int i = 0; i < items.Length; i++)
            {
                DrivingPopupItem item = items[i];
                if (item == null || !item.IsShown) continue;
                int newer = 0;
                for (int j = 0; j < items.Length; j++)
                    if (items[j] != null && items[j].IsShown && items[j].Order > item.Order) newer++;
                item.MoveTowardsSlot(-newer * spacing, stackSmoothTime, dt);
            }
        }

#if UNITY_EDITOR
        public void EditorSetup(DrivingPopupItem[] newItems) => items = newItems;
#endif
    }
}
