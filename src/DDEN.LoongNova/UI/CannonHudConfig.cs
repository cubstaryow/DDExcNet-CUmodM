using BepInEx.Configuration;

namespace DDEN.LoongNova
{
    internal static class CannonHudConfig
    {
        internal static ConfigEntry<CannonHudStyle> StyleEntry;

        internal static CannonHudStyle Style => StyleEntry != null ? StyleEntry.Value : CannonHudStyle.RailGauge;

        internal static void Initialize(ConfigFile config)
        {
            if (config == null) return;
            StyleEntry = config.Bind(
                "HUD",
                "CannonHudStyle",
                CannonHudStyle.RailGauge,
                "蓄能狙击炮矢量仪表样式：A 精密工业导轨仪 / B 准星伴随双弧仪 / C 龙域棱晶核心翼。 / Charge cannon vector HUD style: A Tactical Rail Gauge / B Diegetic Reticle Arc / C LoongNova Hex-Core.");
        }
    }
}
