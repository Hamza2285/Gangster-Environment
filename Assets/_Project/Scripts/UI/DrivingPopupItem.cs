using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// One driving stunt popup (big coloured title + white detail line, both with a dark outline). Only animates its own
    /// texts: punch-in scale, hold, then fade while rising; <see cref="DrivingPopupsView"/> owns, pools and stacks it.
    /// Colours are set on the texts and their outline / shadow effects (no allocations while animating).
    /// </summary>
    [DisallowMultipleComponent]
    public class DrivingPopupItem : MonoBehaviour
    {
        [SerializeField] private RectTransform root;
        [SerializeField] private Text title;
        [SerializeField] private Text detail;

        private Shadow[] titleEffects = new Shadow[0];
        private Shadow[] detailEffects = new Shadow[0];
        private Color[] titleEffectColors = new Color[0];
        private Color[] detailEffectColors = new Color[0];
        private Color titleColor, detailColor;
        private float time, baseY, slotY, slotVelocity, shownAlpha = -1f;
        private bool sticky, ready;

        public bool IsShown { get; private set; }
        /// <summary>Spawn order (higher = newer); the newest sits on top of the stack.</summary>
        public float Order { get; private set; }

        private void Awake() => Init();

        private void Init()
        {
            if (ready) return;
            ready = true;
            if (root == null) root = transform as RectTransform;
            baseY = root.anchoredPosition.y; // the authored spot is the top of the stack
            if (title == null || detail == null)
                Debug.LogError($"[{nameof(DrivingPopupItem)}] Missing title / detail text on '{name}'.", this);
            if (title != null) titleEffects = title.GetComponents<Shadow>();
            if (detail != null) detailEffects = detail.GetComponents<Shadow>();
            titleEffectColors = new Color[titleEffects.Length];
            detailEffectColors = new Color[detailEffects.Length];
            for (int i = 0; i < titleEffects.Length; i++) titleEffectColors[i] = titleEffects[i].effectColor;
            for (int i = 0; i < detailEffects.Length; i++) detailEffectColors[i] = detailEffects[i].effectColor;
            detailColor = detail != null ? detail.color : Color.white;
        }

        public void Hide()
        {
            Init();
            IsShown = false;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        /// <summary>Shows the popup. Sticky: it holds until <see cref="Finish"/> (the running drift).</summary>
        public void Show(string titleText, string detailText, Color color, float order, bool holdUntilFinished)
        {
            Init();
            Order = order;
            sticky = holdUntilFinished;
            bool wasShown = IsShown;
            IsShown = true;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (!wasShown)
            {
                slotY = 0f;
                slotVelocity = 0f;
            }
            SetTexts(titleText, detailText, color);
            time = 0f;
        }

        /// <summary>Turns the popup into its final text and lets it run out (punching in again when asked).</summary>
        public void Finish(string titleText, string detailText, Color color, bool punch)
        {
            sticky = false;
            SetTexts(titleText, detailText, color);
            time = punch ? 0f : -1f; // no punch: straight to the hold
        }

        public void SetDetail(string detailText)
        {
            if (detail != null && detail.text != detailText) detail.text = detailText;
        }

        private void SetTexts(string titleText, string detailText, Color color)
        {
            titleColor = color;
            if (title != null) title.text = titleText;
            if (detail != null)
            {
                detail.text = detailText;
                detail.gameObject.SetActive(!string.IsNullOrEmpty(detailText));
            }
            shownAlpha = -1f;
            SetAlpha(1f);
        }

        /// <summary>Advances the animation. False once it ran out (then it is hidden).</summary>
        public bool Tick(float dt, float punchSeconds, float punchScale, float holdSeconds, float fadeSeconds, float fadeRise)
        {
            // time < 0: a Finish without punch, starts at the hold.
            if (time < 0f) time = punchSeconds;
            time += dt;
            float scale = 1f, alpha = 1f, rise = 0f;
            if (time < punchSeconds)
            {
                // Ease-out-back from the big start scale down to 1, with a small overshoot.
                float k = time / punchSeconds;
                float back = 1f + 2.2f * Mathf.Pow(k - 1f, 3f) + 1.2f * Mathf.Pow(k - 1f, 2f);
                scale = Mathf.LerpUnclamped(punchScale, 1f, back);
                alpha = Mathf.Clamp01(k * 3f);
            }
            else if (!sticky)
            {
                float fadeTime = time - punchSeconds - holdSeconds;
                if (fadeTime >= fadeSeconds)
                {
                    Hide();
                    return false;
                }
                if (fadeTime > 0f)
                {
                    float k = fadeTime / fadeSeconds;
                    alpha = 1f - k;
                    rise = fadeRise * k;
                }
            }
            root.localScale = new Vector3(scale, scale, 1f);
            SetAlpha(alpha);
            Vector2 p = root.anchoredPosition;
            p.y = baseY + slotY + rise;
            root.anchoredPosition = p;
            return true;
        }

        public void MoveTowardsSlot(float targetY, float smoothTime, float dt)
        {
            slotY = Mathf.SmoothDamp(slotY, targetY, ref slotVelocity, smoothTime, Mathf.Infinity, Mathf.Max(dt, 0.0001f));
        }

        private void SetAlpha(float alpha)
        {
            if (Mathf.Abs(alpha - shownAlpha) < 0.01f) return;
            shownAlpha = alpha;
            if (title != null) title.color = WithAlpha(titleColor, alpha);
            if (detail != null) detail.color = WithAlpha(detailColor, alpha);
            for (int i = 0; i < titleEffects.Length; i++) titleEffects[i].effectColor = WithAlpha(titleEffectColors[i], alpha);
            for (int i = 0; i < detailEffects.Length; i++) detailEffects[i].effectColor = WithAlpha(detailEffectColors[i], alpha);
        }

        private static Color WithAlpha(Color c, float alpha)
        {
            c.a *= alpha;
            return c;
        }

#if UNITY_EDITOR
        public void EditorSetup(RectTransform newRoot, Text newTitle, Text newDetail)
        {
            root = newRoot; title = newTitle; detail = newDetail;
        }
#endif
    }
}
