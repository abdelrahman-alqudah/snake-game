using System.Drawing;
using SnakeGame.Core;

namespace SnakeGame.Rendering;

/// <summary>
/// Complete color palette definition for each switchable visual theme.
/// </summary>
public sealed class ThemePalette
{
    public required ThemeId Id { get; init; }
    public required string DisplayName { get; init; }
    public required Color OuterBgTop { get; init; }
    public required Color OuterBgBottom { get; init; }
    public required Color ArenaBgPrimary { get; init; }
    public required Color ArenaBgSecondary { get; init; }
    public required Color GridLine { get; init; }
    public required Color ArenaBorder { get; init; }
    public required Color ObstacleFill { get; init; }
    public required Color ObstacleHighlight { get; init; }

    public required Color Snake1Head { get; init; }
    public required Color Snake1BodyStart { get; init; }
    public required Color Snake1BodyEnd { get; init; }

    public required Color Snake2Head { get; init; }
    public required Color Snake2BodyStart { get; init; }
    public required Color Snake2BodyEnd { get; init; }

    public required Color ApplePrimary { get; init; }
    public required Color AppleGlow { get; init; }
    public required Color HudPanelBg { get; init; }
    public required Color HudAccent { get; init; }
    public required Color TextPrimary { get; init; }
    public required Color TextMuted { get; init; }

    public static ThemePalette Get(ThemeId id) => id switch
    {
        ThemeId.RetroNokia => RetroNokiaPalette,
        ThemeId.ViceSunset => ViceSunsetPalette,
        ThemeId.EmeraldGarden => EmeraldGardenPalette,
        _ => CyberNeonPalette
    };

    public static ThemeId NextTheme(ThemeId current) => current switch
    {
        ThemeId.CyberNeon => ThemeId.RetroNokia,
        ThemeId.RetroNokia => ThemeId.ViceSunset,
        ThemeId.ViceSunset => ThemeId.EmeraldGarden,
        _ => ThemeId.CyberNeon
    };

    private static readonly ThemePalette CyberNeonPalette = new()
    {
        Id = ThemeId.CyberNeon,
        DisplayName = "Cyber Neon",
        OuterBgTop = Color.FromArgb(9, 13, 24),
        OuterBgBottom = Color.FromArgb(16, 22, 42),
        ArenaBgPrimary = Color.FromArgb(13, 18, 32),
        ArenaBgSecondary = Color.FromArgb(17, 23, 40),
        GridLine = Color.FromArgb(26, 38, 66),
        ArenaBorder = Color.FromArgb(0, 229, 255),
        ObstacleFill = Color.FromArgb(46, 58, 92),
        ObstacleHighlight = Color.FromArgb(105, 136, 210),
        Snake1Head = Color.FromArgb(80, 255, 190),
        Snake1BodyStart = Color.FromArgb(0, 232, 168),
        Snake1BodyEnd = Color.FromArgb(0, 145, 225),
        Snake2Head = Color.FromArgb(255, 105, 195),
        Snake2BodyStart = Color.FromArgb(245, 65, 165),
        Snake2BodyEnd = Color.FromArgb(145, 45, 210),
        ApplePrimary = Color.FromArgb(255, 68, 104),
        AppleGlow = Color.FromArgb(110, 255, 68, 104),
        HudPanelBg = Color.FromArgb(215, 14, 20, 36),
        HudAccent = Color.FromArgb(0, 229, 255),
        TextPrimary = Color.FromArgb(240, 246, 255),
        TextMuted = Color.FromArgb(140, 160, 195)
    };

