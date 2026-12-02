using System.Collections.Generic;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.UI;
using OpenworldCrime.Controls;

// Puts HUD panels beside the player's car on screen while driving: the km/h readout floats to the car's left
// (VehicleSpeedReadout); the district banner and the ambulance mission panel go to its right. A panel is kept inside the
// safe area and, with the touch controls on, pushed off the on-screen buttons so it never covers one.
public static class CarSideHud
{
    // The car (or bike) the player is driving; null on foot and in aircraft (they have their own instruments).
    public static Transform PlayerCar()
    {
        var player = GamePlayer.Current;
        if (player == null) return null;
        var interaction = player.transform.GetComponent<PlayerVehicleInteraction>();
        if (interaction == null || !interaction.IsInVehicle) return null;
        var vehicle = interaction.CurrentVehicle;
        if (vehicle == null || vehicle is IFlyingVehicle) return null;
        return vehicle.transform;
    }

    /// <summary>
    /// Screen point (pixels) hugging the car's right side, mirroring the km/h readout on its left (VehicleSpeedReadout):
    /// Offset.x reference pixels (1920x1080 canvas units, times the canvas scale) right of the car's right edge as seen from
    /// the camera, Offset.y above its middle. False when the car is off screen (bonnet camera, cut-scenes).
    /// </summary>
    public static bool TryBeside(Transform car, Vector2 referenceOffset, float scale, out Vector2 point)
    {
        point = Vector2.zero;
        var view = Camera.main;
        if (view == null || car == null) return false;
        Vector3 anchor = car.position + car.up * 1.1f;
        Vector3 screen = view.WorldToScreenPoint(anchor);
        if (screen.z < 0.5f || screen.x < 0f || screen.x > Screen.width || screen.y < 0f || screen.y > Screen.height) return false;
        ScreenEdges(car, view, screen.x, out _, out float right);
        point = new Vector2(right + referenceOffset.x * scale, screen.y + referenceOffset.y * scale);
        return true;
    }

