using System.Collections.Generic;
using OpenworldCrime.Weapons;
using UnityEngine;
using UnityEngine.UI;

// The phone's Inventory app: every weapon the player owns, two to a row, in the white boxes of the user's design. Tapping one
// picks it for the weapon circle (pink glowing box, with its spot's number) or takes it off again; three can be picked (the
// fist is always on the circle as the fourth). The picks are WeaponLoadout's; the circle follows them straight away.
public class PhoneInventoryPage : MonoBehaviour
{
    static readonly Color Pink = new Color(1f, 0.24f, 0.62f, 1f);
    const float BoxW = 172f, BoxH = 120f, Gap = 12f;

    RectTransform content;
    Text count, hint;
    Font font;
    PlayerArsenal arsenal;
    float hintUntil;
    readonly List<GameObject> items = new List<GameObject>();

    public void Build(RectTransform page, Font gameFont)
    {
        font = gameFont;
        var info = NewText(page, "Info", "Pick 3 for your weapon circle", 19, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.75f));
        Top(info.rectTransform, new Vector2(24f, -100f), new Vector2(-90f, 28f));
        count = NewText(page, "Count", "0 / 3", 24, FontStyle.Normal, TextAnchor.MiddleRight, Pink);
        Top(count.rectTransform, new Vector2(-24f, -100f), new Vector2(80f, 30f), true);
        var fist = NewText(page, "Fist Note", "The fist is always on the circle", 16, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.5f));
        Top(fist.rectTransform, new Vector2(24f, -126f), new Vector2(-48f, 24f));

        // The scrolling list.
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
        WeaponLoadout.Changed += Refresh;
        Refresh();
    }

    void OnDisable()
    {
        WeaponLoadout.Changed -= Refresh;
    }

    void Update()
    {
        if (hint != null && hint.text.Length > 0 && Time.unscaledTime > hintUntil) hint.text = "";
    }

    void Refresh()
    {
        if (content == null) return;
        foreach (var item in items) Destroy(item);
        items.Clear();
        if (arsenal == null) arsenal = FindFirstObjectByType<PlayerArsenal>();
        if (count != null) count.text = WeaponLoadout.Count + " / " + WeaponLoadout.Size;

        var owned = new List<WeaponDefinition>();
        if (arsenal != null && arsenal.Catalog != null && arsenal.IsReady)
            foreach (var weapon in arsenal.Catalog.Weapons)
                if (weapon != null && weapon.category != WeaponCategory.Unarmed && arsenal.OwnsWeapon(weapon)) owned.Add(weapon);

        if (owned.Count == 0)
        {
            var none = NewText(content, "None", "No weapons yet.\nBuy some at the gun shop.", 22, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.7f));
            var r = none.rectTransform;
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(1f, 1f);
            r.pivot = new Vector2(0.5f, 1f);
            r.anchoredPosition = new Vector2(0f, -40f);
            r.sizeDelta = new Vector2(-40f, 90f);
            items.Add(none.gameObject);
            content.sizeDelta = new Vector2(0f, 160f);
            return;
        }

        for (int i = 0; i < owned.Count; i++)
        {
            int column = i % 2, row = i / 2;
            var position = new Vector2((column == 0 ? -1f : 1f) * (BoxW + Gap) * 0.5f, -10f - row * (BoxH + Gap) - BoxH * 0.5f);
            items.Add(Item(owned[i], position));
        }
        int rows = (owned.Count + 1) / 2;
        content.sizeDelta = new Vector2(0f, 20f + rows * (BoxH + Gap));
    }

    GameObject Item(WeaponDefinition weapon, Vector2 position)
    {
        int spot = -1;
        for (int i = 0; i < WeaponLoadout.Size; i++) if (WeaponLoadout.Get(i) == weapon.id) spot = i;
        bool picked = spot >= 0;

        var box = new GameObject(weapon.displayName, typeof(RectTransform)).AddComponent<Image>();
        var rect = box.rectTransform;
        rect.SetParent(content, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(BoxW, BoxH) * (picked ? 1.1f : 1f);   // the pink box has its glow round the edge
        box.sprite = picked ? InventoryArt.PinkBox : InventoryArt.WhiteBox;
        box.color = picked ? Color.white : new Color(1f, 1f, 1f, 0.85f);

        var icon = new GameObject("Icon", typeof(RectTransform)).AddComponent<Image>();
        icon.rectTransform.SetParent(rect, false);
        icon.rectTransform.anchoredPosition = new Vector2(0f, 12f);
        icon.rectTransform.sizeDelta = new Vector2(BoxW - 44f, BoxH - 56f);
        icon.sprite = weapon.icon;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        icon.enabled = weapon.icon != null;

        var name = NewText(rect, "Name", weapon.displayName, 17, FontStyle.Normal, TextAnchor.LowerCenter, Color.white);
        name.rectTransform.anchorMin = Vector2.zero;
        name.rectTransform.anchorMax = Vector2.one;
        name.rectTransform.offsetMin = new Vector2(8f, 17f);
        name.rectTransform.offsetMax = new Vector2(-8f, -8f);

        if (picked)
        {
            var badge = new GameObject("Spot", typeof(RectTransform)).AddComponent<Image>();
            badge.rectTransform.SetParent(rect, false);
            badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(1f, 1f);
            badge.rectTransform.anchoredPosition = new Vector2(-24f, -22f);
            badge.rectTransform.sizeDelta = new Vector2(30f, 30f);
            badge.sprite = PhoneArt.Disk;
            badge.color = Pink;
            badge.raycastTarget = false;
            var number = NewText(badge.rectTransform, "Number", (spot + 1).ToString(), 18, FontStyle.Normal, TextAnchor.MiddleCenter, Color.white);
            number.rectTransform.anchorMin = Vector2.zero;
            number.rectTransform.anchorMax = Vector2.one;
            number.rectTransform.offsetMin = number.rectTransform.offsetMax = Vector2.zero;
        }

        var button = box.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(() => Toggle(weapon));
        return box.gameObject;
    }

    void Toggle(WeaponDefinition weapon)
    {
        if (WeaponLoadout.Contains(weapon.id)) { WeaponLoadout.Remove(weapon.id); return; }
        if (WeaponLoadout.Add(weapon.id)) return;
        hint.text = "Your circle is full - tap a pink one to take it off";
        hintUntil = Time.unscaledTime + 3f;
    }

    static void Top(RectTransform rect, Vector2 position, Vector2 size, bool right = false)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(right ? 1f : 0f, 1f);
        if (!right) { rect.anchorMax = new Vector2(1f, 1f); }
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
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
