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

        internal static void ApplyClickThrough(GameObject go)
        {
            if (go == null) return;
            go.layer = 0;
            var group = go.GetComponent<CanvasGroup>() ?? go.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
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

        internal void PieSector(Vector2 center, float radius, float startDeg, float endDeg, Color col, int steps = 10)
        {
            if (steps < 2 || Mathf.Abs(endDeg - startDeg) < 0.5f) return;
            Vector2 prev = PointOnCircle(center, radius, startDeg);
            for (int i = 1; i <= steps; i++)
            {
                float deg = Mathf.Lerp(startDeg, endDeg, (float)i / steps);
                Vector2 cur = PointOnCircle(center, radius, deg);
                Triangle(center, prev, cur, col);
                prev = cur;
            }
        }

        internal void DrawRadarSweepIcon(Vector2 center, float radius, Color col, bool active, float time)
        {
            CircleOutline(center, radius, 1.15f, col, 18, dashed: !active);
            CircleOutline(center, radius * 0.50f, 0.85f, new Color(col.r, col.g, col.b, col.a * 0.45f), 14);
            if (active)
            {
                float angle = -((time / 1.6f) * 360f) % 360f;
                Vector2 tip = PointOnCircle(center, radius, angle);
                PieSector(center, radius, angle, angle + 55f, new Color(col.r, col.g, col.b, col.a * 0.28f), 10);
                Line(center, tip, 1.25f, col);
                float blink = 0.40f + 0.60f * Mathf.Abs(Mathf.Sin(time * 2.5f));
                Vector2 echo = PointOnCircle(center, radius * 0.66f, 155f);
                CircleFill(echo, 1.15f, new Color(0.29f, 0.87f, 0.50f, col.a * blink), 8);
            }
            CircleFill(center, 1.15f, col, 8);
        }

        internal void DrawScanBracketIcon(Vector2 center, float halfSize, Color col, bool active, float time)
        {
            float arm = halfSize * 0.44f;
            float lw = 1.2f;
            Line(center + new Vector2(-halfSize + arm, halfSize), center + new Vector2(-halfSize, halfSize), lw, col);
            Line(center + new Vector2(-halfSize, halfSize), center + new Vector2(-halfSize, halfSize - arm), lw, col);
            Line(center + new Vector2(halfSize - arm, halfSize), center + new Vector2(halfSize, halfSize), lw, col);
            Line(center + new Vector2(halfSize, halfSize), center + new Vector2(halfSize, halfSize - arm), lw, col);
            Line(center + new Vector2(-halfSize + arm, -halfSize), center + new Vector2(-halfSize, -halfSize), lw, col);
            Line(center + new Vector2(-halfSize, -halfSize), center + new Vector2(-halfSize, -halfSize + arm), lw, col);
            Line(center + new Vector2(halfSize - arm, -halfSize), center + new Vector2(halfSize, -halfSize), lw, col);
            Line(center + new Vector2(halfSize, -halfSize), center + new Vector2(halfSize, -halfSize + arm), lw, col);

            if (active)
            {
                float sy = center.y + Mathf.Sin(time * 2.4f) * halfSize * 0.72f;
                float span = (halfSize - 1.3f) * 2f;
                Rect(new Vector2(center.x, sy), span, 2.2f, new Color(col.r, col.g, col.b, col.a * 0.22f));
                Line(new Vector2(center.x - halfSize + 1.1f, sy), new Vector2(center.x + halfSize - 1.1f, sy), 1.2f, col);
            }
            else
            {
                DashedLine(center + new Vector2(-halfSize * 0.45f, 0f), center + new Vector2(halfSize * 0.45f, 0f), 1.0f, col, 1.8f, 1.4f);
            }
        }

        internal void DrawCardChipGlyph(Vector2 center, float scale, Color col, bool loaded)
        {
            var outer = new Vector2[8];
            ChamferPoints(center, 20f * scale, 14f * scale, 2.5f * scale, outer);
            if (loaded) PolygonFill(outer, new Color(col.r, col.g, col.b, col.a * 0.16f));
            PolygonOutline(outer, 1.15f, col, dashed: !loaded, dash: 2.6f, gap: 1.8f);
            RectOutline(center, 10f * scale, 6.5f * scale, 0.95f, col);
            Line(center + new Vector2(-8f * scale, 0f), center + new Vector2(-5f * scale, 0f), 1f, col);
            Line(center + new Vector2(5f * scale, 0f), center + new Vector2(8f * scale, 0f), 1f, col);
        }

        internal void DrawShieldGlyph(Vector2 center, float radius, Color col, bool guardAura)
        {
            var shield = new[]
            {
                center + new Vector2(0f, radius),
                center + new Vector2(radius * 0.85f, radius * 0.36f),
                center + new Vector2(radius * 0.66f, -radius * 0.56f),
                center + new Vector2(0f, -radius),
                center + new Vector2(-radius * 0.66f, -radius * 0.56f),
                center + new Vector2(-radius * 0.85f, radius * 0.36f)
            };
            PolygonFill(shield, new Color(col.r, col.g, col.b, col.a * 0.22f));
            PolygonOutline(shield, 1.2f, col);
            if (guardAura)
            {
                CircleOutline(center, radius * 1.42f, 0.95f, new Color(0.22f, 0.74f, 0.97f, col.a * 0.9f), 16, dashed: true);
            }
        }

        internal void DrawBeltWingGlyph(Vector2 center, float scale, Color col, bool flying)
        {
            float lw = 1.25f;
            Polyline(new[]
            {
                center + new Vector2(-7.8f * scale, 4.4f * scale),
                center + new Vector2(-2.1f * scale, 0f),
                center + new Vector2(-7.0f * scale, -5.0f * scale)
            }, lw, col);
            Polyline(new[]
            {
                center + new Vector2(7.8f * scale, 4.4f * scale),
                center + new Vector2(2.1f * scale, 0f),
                center + new Vector2(7.0f * scale, -5.0f * scale)
            }, lw, col);
            Rect(center, 3.6f * scale, 5.4f * scale, col);
            if (flying)
            {
                Color lift = new Color(0.29f, 0.87f, 0.50f, col.a);
                Polyline(new[]
                {
                    center + new Vector2(-3.5f * scale, 7.6f * scale),
                    center + new Vector2(0f, 10.6f * scale),
                    center + new Vector2(3.5f * scale, 7.6f * scale)
                }, 1.3f, lift);
            }
        }

        internal void DrawExoFrameGlyph(Vector2 center, float scale, Color col)
        {
            float lw = 1.3f;
            Line(center + new Vector2(0f, -7.2f * scale), center + new Vector2(0f, 7.4f * scale), lw * 1.15f, col);
            Polyline(new[]
            {
                center + new Vector2(-6.5f * scale, 4.2f * scale),
                center + new Vector2(0f, 1.2f * scale),
                center + new Vector2(6.5f * scale, 4.2f * scale)
            }, lw, col);
            Polyline(new[]
            {
                center + new Vector2(-5.8f * scale, -2.8f * scale),
                center + new Vector2(0f, -5.0f * scale),
                center + new Vector2(5.8f * scale, -2.8f * scale)
            }, lw, col);
        }

        internal void DrawIconRingBadge(
            Vector2 center,
            float size,
            int iconKind,
            float energyFraction,
            bool cardLoaded,
            bool activeHighlight,
            float durabilityOrNeg,
            float pulse,
            Vector2[] chamferScratch)
        {
            Rgba baseRgba = CannonHudRules.BatteryColor(energyFraction, cardLoaded);
            Color col = iconKind == 2 && activeHighlight && cardLoaded
                ? new Color(0.98f, 0.75f, 0.14f, pulse)
                : ToColor(baseRgba, pulse);
            Color frameCol = activeHighlight && cardLoaded
                ? col
                : new Color(0.15f, 0.21f, 0.29f, 0.90f);

            ChamferPoints(center, size, size, 7f, chamferScratch);
            PolygonFill(chamferScratch, new Color(0.031f, 0.051f, 0.078f, 0.93f));
            PolygonOutline(chamferScratch, activeHighlight && cardLoaded ? 1.4f : 1.0f, frameCol, dashed: !cardLoaded, dash: 3.5f, gap: 2.5f);

            // 270-degree perimeter arc with bottom gap (225 deg CW to -45 deg in Unity Y-up angles)
            float arcRadius = size * 0.37f;
            Arc(center, arcRadius, 225f, -45f, 3.0f, new Color(0.095f, 0.135f, 0.195f, 0.9f), 20);
            float clamped = Mathf.Clamp01(energyFraction);
            if (cardLoaded && clamped > 0.01f)
            {
                Arc(center, arcRadius, 225f, 225f - 270f * clamped, 3.0f, col, 20);
            }

            if (iconKind == 0) DrawBeltWingGlyph(center, 0.92f, col, activeHighlight && cardLoaded);
            else if (iconKind == 1) DrawExoFrameGlyph(center, 0.92f, col);
            else if (iconKind == 3) DrawDroneGlyph(center, 0.92f, col, activeHighlight && cardLoaded);
            else DrawShieldGlyph(center, 7.2f, col, activeHighlight && cardLoaded);

            if (durabilityOrNeg >= 0f && durabilityOrNeg <= 0.25f)
            {
                CircleFill(center + new Vector2(0f, -arcRadius - 0.5f), 2.3f, new Color(0.94f, 0.27f, 0.27f, pulse), 8);
            }
        }

        internal void DrawDroneGlyph(Vector2 center, float scale, Color col, bool active)
        {
            float arm = 5.4f * scale;
            float rotor = 2.0f * scale;
            Line(center + new Vector2(-arm, -arm), center + new Vector2(arm, arm), 1.4f * scale, col);
            Line(center + new Vector2(-arm, arm), center + new Vector2(arm, -arm), 1.4f * scale, col);
            CircleFill(center + new Vector2(-arm, arm), rotor, col, 8);
            CircleFill(center + new Vector2(arm, arm), rotor, col, 8);
            CircleFill(center + new Vector2(-arm, -arm), rotor, col, 8);
            CircleFill(center + new Vector2(arm, -arm), rotor, col, 8);
            if (active)
                CircleFill(center, 2.6f * scale, col, 8);
            else
                CircleOutline(center, 2.6f * scale, 1.2f * scale, col, 8);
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
