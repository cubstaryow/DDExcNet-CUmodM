using UnityEngine;

namespace DDEN.LoongNova
{
    internal static class TacticalIcons
    {
        private static Color OutlineFor(Color color) => new Color(0.01f, 0.02f, 0.03f, 0.92f * color.a);

        internal static bool HasIcon(TacticalIcon icon) => icon != TacticalIcon.None;

        internal static void Draw(TacticalCanvasSurface surface, TacticalIcon icon, Vector2 center, float radius, Color color)
        {
            if (surface == null || icon == TacticalIcon.None || radius <= 0.5f || color.a <= 0.01f) return;
            Color outline = OutlineFor(color);
            if (icon == TacticalIcon.Electric) DrawElectric(surface, center, radius, color, outline);
            else if (icon == TacticalIcon.Radiation) DrawRadiation(surface, center, radius, color, outline);
            else if (icon == TacticalIcon.Sound) DrawSound(surface, center, radius, color, outline);
            else if (icon == TacticalIcon.Turret) DrawTurret(surface, center, radius, color, outline);
            else if (icon == TacticalIcon.Mine) DrawMine(surface, center, radius, color, outline);
            else if (icon == TacticalIcon.Spike) DrawSpike(surface, center, radius, color, outline);
        }

        private static void DrawElectric(TacticalCanvasSurface surface, Vector2 c, float r, Color color, Color outline)
        {
            Vector2 top = c + new Vector2(0.30f, -1.00f) * r;
            Vector2 midL = c + new Vector2(-0.50f, 0.06f) * r;
            Vector2 midR = c + new Vector2(0.50f, -0.06f) * r;
            Vector2 bot = c + new Vector2(-0.30f, 1.00f) * r;

            float wIn = Mathf.Max(2.2f, r * 0.25f);
            float wOut = wIn + 2.6f;

            surface.Line(top, midL, wOut, outline);
            surface.Line(midL, midR, wOut, outline);
            surface.Line(midR, bot, wOut, outline);

            surface.Line(top, midL, wIn, color);
            surface.Line(midL, midR, wIn, color);
            surface.Line(midR, bot, wIn, color);
        }

        private static void DrawRadiation(TacticalCanvasSurface surface, Vector2 c, float r, Color color, Color outline)
        {
            // Screen Y-down angles: upper-left (-150°), upper-right (-30°), bottom (+90°).
            DrawBlade(surface, c, r, -150f, 30f, 0.30f, 1.08f, outline);
            DrawBlade(surface, c, r, -30f, 30f, 0.30f, 1.08f, outline);
            DrawBlade(surface, c, r, 90f, 30f, 0.30f, 1.08f, outline);
            Diamond(surface, c, r * 0.29f, outline);

            DrawBlade(surface, c, r, -150f, 25f, 0.36f, 0.98f, color);
            DrawBlade(surface, c, r, -30f, 25f, 0.36f, 0.98f, color);
            DrawBlade(surface, c, r, 90f, 25f, 0.36f, 0.98f, color);
            Diamond(surface, c, r * 0.19f, color);
        }

        private static void DrawSound(TacticalCanvasSurface surface, Vector2 c, float r, Color color, Color outline)
        {
            float wIn = Mathf.Max(1.9f, r * 0.22f);
            float wOut = wIn + 2.4f;

            Diamond(surface, c, r * 0.26f, outline);
            Arc(surface, c, r * 0.56f, -48f, 48f, wOut, outline);
            Arc(surface, c, r * 0.96f, -48f, 48f, wOut, outline);
            Arc(surface, c, r * 0.56f, 132f, 228f, wOut, outline);
            Arc(surface, c, r * 0.96f, 132f, 228f, wOut, outline);

            Diamond(surface, c, r * 0.16f, color);
            Arc(surface, c, r * 0.56f, -46f, 46f, wIn, color);
            Arc(surface, c, r * 0.96f, -46f, 46f, wIn, color);
            Arc(surface, c, r * 0.56f, 134f, 226f, wIn, color);
            Arc(surface, c, r * 0.96f, 134f, 226f, wIn, color);
        }

        private static void DrawTurret(TacticalCanvasSurface surface, Vector2 c, float r, Color color, Color outline)
        {
            float wIn = Mathf.Max(1.8f, r * 0.20f);
            float wOut = wIn + 2.4f;
            float rIn = r * 0.42f;
            float rOut = r * 0.96f;

            surface.Line(c + new Vector2(-rOut, 0f), c + new Vector2(-rIn, 0f), wOut, outline);
            surface.Line(c + new Vector2(rIn, 0f), c + new Vector2(rOut, 0f), wOut, outline);
            surface.Line(c + new Vector2(0f, -rOut), c + new Vector2(0f, -rIn), wOut, outline);
            surface.Line(c + new Vector2(0f, rIn), c + new Vector2(0f, rOut), wOut, outline);
            Diamond(surface, c, r * 0.26f, outline);

            surface.Line(c + new Vector2(-rOut, 0f), c + new Vector2(-rIn, 0f), wIn, color);
            surface.Line(c + new Vector2(rIn, 0f), c + new Vector2(rOut, 0f), wIn, color);
            surface.Line(c + new Vector2(0f, -rOut), c + new Vector2(0f, -rIn), wIn, color);
            surface.Line(c + new Vector2(0f, rIn), c + new Vector2(0f, rOut), wIn, color);
            Diamond(surface, c, r * 0.16f, color);
        }