    /// <summary>
    /// The body's left-most and right-most points on screen (pixels): its box (car space, from its meshes) projected corner by
    /// corner, so a tall or wide body (ambulance, van) seen up close in perspective is never covered. CentreX: the car's own
    /// projected x, the limit both edges start from (and at most 40% of the screen away from).
    /// </summary>
    public static void ScreenEdges(Transform car, Camera view, float centreX, out float left, out float right)
    {
        Measure(car);
        left = right = centreX;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3((i & 1) == 0 ? body.min.x : body.max.x, (i & 2) == 0 ? body.min.y : body.max.y, (i & 4) == 0 ? body.min.z : body.max.z);
            Vector3 p = view.WorldToScreenPoint(car.TransformPoint(corner));
            if (p.z <= 0.1f) continue;
            left = Mathf.Min(left, p.x);
            right = Mathf.Max(right, p.x);
        }
        left = Mathf.Max(left, centreX - Screen.width * 0.4f);
        right = Mathf.Min(right, centreX + Screen.width * 0.4f);
    }

    /// <summary>The box around the vehicle's drawn body, in its own space (metres).</summary>
    public static Bounds BodyBox(Transform car)
    {
        Measure(car);
        return body;
    }

    static Transform measuredCar;
    static Bounds body = new Bounds(Vector3.up * 0.7f, new Vector3(2f, 1.4f, 4.4f));

    // Once per car: the box around its body in car space, from the meshes it draws (lights, particles and effects left out).
    static void Measure(Transform car)
    {
        if (car == measuredCar) return;
        measuredCar = car;
        bool any = false;
        var box = new Bounds();
        foreach (var r in car.GetComponentsInChildren<Renderer>())
        {
            Mesh mesh = null;
            var filter = r.GetComponent<MeshFilter>();
            if (r is MeshRenderer && filter != null) mesh = filter.sharedMesh;
            else if (r is SkinnedMeshRenderer) mesh = ((SkinnedMeshRenderer)r).sharedMesh;
            if (mesh == null || !r.enabled) continue;
            Bounds b = mesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                Vector3 local = car.InverseTransformPoint(r.transform.TransformPoint(c));
                if (Mathf.Abs(local.x) > 4f || Mathf.Abs(local.z) > 9f || local.y > 6f) continue;  // stray far-off parts
                if (!any) { box = new Bounds(local, Vector3.zero); any = true; }
                else box.Encapsulate(local);
            }
        }
        body = any && box.size.x > 0.5f ? box : new Bounds(Vector3.up * 0.7f, new Vector3(2f, 1.4f, 4.4f));
    }

    static readonly List<RectTransform> controls = new List<RectTransform>();
    static readonly Vector3[] corners = new Vector3[4];
    static float nextScan;
    static int scannedFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        controls.Clear();
        nextScan = 0f;
        scannedFrame = -1;
        measuredCar = null;
    }

    /// <summary>
    /// A panel at Target (pixels, at its pivot) of the given pixel size, moved the shortest way off any on-screen button
    /// (touch controls only) and into the safe area, Margin pixels from its edges.
    /// </summary>
    public static Vector2 KeepClear(Vector2 target, Vector2 size, Vector2 pivot, float gap, float margin, Canvas own)
    {
        if (GameInput.MobileControls)
        {
            ScanControls(own);
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var r in controls)
                {
                    if (r == null || !r.gameObject.activeInHierarchy) continue;
                    var c = r.GetComponentInParent<Canvas>();
                    if (c == null || !c.enabled) continue;
                    target = PushOut(target, size, pivot, r, gap);
                }
                target = ClampToSafeArea(target, size, pivot, margin);
            }
            return target;
        }
        return ClampToSafeArea(target, size, pivot, margin);
    }

    // Every pressable thing on the overlay canvases (uGUI selectables and the touch controls' virtual buttons), refreshed
    // twice a second; sticks and drag areas (big) are left out.
    static void ScanControls(Canvas own)
    {
        if (Time.unscaledTime < nextScan || scannedFrame == Time.frameCount) return;
        nextScan = Time.unscaledTime + 0.5f;
        scannedFrame = Time.frameCount;
        controls.Clear();
        var pressable = new List<RectTransform>();
        foreach (var s in Object.FindObjectsByType<Selectable>(FindObjectsSortMode.None)) pressable.Add(s.transform as RectTransform);
        foreach (var v in Object.FindObjectsByType<VirtualButton>(FindObjectsSortMode.None)) pressable.Add(v.transform as RectTransform);
        Canvas ownRoot = own != null ? own.rootCanvas : null;
        foreach (var r in pressable)
        {
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            var c = r.GetComponentInParent<Canvas>();
            if (c == null) continue;
            Canvas root = c.rootCanvas;
            if (root == ownRoot || root.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            if (r.rect.width * root.scaleFactor > Screen.width * 0.35f || r.rect.height * root.scaleFactor > Screen.height * 0.5f) continue;
            if (!controls.Contains(r)) controls.Add(r);
        }
    }

    static Vector2 PushOut(Vector2 target, Vector2 size, Vector2 pivot, RectTransform other, float gap)
    {
        other.GetWorldCorners(corners);
        float oMinX = Mathf.Min(corners[0].x, corners[2].x) - gap, oMaxX = Mathf.Max(corners[0].x, corners[2].x) + gap;
        float oMinY = Mathf.Min(corners[0].y, corners[2].y) - gap, oMaxY = Mathf.Max(corners[0].y, corners[2].y) + gap;
        float minX = target.x - size.x * pivot.x, maxX = minX + size.x;
        float minY = target.y - size.y * pivot.y, maxY = minY + size.y;
        if (maxX <= oMinX || minX >= oMaxX || maxY <= oMinY || minY >= oMaxY) return target;
        float left = maxX - oMinX, right = oMaxX - minX, down = maxY - oMinY, up = oMaxY - minY;
        float best = Mathf.Min(Mathf.Min(left, right), Mathf.Min(down, up));
        if (best == left) target.x -= left;
        else if (best == right) target.x += right;
        else if (best == down) target.y -= down;
        else target.y += up;
        return target;
    }

    static Vector2 ClampToSafeArea(Vector2 target, Vector2 size, Vector2 pivot, float margin)
    {
        Rect safe = Screen.safeArea;
        float minX = safe.xMin + margin + size.x * pivot.x, maxX = safe.xMax - margin - size.x * (1f - pivot.x);
        float minY = safe.yMin + margin + size.y * pivot.y, maxY = safe.yMax - margin - size.y * (1f - pivot.y);
        target.x = maxX > minX ? Mathf.Clamp(target.x, minX, maxX) : (safe.xMin + safe.xMax) * 0.5f;
        target.y = maxY > minY ? Mathf.Clamp(target.y, minY, maxY) : (safe.yMin + safe.yMax) * 0.5f;
        return target;
    }
}
