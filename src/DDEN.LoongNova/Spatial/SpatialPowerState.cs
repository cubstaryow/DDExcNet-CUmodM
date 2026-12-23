using System;
using Newtonsoft.Json.Linq;

namespace DDEN.LoongNova
{
    internal enum GogglesScanMode { Full = 0, UnitsOnly = 1, ZoomOnly = 2, Off = 3 }

    internal static class SpatialCatalog
    {
        internal const string MembraneId = "dden.loongnova.spatial-membrane";
        internal const string ComponentId = "dden.loongnova.dual-space-component";
        internal const string CrateId = "dden.loongnova.micro-space-supply-crate";
        internal const string ChargerId = "dden.loongnova.spatial-recharger";
        internal const string MaterialCrateId = "dden.loongnova.material-storage-crate";
        internal const float MaterialCrateWeight = 2f;
        internal const float MaterialCrateCapacity = 24f;
        internal const float MaterialCrateEncumbranceMult = 0.5f;
        /// <summary>材料收纳箱：单件最大重量 2u，穿戴防护 10%。</summary>
        internal const float MaterialCrateMaxItemWeight = 2f;
        internal const float MaterialCrateArmor = 0.1f;
        internal const float MaterialCrateDecayMinutes = 720f;
        internal const int MaterialCrateDecayInfo = 1;
        internal const string MaterialCrateV2Id = "dden.loongnova.material-storage-crate-v2";
        internal const float MaterialCrateV2Weight = 2f;
        internal const float MaterialCrateV2Capacity = 48f;
        internal const float MaterialCrateV2EncumbranceMult = 0.05f;
        internal const float MaterialCrateV2MaxItemWeight = 2f;
        internal const float MaterialCrateV2Armor = 0.2f;
        internal static bool IsDevice(string id) => id == CrateId || id == ChargerId || id == "dden.loongnova.tactical-goggles" || id == "dden.loongnova.blast-shield";
        internal const double DrainPerSecond = 0.1;
        internal static float WeightMultiplier(bool loaded, double energy) => loaded && energy > 0 ? 0 : 0.9f;
    }
    internal sealed class SpatialPowerState
    {
        internal readonly EnergyState Cell = new EnergyState();
        internal double Energy { get; private set; }
        internal bool Activated { get; private set; }
        internal GogglesScanMode ScanMode { get; private set; } = GogglesScanMode.Full;
        internal bool PowerActive => ScanMode != GogglesScanMode.Off;
        internal bool ScanEnabled => ScanMode == GogglesScanMode.Full || ScanMode == GogglesScanMode.UnitsOnly;
        internal bool TerrainScanEnabled => ScanMode == GogglesScanMode.Full;
        internal double GogglesDrainRate => ScanMode == GogglesScanMode.Full ? 1.0
            : ScanMode == GogglesScanMode.UnitsOnly ? 0.8
            : ScanMode == GogglesScanMode.ZoomOnly ? 0.1 : 0.0;
        internal void SetScanMode(GogglesScanMode mode)
        {
            if (mode < GogglesScanMode.Full || mode > GogglesScanMode.Off || ScanMode == mode) return;
            ScanMode = mode;
            Cell.Set(Cell.Loaded, (float)Energy, Cell.Favourite);
        }
        internal void CycleScanMode() => SetScanMode((GogglesScanMode)(((int)ScanMode + 1) % 4));
        internal bool Powered => Cell.Loaded && Energy > 0;
        internal float Multiplier => SpatialCatalog.WeightMultiplier(Cell.Loaded, Energy);
        internal void Load(float charge, bool favourite)
        { Activated = false; Energy = Math.Max(0, Math.Min(EnergyState.Capacity, charge)); Cell.Set(true, (float)Energy, favourite); }
        internal bool Activate(float energy, bool favourite)
        {
            if (!BeltPowerState.Finite(energy) || energy < 200 || Cell.Loaded) return false;
            Load(energy - 200, favourite); Activated = true; return true;
        }
        internal bool TrySpend(float amount)
        {
            if (!Cell.Loaded || amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount) || Energy < amount) return false;
            Energy -= amount; Cell.Set(true, (float)Energy, Cell.Favourite); return true;
        }
        internal void SelfCharge(double seconds)
        {
            if (!Activated || !Cell.Loaded || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0 || Energy >= EnergyState.Capacity) return;
            Energy = Math.Min(EnergyState.Capacity, Energy + seconds); Cell.Set(true, (float)Energy, Cell.Favourite);
        }
        internal void Clear() { Activated = false; Energy = 0; Cell.Set(false, 0, false); }
        internal void Advance(double seconds, bool occupied, double rate = SpatialCatalog.DrainPerSecond)
        {
            if (!occupied || !Cell.Loaded || Energy <= 0 || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0) return;
            Energy = Math.Max(0, Energy - seconds * rate);
            if (Energy < 1e-8) Energy = 0;
            Cell.Set(true, (float)Energy, Cell.Favourite);
        }
        internal JObject Capture()
        {
            var data = Cell.Capture();
            data["exactEnergy"] = Energy;
            data["activated"] = Activated;
            if (ScanMode != GogglesScanMode.Full) data["scanMode"] = (int)ScanMode;
            return data;
        }
        internal bool Restore(JToken data)
        {
            var next = new EnergyState();
            if (!next.Restore(data)) return false;
            double exact = data.Value<double?>("exactEnergy") ?? next.Energy;
            var modeToken = data["scanMode"];
            var legacyToken = data["terrainScan"];
            GogglesScanMode restoredMode = GogglesScanMode.Full;
            if (modeToken != null)
            {
                if (modeToken.Type != JTokenType.Integer) return false;
                int raw = modeToken.Value<int>();
                if (raw < 0 || raw > 3) return false;
                restoredMode = (GogglesScanMode)raw;
            }
            else if (legacyToken != null)
            {
                if (legacyToken.Type != JTokenType.Boolean) return false;
                restoredMode = legacyToken.Value<bool>() ? GogglesScanMode.Full : GogglesScanMode.UnitsOnly;
            }
            if (double.IsNaN(exact) || double.IsInfinity(exact) || exact < 0 || exact > EnergyState.Capacity) return false;
            Cell.Restore(data); Energy = Cell.Loaded ? exact : 0; Activated = Cell.Loaded && data.Value<bool?>("activated") == true;
            ScanMode = restoredMode;
            return true;
        }
    }
}
