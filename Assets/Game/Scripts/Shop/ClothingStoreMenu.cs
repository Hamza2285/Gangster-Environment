using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using OpenworldCrime.Shop;
using UnityEngine.UI;

// The clothing store's fitting room: pick a category, browse what is on sale, try things on before buying and keep what
// you like. Selecting an item puts it on straight away; leaving without buying puts back what you came in wearing.
// Lives in the store scene, so clothes can only be changed here.
// Laid out like the gun shop menu (WeaponShopView): title and slanted tabs at the top left, the list under them, cash and X at
// the top right, the buy / wear button at the bottom right. The store and the player stay in view.
public class ClothingStoreMenu : MonoBehaviour
{
    public static ClothingStoreMenu Instance { get; private set; }
    public static bool IsOpen { get; private set; }

    public ClothingCatalog catalog;
    [Header("Look")]
    [Tooltip("Not used by the current layout (it was the side panel's picture).")]
    public Sprite panelSprite;
    [Tooltip("Not used by the current layout.")]
    public Font headingFont;
    [Tooltip("Title, tabs, cash and buttons (Bebas Kai, as in the gun shop). Empty: Unity's built-in font.")]
    public Font textFont;
    [Header("Camera")]
    public float turnSpeed = 90f;
    public float dragTurn = 0.35f;
    public float cameraSmoothing = 6f;

    static readonly Color Pink = new Color(1f, 0.47f, 0.67f);
    static readonly Color Good = new Color(0.49f, 0.95f, 0.55f);
    static readonly Color Bad = new Color(1f, 0.42f, 0.38f);
    static readonly Color Ink = new Color(0.07f, 0.07f, 0.09f);
    static readonly Color Soft = new Color(0.9f, 0.9f, 0.92f);
    static readonly Color Dark = new Color(0.16f, 0.16f, 0.2f, 0.88f);
    const float Margin = 40f, ListWidth = 560f, RowHeight = 66f, ListTop = 168f, ListBottom = 104f;

    PlayerWardrobe wardrobe;
    IGamePlayer player;
    Camera fittingCamera, mainCamera;
    readonly List<Canvas> hiddenCanvases = new List<Canvas>();
    readonly List<Renderer> hiddenWeapon = new List<Renderer>();
    GameObject root;
    Font font, heading;
    Sprite disc;

    int categoryIndex, itemIndex;
    readonly List<Button> tabs = new List<Button>();
    readonly List<Row> rows = new List<Row>();
    RectTransform listContent, safe;
    ScrollRect scroll;
    Text cashText, itemDetail, actionText, toastText;
    Image actionButton;
    float toastUntil;

    float orbitYaw, zoom = 1f, bodyScale = 1f;
    bool dragging;
    Vector2 lastPointer;
    Vector3 cameraVelocity;

    sealed class Row
    {
        public RectTransform rect;
        public Image background;
        public GameObject dot;
        public Text name, price;
    }

    void Awake()
    {
        Instance = this;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        heading = textFont != null ? textFont : font;
    }

    void OnDestroy()
    {
        if (IsOpen) CloseNow();
        if (Instance == this) Instance = null;
    }

    public void Open()
    {
        if (!IsOpen) StartCoroutine(OpenRoutine());
    }

    IEnumerator OpenRoutine()
    {
        player = GamePlayer.Current;
        var interior = ClothingStoreInterior.Instance;
        // Whoever walked in shops for their own clothes; the screen is rebuilt when that is someone else.
        var travel = ClothingStoreTravel.Instance;
        var clothes = travel != null ? travel.CurrentCatalog : null;
        if (clothes != null && clothes != catalog)
        {
            catalog = clothes;
            if (root != null) { Destroy(root); root = null; }
            tabs.Clear();
            rows.Clear();
        }
        if (player == null || interior == null || catalog == null) yield break;
        bodyScale = BodyScale(player.transform);
        wardrobe = PlayerWardrobe.Attach(player.transform.gameObject, catalog);
        IsOpen = true;
        player.SetControl(false);

        var blink = ScreenBlink.Instance;
        if (blink != null) yield return blink.Close(0.22f);

        // Stand in front of the mirror, facing the fitting camera.
        Vector3 toCamera = interior.fittingCamera.position - interior.fittingSpot.position;
        toCamera.y = 0f;
        player.Teleport(interior.fittingSpot.position, Quaternion.LookRotation(toCamera).eulerAngles.y);
        player.LockCursor(false);

        mainCamera = Camera.main;
        if (fittingCamera == null) fittingCamera = MakeCamera(interior);
        orbitYaw = 0f;
        zoom = 1f;
        fittingCamera.transform.SetPositionAndRotation(interior.fittingCamera.position, interior.fittingCamera.rotation);
        fittingCamera.gameObject.SetActive(true);
        if (mainCamera != null && mainCamera != fittingCamera) mainCamera.enabled = false;

        HideOtherScreens();
        HideWeapon(player.transform);
        if (root == null) Build();
        root.SetActive(true);
        EnsureEventSystem();
        categoryIndex = 0;
        ShowCategory(0, true);
        UpdateCash();

        if (blink != null) yield return blink.Open(0.3f);
    }

