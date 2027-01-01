using System.Collections.Generic;
using OpenworldCrime.Shops;
using UnityEngine;
using UnityEngine.UI;

// The phone's Cars app: every car the player bought at the showroom, one to a row (its picture, its name, CALL). Tapping one
// has it brought to the kerb of the nearest road (OwnedCars.Deliver) and puts the phone away. Only one of his cars is out at a
// time: while the wait after the last one runs, the rows show how long is left.
public class PhoneCarsPage : MonoBehaviour
{
    static readonly Color Blue = new Color(0.15f, 0.55f, 1f, 1f);
    static readonly Color Pink = new Color(1f, 0.24f, 0.62f, 1f);
    const float RowW = 356f, RowH = 112f, Gap = 12f;
    public const string IconFolder = "Shops/CarIcons/";

    RectTransform content;
    Text hint, status;
    Font font;
    float hintUntil, nextStatus;
    readonly List<GameObject> rows = new List<GameObject>();
    readonly List<Text> actions = new List<Text>();

    public void Build(RectTransform page, Font gameFont)
    {
        font = gameFont;
        var info = NewText(page, "Info", "Tap a car to have it brought to you", 19, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.75f));
        Stretch(info.rectTransform, -100f, 28f);
        status = NewText(page, "Status", "", 17, FontStyle.Normal, TextAnchor.MiddleLeft, Blue);
        Stretch(status.rectTransform, -126f, 24f);

        var view = new GameObject("List", typeof(RectTransform)).GetComponent<RectTransform>();
        view.SetParent(page, false);
        view.anchorMin = Vector2.zero;
        view.anchorMax = Vector2.one;
        view.offsetMin = new Vector2(0f, 46f);
        view.offsetMax = new Vector2(0f, -146f);
        view.gameObject.AddComponent<RectMask2D>();
        var catcher = view.gameObject.AddComponent<Image>();   // so a drag anywhere in the list scrolls it
        catcher.color = Color.clear;
        content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(view, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = new Vector2(0f, 100f);
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        hint = NewText(page, "Hint", "", 17, FontStyle.Normal, TextAnchor.MiddleCenter, Pink);
        var h = hint.rectTransform;
        h.anchorMin = new Vector2(0f, 0f);
        h.anchorMax = new Vector2(1f, 0f);
        h.pivot = new Vector2(0.5f, 0f);
        h.anchoredPosition = new Vector2(0f, 8f);
        h.sizeDelta = new Vector2(-30f, 36f);
    }

    void OnEnable()
    {
        OwnedCars.Changed += Refresh;
        Refresh();
    }

    void OnDisable()
    {
        OwnedCars.Changed -= Refresh;
    }

    void Update()
    {
        if (hint != null && hint.text.Length > 0 && Time.unscaledTime > hintUntil) hint.text = "";
        if (Time.unscaledTime < nextStatus) return;
        nextStatus = Time.unscaledTime + 0.25f;
        float wait = OwnedCars.CooldownLeft;
        string action = wait > 0f ? Mathf.CeilToInt(wait) + " s" : "CALL";
        foreach (var text in actions) if (text != null) text.text = action;
        if (status != null)
            status.text = wait > 0f ? "Next car ready in " + Mathf.CeilToInt(wait) + " s"
                        : OwnedCars.Current != null ? "Calling another car sends this one away" : "";
    }

