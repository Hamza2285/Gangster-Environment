using System.Collections.Generic;
using OpenworldCrime.Economy;
using OpenworldCrime.Weapons;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenworldCrime.Shop
{
    /// <summary>
    /// The full-screen gun shop menu: tabs and the weapon list on the left, the selected gun large in the middle
    /// (<see cref="GunShopStage"/>; drag to turn it), the seller's words below, cash at the top right and the buy buttons at the
    /// bottom right. Displays the <see cref="WeaponShopController"/>'s state and forwards presses to it; it never changes money
    /// or inventory itself. Built in code the first time the shop opens; pictures and words are in <see cref="GunShopScreenSet"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class WeaponShopView : MonoBehaviour
    {
        [SerializeField] private WeaponShopController controller;

        private static readonly string[] TabNames = { "SIDEARMS", "LONG ARMS", "AMMO" };
        private static readonly string[] StatNames = { "DAMAGE", "FIRE RATE", "ACCURACY", "RANGE" };

        private static readonly Color Pink = new Color(1f, 0.47f, 0.67f);
        private static readonly Color Green = new Color(0.49f, 0.95f, 0.55f);
        private static readonly Color Red = new Color(1f, 0.42f, 0.38f);
        private static readonly Color Ink = new Color(0.07f, 0.07f, 0.09f);
        private static readonly Color Soft = new Color(0.86f, 0.86f, 0.88f);
        private static readonly Color Dark = new Color(0.2f, 0.2f, 0.24f, 0.85f);

        private const float Margin = 40f, ListWidth = 500f, RowHeight = 66f, ListTop = 168f;
        private const float MessageSeconds = 2.2f, FadeSeconds = 0.2f;

        private class Tab { public Image box; public Text label; }

        private class Row
        {
            public GameObject root;
            public Image box;
            public GameObject dot;
            public Text name, price;
            public WeaponDefinition weapon;
        }

        private GunShopScreenSet set;
        private GunShopStage stage;
        private Font heading, body;
        private Sprite disc;
        private RectTransform safe;
        private CanvasGroup fade;
        private RawImage picture;
        private readonly Tab[] tabs = new Tab[3];
        private readonly List<Row> rows = new List<Row>();
        private RectTransform stats;
        private readonly RectTransform[] bars = new RectTransform[4];
        private Text money, seller, description, message, ammo;
        private Button buy, fill;
        private Text buyLabel, fillLabel;
        private float messageTimer;
        private bool built, greet;

        private void Awake()
        {
            if (controller == null)
            {
                Debug.LogError($"[{nameof(WeaponShopView)}] No controller on '{name}'.", this);
                enabled = false;
                return;
            }
            Build();
        }

        private void OnEnable()
        {
            if (!built) return;
            controller.OnSelectionChanged += HandleSelectionChanged;
            controller.OnPurchaseResult += HandlePurchaseResult;
            MoneyManager.OnMoneyChanged += HandleMoneyChanged;
            if (controller.Arsenal != null) controller.Arsenal.OnArsenalChanged += Refresh;
            messageTimer = 0f;
            message.text = string.Empty;
            fade.alpha = 0f;
            FitSafeArea();
            stage.Open(controller.PlayerCamera);
            greet = true;
            Refresh();
        }

        private void OnDisable()
        {
            if (!built) return;
            controller.OnSelectionChanged -= HandleSelectionChanged;
            controller.OnPurchaseResult -= HandlePurchaseResult;
            MoneyManager.OnMoneyChanged -= HandleMoneyChanged;
            if (controller.Arsenal != null) controller.Arsenal.OnArsenalChanged -= Refresh;
            picture.texture = null;
            if (stage != null) stage.Close();
        }

        private void OnDestroy()
        {
            if (stage != null) Destroy(stage.gameObject);
            if (disc != null) { Destroy(disc.texture); Destroy(disc); }
        }

        private void LateUpdate()
        {
            fade.alpha = Mathf.MoveTowards(fade.alpha, 1f, Time.unscaledDeltaTime / FadeSeconds);
            if (picture.texture != stage.Picture) picture.texture = stage.Picture;
            if (messageTimer <= 0f) return;
            messageTimer -= Time.unscaledDeltaTime;
            if (messageTimer <= 0f) message.text = string.Empty;
        }

        // ---------------------------------------------------------------- state

        private void HandleSelectionChanged(WeaponDefinition weapon)
        {
            stage.Show(weapon);
            GunShopScreenSet.WeaponWords words = weapon != null ? set.Find(weapon.id) : null;
            description.text = words != null ? words.description : string.Empty;
            if (greet) Say(set.greeting); // the first gun is selected by the menu, not by the player
            else if (controller.Tab == ShopTab.Ammo) Say(weapon != null ? set.ammoLine : set.noGunsYet);
            else if (words != null) Say(words.sellerLine);
            greet = false;
            Refresh();
        }

        private void HandlePurchaseResult(string text, bool success)
        {
            message.text = text;
            message.color = success ? Green : Red;
            messageTimer = MessageSeconds;
            if (success) Say(set.thanks);
            Refresh();
        }

        private void HandleMoneyChanged(int balance, int delta) => Refresh();

        private void Say(string line)
            => seller.text = string.IsNullOrEmpty(line) ? string.Empty : "<color=#C4F5A6>" + set.sellerName + ":</color> " + line;

        private void Refresh()
        {
            if (!isActiveAndEnabled || !built) return;
            int cash = MoneyManager.Instance != null ? MoneyManager.Instance.Balance : 0;
            money.text = "$" + cash.ToString("N0");
            bool ammoTab = controller.Tab == ShopTab.Ammo;

            for (int i = 0; i < tabs.Length; i++)
            {
                bool open = i == (int)controller.Tab;
                tabs[i].box.color = open ? Color.white : Dark;
                tabs[i].label.color = open ? Ink : Color.white;
            }

            IReadOnlyList<WeaponDefinition> weapons = controller.TabWeapons;
            while (rows.Count < weapons.Count) rows.Add(NewRow(rows.Count));
            for (int i = 0; i < rows.Count; i++)
            {
                Row row = rows[i];
                row.weapon = i < weapons.Count ? weapons[i] : null;
                row.root.SetActive(row.weapon != null);
                if (row.weapon == null) continue;
                bool selected = row.weapon == controller.Selected;
                bool owned = controller.IsOwned(row.weapon);
                int price = ammoTab ? row.weapon.ammoPrice : row.weapon.price;
                bool canBuy = cash >= price && (ammoTab ? !controller.IsAmmoFull(row.weapon) : !owned);
                row.box.color = selected ? Color.white : Color.clear;
                row.name.text = row.weapon.displayName;
                row.name.color = selected ? Ink : Soft;
                row.name.rectTransform.offsetMin = new Vector2(canBuy ? 60f : 20f, 0f);
                row.dot.SetActive(canBuy);
                row.price.text = !ammoTab ? owned ? "OWNED" : "$" + price.ToString("N0")
                    : controller.GetReserve(row.weapon) + " / " + row.weapon.maxReserveAmmo;
                row.price.color = selected ? Color.white : !ammoTab && !owned && cash < price ? Red : Soft;
            }

            WeaponDefinition gun = controller.Selected;
            stats.gameObject.SetActive(gun != null);
            stats.anchoredPosition = new Vector2(Margin, -(ListTop + weapons.Count * RowHeight + 26f));
            if (gun != null)
            {
                SetBar(0, gun.DamageBar);
                SetBar(1, gun.FireRateBar);
                SetBar(2, gun.AccuracyBar);
                SetBar(3, gun.RangeBar);
                ammo.text = gun.UsesAmmo ? "Magazine " + gun.clipSize + "     Spare ammo " + controller.GetReserve(gun) + " / " + gun.maxReserveAmmo : "No ammo needed";
            }

            buy.gameObject.SetActive(gun != null);
            fill.gameObject.SetActive(gun != null && ammoTab);
            if (gun == null) return;
            if (!ammoTab)
            {
                bool owned = controller.IsOwned(gun);
                SetButton(buy, buyLabel, owned ? "OWNED" : "BUY   $" + gun.price.ToString("N0"), !owned && cash >= gun.price);
                return;
            }
            bool full = controller.IsAmmoFull(gun);
            bool affordable = !full && cash >= gun.ammoPrice;
            SetButton(buy, buyLabel, full ? "FULL" : "+" + gun.AmmoPerPurchase + " ROUNDS   $" + gun.ammoPrice, affordable);
            SetButton(fill, fillLabel, full ? "FULL" : "FILL UP   $" + controller.GetFillCost(gun).ToString("N0"), affordable);
        }

        private void SetBar(int index, float value) => bars[index].anchorMax = new Vector2(Mathf.Clamp01(value), 1f);

        private static void SetButton(Button button, Text label, string text, bool usable)
        {
            button.interactable = usable;
            button.targetGraphic.color = usable ? Color.white : Dark;
            label.text = text;
            label.color = usable ? Ink : new Color(1f, 1f, 1f, 0.55f);
        }

        // ---------------------------------------------------------------- building

        private void Build()
        {
            set = Resources.Load<GunShopScreenSet>(GunShopScreenSet.ResourcePath);
            if (set == null)
            {
                Debug.LogWarning($"[{nameof(WeaponShopView)}] No {GunShopScreenSet.ResourcePath} in Resources; the shop menu has no background picture.", this);
                set = ScriptableObject.CreateInstance<GunShopScreenSet>();
            }
            body = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            heading = set.headingFont != null ? set.headingFont : body;
            disc = NewDisc();
            stage = GunShopStage.Create(set.background);

            // The scene may still hold the earlier side panel.
            for (int i = 0; i < transform.childCount; i++) transform.GetChild(i).gameObject.SetActive(false);

            RectTransform root = NewRect("Screen", transform);
            Stretch(root);
            fade = root.gameObject.AddComponent<CanvasGroup>();
            picture = NewRect("Gun", root).gameObject.AddComponent<RawImage>();
            Stretch(picture.rectTransform);
            picture.gameObject.AddComponent<TurnGun>().stage = stage; // also keeps presses off everything behind the menu
            safe = NewRect("Content", root);
            Stretch(safe);

            BuildHeader();
            BuildDetails();
            BuildFooter();
            built = true;
        }

        private void BuildHeader()
        {
            Text title = NewText("Title", safe, set.title, heading, 54, TextAnchor.MiddleLeft, Color.white);
            Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(Margin, -18f), new Vector2(900f, 60f));

            float x = Margin;
            ArrowButton("Previous Tab", "<", x, -1);
            x += 72f;
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                Image box = NewImage("Tab " + TabNames[i], safe, Dark);
                box.gameObject.AddComponent<UiQuadStyle>().Set(8f, Color.white, Color.white);
                Text label = NewText("Label", box.rectTransform, TabNames[i], heading, 34, TextAnchor.MiddleCenter, Color.white);
                Stretch(label.rectTransform);
                float width = label.preferredWidth + 52f;
                Place(box.rectTransform, new Vector2(0f, 1f), new Vector2(x, -86f), new Vector2(width, 56f));
                box.gameObject.AddComponent<Button>().onClick.AddListener(() => controller.ShowTab((ShopTab)index));
                tabs[i] = new Tab { box = box, label = label };
                x += width + 8f;
            }
            ArrowButton("Next Tab", ">", x + 8f, 1);

            Button close = NewButton("Close", safe, "X", 40, out Text closeLabel);
            Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-Margin, -24f), new Vector2(76f, 76f));
            close.targetGraphic.color = Dark;
            closeLabel.color = Color.white;
            close.onClick.AddListener(() => controller.Close());

            money = NewText("Money", safe, "", heading, 52, TextAnchor.MiddleRight, Color.white);
            Place(money.rectTransform, new Vector2(1f, 1f), new Vector2(-Margin - 100f, -30f), new Vector2(420f, 64f));
        }

        private void ArrowButton(string buttonName, string sign, float x, int direction)
        {
            Button button = NewButton(buttonName, safe, sign, 34, out Text label);
            Place((RectTransform)button.transform, new Vector2(0f, 1f), new Vector2(x, -86f), new Vector2(56f, 56f));
            button.targetGraphic.color = Color.white;
            label.color = Ink;
            button.onClick.AddListener(() => controller.ChangeTab(direction));
        }

        private void BuildDetails()
        {
            stats = NewRect("Stats", safe);
            Place(stats, new Vector2(0f, 1f), new Vector2(Margin, -ListTop), new Vector2(ListWidth, 190f));
            for (int i = 0; i < StatNames.Length; i++)
            {
                float y = -i * 34f;
                Text label = NewText(StatNames[i], stats, StatNames[i], heading, 26, TextAnchor.MiddleLeft, Soft);
                Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(20f, y), new Vector2(150f, 30f));
                Image back = NewImage("Bar", stats, new Color(1f, 1f, 1f, 0.16f));
                back.raycastTarget = false;
                Place(back.rectTransform, new Vector2(0f, 1f), new Vector2(170f, y - 11f), new Vector2(ListWidth - 190f, 8f));
                Image value = NewImage("Value", back.rectTransform, Color.white);
                value.raycastTarget = false;
                Stretch(value.rectTransform);
                bars[i] = value.rectTransform;
            }
            ammo = NewText("Ammo", stats, "", body, 24, TextAnchor.MiddleLeft, Soft);
            Place(ammo.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -144f), new Vector2(ListWidth, 34f));
        }

        private void BuildFooter()
        {
            seller = NewText("Seller", safe, "", body, 34, TextAnchor.LowerCenter, Color.white);
            seller.supportRichText = true;
            seller.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(seller.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 146f), new Vector2(1120f, 90f));
            seller.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.8f);

            description = NewText("Description", safe, "", body, 28, TextAnchor.MiddleLeft, Soft);
            Place(description.rectTransform, new Vector2(0f, 0f), new Vector2(Margin, 40f), new Vector2(900f, 40f));

            buy = NewButton("Buy", safe, "", 40, out buyLabel);
            Place((RectTransform)buy.transform, new Vector2(1f, 0f), new Vector2(-Margin, 36f), new Vector2(330f, 82f));
            buy.onClick.AddListener(() =>
            {
                if (controller.Tab == ShopTab.Ammo) controller.BuySelectedAmmo();
                else controller.BuySelectedWeapon();
            });
            fill = NewButton("Fill Up", safe, "", 40, out fillLabel);
            Place((RectTransform)fill.transform, new Vector2(1f, 0f), new Vector2(-Margin - 346f, 36f), new Vector2(330f, 82f));
            fill.onClick.AddListener(() => controller.FillSelectedAmmo());

            message = NewText("Message", safe, "", body, 30, TextAnchor.MiddleRight, Green);
            Place(message.rectTransform, new Vector2(1f, 0f), new Vector2(-Margin, 126f), new Vector2(500f, 40f));
        }

        private Row NewRow(int index)
        {
            Image box = NewImage("Row " + index, safe, Color.clear);
            Place(box.rectTransform, new Vector2(0f, 1f), new Vector2(Margin, -(ListTop + index * RowHeight)), new Vector2(ListWidth, RowHeight));
            box.gameObject.AddComponent<UiQuadStyle>().Set(0f, Color.white, new Color(0.3f, 0.3f, 0.33f));
            Image line = NewImage("Line", box.rectTransform, new Color(1f, 1f, 1f, 0.28f));
            line.raycastTarget = false;
            line.rectTransform.anchorMin = Vector2.zero;
            line.rectTransform.anchorMax = new Vector2(1f, 0f);
            line.rectTransform.sizeDelta = new Vector2(0f, 2f);
            line.rectTransform.anchoredPosition = Vector2.zero;
            line.gameObject.AddComponent<UiQuadStyle>().Set(0f, Color.white, new Color(1f, 1f, 1f, 0f));
            Image dot = NewImage("Dot", box.rectTransform, Pink);
            dot.sprite = disc;
            dot.raycastTarget = false;
            Place(dot.rectTransform, new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(24f, 24f));
            var row = new Row { root = box.gameObject, box = box, dot = dot.gameObject };
            row.name = NewText("Name", box.rectTransform, "", body, 30, TextAnchor.MiddleLeft, Soft);
            Stretch(row.name.rectTransform);
            row.price = NewText("Price", box.rectTransform, "", body, 28, TextAnchor.MiddleRight, Soft);
            Stretch(row.price.rectTransform);
            row.price.rectTransform.offsetMax = new Vector2(-20f, 0f);
            var button = box.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => { if (row.weapon != null) controller.Select(row.weapon); });
            return row;
        }

        // Keeps the words and buttons off a phone's notch and rounded corners; the picture still fills the screen.
        private void FitSafeArea()
        {
            Rect area = Screen.safeArea;
            safe.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
            safe.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
        }

        private Button NewButton(string objectName, RectTransform parent, string text, int size, out Text label)
        {
            Image box = NewImage(objectName, parent, Color.white);
            label = NewText("Label", box.rectTransform, text, heading, size, TextAnchor.MiddleCenter, Ink);
            Stretch(label.rectTransform);
            var button = box.gameObject.AddComponent<Button>();
            button.targetGraphic = box;
            button.transition = Selectable.Transition.None; // the view colours it
            return button;
        }

        private static Image NewImage(string objectName, RectTransform parent, Color color)
        {
            var image = NewRect(objectName, parent).gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private static Text NewText(string objectName, RectTransform parent, string text, Font font, int size, TextAnchor anchor, Color color)
        {
            var label = NewRect(objectName, parent).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.alignment = anchor;
            label.color = color;
            label.text = text;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            return label;
        }

        private static RectTransform NewRect(string objectName, Transform parent)
        {
            var rect = (RectTransform)new GameObject(objectName, typeof(RectTransform)).transform;
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
            return rect;
        }

        // Anchored and pivoted at the same corner, edge or centre of its parent.
        private static void Place(RectTransform rect, Vector2 corner, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static Sprite NewDisc()
        {
            const int size = 48;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Disc", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float edge = size * 0.5f - 1f - Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * size * 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(edge) * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f);
        }

        private class TurnGun : MonoBehaviour, IDragHandler
        {
            public GunShopStage stage;
            public void OnDrag(PointerEventData eventData) => stage.Drag(eventData.delta);
        }
    }
}