    public void Close()
    {
        if (IsOpen) StartCoroutine(CloseRoutine());
    }

    IEnumerator CloseRoutine()
    {
        var blink = ScreenBlink.Instance;
        if (blink != null) yield return blink.Close(0.2f);
        CloseNow();
        if (blink != null) yield return blink.Open(0.3f);
    }

    void CloseNow()
    {
        IsOpen = false;
        if (wardrobe != null) wardrobe.CancelPreview();
        if (root != null) root.SetActive(false);
        if (fittingCamera != null) fittingCamera.gameObject.SetActive(false);
        if (mainCamera != null) mainCamera.enabled = true;
        foreach (var canvas in hiddenCanvases) if (canvas != null) canvas.enabled = true;
        hiddenCanvases.Clear();
        foreach (var renderer in hiddenWeapon) if (renderer != null) renderer.enabled = true;
        hiddenWeapon.Clear();
        if (player != null)
        {
            player.SetControl(true);
            player.LockCursor(true);
        }
    }

    void HideOtherScreens()
    {
        hiddenCanvases.Clear();
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!canvas.isRootCanvas || !canvas.enabled || canvas.renderMode == RenderMode.WorldSpace) continue;
            if (root != null && canvas.transform.IsChildOf(root.transform)) continue;
            if (ScreenBlink.Instance != null && canvas.transform.IsChildOf(ScreenBlink.Instance.transform)) continue;
            canvas.enabled = false;
            hiddenCanvases.Add(canvas);
        }
    }

    // The gun in the player's hand would spoil every outfit, so it is out of sight while trying clothes on.
    void HideWeapon(Transform playerRoot)
    {
        hiddenWeapon.Clear();
        var weapons = playerRoot.GetComponentInChildren<OpenworldCrime.Player.PlayerWeaponController>();
        var weapon = weapons != null ? weapons.CurrentWeapon : null;
        if (weapon == null) return;
        foreach (var renderer in weapon.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled) continue;
            renderer.enabled = false;
            hiddenWeapon.Add(renderer);
        }
    }

    Camera MakeCamera(ClothingStoreInterior interior)
    {
        var go = new GameObject("Fitting Camera");
        go.transform.SetParent(interior.transform, false);
        var cam = go.AddComponent<Camera>();
        if (mainCamera != null)
        {
            cam.CopyFrom(mainCamera);
            var from = mainCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var to = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (to == null) to = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (from != null) to.renderPostProcessing = from.renderPostProcessing;
        }
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 80f;
        cam.depth = 50f;
        return cam;
    }

    static void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        var go = new GameObject("EventSystem");
        go.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
        go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
        go.AddComponent<StandaloneInputModule>();
