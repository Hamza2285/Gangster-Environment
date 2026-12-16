using System;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.Shops
{
    /// <summary>
    /// The showroom's BUY button (local view on its own canvas): under the showroom's info card, with a car icon, the car's
    /// name and its price (or who pays for it). Shows what <see cref="ShowroomDealer"/> tells it and reports the press back;
    /// it owns no shop state. Styled with the game's buttons when the style sheet is there.
    /// </summary>
    [DisallowMultipleComponent]
    public class ShowroomBuyView : MonoBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Button buyButton;
        [SerializeField] private Image buttonImage;
        [SerializeField] private Text titleText;
        [SerializeField] private Text priceText;
        [SerializeField] private Color cannotAffordTint = new Color(0.55f, 0.55f, 0.55f, 1f);

        public event Action OnBuyPressed;

        private bool styled;

        private void Awake()
        {
            if (root == null || buyButton == null)
            {
                Debug.LogError($"[{nameof(ShowroomBuyView)}] References missing on '{name}'.", this);
                enabled = false;
                return;
            }
            styled = GameButtonStyle.Button(buttonImage);
            if (GameButtonStyle.Font != null)
            {
                GameButtonStyle.Label(titleText);
                GameButtonStyle.Label(priceText);
            }
            buyButton.onClick.AddListener(() => OnBuyPressed?.Invoke());
        }

        public void Show(string carName, string priceLabel, bool affordable)
        {
            if (root == null) return;
            if (titleText != null) titleText.text = "BUY " + carName.ToUpperInvariant();
            if (priceText != null) priceText.text = priceLabel;
            if (buttonImage != null) buttonImage.color = affordable ? Color.white : cannotAffordTint;
            if (!styled && buttonImage != null && affordable) buttonImage.color = new Color(0.85f, 0.2f, 0.55f, 1f);
            if (!root.activeSelf) root.SetActive(true);
        }

        public void Hide()
        {
            if (root != null && root.activeSelf) root.SetActive(false);
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject panel, Button button, Image image, Text title, Text price)
        {
            root = panel;
            buyButton = button;
            buttonImage = image;
            titleText = title;
            priceText = price;
        }
#endif
    }
}
