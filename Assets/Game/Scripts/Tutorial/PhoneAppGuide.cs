using System.Collections;
using UnityEngine;

// Shows the player one app of the phone, once: where it is and what it does (the Cars app after Chapter 5, the Inventory app
// after the first gun in Chapter 3).
// 1. Open the phone: the glow on the phone button (touch) or the P key.
// 2. Tap the app: the glow on its tile on the home screen.
// 3. Its page, with what it does. Putting the phone away then saves it as seen under its key.
// Putting the phone away before the page was shown goes back to 1. Started by the story (Show).
[DisallowMultipleComponent]
public class PhoneAppGuide : MonoBehaviour
{
    public const string CarsApp = "Cars", InventoryApp = "Inventory";

    static readonly Color Green = new Color(0.35f, 1f, 0.55f, 1f);

    enum Step { Waiting, OpenPhone, OpenApp, Look, Done }

    static int running;

    /// <summary>A phone guide is on screen (other story steps, like a call, wait for it).</summary>
    public static bool Running => running > 0;

    string app, title, text, intro, doneKey;
    TutorialOverlay overlay;
    Step step = Step.Waiting;
    bool mobile, shown, counted;
    RectTransform lastGlow;
    float startAt;

    /// <summary>Seen before (saved under <paramref name="key"/>).</summary>
    public static bool Seen(string key) => PlayerPrefs.GetInt(key, 0) == 1;

    /// <summary>The app's page was shown and the phone put away (or the guide was removed).</summary>
    public bool Finished => step == Step.Done;

    /// <summary>
    /// Waits for free roam (no call, menu, chase or other guide), then guides the player to <paramref name="app"/> and waits
    /// until it is done. Nothing when it was seen before. <paramref name="stop"/> true: given up (a mission failed meanwhile;
    /// shown again next time).
    /// </summary>
    public static IEnumerator Show(GameObject host, string app, string title, string text, string key, System.Func<bool> stop = null)
    {
        if (host == null || Seen(key)) yield break;
        var poll = new WaitForSeconds(0.5f);
        while (!Ready()) { if (stop != null && stop()) yield break; yield return poll; }
        PhoneAppGuide guide = Begin(host, app, title, text, key);
        while (guide != null && !guide.Finished && (stop == null || !stop())) yield return null;
        if (guide != null) Destroy(guide);
    }

    public static PhoneAppGuide Begin(GameObject host, string app, string title, string text, string key, float delay = 0.5f)
    {
        var guide = host.AddComponent<PhoneAppGuide>();
        guide.app = app;
        guide.title = title;
        guide.text = text;
        guide.intro = "Your phone has a " + app + " app";
        guide.doneKey = key;
        guide.startAt = Time.unscaledTime + delay;
        guide.overlay = TutorialOverlay.Create(host.transform, "Phone App Guide HUD");
        guide.counted = true;
        running++;
        return guide;
    }

    static bool Ready()
    {
        var player = GamePlayer.Current;
        if (player == null || PhoneUI.Instance == null) return false;
        var manager = player.transform.GetComponent<OpenworldCrime.Player.PlayerManager>();
        if (manager != null && manager.CurrentState == OpenworldCrime.Player.PlayerState.Dead) return false;
        return !GamePlayer.MenuOpen && !PhoneUI.InCall && !PhoneUI.IsOpen && !MapTutorial.Running
               && !OpenworldCrime.Story.Missions.MissionHud.PoliceHold && !OpenworldCrime.UI.Menu.LoadingScreen.CoversGame;
    }

    void Update()
    {
        PhoneUI phone = PhoneUI.Instance;
        if (phone == null || overlay == null || step == Step.Done) return;
        if (step == Step.Waiting && Time.unscaledTime < startAt) { overlay.SetShown(false); return; }
        overlay.SetShown(!GamePlayer.MenuOpen && !PhoneUI.InCall && !OpenworldCrime.UI.Menu.LoadingScreen.CoversGame);

        // Put away after the page was shown: done.
        if (!PhoneUI.IsOpen && shown)
        {
            Finish();
            return;
        }
        Step now = phone.ShowingApp(app) ? Step.Look : PhoneUI.IsOpen ? Step.OpenApp : Step.OpenPhone;
        RectTransform glow = now == Step.OpenPhone ? (GameInput.MobileControls ? phone.PhoneButtonRect : null)
                           : now == Step.OpenApp ? phone.AppTile(app)
                           : GameInput.MobileControls ? phone.CloseRect : null;
        if (now == step && mobile == GameInput.MobileControls && glow == lastGlow) return;
        step = now;
        mobile = GameInput.MobileControls;
        lastGlow = glow;
        overlay.ClearHints();
        switch (step)
        {
            case Step.OpenPhone:
                overlay.Prompt(mobile ? "TAP THE PHONE BUTTON" : "PRESS  P  TO OPEN THE PHONE", intro);
                if (glow != null) overlay.GlowOn(glow, Green, TutorialOverlay.GlowShape.Circle);
                if (!mobile) overlay.Key("P", "PHONE");
                break;
            case Step.OpenApp:
                if (glow != null)
                {
                    overlay.Prompt("TAP  " + app.ToUpperInvariant(), intro);
                    overlay.GlowOn(glow, null, TutorialOverlay.GlowShape.Box);
                }
                else overlay.Prompt("GO TO THE HOME SCREEN", mobile ? "Tap the bar at the bottom of the phone" : "Press Esc, then tap " + app);
                break;
            default:
                shown = true;
                overlay.Prompt(title, text + (mobile ? "   (tap X to put the phone away)" : "   (press P to put the phone away)"));
                if (glow != null) overlay.GlowOn(glow, null, TutorialOverlay.GlowShape.Circle);
                break;
        }
    }

    void Finish()
    {
        step = Step.Done;
        PlayerPrefs.SetInt(doneKey, 1);
        PlayerPrefs.Save();
        overlay.ClearHints();
        overlay.SetShown(false);
        Uncount();
    }

    void Uncount()
    {
        if (!counted) return;
        counted = false;
        running--;
    }

    void OnDestroy()
    {
        step = Step.Done;
        Uncount();
        if (overlay != null) Destroy(overlay.gameObject);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => running = 0;
}