    private static readonly ThemePalette RetroNokiaPalette = new()
    {
        Id = ThemeId.RetroNokia,
        DisplayName = "Nokia 3310",
        OuterBgTop = Color.FromArgb(28, 36, 26),
        OuterBgBottom = Color.FromArgb(20, 26, 18),
        ArenaBgPrimary = Color.FromArgb(155, 188, 15),
        ArenaBgSecondary = Color.FromArgb(146, 180, 14),
        GridLine = Color.FromArgb(132, 166, 12),
        ArenaBorder = Color.FromArgb(48, 98, 48),
        ObstacleFill = Color.FromArgb(48, 86, 42),
        ObstacleHighlight = Color.FromArgb(72, 118, 60),
        Snake1Head = Color.FromArgb(15, 56, 15),
        Snake1BodyStart = Color.FromArgb(24, 72, 24),
        Snake1BodyEnd = Color.FromArgb(48, 98, 48),
        Snake2Head = Color.FromArgb(88, 34, 22),
        Snake2BodyStart = Color.FromArgb(110, 48, 32),
        Snake2BodyEnd = Color.FromArgb(128, 66, 44),
        ApplePrimary = Color.FromArgb(24, 58, 20),
        AppleGlow = Color.FromArgb(90, 24, 58, 20),
        HudPanelBg = Color.FromArgb(220, 32, 46, 28),
        HudAccent = Color.FromArgb(172, 212, 32),
        TextPrimary = Color.FromArgb(228, 244, 198),
        TextMuted = Color.FromArgb(164, 192, 134)
    };

    private static readonly ThemePalette ViceSunsetPalette = new()
    {
        Id = ThemeId.ViceSunset,
        DisplayName = "Vice Sunset",
        OuterBgTop = Color.FromArgb(26, 10, 36),
        OuterBgBottom = Color.FromArgb(42, 14, 48),
        ArenaBgPrimary = Color.FromArgb(30, 12, 42),
        ArenaBgSecondary = Color.FromArgb(37, 15, 51),
        GridLine = Color.FromArgb(68, 28, 86),
        ArenaBorder = Color.FromArgb(255, 115, 185),
        ObstacleFill = Color.FromArgb(82, 36, 98),
        ObstacleHighlight = Color.FromArgb(255, 148, 92),
        Snake1Head = Color.FromArgb(255, 224, 102),
        Snake1BodyStart = Color.FromArgb(255, 122, 89),
        Snake1BodyEnd = Color.FromArgb(255, 46, 147),
        Snake2Head = Color.FromArgb(90, 245, 255),
        Snake2BodyStart = Color.FromArgb(40, 205, 255),
        Snake2BodyEnd = Color.FromArgb(82, 95, 255),
        ApplePrimary = Color.FromArgb(64, 245, 255),
        AppleGlow = Color.FromArgb(110, 64, 245, 255),
        HudPanelBg = Color.FromArgb(215, 28, 12, 40),
        HudAccent = Color.FromArgb(255, 145, 90),
        TextPrimary = Color.FromArgb(255, 242, 248),
        TextMuted = Color.FromArgb(210, 158, 198)
    };

    private static readonly ThemePalette EmeraldGardenPalette = new()
    {
        Id = ThemeId.EmeraldGarden,
        DisplayName = "Emerald Garden",
        OuterBgTop = Color.FromArgb(12, 28, 22),
        OuterBgBottom = Color.FromArgb(18, 38, 28),
        ArenaBgPrimary = Color.FromArgb(20, 44, 32),
        ArenaBgSecondary = Color.FromArgb(25, 52, 38),
        GridLine = Color.FromArgb(36, 72, 52),
        ArenaBorder = Color.FromArgb(110, 231, 135),
        ObstacleFill = Color.FromArgb(74, 88, 78),
        ObstacleHighlight = Color.FromArgb(132, 152, 138),
        Snake1Head = Color.FromArgb(165, 255, 120),
        Snake1BodyStart = Color.FromArgb(72, 218, 118),
        Snake1BodyEnd = Color.FromArgb(22, 154, 96),
        Snake2Head = Color.FromArgb(255, 198, 88),
        Snake2BodyStart = Color.FromArgb(245, 148, 52),
        Snake2BodyEnd = Color.FromArgb(198, 86, 36),
        ApplePrimary = Color.FromArgb(245, 62, 66),
        AppleGlow = Color.FromArgb(100, 245, 62, 66),
        HudPanelBg = Color.FromArgb(215, 14, 34, 24),
        HudAccent = Color.FromArgb(110, 231, 135),
        TextPrimary = Color.FromArgb(240, 252, 244),
        TextMuted = Color.FromArgb(156, 198, 168)
    };
}