    void Refresh()
    {
        if (content == null) return;
        foreach (var row in rows) Destroy(row);
        rows.Clear();
        actions.Clear();
        nextStatus = 0f;

        IReadOnlyList<OwnedCars.Car> owned = OwnedCars.All;
        if (owned.Count == 0)
        {
            var none = NewText(content, "None", "No cars yet.\nBuy one at the car showroom.", 22, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.7f));
            var r = none.rectTransform;
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(1f, 1f);
            r.pivot = new Vector2(0.5f, 1f);
            r.anchoredPosition = new Vector2(0f, -40f);
            r.sizeDelta = new Vector2(-40f, 90f);
            rows.Add(none.gameObject);
            content.sizeDelta = new Vector2(0f, 160f);
            return;
        }
        for (int i = 0; i < owned.Count; i++) rows.Add(Row(owned[i], new Vector2(0f, -10f - i * (RowH + Gap) - RowH * 0.5f)));
        content.sizeDelta = new Vector2(0f, 20f + owned.Count * (RowH + Gap));
    }

    GameObject Row(OwnedCars.Car car, Vector2 position)
    {
        var box = new GameObject(car.name, typeof(RectTransform)).AddComponent<Image>();
        var rect = box.rectTransform;
        rect.SetParent(content, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(RowW, RowH);
        box.sprite = InventoryArt.WhiteBox;
        box.type = Image.Type.Sliced;
        box.color = new Color(1f, 1f, 1f, 0.85f);

        Sprite picture = CarPicture(car.index);
        var icon = new GameObject("Picture", typeof(RectTransform)).AddComponent<Image>();
        icon.rectTransform.SetParent(rect, false);
        icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        icon.rectTransform.pivot = new Vector2(0f, 0.5f);
        icon.rectTransform.anchoredPosition = new Vector2(10f, 0f);
        icon.rectTransform.sizeDelta = new Vector2(150f, RowH - 20f);
        icon.sprite = picture != null ? picture : PhoneArt.Car;
        icon.preserveAspect = true;
        icon.raycastTarget = false;

        var name = NewText(rect, "Name", car.name, 20, FontStyle.Normal, TextAnchor.MiddleLeft, Color.white);
        name.rectTransform.anchorMin = new Vector2(0f, 0f);
        name.rectTransform.anchorMax = new Vector2(1f, 1f);
        name.rectTransform.offsetMin = new Vector2(168f, 8f);
        name.rectTransform.offsetMax = new Vector2(-96f, -8f);

        var pill = new GameObject("Call", typeof(RectTransform)).AddComponent<Image>();
        pill.rectTransform.SetParent(rect, false);
        pill.rectTransform.anchorMin = pill.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        pill.rectTransform.pivot = new Vector2(1f, 0.5f);
        pill.rectTransform.anchoredPosition = new Vector2(-12f, 0f);
        pill.rectTransform.sizeDelta = new Vector2(78f, 40f);
        pill.sprite = PhoneArt.Rounded;
        pill.type = Image.Type.Sliced;
        pill.pixelsPerUnitMultiplier = 2.4f;
        pill.color = Blue;
        pill.raycastTarget = false;
        var action = NewText(pill.rectTransform, "Label", "CALL", 17, FontStyle.Normal, TextAnchor.MiddleCenter, Color.white);
        action.rectTransform.anchorMin = Vector2.zero;
        action.rectTransform.anchorMax = Vector2.one;
        action.rectTransform.offsetMin = action.rectTransform.offsetMax = Vector2.zero;
        actions.Add(action);

        var button = box.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(() => Call(car));
        return box.gameObject;
    }

    void Call(OwnedCars.Car car)
    {
        string said = OwnedCars.Deliver(car, out bool done);
        if (done)
        {
            OpenworldCrime.Story.Missions.MissionHud.ShowNotice("CARS", said + ".", 3.5f);
            if (PhoneUI.Instance != null) PhoneUI.Instance.Close();
            return;
        }
        hint.text = said;
        hintUntil = Time.unscaledTime + 3f;
    }

    // The picture made for the car (PhoneCarIconBuilder), by its drivable prefab's name.
    static Sprite CarPicture(int index)
    {
        var dealer = FindFirstObjectByType<ShowroomDealer>(FindObjectsInactive.Include);
        var entry = dealer != null && dealer.Catalog != null ? dealer.Catalog.Get(index) : null;
        return entry != null && entry.drivablePrefab != null ? Resources.Load<Sprite>(IconFolder + entry.drivablePrefab.name) : null;
    }

    static void Stretch(RectTransform rect, float y, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(24f, y);
        rect.sizeDelta = new Vector2(-48f, height);
    }

    Text NewText(RectTransform parent, string name, string value, int size, FontStyle style, TextAnchor align, Color colour)
    {
        var text = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
        text.rectTransform.SetParent(parent, false);
        text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value;
        text.fontSize = size;
        text.fontStyle = style;
        text.alignment = align;
        text.color = colour;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        var shadow = text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
        shadow.effectDistance = new Vector2(1.2f, -1.2f);
        return text;
    }
}
