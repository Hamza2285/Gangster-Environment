using System.Collections.Generic;
using UnityEngine;

// A place shown on the minimap and the full map with its own icon, like a shop.
public class MapIcon : MonoBehaviour
{
    public static readonly List<MapIcon> All = new List<MapIcon>();

    public Sprite icon;
    public string label;
    public Color tint = Color.white;
    public float size = 30f;
    [Tooltip("On the minimap, only shown within this distance of the player. 0 = whenever it fits on the minimap.")]
    public float minimapRange;
    // Shown even while the map hides places (GameMapUI.ShowPlaceIcons off): the story has opened this place.
    [System.NonSerialized] public bool storyUnlocked;

    /// <summary>On the maps now: all places are shown, or the story has opened this one.</summary>
    public bool Shown => GameMapUI.ShowPlaceIcons || storyUnlocked;

    void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    void OnDisable()
    {
        All.Remove(this);
    }
}
