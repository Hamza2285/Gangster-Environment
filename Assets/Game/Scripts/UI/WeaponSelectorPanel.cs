using OpenworldCrime.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The HUD's weapon button (HUD/WeaponInfo), top right: one box in the inventory's look (the pink glowing box of the user's design)
// with the weapon in hand (the fist when unarmed) and its ammo. Hold it and the weapon circle opens; slide the finger toward a
// box and let go to equip that weapon. Let go without sliding and the circle stays open to tap a box (or the space around it
// to close). A quick tap only says to hold. UIManager still fills in the picture and the ammo; this lays the button out and
// handles the hold. (PC: holding Tab still opens the circle too.)
[DisallowMultipleComponent]
public class WeaponSelectorPanel : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
{
    // Not serialized: the scene still holds the old wide weapon box's values.
    static readonly Vector2 size = new Vector2(190f, 124f);
    static readonly Vector2 topRightOffset = new Vector2(-30f, -30f);
    [Tooltip("Seconds the button is held before the circle opens.")]
    public float holdTime = 0.22f;
    [Tooltip("How far the finger slides (HUD units, 1920x1080) for a full pick toward a box.")]
    public float slideRange = 140f;

    const float GlowMargin = 1.12f;   // the pink box's glow round its edge (its picture is that much bigger than the white one)
    Image panel, icon;
    Text ammo;
    RectTransform rect;
    UIManager ui;
    bool pressed, opened;
    float downAt;
    Vector2 downPoint;
    int pointerId;
    Transform invectorDisplay;
    float nextDisplayLookup;

    void Awake()
    {
        rect = (RectTransform)transform;
        rect.sizeDelta = size * GlowMargin;
        rect.anchoredPosition = topRightOffset;
        panel = GetComponent<Image>();
        if (panel != null)
        {
            if (InventoryArt.PinkBox != null) panel.sprite = InventoryArt.PinkBox;
            panel.type = Image.Type.Simple;
            panel.color = Color.white;
            panel.raycastTarget = true;
        }

        var iconRect = transform.Find("WeaponIcon") as RectTransform;
        if (iconRect != null)
        {
            iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = new Vector2(0f, 10f);
            iconRect.sizeDelta = new Vector2(size.x - 50f, size.y - 52f);
            icon = iconRect.GetComponent<Image>();
            if (icon != null) { icon.preserveAspect = true; icon.raycastTarget = false; }
        }
        // The name is gone: the picture says it (the circle shows names).
        var name = transform.Find("WeaponName");
        if (name != null) name.gameObject.SetActive(false);
        // The old previous / next arrows.
        foreach (var arrow in new[] { "Previous Weapon", "Next Weapon" })
        {
            var old = transform.Find(arrow);
            if (old != null) Destroy(old.gameObject);
        }
        var oldButton = GetComponent<Button>();
        if (oldButton != null) Destroy(oldButton);

        var ammoRect = transform.Find("Ammo") as RectTransform;
        if (ammoRect != null)
        {
            ammoRect.anchorMin = new Vector2(0f, 0f);
            ammoRect.anchorMax = new Vector2(1f, 0f);
            ammoRect.pivot = new Vector2(0.5f, 0f);
            ammoRect.anchoredPosition = new Vector2(0f, 12f);
            ammoRect.sizeDelta = new Vector2(-20f, 28f);
            ammo = ammoRect.GetComponent<Text>();
            if (ammo != null)
            {
                if (GameButtonStyle.Font != null) { ammo.font = GameButtonStyle.Font; ammo.fontStyle = FontStyle.Normal; }
                ammo.fontSize = 22;
                ammo.alignment = TextAnchor.LowerCenter;
                ammo.raycastTarget = false;
            }
        }
    }

    void LateUpdate()
    {
        // Unarmed: the fist (UIManager leaves the picture empty).
        if (icon != null && (!icon.enabled || icon.sprite == null) && InventoryArt.Fist != null)
        {
            icon.sprite = InventoryArt.Fist;
            icon.enabled = true;
        }
        if (ui == null) ui = FindFirstObjectByType<UIManager>();
        HideInvectorDisplay();

        // Held long enough: the circle opens.
        if (pressed && !opened && Time.unscaledTime - downAt >= holdTime && ui != null)
        {
            ui.BeginHoldWheel();
            opened = ui.IsWeaponWheelOpen;
        }

        // Always the pink glowing box; it breathes a little, and dips while pressed.
        bool lit = pressed || (ui != null && ui.IsWeaponWheelOpen);
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f * 0.8f);
        if (panel != null) panel.color = new Color(1f, 1f, 1f, lit ? 1f : Mathf.Lerp(0.8f, 1f, pulse));
        rect.localScale = Vector3.one * (pressed ? 0.94f : 1f);
    }

    // Invector's own equipped-weapon display (left side) repeats what this button shows: kept invisible.
    void HideInvectorDisplay()
    {
        if (invectorDisplay == null)
        {
            if (Time.unscaledTime < nextDisplayLookup) return;
            nextDisplayLookup = Time.unscaledTime + 2f;
            var player = GamePlayer.Current;
            var window = player != null ? FindChild(player.transform, "EquipmentDisplayWindow") : null;
            if (window == null) return;
            invectorDisplay = window;
        }
        invectorDisplay.localScale = Vector3.zero;   // (it fades itself in and out, so its alpha is not ours to set)
    }

    static Transform FindChild(Transform root, string childName)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == childName) return t;
        return null;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (pressed) return;
        pressed = true;
        opened = false;
        downAt = Time.unscaledTime;
        downPoint = eventData.position;
        pointerId = eventData.pointerId;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!pressed || eventData.pointerId != pointerId || !opened || ui == null) return;
        ui.DragHoldWheel(Slide(eventData.position));
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!pressed || eventData.pointerId != pointerId) return;
        pressed = false;
        if (opened)
        {
            if (ui != null) ui.EndHoldWheel(Slide(eventData.position));
        }
        else if (GameMapUI.Instance != null)
        {
            GameMapUI.Instance.ShowMessage("Hold to choose a weapon", 1.6f);
        }
        opened = false;
    }

    // The finger's slide from where it went down, as a wheel cursor (length 1 = a full pick).
    Vector2 Slide(Vector2 screenPoint)
    {
        var canvas = GetComponentInParent<Canvas>();
        float scale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        return Vector2.ClampMagnitude((screenPoint - downPoint) / (slideRange * scale), 1f);
    }
}
