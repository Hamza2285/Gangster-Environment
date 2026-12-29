using System;
using UnityEngine;

namespace OpenworldCrime.UI.Menu
{
    /// <summary>
    /// What the splash / loading panel shows (configuration only): the panel artwork and the pictures with their one-liners.
    /// Lives at Resources/UI/SplashPanelSet so every loading screen finds it without a scene reference.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/UI/Splash Panel Set", fileName = "SplashPanelSet")]
    public class SplashPanelSet : ScriptableObject
    {
        public const string ResourcePath = "UI/SplashPanelSet";

        [Serializable]
        public class Slide
        {
            public Texture2D picture;
            [Tooltip("Short name on the panel's coloured tab.")]
            public string title;
            [Tooltip("One-line tip / feature shown on the right side while this picture is up.")]
            [TextArea(1, 3)] public string line;
            [Tooltip("The point of the picture the zoom closes in on (0-1, from the bottom left).")]
            public Vector2 focus = new Vector2(0.5f, 0.5f);
        }

        [Tooltip("The panel, with a see-through window for the picture.")]
        public Sprite panel;
        public Font font;
        public Slide[] slides = new Slide[0];

        public bool IsValid => panel != null && font != null && slides != null && slides.Length > 0;
    }
}
