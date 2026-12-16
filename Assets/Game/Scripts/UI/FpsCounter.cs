using UnityEngine;
using UnityEngine.UI;

// Live frames per second in green, bottom right corner of the screen, over everything (menus, loading, cutscenes).
// Makes itself when the game starts and stays across scenes; it takes no touches. The number is the average over the
// last half second, so it reads steady instead of flickering every frame.
public class FpsCounter : MonoBehaviour
{
    const float Interval = 0.5f;

    Text label;
    int frames;
    float elapsed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<FpsCounter>() != null) return;
        var go = new GameObject("FPS Counter");
        DontDestroyOnLoad(go);
        go.AddComponent<FpsCounter>();
    }

    void Awake()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var text = new GameObject("FPS", typeof(RectTransform));
        text.transform.SetParent(transform, false);
        var rect = (RectTransform)text.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = new Vector2(-12f, 6f);
        rect.sizeDelta = new Vector2(200f, 40f);
        label = text.AddComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 26;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.LowerRight;
        label.color = new Color(0.2f, 1f, 0.3f, 1f);
        label.raycastTarget = false;
        label.text = "FPS --";
        var shadow = text.AddComponent<Outline>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(1.5f, -1.5f);
    }

    void Update()
    {
        frames++;
        elapsed += Time.unscaledDeltaTime;
        if (elapsed < Interval) return;
        label.text = "FPS " + Mathf.RoundToInt(frames / elapsed);
        frames = 0;
        elapsed = 0f;
    }
}
