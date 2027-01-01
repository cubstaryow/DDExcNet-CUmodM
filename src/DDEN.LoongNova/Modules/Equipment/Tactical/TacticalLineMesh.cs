using System.Collections.Generic;
using UnityEngine;

namespace DDEN.LoongNova
{
    // Screen-space quads avoid world bloom, color grading and one-pixel hardware lines.
    internal sealed class TacticalLineMesh
    {
        private struct Segment { internal Vector2 A, B, Inward; internal Color Color; }

        private List<Segment> _front = new List<Segment>(2048), _back = new List<Segment>(2048);
        private readonly List<Segment> _projected = new List<Segment>(2048);
        private readonly TacticalCanvasSurface _surface;
        private readonly float _width, _shadowPad;
        private readonly Color _shadowColor;
        private bool _shown;
        private int _version, _drawnVersion = -1;
        private Vector2 _lastOrigin, _lastUx, _lastUy;
        private int _lastWidth, _lastHeight;

        internal TacticalLineMesh(string name, int order, Transform owner)
        {
            bool hazard = order >= 96;
            _width = hazard ? 2.2f : 2.0f;
            _shadowPad = hazard ? 2.0f : 1.8f;
            _shadowColor = hazard ? new Color(0.01f, 0.02f, 0.03f, 0.85f) : new Color(0.01f, 0.02f, 0.03f, 0.78f);
            _surface = new TacticalCanvasSurface(name);
        }

        internal void Begin() => _back.Clear();

        internal void Line(Vector2 a, Vector2 b, Color color) => Line(a, b, color, Vector2.zero);

        internal void Line(Vector2 a, Vector2 b, Color color, Vector2 inward)
        {
            if (_back.Count < 5000) _back.Add(new Segment { A = a, B = b, Inward = inward, Color = color });
        }

        internal void Box(Bounds bounds, Color color)
        {
            Vector2 a = bounds.min, b = bounds.max;
            Line(a, new Vector2(b.x, a.y), color);
            Line(new Vector2(b.x, a.y), b, color);
            Line(b, new Vector2(a.x, b.y), color);
            Line(new Vector2(a.x, b.y), a, color);
        }

        internal void BracketBox(Bounds bounds, Color color)
        {
            Vector2 min = bounds.min, max = bounds.max;
            float w = max.x - min.x, h = max.y - min.y;
            float leg = Mathf.Clamp(Mathf.Min(w, h) * 0.28f, 0.22f, 0.9f);
            leg = Mathf.Min(leg, w * 0.45f, h * 0.45f);
            if (leg <= 0.001f) return;

            Line(min, new Vector2(min.x + leg, min.y), color);
            Line(min, new Vector2(min.x, min.y + leg), color);

            Line(new Vector2(max.x, min.y), new Vector2(max.x - leg, min.y), color);
            Line(new Vector2(max.x, min.y), new Vector2(max.x, min.y + leg), color);

            Line(new Vector2(min.x, max.y), new Vector2(min.x + leg, max.y), color);
            Line(new Vector2(min.x, max.y), new Vector2(min.x, max.y - leg), color);

            Line(max, new Vector2(max.x - leg, max.y), color);
            Line(max, new Vector2(max.x, max.y - leg), color);
        }

        internal void Commit()
        {
            var previous = _front;
            _front = _back;
            _back = previous;
            _version++;
        }

        internal void Show(bool show)
        {
            _shown = show;
            _surface.Show(show);
        }

        internal void Draw(Camera camera)
        {
            if (!_shown || camera == null) return;
            Vector3 o3 = camera.WorldToScreenPoint(Vector3.zero);
            if (o3.z <= 0f) return;
            Vector3 x3 = camera.WorldToScreenPoint(Vector3.right);
            Vector3 y3 = camera.WorldToScreenPoint(Vector3.up);
            float screenH = Screen.height;
            Vector2 origin = new Vector2(o3.x, screenH - o3.y);
            Vector2 ux = new Vector2(x3.x - o3.x, (screenH - x3.y) - origin.y);
            Vector2 uy = new Vector2(y3.x - o3.x, (screenH - y3.y) - origin.y);

            if (_drawnVersion == _version
                && _lastWidth == Screen.width && _lastHeight == Screen.height
                && (origin - _lastOrigin).sqrMagnitude < 1e-4f
                && (ux - _lastUx).sqrMagnitude < 1e-4f
                && (uy - _lastUy).sqrMagnitude < 1e-4f)
            {
                return;
            }

            _drawnVersion = _version;
            _lastOrigin = origin;
            _lastUx = ux;
            _lastUy = uy;
            _lastWidth = Screen.width;
            _lastHeight = Screen.height;

            _projected.Clear();
            float maxW = Screen.width + 8f, maxH = screenH + 8f;
            for (int i = 0; i < _front.Count; i++)
            {
                var line = _front[i];
                Vector2 a = origin + ux * line.A.x + uy * line.A.y;
                Vector2 c = origin + ux * line.B.x + uy * line.B.y;
                if (Mathf.Max(a.x, c.x) < -8f || Mathf.Min(a.x, c.x) > maxW
                    || Mathf.Max(a.y, c.y) < -8f || Mathf.Min(a.y, c.y) > maxH)
                    continue;
                if (Mathf.Abs(a.x - c.x) < 0.01f || Mathf.Abs(a.y - c.y) < 0.01f)
                {
                    a.x = Mathf.Round(a.x) + 0.5f;
                    a.y = Mathf.Round(a.y) + 0.5f;
                    c.x = Mathf.Round(c.x) + 0.5f;
                    c.y = Mathf.Round(c.y) + 0.5f;
                }
                Vector2 inward = Vector2.zero;
                if (line.Inward.sqrMagnitude > 0.5f)
                {
                    Vector2 iw = ux * line.Inward.x + uy * line.Inward.y;
                    if (iw.sqrMagnitude > 1e-6f) inward = iw.normalized;
                }
                _projected.Add(new Segment { A = a, B = c, Inward = inward, Color = line.Color });
            }

            _surface.Begin();
            for (int i = 0; i < _projected.Count; i++)
            {
                var seg = _projected[i];
                if (seg.Inward.sqrMagnitude < 0.5f) continue;
                Vector2 offset = seg.Inward * 2.75f;
                _surface.Line(seg.A + offset, seg.B + offset, 5.5f,
                    new Color(seg.Color.r, seg.Color.g, seg.Color.b, seg.Color.a * 0.24f));
            }
            float shadowWidth = _width + _shadowPad;
            for (int i = 0; i < _projected.Count; i++)
                _surface.Line(_projected[i].A, _projected[i].B, shadowWidth, _shadowColor);
            for (int i = 0; i < _projected.Count; i++)
                _surface.Line(_projected[i].A, _projected[i].B, _width, _projected[i].Color);
            _surface.Finish();
        }

        internal void Dispose()
        {
            _surface.Dispose();
            _front.Clear();
            _back.Clear();
            _projected.Clear();
        }
    }
}
