using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CardCards.Battle
{
    /// <summary>Maps an ordinary uGUI graphic onto a page quadrilateral without changing its UVs.</summary>
    [DisallowMultipleComponent]
    public sealed class BookPageMeshEffect : BaseMeshEffect
    {
        private Vector2 topLeft;
        private Vector2 topRight;
        private Vector2 bottomLeft;
        private Vector2 bottomRight;
        private bool configured;
        private readonly List<UIVertex> input = new List<UIVertex>();

        public void SetCorners(Vector2 tl, Vector2 tr, Vector2 bl, Vector2 br)
        {
            if (configured && topLeft == tl && topRight == tr && bottomLeft == bl && bottomRight == br) return;
            topLeft = tl;
            topRight = tr;
            bottomLeft = bl;
            bottomRight = br;
            configured = true;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive() || !configured || vertices.currentVertCount == 0) return;
            Rect rect = graphic.rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f) return;
            input.Clear();
            vertices.GetUIVertexStream(input);
            vertices.Clear();
            // Extra triangles keep texture sampling smooth across a perspective page.
            const int divisions = 4;
            for (int triangle = 0; triangle < input.Count; triangle += 3)
            {
                UIVertex a = input[triangle];
                UIVertex b = input[triangle + 1];
                UIVertex c = input[triangle + 2];
                for (int row = 0; row < divisions; row++)
                    for (int column = 0; column < divisions - row; column++)
                    {
                        UIVertex p = Interpolate(a, b, c, row / (float)divisions, column / (float)divisions);
                        UIVertex q = Interpolate(a, b, c, (row + 1f) / divisions, column / (float)divisions);
                        UIVertex r = Interpolate(a, b, c, row / (float)divisions, (column + 1f) / divisions);
                        AddTriangle(vertices, p, q, r, rect);
                        if (column + row < divisions - 1)
                        {
                            UIVertex s = Interpolate(a, b, c, (row + 1f) / divisions, (column + 1f) / divisions);
                            AddTriangle(vertices, q, s, r, rect);
                        }
                    }
            }
        }

        private void AddTriangle(VertexHelper target, UIVertex a, UIVertex b, UIVertex c, Rect rect)
        {
            int start = target.currentVertCount;
            target.AddVert(Warp(a, rect));
            target.AddVert(Warp(b, rect));
            target.AddVert(Warp(c, rect));
            target.AddTriangle(start, start + 1, start + 2);
        }

        private UIVertex Warp(UIVertex vertex, Rect rect)
        {
            float u = (vertex.position.x - rect.xMin) / rect.width;
            float v = (rect.yMax - vertex.position.y) / rect.height;
            Vector2 point = Project(topLeft, topRight, bottomLeft, bottomRight, u, v);
            vertex.position = new Vector3(point.x, point.y, vertex.position.z);
            return vertex;
        }

        private static UIVertex Interpolate(UIVertex a, UIVertex b, UIVertex c, float u, float v)
        {
            float t = 1f - u - v;
            var vertex = a;
            vertex.position = a.position * t + b.position * u + c.position * v;
            vertex.color = (Color)a.color * t + (Color)b.color * u + (Color)c.color * v;
            vertex.uv0 = a.uv0 * t + b.uv0 * u + c.uv0 * v;
            vertex.uv1 = a.uv1 * t + b.uv1 * u + c.uv1 * v;
            vertex.uv2 = a.uv2 * t + b.uv2 * u + c.uv2 * v;
            vertex.uv3 = a.uv3 * t + b.uv3 * u + c.uv3 * v;
            return vertex;
        }

        public static Vector2 Project(Vector2 tl, Vector2 tr, Vector2 bl, Vector2 br, float u, float v)
        {
            Coefficients(tl, tr, bl, br, out Vector2 a, out Vector2 b, out Vector2 c, out Vector2 perspective);
            float divisor = perspective.x * u + perspective.y * v + 1f;
            return (a * u + b * v + c) / divisor;
        }

        public static bool TryUnproject(Vector2 tl, Vector2 tr, Vector2 bl, Vector2 br, Vector2 point, out Vector2 uv)
        {
            Coefficients(tl, tr, bl, br, out Vector2 a, out Vector2 b, out Vector2 c, out Vector2 perspective);
            Vector2 first = a - point * perspective.x;
            Vector2 second = b - point * perspective.y;
            Vector2 target = point - c;
            float determinant = first.x * second.y - second.x * first.y;
            if (Mathf.Abs(determinant) < 0.00001f) { uv = Vector2.zero; return false; }
            uv = new Vector2((target.x * second.y - second.x * target.y) / determinant,
                (first.x * target.y - target.x * first.y) / determinant);
            return true;
        }

        private static void Coefficients(Vector2 tl, Vector2 tr, Vector2 bl, Vector2 br,
            out Vector2 a, out Vector2 b, out Vector2 c, out Vector2 perspective)
        {
            Vector2 first = tr - br;
            Vector2 second = bl - br;
            Vector2 difference = tl - tr + br - bl;
            float determinant = first.x * second.y - second.x * first.y;
            perspective = Mathf.Abs(determinant) < 0.00001f ? Vector2.zero : new Vector2(
                (difference.x * second.y - second.x * difference.y) / determinant,
                (first.x * difference.y - difference.x * first.y) / determinant);
            a = tr - tl + tr * perspective.x;
            b = bl - tl + bl * perspective.y;
            c = tl;
        }
    }
}
