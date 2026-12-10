using System;
using System.ComponentModel;

namespace DDEN.LoongNova
{
    public enum CannonHudStyle
    {
        [Description("A · 精密工业导轨仪 / A · Tactical Rail Gauge")]
        RailGauge = 0,
        [Description("B · 准星伴随双弧仪 / B · Diegetic Reticle Arc")]
        ReticleArc = 1,
        [Description("C · 龙域棱晶核心翼 / C · LoongNova Hex-Core")]
        HexCore = 2
    }

    internal enum CannonGlyphKind
    {
        Empty,
        Spent,
        Bio,
        Demolition,
        Explosive,
        Drill,
        Drain,
        Breach,
        Revival,
        Unknown
    }

    internal readonly struct Rgba
    {
        internal readonly float R, G, B, A;

        internal Rgba(float r, float g, float b, float a = 1f)
        {
            R = r; G = g; B = b; A = a;
        }
    }

    internal static class CannonHudRules
    {
        internal const int SegmentCount = 24;

        internal static CannonGlyphKind GlyphOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return CannonGlyphKind.Empty;
            switch (id)
            {
                case CannonAmmoState.CarrierId: return CannonGlyphKind.Spent;
                case CannonAmmoState.BioId: return CannonGlyphKind.Bio;
                case CannonAmmoState.DemolitionId: return CannonGlyphKind.Demolition;
                case CannonAmmoState.ExplosiveId: return CannonGlyphKind.Explosive;
                case CannonAmmoState.DrillId: return CannonGlyphKind.Drill;
                case CannonAmmoState.DrainId: return CannonGlyphKind.Drain;
                case CannonAmmoState.BreachId: return CannonGlyphKind.Breach;
                case CannonAmmoState.RevivalId: return CannonGlyphKind.Revival;
                default: return CannonGlyphKind.Unknown;
            }
        }

        internal static Rgba RoundColor(CannonGlyphKind kind)
        {
            switch (kind)
            {
                case CannonGlyphKind.Bio: return new Rgba(1f, 0.30f, 0.62f);
                case CannonGlyphKind.Demolition: return new Rgba(1f, 0.75f, 0.24f);
                case CannonGlyphKind.Explosive: return new Rgba(1f, 0.35f, 0.21f);
                case CannonGlyphKind.Drill: return new Rgba(0.30f, 0.65f, 1f);
                case CannonGlyphKind.Drain: return new Rgba(0.18f, 0.89f, 0.90f);
                case CannonGlyphKind.Breach: return new Rgba(0.62f, 0.48f, 1f);
                case CannonGlyphKind.Revival: return new Rgba(0.30f, 1f, 0.53f);
                case CannonGlyphKind.Spent: return new Rgba(0.60f, 0.65f, 0.69f);
                case CannonGlyphKind.Empty: return new Rgba(0.33f, 0.38f, 0.43f);
                default: return new Rgba(0.88f, 0.92f, 0.96f);
            }
        }

        internal static bool ScalesWithCharge(string id)
            => CannonRoundRegistry.Contains(id) && CannonRoundRegistry.Get(id).MaximumMultiplier > 1.001f;

        internal static Rgba ChargeColor(float seconds, bool scales, CannonGlyphKind kind)
        {
            if (seconds < 0.01f) return new Rgba(0.29f, 0.33f, 0.39f);
            if (seconds < (float)ChargeCycle.Minimum) return new Rgba(0.39f, 0.45f, 0.55f);
            if (!scales) return RoundColor(kind);
            if (seconds < (float)ChargeCycle.Commit) return new Rgba(0.29f, 0.87f, 0.50f);
            if (seconds < 2.0f) return new Rgba(0.98f, 0.80f, 0.08f);
            if (seconds < 2.85f) return new Rgba(0.98f, 0.57f, 0.24f);
            return new Rgba(1f, 0.30f, 0.31f);
        }

        internal static float SegmentMidSeconds(int index, int count)
            => ((index + 0.5f) / Math.Max(1, count)) * (float)ChargeCycle.Maximum;

        internal static bool SegmentLit(int index, int count, float seconds)
            => seconds > 0.02f && seconds >= ((index + 0.15f) / Math.Max(1, count)) * (float)ChargeCycle.Maximum;

        internal static float SegmentHeightRatio(int index, int count, bool scales)
            => !scales && SegmentMidSeconds(index, count) > (float)ChargeCycle.Minimum ? 0.58f : 1f;

        internal static float ReticleSpread(float fraction)
            => 24f - Clamp01(fraction) * 11f;

        internal static float ArcSpanDegrees(float fraction)
            => Clamp01(fraction) * 110f;

        internal static float BoostWingFraction(float seconds, bool scales)
        {
            if (!scales || seconds <= (float)ChargeCycle.Commit) return 0f;
            return Clamp01((seconds - (float)ChargeCycle.Commit) / (float)(ChargeCycle.Maximum - ChargeCycle.Commit));
        }

        internal static float ChamberAlpha(bool loaded, bool chambered)
            => loaded && !chambered ? 0.35f : 1f;

        internal static void MultiplierPips(string id, float seconds, out int lit, out int total)
        {
            lit = 0;
            total = 0;
            if (!CannonRoundRegistry.Contains(id)) return;
            var profile = CannonRoundRegistry.Get(id);
            if (profile.MaximumMultiplier <= 1.001f) return;
            total = Math.Max(0, Math.Min(5, (int)Math.Round(profile.MaximumMultiplier) - 1));
            float mult = profile.DamageMultiplier(seconds);
            lit = Math.Max(0, Math.Min(total, (int)Math.Floor(mult - 1f + 0.01f)));
        }

        private static float Clamp01(float value)
            => value < 0f ? 0f : (value > 1f ? 1f : value);
    }
}
