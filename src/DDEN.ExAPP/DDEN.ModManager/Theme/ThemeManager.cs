using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using DDEN.ModManager.Core;

namespace DDEN.ModManager.Theme;

public sealed record ThemePalette(
    string Name,
    string BgDeep,
    string BgHeader,
    string BgNav,
    string BgPanel,
    string BgCard,
    string BgCardHover,
    string BgInput,
    string BgButton,
    string BgButtonHover,
    string BgButtonPressed,
    string BgPrimaryBtn,
    string BgPrimaryBtnHover,
    string BgPrimaryBtnPressed,
    string BgPrimaryBtnFg,
    string BgTooltip,
    string BorderTooltip,
    string FgTooltip,
    string BorderHairline,
    string BorderHover,
    string BorderCardWarn,
    string BorderCardError,
    string AccentCyan,
    string AccentCyanSoft,
    string AccentMint,
    string AccentMintSoft,
    string AccentAmber,
    string AccentCrimson,
    string BgConflictWarn,
    string BgConflictErr,
    string BgSelected,
    string TextPrimary,
    string TextSecondary,
    string TextMuted,
    string TextDisabled,
    string ScrollThumb);

public static class ThemeManager
{
    public const int MinScalePercent = 75;
    public const int MaxScalePercent = 175;

    private static readonly ThemePalette TacticalCyanPalette = new(
        Name: "TacticalCyan",
        BgDeep: "#060A10",
        BgHeader: "#080D15",
        BgNav: "#090F18",
        BgPanel: "#0B111B",
        BgCard: "#101826",
        BgCardHover: "#142033",
        BgInput: "#091019",
        BgButton: "#101A29",
        BgButtonHover: "#16253A",
        BgButtonPressed: "#0E1B2D",
        BgPrimaryBtn: "#0B2E3B",
        BgPrimaryBtnHover: "#114659",
        BgPrimaryBtnPressed: "#092530",
        BgPrimaryBtnFg: "#D6FAFF",
        BgTooltip: "#0D1726",
        BorderTooltip: "#22577A",
        FgTooltip: "#E6F1FF",
        BorderHairline: "#1B2D45",
        BorderHover: "#38BDF8",
        BorderCardWarn: "#664615",
        BorderCardError: "#701F32",
        AccentCyan: "#00E5FF",
        AccentCyanSoft: "#1A00E5FF",
        AccentMint: "#22E5A8",
        AccentMintSoft: "#0B2A23",
        AccentAmber: "#F59E0B",
        AccentCrimson: "#FF4D6D",
        BgConflictWarn: "#291E0B",
        BgConflictErr: "#2D111B",
        BgSelected: "#0E2C3C",
        TextPrimary: "#E6F1FF",
        TextSecondary: "#8BA3C4",
        TextMuted: "#526987",
        TextDisabled: "#697F9E",
        ScrollThumb: "#20344F");

    private static readonly ThemePalette DeepCaveAmberPalette = new(
        Name: "DeepCaveAmber",
        BgDeep: "#0A0806",
        BgHeader: "#100C09",
        BgNav: "#130F0B",
        BgPanel: "#16120D",
        BgCard: "#1E1812",
        BgCardHover: "#282018",
        BgInput: "#120E0A",
        BgButton: "#211912",
        BgButtonHover: "#2E2319",
        BgButtonPressed: "#19130D",
        BgPrimaryBtn: "#3D260A",
        BgPrimaryBtnHover: "#57370F",
        BgPrimaryBtnPressed: "#2E1C07",
        BgPrimaryBtnFg: "#FFF2DC",
        BgTooltip: "#1C150F",
        BorderTooltip: "#7A5422",
        FgTooltip: "#F7EFE5",
        BorderHairline: "#3B2D1E",
        BorderHover: "#FFB347",
        BorderCardWarn: "#7D5817",
        BorderCardError: "#7A232D",
        AccentCyan: "#FF9F1C",
        AccentCyanSoft: "#22FF9F1C",
        AccentMint: "#34D399",
        AccentMintSoft: "#0D2B20",
        AccentAmber: "#FBBF24",
        AccentCrimson: "#FF5C77",
        BgConflictWarn: "#2E2009",
        BgConflictErr: "#301219",
        BgSelected: "#38250D",
        TextPrimary: "#F7EFE5",
        TextSecondary: "#C2AE95",
        TextMuted: "#87725A",
        TextDisabled: "#7A6955",
        ScrollThumb: "#4A3825");

