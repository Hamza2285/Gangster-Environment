using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.Shop
{
    /// <summary>Slants a UI graphic (menu tabs) and tints it from left to right (the selected row).</summary>
    [DisallowMultipleComponent]
    public class UiQuadStyle : BaseMeshEffect
    {
        private float slant;
        private Color left = Color.white, right = Color.white;

        /// <param name="slantPixels">How far the top edge is moved right of the bottom edge.</param>
        public void Set(float slantPixels, Color leftTint, Color rightTint)
        {
            slant = slantPixels;
            left = leftTint;
            right = rightTint;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive()) return;
            Rect rect = graphic.rectTransform.rect;
            var vertex = new UIVertex();
            for (int i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                float x = Mathf.InverseLerp(rect.xMin, rect.xMax, vertex.position.x);
                float y = Mathf.InverseLerp(rect.yMin, rect.yMax, vertex.position.y);
                vertex.color = (Color)vertex.color * Color.Lerp(left, right, x);
                vertex.position.x += (y - 0.5f) * slant;
                mesh.SetUIVertex(vertex, i);
            }
        }
    }
}
