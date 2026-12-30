using System.Reflection;
using UnityEngine;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// Makes the phone bigger while in a vehicle. PhoneUI shrinks it to 45 % there, too small to read or tap on a phone screen;
    /// with the handbrake and exit buttons on the left (<see cref="CarTouchLayout"/>) the right side has room above the gas
    /// pedal for <see cref="VehicleScale"/>. Sized and placed after PhoneUI each frame, following its own slide and its change
    /// between on foot and vehicle, and kept off other on-screen buttons the same way. Starts by itself; PhoneUI is not changed.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(500)]
    public class CarPhoneSize : MonoBehaviour
    {
        private const float VehicleScale = 0.75f;
        // In canvas units (1080 high): below the top of the screen, from the right edge.
        private const float Top = 110f, Right = 40f;
        private const float ClearCheckSeconds = 0.5f;

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo PhoneField = typeof(PhoneUI).GetField("phone", Private);
        private static readonly FieldInfo SlideField = typeof(PhoneUI).GetField("slide", Private);
        private static readonly FieldInfo CompactField = typeof(PhoneUI).GetField("compact", Private);

        private PhoneUI owner;
        private RectTransform phone;
        private Canvas canvas;
        private Vector2 spot;           // where it is kept, in screen pixels (middle of its right edge)
        private bool hasSpot;
        private Vector2Int spotScreen;
        private float nextClearCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (PhoneField == null || SlideField == null || CompactField == null)
            {
                Debug.LogWarning($"[{nameof(CarPhoneSize)}] PhoneUI no longer has the expected fields; the phone keeps its own size in vehicles.");
                return;
            }
            var host = new GameObject("Car Phone Size");
            DontDestroyOnLoad(host);
            host.AddComponent<CarPhoneSize>();
        }

        private void LateUpdate()
        {
            PhoneUI ui = PhoneUI.Instance;
            if (ui == null) return;
            if (ui != owner || phone == null)
            {
                owner = ui;
                phone = PhoneField.GetValue(ui) as RectTransform;
                canvas = phone != null ? phone.GetComponentInParent<Canvas>(true) : null;
                if (canvas != null) canvas = canvas.rootCanvas;
                hasSpot = false;
            }
            if (phone == null || canvas == null || !phone.gameObject.activeInHierarchy) { hasSpot = false; return; }
            float compact = (float)CompactField.GetValue(ui);
            if (compact <= 0f) { hasSpot = false; return; }

            float unit = canvas.scaleFactor;
            if (unit <= 0f) return;
            Vector2 size = phone.rect.size * VehicleScale;
            Vector2 open = Spot(size * unit, unit);
            float middle = Screen.height * 0.5f;
            var inVehicle = new Vector2((open.x - Screen.width) / unit, (open.y - middle) / unit);
            var onFoot = new Vector2(-60f, 0f);   // PhoneUI's own place on foot
            Vector2 target = Vector2.Lerp(onFoot, inVehicle, compact);
            float hiddenX = size.x + Right;       // off the right edge
            float slide = Mathf.SmoothStep(0f, 1f, (float)SlideField.GetValue(ui));
            float scale = Mathf.Lerp(1f, VehicleScale, compact);
            phone.localScale = new Vector3(scale, scale, 1f);
            phone.anchoredPosition = new Vector2(Mathf.Lerp(Mathf.Max(hiddenX, 480f), target.x, slide), target.y);
        }

        // The phone's place on screen, off any on-screen button. Kept while it stays clear, so it does not jump about.
        private Vector2 Spot(Vector2 pixels, float unit)
        {
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (hasSpot && screen == spotScreen && Time.unscaledTime < nextClearCheck) return spot;
            nextClearCheck = Time.unscaledTime + ClearCheckSeconds;
            var pivot = new Vector2(1f, 0.5f);
            var wanted = new Vector2(Screen.width - Right * unit, Screen.height - Top * unit - pixels.y * 0.5f);
            if (hasSpot && screen == spotScreen)
            {
                Vector2 check = CarSideHud.KeepClear(spot, pixels, pivot, 12f * unit, 16f * unit, canvas);
                if ((check - spot).sqrMagnitude < 4f) return spot;
            }
            spot = CarSideHud.KeepClear(wanted, pixels, pivot, 12f * unit, 16f * unit, canvas);
            spotScreen = screen;
            hasSpot = true;
            return spot;
        }
    }
}
