using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI.Menu
{
    /// <summary>
    /// A picture cut to a convex window shape (the slanted window of the splash panel), without a mask or extra draw calls.
    /// The picture always covers the window's bounds without stretching; <see cref="SetView"/> zooms into it by moving the
    /// texture coordinates, so the window itself stays still and the motion is smooth below one pixel.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class WindowPicture : MaskableGraphic
    {
        private Texture picture;
        private Vector2[] shape = new Vector2[0]; // corners in local space, in order round the window
        private Rect bounds;
        private float zoom = 1f;
        private Vector2 focus = new Vector2(0.5f, 0.5f);

        public override Texture mainTexture => picture != null ? picture : s_WhiteTexture;

        public void SetShape(Vector2[] corners)
        {
            shape = corners;
            Vector2 min = corners[0], max = corners[0];
            foreach (Vector2 c in corners) { min = Vector2.Min(min, c); max = Vector2.Max(max, c); }
            bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            SetVerticesDirty();
        }

        public void SetPicture(Texture texture)
        {
            picture = texture;
            SetAllDirty();
        }

        /// <summary>zoom 1 = the picture just covers the window; focus = the point (0-1) it closes in on.</summary>
        public void SetView(float newZoom, Vector2 newFocus)
        {
            zoom = Mathf.Max(1f, newZoom);
            focus = newFocus;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (picture == null || shape.Length < 3 || bounds.height <= 0f) return;
            // The part of the picture seen through the bounds: covers it, then shrinks round the focus as it zooms.
            float windowAspect = bounds.width / bounds.height;
            float pictureAspect = (float)picture.width / picture.height;
            Vector2 seen = pictureAspect > windowAspect ? new Vector2(windowAspect / pictureAspect, 1f) : new Vector2(1f, pictureAspect / windowAspect);
            seen /= zoom;
            Vector2 low = new Vector2((1f - seen.x) * focus.x, (1f - seen.y) * focus.y);
            Color32 tint = color;
            foreach (Vector2 c in shape)
            {
                var at = new Vector2((c.x - bounds.xMin) / bounds.width, (c.y - bounds.yMin) / bounds.height);
                vh.AddVert(c, tint, low + Vector2.Scale(at, seen));
            }
            for (int i = 1; i < shape.Length - 1; i++) vh.AddTriangle(0, i, i + 1);
        }
    }
}
