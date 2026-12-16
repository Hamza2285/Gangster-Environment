using System;
using System.Collections.Generic;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.Shops
{
    /// <summary>
    /// The paint shop's colour picker (local view on its own canvas): a panel with one round swatch button per colour the car
    /// can wear (its <see cref="VehiclePaintVariants"/>), the price, and a close button. Swatches are copies of one template
    /// button, made once and reused. Reports the choice back to <see cref="PaintSprayShop"/>; it owns no shop state.
    /// </summary>
    [DisallowMultipleComponent]
    public class PaintShopView : MonoBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Image panelImage;
        [SerializeField] private Text titleText;
        [SerializeField] private Text priceText;
        [SerializeField] private Text colourNameText;
        [SerializeField] private Button closeButton;
        [Tooltip("Inactive swatch button copied for each colour: its Image is tinted with the colour.")]
        [SerializeField] private Button swatchTemplate;
        [SerializeField] private RectTransform swatchArea;
        [SerializeField, Min(20f)] private float swatchSpacing = 92f;
        [SerializeField, Min(1)] private int swatchesPerRow = 7;
        [Tooltip("Ring image (child of the template) shown on the colour the car wears now.")]
        [SerializeField] private string currentRingName = "Current";

        public event Action<int> OnColourChosen;
        public event Action OnClosed;

        private readonly List<Button> swatches = new List<Button>();

        private void Awake()
        {
            if (root == null || swatchTemplate == null || swatchArea == null)
            {
                Debug.LogError($"[{nameof(PaintShopView)}] References missing on '{name}'.", this);
                enabled = false;
                return;
            }
            swatchTemplate.gameObject.SetActive(false);
            GameButtonStyle.Panel(panelImage);
            if (GameButtonStyle.Font != null)
            {
                GameButtonStyle.Label(titleText);
                GameButtonStyle.Label(priceText);
                GameButtonStyle.Label(colourNameText);
            }
            if (closeButton != null) closeButton.onClick.AddListener(() => OnClosed?.Invoke());
        }

        public bool IsShown => root != null && root.activeSelf;

        /// <summary>One swatch per colour of <paramref name="paint"/>; the one it wears now ringed.</summary>
        public void Show(VehiclePaintVariants paint, string priceLabel)
        {
            if (root == null || paint == null) return;
            if (priceText != null) priceText.text = priceLabel;
            if (colourNameText != null) colourNameText.text = Pretty(paint.GetColourName(paint.CurrentIndex));
            int count = paint.Count;
            while (swatches.Count < count)
            {
                Button b = Instantiate(swatchTemplate, swatchArea);
                int index = swatches.Count;
                b.name = "Swatch " + index;
                b.onClick.AddListener(() => OnColourChosen?.Invoke(index));
                swatches.Add(b);
            }
            int rows = Mathf.CeilToInt(count / (float)swatchesPerRow);
            for (int i = 0; i < swatches.Count; i++)
            {
                Button b = swatches[i];
                bool used = i < count;
                b.gameObject.SetActive(used);
                if (!used) continue;
                int row = i / swatchesPerRow, col = i % swatchesPerRow;
                int inRow = Mathf.Min(swatchesPerRow, count - row * swatchesPerRow);
                var rect = (RectTransform)b.transform;
                rect.anchoredPosition = new Vector2((col - (inRow - 1) * 0.5f) * swatchSpacing, ((rows - 1) * 0.5f - row) * swatchSpacing);
                Color c = paint.GetSwatchColour(i);
                c.a = 1f;
                b.image.color = c;
                Transform ring = b.transform.Find(currentRingName);
                if (ring != null) ring.gameObject.SetActive(i == paint.CurrentIndex);
            }
            if (!root.activeSelf) root.SetActive(true);
        }

        public void Hide()
        {
            if (root != null && root.activeSelf) root.SetActive(false);
        }

        private static string Pretty(string colour)
        {
            if (string.IsNullOrEmpty(colour)) return "";
            var sb = new System.Text.StringBuilder(colour.Length + 4);
            for (int i = 0; i < colour.Length; i++)
            {
                if (i > 0 && char.IsUpper(colour[i]) && !char.IsUpper(colour[i - 1])) sb.Append(' ');
                sb.Append(char.ToUpperInvariant(colour[i]));
            }
            return "NOW:  " + sb;
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject panel, Image panelBackground, Text title, Text price, Text colourName, Button close, Button template, RectTransform area)
        {
            root = panel;
            panelImage = panelBackground;
            titleText = title;
            priceText = price;
            colourNameText = colourName;
            closeButton = close;
            swatchTemplate = template;
            swatchArea = area;
        }
#endif
    }
}
