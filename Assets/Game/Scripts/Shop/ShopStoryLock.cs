using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Keeps the clothing stores, the car showroom, the petrol station garages and the night club shut until the story opens them (the
// gun shops have their own lock, GunShopStoryLock, opened by Chapter 3). Chapter 3's ride with Mia opens the clothing stores, her
// ride to the club before Chapter 6 the club, Chapter 5 the showroom and the garages. While shut a door cannot be used, has no map icon and no yellow marker.
// Added at run time to every such door of each scene that loads; a mission opens a kind of shop with Unlock(kind),
// which is saved. Testing: Tools > OpenworldCrime > Story > Unlock All Shops.
[DisallowMultipleComponent]
public class ShopStoryLock : MonoBehaviour
{
    public enum Kind { Clothing, Showroom, Garage, Club }

    /// <summary>The night club's street door is a ShopEntrance into this scene.</summary>
    public const string ClubScene = "Club_Interior";

    static readonly string[] DoorVisuals = { "Marker Column", "Marker Ring", "Entry Marker", "Wanted Notice", "Visual" };

    public static event System.Action OnUnlocked;

    static string Key(Kind kind) => "Story.ShopUnlocked." + kind;

    public static bool IsOpen(Kind kind) => PlayerPrefs.GetInt(Key(kind), 0) == 1;

    public static void Unlock(Kind kind)
    {
        if (IsOpen(kind)) return;
        PlayerPrefs.SetInt(Key(kind), 1);
        PlayerPrefs.Save();
        OnUnlocked?.Invoke();
    }

    /// <summary>Shut again until the story opens it (testing).</summary>
    public static void Lock(Kind kind)
    {
        if (!IsOpen(kind)) return;
        PlayerPrefs.DeleteKey(Key(kind));
        PlayerPrefs.Save();
        OnUnlocked?.Invoke();
    }

    public static void LockAll()
    {
        foreach (Kind kind in System.Enum.GetValues(typeof(Kind))) PlayerPrefs.DeleteKey(Key(kind));
        PlayerPrefs.Save();
        OnUnlocked?.Invoke();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Bootstrap()
    {
        OnUnlocked = null;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (var door in root.GetComponentsInChildren<ClothingStoreEntrance>(true)) Add(door, Kind.Clothing);
            foreach (var door in root.GetComponentsInChildren<ShowroomEntrance>(true)) Add(door, Kind.Showroom);
            foreach (var garage in root.GetComponentsInChildren<GarageRepairShop>(true)) Add(garage, Kind.Garage);
            foreach (var door in root.GetComponentsInChildren<OpenworldCrime.Interiors.ShopEntrance>(true))
                if (door.InteriorSceneName == ClubScene) Add(door, Kind.Club);
        }
    }

    static void Add(Behaviour door, Kind kind)
    {
        if (door.GetComponent<ShopStoryLock>() != null) return;
        var lockPart = door.gameObject.AddComponent<ShopStoryLock>();
        lockPart.kind = kind;
        lockPart.Apply();
    }

    Kind kind;
    // How the scene had each part before the lock first touched it (a part that was off stays off when opened).
    readonly Dictionary<GameObject, bool> visualsWereOn = new Dictionary<GameObject, bool>();
    readonly Dictionary<Behaviour, bool> iconsWereOn = new Dictionary<Behaviour, bool>();

    void OnEnable() { OnUnlocked += Apply; }
    void OnDisable() { OnUnlocked -= Apply; }
    // Again once the scene's start-up steps have run (the wanted notice child is added when the scene loads).
    void Start() => Apply();

    void Apply()
    {
        bool open = IsOpen(kind);
        var mapIcon = GetComponentInChildren<MapIcon>(true);   // (a garage has its icon on a child)
        SetIcon(mapIcon, open);
        if (mapIcon != null) mapIcon.storyUnlocked = open;
        SetIcon(GetComponent<OpenworldCrime.UI.MapBlip>(), open);
        if (kind == Kind.Club)
        {
            // The club's door has no story check of its own: shut, it is switched off. Its blip is on a child.
            SetIcon(GetComponent<OpenworldCrime.Interiors.ShopEntrance>(), open);
            foreach (var blip in GetComponentsInChildren<OpenworldCrime.UI.MapBlip>(true)) SetIcon(blip, open);
        }
        foreach (string child in DoorVisuals)
        {
            Transform t = transform.Find(child);
            if (t == null) continue;
            GameObject visual = t.gameObject;
            if (!visualsWereOn.TryGetValue(visual, out bool wasOn)) { wasOn = visual.activeSelf; visualsWereOn[visual] = wasOn; }
            bool on = open && wasOn;
            if (visual.activeSelf != on) visual.SetActive(on);
        }
    }

    void SetIcon(Behaviour icon, bool open)
    {
        if (icon == null) return;
        if (!iconsWereOn.TryGetValue(icon, out bool wasOn)) { wasOn = icon.enabled; iconsWereOn[icon] = wasOn; }
        bool on = open && wasOn;
        if (icon.enabled != on) icon.enabled = on;
    }
}
