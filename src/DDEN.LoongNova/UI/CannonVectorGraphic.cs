using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DDEN.LoongNova
{
    public sealed class CannonVectorGraphic : MaskableGraphic
    {
        private readonly List<UIVertex> _vertices = new List<UIVertex>(2048);
        private readonly List<int> _indices = new List<int>(3072);
        private readonly List<Vector2> _ringBuffer = new List<Vector2>(32);

        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            if (_vertices.Count > 0) helper.AddUIVertexStream(_vertices, _indices);
        }

        internal void Clear()
        {
            _vertices.Clear();
            _indices.Clear();
        }

        internal void Finish() => SetVerticesDirty();

        internal static Color ToColor(Rgba c, float alphaScale = 1f)
            => new Color(c.R, c.G, c.B, c.A * alphaScale);

        internal void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col)
        {
            int i = _vertices.Count;
            if (i > 63996) return;
            AddVertex(a, col); AddVertex(b, col); AddVertex(c, col); AddVertex(d, col);
            _indices.Add(i); _indices.Add(i + 1); _indices.Add(i + 2);
            _indices.Add(i); _indices.Add(i + 2); _indices.Add(i + 3);
        }

        internal void Triangle(Vector2 a, Vector2 b, Vector2 c, Color col)
        {
            int i = _vertices.Count;
            if (i > 63996) return;
            AddVertex(a, col); AddVertex(b, col); AddVertex(c, col);
            _indices.Add(i); _indices.Add(i + 1); _indices.Add(i + 2);
        }

        internal void Rect(Vector2 center, float w, float h, Color col)
        {
            float hw = w * 0.5f, hh = h * 0.5f;
            Quad(
                new Vector2(center.x - hw, center.y - hh),
                new Vector2(center.x + hw, center.y - hh),
                new Vector2(center.x + hw, center.y + hh),
                new Vector2(center.x - hw, center.y + hh),
                col);
        }

        internal void RectOutline(Vector2 center, float w, float h, float thickness, Color col)
        {
            float hw = w * 0.5f, hh = h * 0.5f;
            var pts = new[]
            {
                new Vector2(center.x - hw, center.y - hh),
                new Vector2(center.x + hw, center.y - hh),
                new Vector2(center.x + hw, center.y + hh),
                new Vector2(center.x - hw, center.y + hh)
            };
            PolygonOutline(pts, thickness, col);
        }

        internal void Line(Vector2 a, Vector2 b, float width, Color col)
        {
            Vector2 v = b - a;
            if (v.sqrMagnitude < 0.0025f) return;
            Vector2 n = new Vector2(-v.y, v.x).normalized * (width * 0.5f);
            Quad(a + n, b + n, b - n, a - n, col);
        }

        internal void DashedLine(Vector2 a, Vector2 b, float width, Color col, float dashLen, float gapLen)
        {
            Vector2 v = b - a;
            float total = v.magnitude;
            if (total < 0.05f || dashLen <= 0f) return;
            Vector2 dir = v / total;
            float pos = 0f;
            while (pos < total)
            {
                float end = Mathf.Min(total, pos + dashLen);
                Line(a + dir * pos, a + dir * end, width, col);
                pos = end + gapLen;
            }
        }

        internal void Polyline(IReadOnlyList<Vector2> pts, float width, Color col, bool closed = false)
        {
            if (pts == null || pts.Count < 2) return;
            for (int i = 0; i < pts.Count - 1; i++) Line(pts[i], pts[i + 1], width, col);
            if (closed && pts.Count > 2) Line(pts[pts.Count - 1], pts[0], width, col);
        }

        internal void PolygonFill(IReadOnlyList<Vector2> convexOrFanPts, Color col)
        {
            if (convexOrFanPts == null || convexOrFanPts.Count < 3) return;
            Vector2 center = Vector2.zero;
            for (int i = 0; i < convexOrFanPts.Count; i++) center += convexOrFanPts[i];
            center /= convexOrFanPts.Count;
            for (int i = 0; i < convexOrFanPts.Count; i++)
            {
                int next = (i + 1) % convexOrFanPts.Count;
                Triangle(center, convexOrFanPts[i], convexOrFanPts[next], col);
            }
        }

        internal void PolygonOutline(IReadOnlyList<Vector2> pts, float width, Color col, bool dashed = false, float dash = 4f, float gap = 2.5f)
        {
            if (pts == null || pts.Count < 2) return;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % pts.Count];
                if (dashed) DashedLine(a, b, width, col, dash, gap);
                else Line(a, b, width, col);
            }
        }

        internal void ChamferPoints(Vector2 center, float w, float h, float cut, Vector2[] output)
        {
            float hw = w * 0.5f, hh = h * 0.5f;
            float c = Mathf.Min(cut, Mathf.Min(hw, hh));
            output[0] = new Vector2(center.x - hw + c, center.y - hh);
            output[1] = new Vector2(center.x + hw - c, center.y - hh);
            output[2] = new Vector2(center.x + hw, center.y - hh + c);
            output[3] = new Vector2(center.x + hw, center.y + hh - c);
            output[4] = new Vector2(center.x + hw - c, center.y + hh);
            output[5] = new Vector2(center.x - hw + c, center.y + hh);
            output[6] = new Vector2(center.x - hw, center.y + hh - c);
            output[7] = new Vector2(center.x - hw, center.y - hh + c);
        }

        internal void HexPoints(Vector2 center, float radius, Vector2[] output)
        {
            for (int i = 0; i < 6; i++)
            {
                float rad = (60f * i + 30f) * Mathf.Deg2Rad;
                output[i] = new Vector2(center.x + radius * Mathf.Cos(rad), center.y + radius * Mathf.Sin(rad));
            }
        }

        internal void CircleOutline(Vector2 center, float radius, float width, Color col, int segments = 16, bool dashed = false)
        {
            _ringBuffer.Clear();
            for (int i = 0; i < segments; i++)
            {
                float a = (Mathf.PI * 2f * i) / segments;
                _ringBuffer.Add(new Vector2(center.x + radius * Mathf.Cos(a), center.y + radius * Mathf.Sin(a)));
            }
            for (int i = 0; i < segments; i++)
            {
                if (dashed && (i & 1) == 1) continue;
                Line(_ringBuffer[i], _ringBuffer[(i + 1) % segments], width, col);
            }
        }

        internal void CircleFill(Vector2 center, float radius, Color col, int segments = 14)
        {
            _ringBuffer.Clear();
            for (int i = 0; i < segments; i++)
            {
                float a = (Mathf.PI * 2f * i) / segments;
                _ringBuffer.Add(new Vector2(center.x + radius * Mathf.Cos(a), center.y + radius * Mathf.Sin(a)));
            }
            PolygonFill(_ringBuffer, col);
        }

        internal void Arc(Vector2 center, float radius, float startDeg, float endDeg, float width, Color col, int steps = 16)
        {
            if (steps < 2 || Mathf.Abs(endDeg - startDeg) < 0.5f) return;
            float inner = radius - width * 0.5f;
            float outer = radius + width * 0.5f;
            Vector2 prevIn = PointOnCircle(center, inner, startDeg);
            Vector2 prevOut = PointOnCircle(center, outer, startDeg);
            for (int i = 1; i <= steps; i++)
            {
                float deg = Mathf.Lerp(startDeg, endDeg, (float)i / steps);
                Vector2 curIn = PointOnCircle(center, inner, deg);
                Vector2 curOut = PointOnCircle(center, outer, deg);
                Quad(prevIn, prevOut, curOut, curIn, col);
                prevIn = curIn;
                prevOut = curOut;
            }
        }

        internal void CartridgeSilhouette(Vector2 leftCenter, float w, float h, Color col, float alpha, bool dashed, bool filled)
        {
            float hh = h * 0.5f;
            float tip = w * 0.28f;
            var pts = new[]
            {
                new Vector2(leftCenter.x, leftCenter.y - hh),
                new Vector2(leftCenter.x + w - tip, leftCenter.y - hh),
                new Vector2(leftCenter.x + w, leftCenter.y),
                new Vector2(leftCenter.x + w - tip, leftCenter.y + hh),
                new Vector2(leftCenter.x, leftCenter.y + hh)
            };
            if (filled) PolygonFill(pts, new Color(col.r, col.g, col.b, alpha * 0.22f));
            PolygonOutline(pts, 1.4f, new Color(col.r, col.g, col.b, alpha), dashed, 3f, 2f);
        }

        internal void AmmoGlyph(CannonGlyphKind kind, Vector2 center, float s, Color col, float alpha = 1f)
        {
            Color stroke = new Color(col.r, col.g, col.b, col.a * alpha);
            Color fillTint = new Color(col.r, col.g, col.b, col.a * alpha * 0.24f);
            float lw = Mathf.Max(1.2f, s * 0.14f);

            switch (kind)
            {
                case CannonGlyphKind.Bio:
                    CircleOutline(center, s * 0.58f, lw, stroke, 16);
                    Line(center + new Vector2(-s * 0.90f, 0), center + new Vector2(-s * 0.30f, 0), lw, stroke);
                    Line(center + new Vector2(s * 0.30f, 0), center + new Vector2(s * 0.90f, 0), lw, stroke);
                    Line(center + new Vector2(0, -s * 0.90f), center + new Vector2(0, -s * 0.30f), lw, stroke);
                    Line(center + new Vector2(0, s * 0.30f), center + new Vector2(0, s * 0.90f), lw, stroke);
                    CircleFill(center, s * 0.18f, stroke, 10);
                    break;

                case CannonGlyphKind.Demolition:
                    Line(center + new Vector2(-s * 0.80f, 0), center + new Vector2(s * 0.90f, 0), lw * 1.2f, stroke);
                    Line(center + new Vector2(-s * 0.70f, 0), center + new Vector2(s * 0.72f, s * 0.58f), lw, stroke);
                    Line(center + new Vector2(-s * 0.70f, 0), center + new Vector2(s * 0.72f, -s * 0.58f), lw, stroke);
                    Triangle(
                        center + new Vector2(s * 0.95f, 0),
                        center + new Vector2(s * 0.42f, s * 0.26f),
                        center + new Vector2(s * 0.42f, -s * 0.26f),
                        stroke);
                    break;

                case CannonGlyphKind.Explosive:
                    var star = new[]
                    {
                        center + new Vector2(0, s * 0.90f),
                        center + new Vector2(s * 0.25f, s * 0.28f),
                        center + new Vector2(s * 0.88f, s * 0.35f),
                        center + new Vector2(s * 0.38f, -s * 0.12f),
                        center + new Vector2(s * 0.62f, -s * 0.82f),
                        center + new Vector2(0, -s * 0.42f),
                        center + new Vector2(-s * 0.62f, -s * 0.82f),
                        center + new Vector2(-s * 0.38f, -s * 0.12f),
                        center + new Vector2(-s * 0.88f, s * 0.35f),
                        center + new Vector2(-s * 0.25f, s * 0.28f)
                    };
                    PolygonOutline(star, lw, stroke);
                    CircleFill(center + new Vector2(0, -s * 0.04f), s * 0.20f, stroke, 10);
                    break;

                case CannonGlyphKind.Drill:
                    var drillPts = new[]
                    {
                        center + new Vector2(s * 0.90f, 0),
                        center + new Vector2(-s * 0.75f, s * 0.65f),
                        center + new Vector2(-s * 0.75f, -s * 0.65f)
                    };
                    PolygonFill(drillPts, fillTint);
                    PolygonOutline(drillPts, lw, stroke);
                    Line(center + new Vector2(-s * 0.44f, s * 0.48f), center + new Vector2(-s * 0.08f, -s * 0.40f), lw, stroke);
                    Line(center + new Vector2(0, s * 0.34f), center + new Vector2(s * 0.32f, -s * 0.24f), lw, stroke);
                    break;

                case CannonGlyphKind.Drain:
                    var drop = new[]
                    {
                        center + new Vector2(0, s * 0.85f),
                        center + new Vector2(s * 0.62f, -s * 0.10f),
                        center + new Vector2(s * 0.44f, -s * 0.64f),
                        center + new Vector2(0, -s * 0.82f),
                        center + new Vector2(-s * 0.44f, -s * 0.64f),
                        center + new Vector2(-s * 0.62f, -s * 0.10f)
                    };
                    PolygonFill(drop, fillTint);
                    PolygonOutline(drop, lw, stroke);
                    Line(center + new Vector2(-s * 0.32f, -s * 0.25f), center + new Vector2(s * 0.32f, -s * 0.25f), lw, stroke);
                    Polyline(new[]
                    {
                        center + new Vector2(-s * 0.24f, s * 0.06f),
                        center + new Vector2(0, -s * 0.18f),
                        center + new Vector2(s * 0.24f, s * 0.06f)
                    }, lw, stroke);
                    break;

                case CannonGlyphKind.Breach:
                    var bolt = new[]
                    {
                        center + new Vector2(s * 0.22f, s * 0.90f),
                        center + new Vector2(-s * 0.46f, -s * 0.04f),
                        center + new Vector2(s * 0.08f, -s * 0.04f),
                        center + new Vector2(-s * 0.22f, -s * 0.90f),
                        center + new Vector2(s * 0.48f, s * 0.08f),
                        center + new Vector2(-s * 0.06f, s * 0.08f)
                    };
                    PolygonFill(bolt, fillTint);
                    PolygonOutline(bolt, lw, stroke);
                    break;

                case CannonGlyphKind.Revival:
                    Rect(center, s * 0.48f, s * 1.56f, fillTint);
                    Rect(center, s * 1.56f, s * 0.48f, fillTint);
                    var cross = new[]
                    {
                        center + new Vector2(-s * 0.25f, s * 0.82f),
                        center + new Vector2(s * 0.25f, s * 0.82f),
                        center + new Vector2(s * 0.25f, s * 0.25f),
                        center + new Vector2(s * 0.82f, s * 0.25f),
                        center + new Vector2(s * 0.82f, -s * 0.25f),
                        center + new Vector2(s * 0.25f, -s * 0.25f),
                        center + new Vector2(s * 0.25f, -s * 0.82f),
                        center + new Vector2(-s * 0.25f, -s * 0.82f),
                        center + new Vector2(-s * 0.25f, -s * 0.25f),
                        center + new Vector2(-s * 0.82f, -s * 0.25f),
                        center + new Vector2(-s * 0.82f, s * 0.25f),
                        center + new Vector2(-s * 0.25f, s * 0.25f)
                    };
                    PolygonOutline(cross, lw, stroke);
                    break;

                case CannonGlyphKind.Spent:
                    var casing = new[]
                    {
                        center + new Vector2(-s * 0.62f, -s * 0.36f),
                        center + new Vector2(s * 0.62f, -s * 0.36f),
                        center + new Vector2(s * 0.62f, s * 0.36f),
                        center + new Vector2(-s * 0.62f, s * 0.36f)
                    };
                    PolygonOutline(casing, lw, stroke, true, Mathf.Max(2f, s * 0.25f), Mathf.Max(1.5f, s * 0.18f));
                    Color amber = new Color(0.98f, 0.75f, 0.14f, col.a * alpha);
                    Line(center + new Vector2(-s * 0.45f, s * 0.64f), center + new Vector2(s * 0.45f, s * 0.64f), lw, amber);
                    Polyline(new[]
                    {
                        center + new Vector2(s * 0.20f, s * 0.84f),
                        center + new Vector2(s * 0.50f, s * 0.64f),
                        center + new Vector2(s * 0.20f, s * 0.44f)
                    }, lw, amber);
                    break;

                case CannonGlyphKind.Empty:
                    DashedLine(center + new Vector2(-s * 0.48f, 0), center + new Vector2(s * 0.48f, 0), lw, stroke, Mathf.Max(2f, s * 0.22f), Mathf.Max(1.5f, s * 0.18f));
                    break;
            }
        }

        internal static Vector2 PointOnCircle(Vector2 center, float radius, float deg)
        {
            float rad = deg * Mathf.Deg2Rad;
            return new Vector2(center.x + radius * Mathf.Cos(rad), center.y + radius * Mathf.Sin(rad));
        }

        private void AddVertex(Vector2 point, Color col)
        {
            var vertex = UIVertex.simpleVert;
            vertex.position = point;
            vertex.color = col;
            _vertices.Add(vertex);
        }
    }
}
