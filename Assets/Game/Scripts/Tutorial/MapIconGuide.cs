using UnityEngine;

// Shows the player one icon on the map, once: what it stands for (Don Emelio's "EM" missions, Mia's "M" rides).
// 1. Open the map: the glow on the minimap (tap it) or the M key.
// 2. The map opens on the icon, which glows, with what it means.
// 3. Close the map: the glow on EXIT MAP (phones) or the M key. Then it is saved as seen under its key.
// Closing the map before the icon was shown goes back to 1. Started by the story (HitListMission).
[DisallowMultipleComponent]
public class MapIconGuide : MonoBehaviour
{
    static readonly Color Pink = new Color(1f, 0.25f, 0.65f, 1f);

    enum Step { Waiting, OpenMap, Look, Done }

    Vector3 target;
    string title, text, doneKey;
    TutorialOverlay overlay;
    Step step = Step.Waiting;
    bool mobile, shown;
    float startAt;

    /// <summary>Seen before (saved under <paramref name="key"/>).</summary>
    public static bool Seen(string key) => PlayerPrefs.GetInt(key, 0) == 1;

    /// <summary>The map was opened on the icon and closed again (or the guide was removed).</summary>
    public bool Finished => step == Step.Done;

    public static MapIconGuide Begin(GameObject host, Vector3 target, string title, string text, string key, float delay = 0.5f)
    {
        var guide = host.AddComponent<MapIconGuide>();
        guide.target = target;
        guide.title = title;
        guide.text = text;
        guide.doneKey = key;
        guide.startAt = Time.unscaledTime + delay;
        guide.overlay = TutorialOverlay.Create(host.transform, "Map Icon Guide HUD");
        return guide;
    }

    void Update()
    {
        var map = GameMapUI.Instance;
        if (map == null || overlay == null || step == Step.Done) return;
        if (step == Step.Waiting && Time.unscaledTime < startAt) { overlay.SetShown(false); return; }
        overlay.SetShown(!GamePlayer.MenuOpen && !PhoneUI.IsOpen && !OpenworldCrime.UI.Menu.LoadingScreen.CoversGame);

        // Closed again after the icon was shown: done.
        if (!map.IsMapOpen && shown)
        {
            step = Step.Done;
            PlayerPrefs.SetInt(doneKey, 1);
            PlayerPrefs.Save();
            overlay.ClearHints();
            overlay.SetShown(false);
            return;
        }
        Step now = map.IsMapOpen ? Step.Look : Step.OpenMap;
        if (now == step && mobile == GameInput.MobileControls) return;
        bool entering = now != step;
        step = now;
        mobile = GameInput.MobileControls;
        overlay.ClearHints();
        if (step == Step.OpenMap)
        {
            overlay.Prompt(mobile ? "TAP THE MINIMAP TO OPEN THE MAP" : "PRESS  M  TO OPEN THE MAP", "A new icon is on your map");
            overlay.GlowOn(map.MinimapRect, Pink, map.minimapShape == GameMapUI.MinimapShape.Circle
                ? TutorialOverlay.GlowShape.Circle : TutorialOverlay.GlowShape.Box);
            if (!mobile) overlay.Key("M", "MAP");
            return;
        }
        if (entering) map.FocusFullMap(target);
        shown = true;
        overlay.Prompt(title, text + (mobile ? "   (tap EXIT MAP to close)" : "   (press M to close)"));
        overlay.GlowAt(() => map.TryFullMapScreenPoint(target, out Vector2 at) ? at : (Vector2?)null, new Vector2(150f, 150f));
    }

    void OnDestroy()
    {
        step = Step.Done;
        if (overlay != null) Destroy(overlay.gameObject);
    }
}
