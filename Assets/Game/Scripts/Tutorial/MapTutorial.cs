using UnityEngine;

// Teaches the map, once: at the start of chapter 2, when the player is told to meet the smuggler.
// 1. Open the map: the glow on the minimap (tap it) or the M key.
// 2. The map opens centred on the smuggler: tap (click) his "?" to put a waypoint there.
// 3. Close the map: the glow on EXIT MAP (phones) or the M key.
// 4. "Follow the route": the GPS line on the map and the arrows on the road lead to him.
// Closing the map before the waypoint is set goes back to 1. Started by PackageDropMission; saved as done once the waypoint is
// set and the map closed; the mission removes it if the player gets to the smuggler first.
[DisallowMultipleComponent]
public class MapTutorial : MonoBehaviour
{
    public const string DoneKey = "MapTutorialDone";
    public static bool Done => PlayerPrefs.GetInt(DoneKey, 0) == 1;
    /// <summary>A map tutorial is showing its steps (the objective panel keeps them open, not folded, on phones).</summary>
    public static bool Running => current != null && current.step != Step.Waiting;
    static MapTutorial current;

    enum Step { Waiting, OpenMap, SetWaypoint, CloseMap, Follow }

    const float OnTarget = 60f;
    static readonly Color Pink = new Color(1f, 0.25f, 0.65f, 1f);      // a waypoint this close to the smuggler (m) counts: it snaps to the nearest road

    Vector3 target;
    string who;
    string mark = "?";          // what glows on the map at the target
    string waiting = " is waiting there";
    TutorialOverlay overlay;
    Step step = Step.Waiting;
    bool mobile;
    float startAt, followUntil;
    bool wrongSpot;

    /// <summary>The same for a place with its own map icon: <paramref name="mark"/> names the icon ("food icon"), <paramref name="what"/>
    /// what is there ("Food refills your health").</summary>
    public static MapTutorial Begin(GameObject host, Vector3 target, string who, string mark, string what, float delay = 1.5f)
    {
        var tutorial = Begin(host, target, who, delay);
        tutorial.mark = mark;
        tutorial.waiting = " - " + what;
        return tutorial;
    }

    public static MapTutorial Begin(GameObject host, Vector3 target, string who, float delay = 1.5f)
    {
        var tutorial = host.AddComponent<MapTutorial>();
        current = tutorial;
        tutorial.target = target;
        tutorial.who = who;
        tutorial.startAt = Time.unscaledTime + delay;
        tutorial.overlay = TutorialOverlay.Create(host.transform, "Map Tutorial HUD");
        return tutorial;
    }

    bool MarkerOnTarget()
    {
        var gps = WaypointSystem.Instance;
        if (gps == null || !gps.HasMarker) return false;
        Vector3 d = gps.MarkerPosition - target;
        d.y = 0f;
        return d.magnitude <= OnTarget;
    }

    void Update()
    {
        var map = GameMapUI.Instance;
        if (map == null || overlay == null) return;
        if (step == Step.Waiting && Time.unscaledTime < startAt) { overlay.SetShown(false); return; }
        overlay.SetShown(!GamePlayer.MenuOpen && !PhoneUI.IsOpen && !OpenworldCrime.UI.Menu.LoadingScreen.CoversGame);

        Step now;
        if (step == Step.Follow) now = Step.Follow;
        else if (!map.IsMapOpen) now = MarkerOnTarget() && step == Step.CloseMap ? Step.Follow : Step.OpenMap;
        else now = MarkerOnTarget() ? Step.CloseMap : Step.SetWaypoint;

        if (now == Step.Follow && Time.unscaledTime > followUntil && step == Step.Follow) { Destroy(this); return; }

        // A waypoint put somewhere else.
        var gps = WaypointSystem.Instance;
        bool wrong = now == Step.SetWaypoint && gps != null && gps.HasMarker && !MarkerOnTarget();
        if (now == step && mobile == GameInput.MobileControls && wrong == wrongSpot) return;
        bool entering = now != step;
        step = now;
        mobile = GameInput.MobileControls;
        wrongSpot = wrong;
        overlay.ClearHints();
        switch (step)
        {
            case Step.OpenMap:
                overlay.Prompt(mobile ? "TAP THE MINIMAP TO OPEN THE MAP" : "PRESS  M  TO OPEN THE MAP", "Find " + who + " on the map");
                // White would not show on the pale minimap. A border hugging its shape: a ring round a round
                // minimap, a box round a square or rectangular one.
                overlay.GlowOn(map.MinimapRect, Pink, map.minimapShape == GameMapUI.MinimapShape.Circle
                    ? TutorialOverlay.GlowShape.Circle : TutorialOverlay.GlowShape.Box);
                if (!mobile) overlay.Key("M", "MAP");
                break;
            case Step.SetWaypoint:
                if (entering) map.FocusFullMap(target);
                overlay.Prompt(mobile ? "TAP ON THE LOCATION TO SET A WAYPOINT" : "CLICK ON THE LOCATION TO SET A WAYPOINT",
                               wrong ? "Not there - tap the glowing  " + mark : mark == "?" ? "The glowing  ?  - " + Capital(who) + waiting : "The glowing " + mark + waiting);
                overlay.GlowAt(() => map.TryFullMapScreenPoint(target, out Vector2 at) ? at : (Vector2?)null, new Vector2(150f, 150f));
                break;
            case Step.CloseMap:
                overlay.Prompt(mobile ? "WAYPOINT SET!  TAP EXIT MAP" : "WAYPOINT SET!  PRESS  M  TO CLOSE THE MAP", "The route is marked");
                if (mobile) overlay.GlowOn(ExitMapButton());   // (no key on screen: it would sit on the "?")
                break;
            case Step.Follow:
                PlayerPrefs.SetInt(DoneKey, 1);
                PlayerPrefs.Save();
                followUntil = Time.unscaledTime + 6f;
                overlay.Prompt("FOLLOW THE ROUTE", "The arrows on the road lead to " + who);
                break;
        }
    }

    static string Capital(string text) => string.IsNullOrEmpty(text) ? "" : char.ToUpperInvariant(text[0]) + text.Substring(1);

    static RectTransform ExitMapButton()
    {
        var buttons = FindFirstObjectByType<MobileGameButtons>();
        if (buttons == null) return null;
        foreach (var rect in buttons.GetComponentsInChildren<RectTransform>(true))
            if (rect.name == "EXIT MAP") return rect;
        return null;
    }

    void OnDestroy()
    {
        if (current == this) current = null;
        if (overlay != null) Destroy(overlay.gameObject);
    }
}
