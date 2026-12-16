using UnityEngine;

// Mia's first call (the end of the opening mission) teaches the phone: while it rings, the glow sits on the ringing badge
// ("tap to answer" / Enter); once the talk is over the call stays open until the player hangs up himself, with the glow on the
// red END button. Started by IntroMission together with the call (PhoneUI.IncomingCall with playerHangsUp); goes away when
// the call is over.
[DisallowMultipleComponent]
public class CallTutorial : MonoBehaviour
{
    enum Step { None, Ringing, Talking, HangUp, Over }

    TutorialOverlay overlay;
    Step step = Step.None;
    bool mobile;

    public static CallTutorial Begin(GameObject host)
    {
        var tutorial = host.AddComponent<CallTutorial>();
        tutorial.overlay = TutorialOverlay.Create(host.transform, "Call Tutorial HUD");
        return tutorial;
    }

    void Update()
    {
        var phone = PhoneUI.Instance;
        if (phone == null || overlay == null) return;
        Step now = PhoneUI.AwaitingHangUp ? Step.HangUp
                 : PhoneUI.OnCall ? Step.Talking
                 : PhoneUI.InCall ? Step.Ringing
                 : step == Step.None ? Step.None : Step.Over;
        if (now == Step.Over) { Destroy(this); return; }

        bool phoneUp = !GamePlayer.MenuOpen;
        overlay.SetShown(phoneUp && (now != Step.Ringing || (phone.IncomingBadge != null && phone.IncomingBadge.gameObject.activeInHierarchy)));
        if (now == step && mobile == GameInput.MobileControls) return;
        step = now;
        mobile = GameInput.MobileControls;
        overlay.ClearHints();
        switch (step)
        {
            case Step.Ringing:
                overlay.Prompt(mobile ? "TAP TO ANSWER THE CALL" : "PRESS  ENTER  TO ANSWER", "Mia is calling you");
                overlay.GlowOn(phone.IncomingBadge);
                if (!mobile) overlay.Key("ENTER", "ANSWER");
                break;
            case Step.Talking:
                overlay.Prompt("", "");
                break;
            case Step.HangUp:
                overlay.Prompt(mobile ? "TAP THE RED BUTTON TO END THE CALL" : "CLICK THE RED BUTTON TO END THE CALL", "Hang up when the talk is over");
                overlay.GlowOn(phone.EndCallRect);
                break;
            default:
                overlay.Prompt("", "");
                break;
        }
    }

    void OnDestroy()
    {
        if (overlay != null) Destroy(overlay.gameObject);
    }
}