    private static readonly ThemePalette CrimsonProtocolPalette = new(
        Name: "CrimsonProtocol",
        BgDeep: "#0A0608",
        BgHeader: "#110A0E",
        BgNav: "#140C11",
        BgPanel: "#170E13",
        BgCard: "#20141B",
        BgCardHover: "#2A1B24",
        BgInput: "#120A0F",
        BgButton: "#23151D",
        BgButtonHover: "#331E2A",
        BgButtonPressed: "#1A1016",
        BgPrimaryBtn: "#471124",
        BgPrimaryBtnHover: "#631833",
        BgPrimaryBtnPressed: "#380D1C",
        BgPrimaryBtnFg: "#FFE6EE",
        BgTooltip: "#1C0F16",
        BorderTooltip: "#8A2B4B",
        FgTooltip: "#FCEEF2",
        BorderHairline: "#3D202F",
        BorderHover: "#FF6B93",
        BorderCardWarn: "#754F18",
        BorderCardError: "#8A1D38",
        AccentCyan: "#FF4778",
        AccentCyanSoft: "#22FF4778",
        AccentMint: "#22E5A8",
        AccentMintSoft: "#0B2A23",
        AccentAmber: "#F59E0B",
        AccentCrimson: "#FF3B6B",
        BgConflictWarn: "#2C1E0B",
        BgConflictErr: "#381120",
        BgSelected: "#3D1225",
        TextPrimary: "#FCEEF2",
        TextSecondary: "#C49AA9",
        TextMuted: "#825C6B",
        TextDisabled: "#785764",
        ScrollThumb: "#4F293B");

    private static readonly ThemePalette ArcticLightPalette = new(
        Name: "ArcticLight",
        BgDeep: "#E6EEF6",
        BgHeader: "#DCE6F2",
        BgNav: "#E2EBF5",
        BgPanel: "#F4F8FC",
        BgCard: "#FFFFFF",
        BgCardHover: "#EDF4FB",
        BgInput: "#F8FBFF",
        BgButton: "#EAF1F8",
        BgButtonHover: "#D9E7F5",
        BgButtonPressed: "#CADCED",
        BgPrimaryBtn: "#0277A8",
        BgPrimaryBtnHover: "#038EC7",
        BgPrimaryBtnPressed: "#02628A",
        BgPrimaryBtnFg: "#FFFFFF",
        BgTooltip: "#FFFFFF",
        BorderTooltip: "#93B7D4",
        FgTooltip: "#0F172A",
        BorderHairline: "#C2D3E4",
        BorderHover: "#0284C7",
        BorderCardWarn: "#D97706",
        BorderCardError: "#DC2626",
        AccentCyan: "#0284C7",
        AccentCyanSoft: "#1A0284C7",
        AccentMint: "#0D9488",
        AccentMintSoft: "#CCFBF1",
        AccentAmber: "#D97706",
        AccentCrimson: "#DC2626",
        BgConflictWarn: "#FEF3C7",
        BgConflictErr: "#FEE2E2",
        BgSelected: "#D8EEF9",
        TextPrimary: "#0F172A",
        TextSecondary: "#475569",
        TextMuted: "#64748B",
        TextDisabled: "#94A3B8",
        ScrollThumb: "#AFC3D8");

    public static AppTheme CurrentTheme { get; private set; } = AppTheme.TacticalCyan;
    public static int CurrentScalePercent { get; private set; } = 100;

    public static SolidColorBrush TextPrimary { get; private set; } = Freeze(TacticalCyanPalette.TextPrimary);
    public static SolidColorBrush TextSecondary { get; private set; } = Freeze(TacticalCyanPalette.TextSecondary);
    public static SolidColorBrush TextMuted { get; private set; } = Freeze(TacticalCyanPalette.TextMuted);
    public static SolidColorBrush TextDisabled { get; private set; } = Freeze(TacticalCyanPalette.TextDisabled);
    public static SolidColorBrush AccentPrimary { get; private set; } = Freeze(TacticalCyanPalette.AccentCyan);
    public static SolidColorBrush AccentMint { get; private set; } = Freeze(TacticalCyanPalette.AccentMint);
    public static SolidColorBrush AccentAmber { get; private set; } = Freeze(TacticalCyanPalette.AccentAmber);
    public static SolidColorBrush AccentCrimson { get; private set; } = Freeze(TacticalCyanPalette.AccentCrimson);
    public static SolidColorBrush CardBorderNormal { get; private set; } = Freeze(TacticalCyanPalette.BorderHairline);
    public static SolidColorBrush CardBorderWarn { get; private set; } = Freeze(TacticalCyanPalette.BorderCardWarn);
    public static SolidColorBrush CardBorderError { get; private set; } = Freeze(TacticalCyanPalette.BorderCardError);
    public static SolidColorBrush ConflictBgWarn { get; private set; } = Freeze(TacticalCyanPalette.BgConflictWarn);
    public static SolidColorBrush ConflictBgErr { get; private set; } = Freeze(TacticalCyanPalette.BgConflictErr);
    public static SolidColorBrush MintSoftBg { get; private set; } = Freeze(TacticalCyanPalette.AccentMintSoft);

