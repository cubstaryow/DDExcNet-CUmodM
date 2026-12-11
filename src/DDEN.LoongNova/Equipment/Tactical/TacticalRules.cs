using System;

namespace DDEN.LoongNova
{
    internal enum TacticalKind { Trap, Turret, Sound, Creature, Electric, Radiation }
    internal enum TacticalIcon { None, Electric, Radiation, Sound, Turret, Mine, Spike }
    internal static class TacticalRules
    {
        internal const int CellsPerFrame = 384, TargetsPerFrame = 128, MaxWarnings = 10;
        internal const int ElderBiome = 4;
        internal const float ElderRange = 1000, TraderRange = 500;
        internal const float ViewMarginX = 16f, ViewMarginTop = 12f, ViewMarginBottom = 24f;
        internal const float RadiationViewMarginX = 12f, RadiationViewMarginY = 10f;
        internal static bool LocatorAvailable(bool sceneLoaded, bool living) => sceneLoaded && living;
        internal static bool ShouldScanDisplay(
            bool hasCamera,
            bool hasCanvas,
            bool worldReady,
            bool paused,
            bool hubOpen,
            bool craftingOpen,
            bool radialOpen,
            bool woundOpen,
            bool tradeOpen,
            bool saveOpen,
            bool minigameOpen)
        {
            return hasCamera && hasCanvas && worldReady && !paused
                && !hubOpen && !craftingOpen && !radialOpen && !woundOpen && !tradeOpen && !saveOpen && !minigameOpen;
        }
        internal static bool TraderSignal(float squared) => squared >= 0 && squared <= TraderRange * TraderRange;
        internal static bool ElderSignal(int biome, bool living, bool active, float distanceSquared) => biome == ElderBiome
            && living && active && distanceSquared >= 0 && distanceSquared <= ElderRange * ElderRange;
        internal static bool BelowHazard(TacticalKind kind)
            => kind == TacticalKind.Trap || kind == TacticalKind.Electric || kind == TacticalKind.Turret || kind == TacticalKind.Sound;
        internal static bool InOffscreenMargin(TacticalKind kind, float viewMinX, float viewMinY, float viewMaxX, float viewMaxY, float px, float py, out float edgeDistance, out bool belowDrop)
        {
            edgeDistance = 0f;
            belowDrop = false;
            if (float.IsNaN(viewMinX) || float.IsNaN(viewMinY) || float.IsNaN(viewMaxX) || float.IsNaN(viewMaxY)
                || float.IsNaN(px) || float.IsNaN(py)
                || float.IsInfinity(viewMinX) || float.IsInfinity(viewMinY) || float.IsInfinity(viewMaxX) || float.IsInfinity(viewMaxY)
                || float.IsInfinity(px) || float.IsInfinity(py))
                return false;

            float dxOut = px < viewMinX ? viewMinX - px : (px > viewMaxX ? px - viewMaxX : 0f);
            float dyAbove = py > viewMaxY ? py - viewMaxY : 0f;
            float dyBelow = py < viewMinY ? viewMinY - py : 0f;
            if (dxOut == 0f && dyAbove == 0f && dyBelow == 0f) return false;

            float maxX = kind == TacticalKind.Radiation ? RadiationViewMarginX : ViewMarginX;
            float maxTop = kind == TacticalKind.Radiation ? RadiationViewMarginY : ViewMarginTop;
            float maxBottom = BelowHazard(kind) ? ViewMarginBottom : (kind == TacticalKind.Radiation ? RadiationViewMarginY : ViewMarginTop);
            if (dxOut > maxX || dyAbove > maxTop || dyBelow > maxBottom) return false;

            edgeDistance = (float)Math.Sqrt(dxOut * dxOut + dyAbove * dyAbove + dyBelow * dyBelow);
            belowDrop = BelowHazard(kind) && dyBelow > 0f;
            return true;
        }
        internal static float EdgeProximity(TacticalKind kind, float edgeDistance)
        {
            if (float.IsNaN(edgeDistance) || float.IsInfinity(edgeDistance)) return 0f;
            float maxRef = BelowHazard(kind) ? ViewMarginBottom : (kind == TacticalKind.Radiation ? RadiationViewMarginX : ViewMarginX);
            return 1f - Math.Min(1f, Math.Max(0f, edgeDistance / maxRef));
        }
        internal static bool HazardScript(string name) => (BreachTargets.IsScript(name) || name == "CaveTicks" || name == "CaveTickSpawner" || name == "CrystalUnstable")
            && name != "LampScript" && name != "BatteryRecharger" && name != "ScrapEaterScript" && name != "DamagingCrate" && name != "CrystalBehaviour";
    }
}
