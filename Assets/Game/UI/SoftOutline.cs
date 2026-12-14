using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>Draws an even outline by repeating the graphic in a circle around itself.</summary>
    [DisallowMultipleComponent]
    public sealed class SoftOutline : BaseMeshEffect
    {
        const int Copies = 12;

        static readonly List<UIVertex> Source = new List<UIVertex>();
        static readonly List<UIVertex> Result = new List<UIVertex>();

        public Color OutlineColor = Color.black;
        public float Thickness = 2f;

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount == 0)
            {
                return;
            }

            Source.Clear();
            Result.Clear();
            mesh.GetUIVertexStream(Source);
            Color32 outline = OutlineColor;
            for (int copy = 0; copy < Copies; copy++)
            {
                float angle = copy * Mathf.PI * 2f / Copies;
                var offset = new Vector3(Mathf.Cos(angle) * Thickness, Mathf.Sin(angle) * Thickness, 0f);
                foreach (UIVertex vertex in Source)
                {
                    UIVertex moved = vertex;
                    moved.position += offset;
                    outline.a = (byte)(OutlineColor.a * vertex.color.a);
                    moved.color = outline;
                    Result.Add(moved);
                }
            }

            Result.AddRange(Source);
            mesh.Clear();
            mesh.AddUIVertexTriangleStream(Result);
        }
    }
}