    public static ThemePalette GetPalette(AppTheme theme) => theme switch
    {
        AppTheme.DeepCaveAmber => DeepCaveAmberPalette,
        AppTheme.CrimsonProtocol => CrimsonProtocolPalette,
        AppTheme.ArcticLight => ArcticLightPalette,
        _ => TacticalCyanPalette
    };

    public static int ClampScalePercent(int percent)
    {
        if (percent <= 0) return 100;
        return Math.Clamp(percent, MinScalePercent, MaxScalePercent);
    }

    public static void ApplyTheme(AppTheme theme, ResourceDictionary? target = null)
    {
        CurrentTheme = theme;
        ThemePalette p = GetPalette(theme);

        TextPrimary = Freeze(p.TextPrimary);
        TextSecondary = Freeze(p.TextSecondary);
        TextMuted = Freeze(p.TextMuted);
        TextDisabled = Freeze(p.TextDisabled);
        AccentPrimary = Freeze(p.AccentCyan);
        AccentMint = Freeze(p.AccentMint);
        AccentAmber = Freeze(p.AccentAmber);
        AccentCrimson = Freeze(p.AccentCrimson);
        CardBorderNormal = Freeze(p.BorderHairline);
        CardBorderWarn = Freeze(p.BorderCardWarn);
        CardBorderError = Freeze(p.BorderCardError);
        ConflictBgWarn = Freeze(p.BgConflictWarn);
        ConflictBgErr = Freeze(p.BgConflictErr);
        MintSoftBg = Freeze(p.AccentMintSoft);

        ResourceDictionary? res = target ?? Application.Current?.Resources;
        if (res == null) return;

        res["BgDeepBrush"] = Freeze(p.BgDeep);
        res["BgHeaderBrush"] = Freeze(p.BgHeader);
        res["BgNavBrush"] = Freeze(p.BgNav);
        res["BgPanelBrush"] = Freeze(p.BgPanel);
        res["BgCardBrush"] = Freeze(p.BgCard);
        res["BgCardHoverBrush"] = Freeze(p.BgCardHover);
        res["BgInputBrush"] = Freeze(p.BgInput);
        res["BgButtonBrush"] = Freeze(p.BgButton);
        res["BgButtonHoverBrush"] = Freeze(p.BgButtonHover);
        res["BgButtonPressedBrush"] = Freeze(p.BgButtonPressed);
        res["BgPrimaryBtnBrush"] = Freeze(p.BgPrimaryBtn);
        res["BgPrimaryBtnHoverBrush"] = Freeze(p.BgPrimaryBtnHover);
        res["BgPrimaryBtnPressedBrush"] = Freeze(p.BgPrimaryBtnPressed);
        res["BgPrimaryBtnFgBrush"] = Freeze(p.BgPrimaryBtnFg);
        res["BgTooltipBrush"] = Freeze(p.BgTooltip);
        res["BorderTooltipBrush"] = Freeze(p.BorderTooltip);
        res["FgTooltipBrush"] = Freeze(p.FgTooltip);
        res["BorderHairlineBrush"] = Freeze(p.BorderHairline);
        res["BorderHoverBrush"] = Freeze(p.BorderHover);
        res["BorderGlowBrush"] = AccentPrimary;
        res["BorderCardWarnBrush"] = CardBorderWarn;
        res["BorderCardErrorBrush"] = CardBorderError;
        res["AccentCyanBrush"] = AccentPrimary;
        res["AccentCyanSoftBrush"] = Freeze(p.AccentCyanSoft);
        res["AccentMintBrush"] = AccentMint;
        res["BgMintSoftBrush"] = MintSoftBg;
        res["AccentAmberBrush"] = AccentAmber;
        res["AccentCrimsonBrush"] = AccentCrimson;
        res["BgConflictWarnBrush"] = ConflictBgWarn;
        res["BgConflictErrBrush"] = ConflictBgErr;
        res["BgSelectedBrush"] = Freeze(p.BgSelected);
        res["TextPrimaryBrush"] = TextPrimary;
        res["TextSecondaryBrush"] = TextSecondary;
        res["TextMutedBrush"] = TextMuted;
        res["TextDisabledBrush"] = TextDisabled;
        res["ScrollThumbBrush"] = Freeze(p.ScrollThumb);
    }

    public static void ApplyScale(int scalePercent, ResourceDictionary? target = null)
    {
        CurrentScalePercent = ClampScalePercent(scalePercent);
        double scale = CurrentScalePercent / 100.0;

        ResourceDictionary? res = target ?? Application.Current?.Resources;
        if (res != null)
            res["UiScale"] = scale;
    }

    public static void UpdateWindowChromeCaption(Window window, double baseCaptionHeight, int scalePercent)
    {
        double scale = ClampScalePercent(scalePercent) / 100.0;
        var chrome = WindowChrome.GetWindowChrome(window);
        if (chrome != null)
            chrome.CaptionHeight = Math.Round(baseCaptionHeight * scale);
    }

    private static SolidColorBrush Freeze(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }
}