#endif
    }

    void Update()
    {
        if (!IsOpen || root == null || !root.activeSelf) return;

        if (GameInput.MenuBackDown) { Close(); return; }
        if (GameInput.MenuRightDown) ShowCategory((categoryIndex + 1) % catalog.categories.Length, false);
        else if (GameInput.MenuLeftDown) ShowCategory((categoryIndex + catalog.categories.Length - 1) % catalog.categories.Length, false);
        else if (GameInput.MenuDownDown) SelectItem(Mathf.Min(itemIndex + 1, CurrentCategory.items.Length - 1));
        else if (GameInput.MenuUpDown) SelectItem(Mathf.Max(itemIndex - 1, 0));
        else if (GameInput.EnterDown) BuyOrWear();
        if (GameInput.ResetViewDown) { orbitYaw = 0f; zoom = 1f; }

        orbitYaw += GameInput.TurnKeys * turnSpeed * Time.unscaledDeltaTime;
        HandleDragAndZoom();
        MoveCamera();
        toastText.enabled = Time.unscaledTime < toastUntil;
    }

    void HandleDragAndZoom()
    {
        Vector2 pointer = GameInput.PointerPosition;
        bool overPanel = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        if (GameInput.PrimaryClickDown && !overPanel)
        {
            dragging = true;
            lastPointer = pointer;
        }
        if (!GameInput.PrimaryHeld) dragging = false;
        if (dragging)
        {
            orbitYaw += (pointer.x - lastPointer.x) * dragTurn;
            lastPointer = pointer;
        }
        if (!overPanel) zoom = Mathf.Clamp(zoom - GameInput.ScrollStep * 0.12f, 0.55f, 1.35f);
    }

    // The camera frames the part of the body the category is about, and circles round the player on request.
    void MoveCamera()
    {
        var interior = ClothingStoreInterior.Instance;
        if (interior == null || fittingCamera == null) return;
        Vector3 feet = interior.fittingSpot.position;
        Vector3 toCamera = interior.fittingCamera.position - feet;
        toCamera.y = 0f;
        Vector3 direction = Quaternion.Euler(0f, orbitYaw, 0f) * toCamera.normalized;

        float height, distance;
        switch (CurrentCategory.focus)
        {
            case ClothingCatalog.Focus.Head: height = 1.62f; distance = 1.05f; break;
            case ClothingCatalog.Focus.Neck: height = 1.42f; distance = 1.25f; break;
            case ClothingCatalog.Focus.Torso: height = 1.2f; distance = 2.0f; break;
            case ClothingCatalog.Focus.Legs: height = 0.62f; distance = 2.0f; break;
            case ClothingCatalog.Focus.Feet: height = 0.2f; distance = 1.25f; break;
            default: height = 0.95f; distance = 3.1f; break;
        }
        // Framed for Jason's height; shorter or taller characters scale with it.
        height *= bodyScale;
        distance *= Mathf.Lerp(1f, bodyScale, 0.5f);
        // The menu covers the left of the screen, so the player is framed a little to the right.
        Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
        Vector3 target = feet + Vector3.up * height + side * (distance * 0.22f);
        Vector3 wanted = target + direction * distance * zoom + Vector3.up * 0.08f;

        var cam = fittingCamera.transform;
        cam.position = Vector3.SmoothDamp(cam.position, wanted, ref cameraVelocity, 1f / cameraSmoothing, Mathf.Infinity, Time.unscaledDeltaTime);
        var look = Quaternion.LookRotation(target - cam.position);
        cam.rotation = Quaternion.Slerp(cam.rotation, look, 1f - Mathf.Exp(-cameraSmoothing * 1.5f * Time.unscaledDeltaTime));
    }

    // Head height against Jason's (about 1.6 m to the head bone).
    static float BodyScale(Transform character)
    {
        var animator = character.GetComponent<Animator>();
        var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        if (head == null) return 1f;
        return Mathf.Clamp((head.position.y - character.position.y) / 1.59f, 0.8f, 1.2f);
    }

    ClothingCatalog.Category CurrentCategory => catalog.categories[categoryIndex];
    ClothingCatalog.Item CurrentItem => CurrentCategory.items.Length > 0 ? CurrentCategory.items[itemIndex] : null;

    void ShowCategory(int index, bool first)
    {
        // Changing category drops whatever was being tried on in the last one.
        if (!first) wardrobe.CancelPreview();
        categoryIndex = index;
        var category = CurrentCategory;
        for (int i = 0; i < tabs.Count; i++)
        {
            bool on = i == index;
            tabs[i].GetComponent<Image>().color = on ? Color.white : Dark;
            tabs[i].GetComponentInChildren<Text>().color = on ? Ink : Color.white;
        }
        BuildRows(category);
        int worn = 0;
        for (int i = 0; i < category.items.Length; i++) if (category.items[i].id == wardrobe.EquippedId(category.id)) worn = i;
        SelectItem(worn);
    }

    void SelectItem(int index)
    {
        if (CurrentCategory.items.Length == 0) return;
        itemIndex = index;
        var item = CurrentItem;
        wardrobe.Preview(CurrentCategory, item);
        RefreshRows();
        itemDetail.text = item.description;
        ScrollTo(index);
    }

    void BuyOrWear()
    {
        var item = CurrentItem;
        if (item == null) return;
        bool owned = wardrobe.Owns(item);
        switch (wardrobe.BuyOrWear(CurrentCategory, item))
        {
            case PlayerWardrobe.Result.Bought: Toast("Purchased  " + item.displayName + "  -$" + item.price.ToString("N0"), Good); break;
            case PlayerWardrobe.Result.Worn: Toast("Now wearing  " + item.displayName, Good); break;
            case PlayerWardrobe.Result.AlreadyWearing: Toast("Already wearing this", Soft); break;
            case PlayerWardrobe.Result.DoesNotFit: Toast(item.displayName + " is not available right now", Bad); break;
            case PlayerWardrobe.Result.NotEnoughCash: Toast("Not enough cash for  " + item.displayName, Bad); break;
        }
        if (!owned && wardrobe.Owns(item)) UpdateCash();
        RefreshRows();
    }

    void Toast(string text, Color color)
    {
        toastText.text = text;
        toastText.color = color;
        toastUntil = Time.unscaledTime + 2.2f;
    }

    void UpdateCash()
    {
        cashText.text = "$" + wardrobe.Cash.ToString("N0");
    }

    void RefreshRows()
    {
        var category = CurrentCategory;
        string worn = wardrobe.EquippedId(category.id);
        for (int i = 0; i < rows.Count; i++)
        {
            var item = category.items[i];
            var row = rows[i];
            bool selected = i == itemIndex, wearing = item.id == worn, owned = wardrobe.Owns(item);
            bool canBuy = !wearing && !owned && wardrobe.Cash >= item.price;
            row.background.color = selected ? Color.white : Color.clear;
            row.dot.SetActive(canBuy);
            row.name.color = selected ? Ink : Soft;
            row.price.text = wearing ? "WEARING" : owned ? "OWNED" : "$" + item.price.ToString("N0");
            row.price.color = selected ? Color.white : wearing ? Good : owned || canBuy ? Soft : Bad;
        }

        var current = CurrentItem;
        if (current == null) return;
        bool currentWorn = current.id == worn, currentOwned = wardrobe.Owns(current);
        bool usable = !currentWorn && (currentOwned || wardrobe.Cash >= current.price);
        actionText.text = currentWorn ? "WEARING" : currentOwned ? "WEAR" : "BUY   $" + current.price.ToString("N0");
        actionButton.color = usable ? Color.white : Dark;
        actionText.color = usable ? Ink : new Color(1f, 1f, 1f, 0.6f);
    }

    void ScrollTo(int index)
    {
        if (scroll == null) return;
        float viewport = scroll.viewport.rect.height;
        float top = index * RowHeight, bottom = top + RowHeight;
        float y = listContent.anchoredPosition.y;
        if (top < y) y = top;
        else if (bottom > y + viewport) y = bottom - viewport;
        listContent.anchoredPosition = new Vector2(0f, y);
    }

    // ---------- Building the screen ----------

    void Build()
    {
        root = new GameObject("Clothing Store Menu");
        root.transform.SetParent(transform, false);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 120;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();

        // Soft shades behind the list and along the bottom so text reads against the bright store.
        Shade(new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(ListWidth + 420f, 0f), Gradient(false), 0.86f);
        Shade(new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 230f), Gradient(true), 0.7f);

        // Words and buttons stay off a phone's notch and rounded corners.
        safe = Rect("Content", root.transform, Vector2.zero, Vector2.one);
        UnityEngine.Rect area = Screen.safeArea;
        safe.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
        safe.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);

        disc = Disc();
        BuildHeader();
        BuildList();
        BuildFooter();
    }

    void Shade(Vector2 anchorMin, Vector2 anchorMax, Vector2 size, Sprite sprite, float strength)
    {
        var rect = Rect("Shade", root.transform, anchorMin, anchorMax);
        rect.pivot = Vector2.zero;
        rect.sizeDelta = size;
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = new Color(0.02f, 0.02f, 0.035f, strength);
        image.raycastTarget = false;
    }

    void BuildHeader()
    {
        var title = Label("Title", safe, heading, 54, TextAnchor.MiddleLeft, Color.white);
        title.text = catalog.storeName.ToUpperInvariant();
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(Margin, -18f), new Vector2(900f, 60f));

        int count = catalog.categories.Length;
        float x = Margin;
        ArrowButton("Previous Tab", "<", x, count - 1);
        x += 72f;
        tabs.Clear();
        for (int i = 0; i < count; i++)
        {
            int index = i;
            var button = MakeButton("Tab " + catalog.categories[i].displayName, 34, out var label);
            label.text = catalog.categories[i].displayName.ToUpperInvariant();
            button.gameObject.AddComponent<UiQuadStyle>().Set(8f, Color.white, Color.white);
            float width = label.preferredWidth + 48f;
            Place((RectTransform)button.transform, new Vector2(0f, 1f), new Vector2(x, -86f), new Vector2(width, 56f));
            button.onClick.AddListener(() => ShowCategory(index, false));
            tabs.Add(button);
            x += width + 8f;
        }
        ArrowButton("Next Tab", ">", x + 8f, 1);

        var close = MakeButton("Close", 40, out var closeLabel);
        Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-Margin, -24f), new Vector2(76f, 76f));
        close.targetGraphic.color = Dark;
        closeLabel.text = "X";
        closeLabel.color = Color.white;
        close.onClick.AddListener(Close);

        cashText = Label("Cash", safe, heading, 52, TextAnchor.MiddleRight, Color.white);
        Place(cashText.rectTransform, new Vector2(1f, 1f), new Vector2(-Margin - 100f, -30f), new Vector2(420f, 64f));
        Shadowed(cashText);
    }

    void ArrowButton(string name, string sign, float x, int step)
    {
        var button = MakeButton(name, 34, out var label);
        Place((RectTransform)button.transform, new Vector2(0f, 1f), new Vector2(x, -86f), new Vector2(56f, 56f));
        label.text = sign;
        button.onClick.AddListener(() => ShowCategory((categoryIndex + step) % catalog.categories.Length, false));
    }

    void BuildList()
    {
        var area = Rect("List", safe, new Vector2(0f, 0f), new Vector2(0f, 1f));
        area.offsetMin = new Vector2(Margin, ListBottom);
        area.offsetMax = new Vector2(Margin + ListWidth, -ListTop);
        area.gameObject.AddComponent<Image>().color = Color.clear;   // takes the finger that scrolls the list
        area.gameObject.AddComponent<RectMask2D>();
        scroll = area.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;
        scroll.viewport = area;

        listContent = Rect("Content", area, new Vector2(0f, 1f), new Vector2(1f, 1f));
        listContent.pivot = new Vector2(0.5f, 1f);
        scroll.content = listContent;
    }

    void BuildRows(ClothingCatalog.Category category)
    {
        foreach (var row in rows) Destroy(row.rect.gameObject);
        rows.Clear();
        listContent.sizeDelta = new Vector2(0f, category.items.Length * RowHeight);
        listContent.anchoredPosition = Vector2.zero;

        for (int i = 0; i < category.items.Length; i++)
        {
            int index = i;
            var item = category.items[i];
            var row = new Row();
            row.rect = Rect("Row " + item.displayName, listContent, new Vector2(0f, 1f), new Vector2(1f, 1f));
            row.rect.pivot = new Vector2(0.5f, 1f);
            row.rect.anchoredPosition = new Vector2(0f, -i * RowHeight);
            row.rect.sizeDelta = new Vector2(0f, RowHeight);
            row.background = row.rect.gameObject.AddComponent<Image>();
            row.background.gameObject.AddComponent<UiQuadStyle>().Set(0f, Color.white, new Color(0.3f, 0.3f, 0.33f));
            var button = row.rect.gameObject.AddComponent<Button>();
            button.targetGraphic = row.background;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                if (itemIndex == index) BuyOrWear();
                else SelectItem(index);
            });

            var line = Rect("Line", row.rect, new Vector2(0f, 0f), new Vector2(1f, 0f));
            line.sizeDelta = new Vector2(0f, 2f);
            var lineImage = line.gameObject.AddComponent<Image>();
            lineImage.color = new Color(1f, 1f, 1f, 0.28f);
            lineImage.raycastTarget = false;
            line.gameObject.AddComponent<UiQuadStyle>().Set(0f, Color.white, new Color(1f, 1f, 1f, 0f));

            var dot = Rect("Dot", row.rect, Vector2.zero, Vector2.zero);
            Place(dot, new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(22f, 22f));
            var dotImage = dot.gameObject.AddComponent<Image>();
            dotImage.sprite = disc;
            dotImage.color = Pink;
            dotImage.raycastTarget = false;
            row.dot = dot.gameObject;

            var picture = Rect("Icon", row.rect, Vector2.zero, Vector2.zero);
            Place(picture, new Vector2(0f, 0.5f), new Vector2(48f, 0f), new Vector2(58f, 58f));
            var icon = picture.gameObject.AddComponent<Image>();
            icon.sprite = item.icon;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.enabled = item.icon != null;

            row.name = Label("Name", row.rect, font, 28, TextAnchor.MiddleLeft, Soft);
            row.name.text = item.displayName;
            row.name.resizeTextForBestFit = true;   // a long name gets smaller instead of running into the price
            row.name.resizeTextMinSize = 18;
            row.name.resizeTextMaxSize = 28;
            row.name.verticalOverflow = VerticalWrapMode.Truncate;
            Place(row.name.rectTransform, new Vector2(0f, 0.5f), new Vector2(118f, 0f), new Vector2(ListWidth - 118f - 160f, 40f));
            row.price = Label("Price", row.rect, font, 26, TextAnchor.MiddleRight, Soft);
            Place(row.price.rectTransform, new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(150f, RowHeight));
            rows.Add(row);
        }
    }

    void BuildFooter()
    {
        itemDetail = Label("About", safe, font, 28, TextAnchor.MiddleLeft, Soft);
        itemDetail.horizontalOverflow = HorizontalWrapMode.Overflow;
        Place(itemDetail.rectTransform, new Vector2(0f, 0f), new Vector2(Margin, 40f), new Vector2(900f, 40f));
        Shadowed(itemDetail);

        var action = MakeButton("Buy", 40, out actionText);
        Place((RectTransform)action.transform, new Vector2(1f, 0f), new Vector2(-Margin, 36f), new Vector2(330f, 82f));
        actionButton = (Image)action.targetGraphic;
        action.onClick.AddListener(BuyOrWear);

        toastText = Label("Toast", safe, font, 30, TextAnchor.MiddleRight, Good);
        Place(toastText.rectTransform, new Vector2(1f, 0f), new Vector2(-Margin, 126f), new Vector2(900f, 40f));
        Shadowed(toastText);
        toastText.enabled = false;
    }

    Button MakeButton(string name, int size, out Text label)
    {
        var rect = Rect(name, safe, Vector2.zero, Vector2.zero);
        var image = rect.gameObject.AddComponent<Image>();
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.None;
        label = Label("Label", rect, heading, size, TextAnchor.MiddleCenter, Ink);
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.sizeDelta = Vector2.zero;
        return button;
    }

    static void Shadowed(Text text) => text.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.85f);

    // ---------- Small helpers ----------

    static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = Vector2.zero;
        return rect;
    }

    static Text Label(string name, Transform parent, Font font, int size, TextAnchor anchor, Color color)
    {
        var text = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
        text.transform.SetParent(parent, false);
        text.font = font;
        text.fontSize = size;
        text.alignment = anchor;
        text.color = color;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        // Bebas sits taller than their size: never clip a line to nothing.
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }

    // Anchored and pivoted at the same corner, edge or centre of its parent.
    static void Place(RectTransform rect, Vector2 corner, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = corner;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    // Solid on the left (or at the bottom), clear on the right (or at the top).
    static Sprite Gradient(bool upwards)
    {
        const int length = 64;
        int width = upwards ? 1 : length, height = upwards ? length : 1;
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int i = 0; i < length; i++)
            tex.SetPixel(upwards ? 0 : i, upwards ? i : 0, new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(upwards ? 0f : 0.35f, 1f, i / (length - 1f)))));
        tex.Apply();
        return Sprite.Create(tex, new UnityEngine.Rect(0, 0, width, height), new Vector2(0.5f, 0.5f));
    }

    static Sprite Disc()
    {
        const int size = 48;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(size * 0.5f - 1f - Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * size * 0.5f))));
        tex.Apply();
        return Sprite.Create(tex, new UnityEngine.Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}
