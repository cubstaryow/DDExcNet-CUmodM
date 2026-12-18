using BepInEx.Configuration;
using DDEN.Shared;

namespace DDEN.LoongNova
{
    internal static class CannonHudConfig
    {
        internal static ConfigEntry<bool> RequireTacticalGogglesEntry;
        internal static ConfigEntry<bool> ShowCannonHudEntry;
        internal static ConfigEntry<CannonHudStyle> StyleEntry;
        internal static ConfigEntry<bool> ShowScorchHudEntry;
        internal static ConfigEntry<bool> ShowShieldHudEntry;
        internal static ConfigEntry<bool> ShowGogglesHudEntry;
        internal static ConfigEntry<GogglesScanIconStyle> GogglesIconStyleEntry;
        internal static ConfigEntry<bool> ShowBeltHudEntry;
        internal static ConfigEntry<bool> ShowExoHudEntry;
        internal static ConfigEntry<bool> ShowDroneHudEntry;
        internal static ConfigEntry<EquipmentBadgeLayout> BadgeLayoutEntry;
        internal static ConfigEntry<float> HudScaleEntry;

        internal static bool RequireTacticalGoggles => RequireTacticalGogglesEntry != null && RequireTacticalGogglesEntry.Value;
        internal static bool ShowCannonHud => ShowCannonHudEntry == null || ShowCannonHudEntry.Value;
        internal static CannonHudStyle Style => StyleEntry != null ? StyleEntry.Value : CannonHudStyle.RailGauge;
        internal static bool ShowScorchHud => ShowScorchHudEntry == null || ShowScorchHudEntry.Value;
        internal static bool ShowShieldHud => ShowShieldHudEntry == null || ShowShieldHudEntry.Value;
        internal static bool ShowGogglesHud => ShowGogglesHudEntry == null || ShowGogglesHudEntry.Value;
        internal static GogglesScanIconStyle GogglesIconStyle => GogglesIconStyleEntry != null ? GogglesIconStyleEntry.Value : GogglesScanIconStyle.RadarSweep;
        internal static bool ShowBeltHud => ShowBeltHudEntry == null || ShowBeltHudEntry.Value;
        internal static bool ShowExoHud => ShowExoHudEntry != null && ShowExoHudEntry.Value;
        internal static bool ShowDroneHud => ShowDroneHudEntry == null || ShowDroneHudEntry.Value;
        internal static EquipmentBadgeLayout BadgeLayout => BadgeLayoutEntry != null ? BadgeLayoutEntry.Value : EquipmentBadgeLayout.WeaponFlanks;
        internal static float HudScale => HudScaleEntry != null ? HudScaleEntry.Value : 1f;

        internal static void Initialize(ConfigFile config)
        {
            if (config == null) return;

            RequireTacticalGogglesEntry = config.Bind(
                "HUD",
                "RequireTacticalGoggles",
                false,
                "仅在佩戴且有电启用战术护目镜时才显示龙域武库特殊矢量 HUD。 / Only show LoongNova vector HUD elements while Tactical Goggles are worn and powered.");

            ShowCannonHudEntry = config.Bind(
                "HUD",
                "ShowCannonHud",
                true,
                "显示蓄能狙击炮的弹药与蓄力矢量仪。 / Show vector ammo & charge HUD when holding Charge Sniper Cannon.");

            StyleEntry = config.Bind(
                "HUD",
                "CannonHudStyle",
                CannonHudStyle.RailGauge,
                "蓄能狙击炮矢量仪表样式：A 精密工业导轨仪 / B 准星伴随双弧仪 / C 龙域棱晶核心翼。 / Charge cannon vector HUD style: A Tactical Rail Gauge / B Diegetic Reticle Arc / C LoongNova Hex-Core.");

            ShowScorchHudEntry = config.Bind(
                "HUD",
                "ShowScorchHud",
                true,
                "手持龙灼线束时在屏幕底端显示龙源心量卡电量与耐久导轨（D1）。 / Show Dragon Scorch Harness D1 energy & durability rail when held.");

            ShowShieldHudEntry = config.Bind(
                "HUD",
                "ShowShieldHud",
                true,
                "主手持握或副手下蹲启用御守龙圣盾时显示守护电量与物理耐久 UI。 / Show Blast Shield guard energy & durability HUD when held in main hand or crouching off-hand.");

            ShowGogglesHudEntry = config.Bind(
                "HUD",
                "ShowGogglesHud",
                true,
                "佩戴战术护目镜时在屏幕顶部正中显示细窄电量条。 / Show top-center Tactical Goggles energy bar while worn.");

            GogglesIconStyleEntry = config.Bind(
                "HUD",
                "GogglesIconStyle",
                GogglesScanIconStyle.RadarSweep,
                "战术护目镜顶部电量条左侧的扫描图标样式：S1 雷达扫掠 / S2 取景框扫描线。 / Tactical Goggles scan icon style: S1 Radar Sweep / S2 Scan Bracket.");

            ShowBeltHudEntry = config.Bind(
                "HUD",
                "ShowBeltHud",
                true,
                "佩戴龙翼腰带时显示外环电量纯图标徽章（无横条）。 / Show barless perimeter-arc energy icon badge when wearing Gravity Belt.");

            ShowExoHudEntry = config.Bind(
                "HUD",
                "ShowExoHud",
                false,
                "（实验性）穿戴动力外骨骼时显示外环电量与低耐久预警纯图标徽章（默认关闭）。 / (Experimental) Show barless perimeter-arc energy icon badge when wearing Powered Exoskeleton (off by default).");

            ShowDroneHudEntry = config.Bind(
                "HUD",
                "ShowDroneHud",
                true,
                "佩戴通用作业僚机时显示外环电量纯图标徽章（无横条）。 / Show barless perimeter-arc energy icon badge when wearing General Utility Drone.");

            BadgeLayoutEntry = config.Bind(
                "HUD",
                "EquipmentBadgeLayout",
                EquipmentBadgeLayout.WeaponFlanks,
                "龙翼腰带与外骨骼纯图标徽章排布位置：U1 主武器两侧耳翼 / U2 主武器正下方居中。 / Layout for belt/exoskeleton icon badges: U1 Weapon Flanks / U2 Bottom Center Row.");

            HudScaleEntry = config.Bind(
                "HUD",
                "HudScale",
                1.0f,
                new ConfigDescription(
                    "龙域武库全矢量 HUD 整体缩放倍率。 / Global scale factor for LoongNova vector HUD.",
                    new AcceptableValueRange<float>(0.75f, 1.50f)));

            RegisterDocs();
        }