        private static void DrawMine(TacticalCanvasSurface surface, Vector2 c, float r, Color color, Color outline)
        {
            float wIn = Mathf.Max(1.6f, r * 0.19f);
            float wOut = wIn + 2.2f;
            float inner = r * 0.36f;
            float outerCard = r * 0.98f;
            float outerDiag = r * 0.84f;

            for (int i = 0; i < 8; i++)
            {
                float rad = i * 45f * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                float tip = (i & 1) == 0 ? outerCard : outerDiag;
                surface.Line(c + dir * inner, c + dir * tip, wOut, outline);
            }
            Diamond(surface, c, r * 0.54f, outline);

            for (int i = 0; i < 8; i++)
            {
                float rad = i * 45f * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                float tip = (i & 1) == 0 ? outerCard : outerDiag;
                surface.Line(c + dir * inner, c + dir * tip, wIn, color);
            }
            Diamond(surface, c, r * 0.42f, color);
        }

        private static void DrawSpike(TacticalCanvasSurface surface, Vector2 c, float r, Color color, Color outline)
        {
            float baseW = Mathf.Max(1.8f, r * 0.20f);
            float baseOutW = baseW + 2.4f;
            float baseY = r * 0.72f;

            surface.Line(c + new Vector2(-0.92f * r, baseY), c + new Vector2(0.92f * r, baseY), baseOutW, outline);
            Tri(surface, c + new Vector2(-0.34f * r, baseY + 1.4f), c + new Vector2(0f, -1.06f * r), c + new Vector2(0.34f * r, baseY + 1.4f), outline);
            Tri(surface, c + new Vector2(-0.88f * r, baseY + 1.4f), c + new Vector2(-0.56f * r, -0.54f * r), c + new Vector2(-0.24f * r, baseY + 1.4f), outline);
            Tri(surface, c + new Vector2(0.24f * r, baseY + 1.4f), c + new Vector2(0.56f * r, -0.54f * r), c + new Vector2(0.88f * r, baseY + 1.4f), outline);

            surface.Line(c + new Vector2(-0.88f * r, baseY), c + new Vector2(0.88f * r, baseY), baseW, color);
            Tri(surface, c + new Vector2(-0.26f * r, baseY), c + new Vector2(0f, -0.94f * r), c + new Vector2(0.26f * r, baseY), color);
            Tri(surface, c + new Vector2(-0.80f * r, baseY), c + new Vector2(-0.56f * r, -0.42f * r), c + new Vector2(-0.32f * r, baseY), color);
            Tri(surface, c + new Vector2(0.32f * r, baseY), c + new Vector2(0.56f * r, -0.42f * r), c + new Vector2(0.80f * r, baseY), color);
        }

        private static void Tri(TacticalCanvasSurface surface, Vector2 a, Vector2 b, Vector2 c, Color color)
            => surface.Quad(a, b, c, c, color);

        private static void DrawBlade(TacticalCanvasSurface surface, Vector2 c, float r, float centerDeg, float halfSpanDeg, float innerMul, float outerMul, Color color)
        {
            float rIn = r * innerMul;
            float rOut = r * outerMul;
            float a0 = (centerDeg - halfSpanDeg) * Mathf.Deg2Rad;
            float a1 = centerDeg * Mathf.Deg2Rad;
            float a2 = (centerDeg + halfSpanDeg) * Mathf.Deg2Rad;

            SectorQuad(surface, c, rIn, rOut, a0, a1, color);
            SectorQuad(surface, c, rIn, rOut, a1, a2, color);
        }

        private static void SectorQuad(TacticalCanvasSurface surface, Vector2 c, float rIn, float rOut, float a0, float a1, Color color)
        {
            Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
            Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
            surface.Quad(c + d0 * rIn, c + d0 * rOut, c + d1 * rOut, c + d1 * rIn, color);
        }

        private static void Arc(TacticalCanvasSurface surface, Vector2 c, float radius, float startDeg, float endDeg, float width, Color color)
        {
            const int segments = 3;
            Vector2 prev = c + new Vector2(Mathf.Cos(startDeg * Mathf.Deg2Rad), Mathf.Sin(startDeg * Mathf.Deg2Rad)) * radius;
            for (int i = 1; i <= segments; i++)
            {
                float rad = Mathf.Lerp(startDeg, endDeg, i / (float)segments) * Mathf.Deg2Rad;
                Vector2 next = c + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * radius;
                surface.Line(prev, next, width, color);
                prev = next;
            }
        }

        private static void Diamond(TacticalCanvasSurface surface, Vector2 c, float r, Color color)
        {
            surface.Quad(c + new Vector2(0f, -r), c + new Vector2(r, 0f), c + new Vector2(0f, r), c + new Vector2(-r, 0f), color);
        }
    }
}
