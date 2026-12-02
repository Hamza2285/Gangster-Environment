using UnityEngine;

// Picks the minimap's shape for the game: round, square or a wide rectangle with blurred edges. Lives on the "Minimap Manager" object at the top of the
// hierarchy. Runs before GameMapUI builds the minimap; changing it while playing switches the shape at once.
[DefaultExecutionOrder(-500)]
[DisallowMultipleComponent]
public class MinimapManager : MonoBehaviour
{
    [Tooltip("Which minimap the game uses.")]
    public GameMapUI.MinimapShape shape = GameMapUI.MinimapShape.Rectangle;
    [SerializeField] GameMapUI map;

    // The player's choice on the menu's Navigation Experience screen (PlayerPrefs "MinimapShape": "Square" or "Circle").
    void Awake()
    {
        shape = FromSavedChoice();
        Apply();
    }

    /// <summary>
    /// The minimap for the menu's saved choice, on PC and phones alike: Circle is the round one; the other choice (and no
    /// choice yet) is the wide rectangle with blurred edges.
    /// </summary>
    public static GameMapUI.MinimapShape FromSavedChoice() =>
        OpenworldCrime.UI.Menu.NavigationScreen.SavedShape == OpenworldCrime.UI.Menu.NavigationScreen.Circle
            ? GameMapUI.MinimapShape.Circle : GameMapUI.MinimapShape.Rectangle;

    void OnValidate() => Apply();

    void Apply()
    {
        if (map == null) map = FindFirstObjectByType<GameMapUI>(FindObjectsInactive.Include);
        if (map == null) return;
        if (Application.isPlaying) map.SetMinimapShape(shape);
        else map.minimapShape = shape;
    }
}