        private static void RegisterDocs()
        {
            DdenDocs.AddStructured("HUD", "RequireTacticalGoggles",
                "限制本模组特殊矢量 HUD 仅在战术护目镜供能有效时显示。",
                "觉得不戴护目镜就不该显示全息战术 HUD 时可打开。",
                "检测本地角色佩戴的战术护目镜是否处于有电启用状态，未启用时隐藏顶部和底部全部矢量 HUD。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.None);

            DdenDocs.AddStructured("HUD", "ShowCannonHud",
                "控制蓄能狙击炮的弹药与蓄力矢量仪开关。",
                "希望专注原生界面时可单独关闭。",
                "持枪且原版枪械菜单激活时在屏幕底端居中或准心旁绘制纯矢量仪表。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.Low, performanceNote: "仅持枪绘制");

            DdenDocs.AddStructured("HUD", "CannonHudStyle",
                "切换蓄能狙击炮的 3 种矢量 HUD 样式（A / B / C）。",
                "适应不同战斗视野习惯。",
                "A 为屏幕中下导轨条，B 为随光标微缩双弧，C 为屏幕中下六角对称翼。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.Low);

            DdenDocs.AddStructured("HUD", "ShowScorchHud",
                "手持龙灼线束时在屏幕底端居中显示 D1 电容导轨电量 UI。",
                "原版不会直观显示龙源心量卡剩余能量，开火前需频繁看悬浮提示。",
                "直接读取龙灼线束当前心量卡电量（1000 容量，每发 -20）与枪械耐久绘制 10 格电容条，全节点点击穿透。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.Low);

            DdenDocs.AddStructured("HUD", "ShowShieldHud",
                "主手持握或副手下蹲举起御守龙圣盾时显示电量与物理耐久 UI。",
                "背负时不占视野，但举盾作战时需要掌握力场与盾面状况。",
                "主手举盾时在屏幕底端居中显示条状仪；若主手另有武器而副手下蹲举盾，则缩为武器旁纯图标守护徽章。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.Low);

            DdenDocs.AddStructured("HUD", "ShowGogglesHud",
                "佩戴战术护目镜时在屏幕顶部正中显示细窄扫描电量条。",
                "避免战斗中被断电骤暗打个措手不及。",
                "仅占用屏幕最上方 156×26 像素，带动态扫描图标与 10 格电量色阶，不遮挡视野且支持点击穿透。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.Low);

            DdenDocs.AddStructured("HUD", "GogglesIconStyle",
                "在 S1 雷达扫掠 与 S2 取景框扫描线 两种顶部扫描图标之间切换。",
                "替换原本的眼镜图标，更贴合战术扫描感知。",
                "扫描运行中显示旋转扫掠或往返激光线，断电后自动停止并转虚线提示。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.None);

            DdenDocs.AddStructured("HUD", "ShowBeltHud",
                "佩戴龙翼腰带时以纯图标外环方式显示剩余电量与飞行激活状态。",
                "腾空飞行或高空缓降时需要一眼分辨余电。",
                "40×40 纯图标无横条，外围 270° 矢量弧显示电量比例，按住升空时亮起飞行标识。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.Low);

            DdenDocs.AddStructured("HUD", "ShowExoHud",
                "穿戴动力外骨骼时显示外环电量与低耐久预警纯图标徽章（默认关闭）。",
                "外骨骼仍属实验性内容，默认不主动显示以免干扰普通局游玩。",
                "开启后显示 40×40 胸脊外环电量图标，护甲耐久 ≤25% 时底部点亮红点提示。",
                isExperimental: true, performanceImpact: DdenPerformanceImpact.Low,
                experimentalNote: "外骨骼为实验性装备 / Experimental exoskeleton");

            DdenDocs.AddStructured("HUD", "ShowDroneHud",
                "佩戴通用作业僚机时以纯图标外环方式显示剩余电量与激活状态。",
                "僚机在外作业或待命时可快速确认余电。",
                "40×40 纯图标无横条，外围 270° 矢量弧显示电量比例，开启非关闭模式时亮起运行标识。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.Low);

            DdenDocs.AddStructured("HUD", "EquipmentBadgeLayout",
                "控制龙翼腰带与动力外骨骼纯图标环相对于底部主武器框的摆放位置（U1 两侧耳翼 / U2 正下方）。",
                "兼顾纵向极简与横向极简两种屏幕布局偏好。",
                "U1 将图标贴在武器框左右两侧，高度最省；U2 将图标收在武器框正下方极窄居中区域。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.None);

            DdenDocs.AddStructured("HUD", "HudScale",
                "统一放大或缩小本模组全部矢量 HUD 元素（0.75× ~ 1.50×）。",
                "适配不同分辨率及 DPI 习惯。",
                "仅对屏幕底端与顶端 HUD 容器施加等比缩放，不影响准心点击穿透。",
                isExperimental: false, performanceImpact: DdenPerformanceImpact.None);
        }
    }
}
