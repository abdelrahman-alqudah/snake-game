using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using SnakeGame.Core;
using SnakeGame.Entities;
using SnakeGame.Services;

namespace SnakeGame.Rendering;

public sealed record UiHitRegion(RectangleF Bounds, string ActionId, object? Payload = null);

public sealed record DebugTelemetry(
    float Fps,
    float FrameTimeMs,
    float TickIntervalMs,
    float Alpha,
    int ParticleCount,
    int FoodCount,
    int HazardCount,
    GridPoint? AiTarget,
    int AiSpaceEstimate);

/// <summary>
/// High-craft 60 FPS GDI+ arcade renderer with live attract-mode backdrop, sub-cell interpolation,
/// clean tactical HUD, and humanized interactive menus.
/// </summary>
public sealed class GameRenderer : IDisposable
{
    private const float TopHudHeight = 80f;
    private const float BottomStripHeight = 28f;
    private static readonly HashSet<GridPoint> EmptyObstacles = [];

    private Bitmap? _arenaCache;
    private int _cachedCellSize;
    private ThemeId _cachedTheme;
    private int _cachedObstacleSignature;

    private readonly Font _titleHeroFont = new("Segoe UI", 30f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _hudBigFont = new("Segoe UI", 22f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _hudLabelFont = new("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _cardTitleFont = new("Segoe UI", 16f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _bodyFont = new("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font _smallBoldFont = new("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _smallMutedFont = new("Segoe UI", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font _floatingFont = new("Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel);

    private readonly StringFormat _centerFormat = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center
    };

    private readonly StringFormat _leftCenterFormat = new()
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center
    };

    private readonly StringFormat _rightCenterFormat = new()
    {
        Alignment = StringAlignment.Far,
        LineAlignment = StringAlignment.Center
    };

    public List<UiHitRegion> HitRegions { get; } = [];
    public PointF HoverPoint { get; set; } = new(-9999f, -9999f);
    public bool ShowDebugOverlay { get; set; }

    public static string GetFriendlyModeName(GameMode mode) => mode switch
    {
        GameMode.Classic => "Classic Snake",
        GameMode.Overdrive => "Overdrive",
        GameMode.Campaign => "Campaign",
        GameMode.SurvivalBlitz => "Time Attack",
        GameMode.CyberDuel => "Versus",
        _ => mode.ToString()
    };

    public void Render(Graphics g, Size viewportSize, GameEngine engine, DebugTelemetry telemetry)
    {
        if (viewportSize.Width < 32 || viewportSize.Height < 32) return;

        HitRegions.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        ThemePalette palette = ThemePalette.Get(engine.ActiveTheme);

        // 1. Full window background gradient
        var fullRect = new RectangleF(0, 0, viewportSize.Width, viewportSize.Height);
        using (var bgBrush = new LinearGradientBrush(fullRect, palette.OuterBgTop, palette.OuterBgBottom, LinearGradientMode.Vertical))
        {
            g.FillRectangle(bgBrush, fullRect);
        }

        bool isMenuScreen = engine.State is GameState.TitleMenu or GameState.AchievementsView or GameState.ControlsHelp;

        if (isMenuScreen)
        {
            RenderMenuBackdrop(g, viewportSize, palette, engine);
        }
        else
        {
            RenderActiveArena(g, viewportSize, palette, engine, telemetry);
        }

        // Achievement toast banner
        if (!string.IsNullOrEmpty(engine.AchievementToastText))
        {
            DrawAchievementToast(g, viewportSize, palette, engine.AchievementToastText, isMenuScreen);
        }

        // Modal / Menu Overlays
        switch (engine.State)
        {
            case GameState.TitleMenu:
                DrawTitleMenu(g, viewportSize, palette, engine);
                break;
            case GameState.Paused:
                DrawPauseOverlay(g, viewportSize, palette, engine);
                break;
            case GameState.StageClear:
                DrawStageClearOverlay(g, viewportSize, palette, engine);
                break;
            case GameState.GameOver:
            case GameState.Victory:
                DrawEndRunOverlay(g, viewportSize, palette, engine);
                break;
            case GameState.AchievementsView:
                DrawAchievementsOverlay(g, viewportSize, palette, engine);
                break;
            case GameState.ControlsHelp:
                DrawControlsOverlay(g, viewportSize, palette);
                break;
        }

        if (ShowDebugOverlay)
        {
            DrawDebugTelemetryPanel(g, viewportSize, engine, telemetry);
        }
    }

    private void RenderMenuBackdrop(Graphics g, Size viewportSize, ThemePalette palette, GameEngine engine)
    {
        float availW = Math.Max(160f, viewportSize.Width - 28f);
        float availH = Math.Max(160f, viewportSize.Height - 28f);
        int cellSize = Math.Max(10, (int)Math.Floor(Math.Min(availW / GameConfig.GridWidth, availH / GameConfig.GridHeight)));

        float arenaW = cellSize * GameConfig.GridWidth;
        float arenaH = cellSize * GameConfig.GridHeight;
        float arenaX = (viewportSize.Width - arenaW) * 0.5f;
        float arenaY = (viewportSize.Height - arenaH) * 0.5f;

        EnsureArenaCache(cellSize, palette, EmptyObstacles);
        if (_arenaCache != null)
        {
            g.DrawImageUnscaled(_arenaCache, (int)Math.Round(arenaX), (int)Math.Round(arenaY));
        }

        var saved = g.Save();
        g.TranslateTransform(arenaX, arenaY);
        g.SetClip(new RectangleF(0, 0, arenaW, arenaH));

        DrawFoodsList(g, cellSize, palette, engine.AttractFoods, engine.TitleAnimationTime);
        DrawSnake(g, cellSize, engine.AttractSnake, palette.Snake1Head, palette.Snake1BodyStart, palette.Snake1BodyEnd, engine, engine.AttractAlpha);
        DrawParticlesAndShockwaves(g, cellSize, engine);

        g.Restore(saved);
    }

    private void RenderActiveArena(Graphics g, Size viewportSize, ThemePalette palette, GameEngine engine, DebugTelemetry telemetry)
    {
        float availW = Math.Max(160f, viewportSize.Width - 40f);
        float availH = Math.Max(160f, viewportSize.Height - TopHudHeight - BottomStripHeight - 24f);
        int cellSize = Math.Max(10, (int)Math.Floor(Math.Min(availW / GameConfig.GridWidth, availH / GameConfig.GridHeight)));

        float arenaW = cellSize * GameConfig.GridWidth;
        float arenaH = cellSize * GameConfig.GridHeight;
        float arenaX = (viewportSize.Width - arenaW) * 0.5f;
        float arenaY = TopHudHeight + (availH - arenaH) * 0.5f + 8f;

        var arenaRect = new RectangleF(arenaX + engine.Effects.ShakeOffsetX, arenaY + engine.Effects.ShakeOffsetY, arenaW, arenaH);

        DrawTopHud(g, viewportSize, palette, engine);

        EnsureArenaCache(cellSize, palette, engine.Obstacles);
        if (_arenaCache != null)
        {
            g.DrawImageUnscaled(_arenaCache, (int)Math.Round(arenaRect.X), (int)Math.Round(arenaRect.Y));
        }

        DrawArenaBorder(g, arenaRect, palette, engine);

        var savedState = g.Save();
        g.TranslateTransform(arenaRect.X, arenaRect.Y);
        g.SetClip(new RectangleF(0, 0, arenaW, arenaH));

        DrawPortals(g, cellSize, engine);
        DrawHazards(g, cellSize, engine);
        DrawFoodsList(g, cellSize, palette, engine.Foods, engine.TitleAnimationTime);
        DrawAfterimages(g, cellSize, engine);

        float playAlpha = engine.State == GameState.Playing ? engine.InterpolationAlpha : 1f;
        if (engine.SecondarySnake != null && engine.SecondarySnake.IsAlive)
        {
            DrawSnake(g, cellSize, engine.SecondarySnake, palette.Snake2Head, palette.Snake2BodyStart, palette.Snake2BodyEnd, engine, playAlpha);
        }
        if (engine.PrimarySnake.IsAlive || engine.State == GameState.GameOver || engine.State == GameState.Victory)
        {
            DrawSnake(g, cellSize, engine.PrimarySnake, palette.Snake1Head, palette.Snake1BodyStart, palette.Snake1BodyEnd, engine, playAlpha);
        }

        DrawParticlesAndShockwaves(g, cellSize, engine);
        DrawFloatingTexts(g, cellSize, engine);

        if (ShowDebugOverlay && engine.SelectedMode == GameMode.CyberDuel && telemetry.AiTarget.HasValue && engine.SecondarySnake != null)
        {
            DrawAiDebugVector(g, cellSize, engine.SecondarySnake.Head, telemetry.AiTarget.Value);
        }

        g.Restore(savedState);

        DrawBottomStatusStrip(g, viewportSize, palette);
    }

    private void EnsureArenaCache(int cellSize, ThemePalette palette, HashSet<GridPoint> obstacles)
    {
        int signature = 17;
        foreach (var o in obstacles)
        {
            signature = unchecked(signature * 31 + o.GetHashCode());
        }

        if (_arenaCache != null && _cachedCellSize == cellSize && _cachedTheme == palette.Id && _cachedObstacleSignature == signature)
        {
            return;
        }

        _arenaCache?.Dispose();
        int width = Math.Max(1, cellSize * GameConfig.GridWidth);
        int height = Math.Max(1, cellSize * GameConfig.GridHeight);
        _arenaCache = new Bitmap(width, height);
        _cachedCellSize = cellSize;
        _cachedTheme = palette.Id;
        _cachedObstacleSignature = signature;

        using var g = Graphics.FromImage(_arenaCache);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using var primaryBrush = new SolidBrush(palette.ArenaBgPrimary);
        using var secondaryBrush = new SolidBrush(palette.ArenaBgSecondary);
        g.FillRectangle(primaryBrush, 0, 0, width, height);

        for (int x = 0; x < GameConfig.GridWidth; x++)
        {
            for (int y = 0; y < GameConfig.GridHeight; y++)
            {
                if (((x + y) & 1) == 1)
                {
                    g.FillRectangle(secondaryBrush, x * cellSize, y * cellSize, cellSize, cellSize);
                }
            }
        }

        using var gridPen = new Pen(palette.GridLine, 1f);
        for (int x = 1; x < GameConfig.GridWidth; x++)
        {
            g.DrawLine(gridPen, x * cellSize, 0, x * cellSize, height);
        }
        for (int y = 1; y < GameConfig.GridHeight; y++)
        {
            g.DrawLine(gridPen, 0, y * cellSize, width, y * cellSize);
        }

        using var wallBrush = new SolidBrush(palette.ObstacleFill);
        using var wallBorderPen = new Pen(palette.ObstacleHighlight, 1.5f);
        foreach (var wall in obstacles)
        {
            var r = new RectangleF(wall.X * cellSize + 1.5f, wall.Y * cellSize + 1.5f, cellSize - 3f, cellSize - 3f);
            using var path = CreateRoundedRect(r, Math.Max(3f, cellSize * 0.18f));
            g.FillPath(wallBrush, path);
            g.DrawPath(wallBorderPen, path);

            using var innerPen = new Pen(Color.FromArgb(70, palette.ObstacleHighlight), 1f);
            g.DrawLine(innerPen, r.Left + 4, r.Top + 4, r.Right - 4, r.Bottom - 4);
            g.DrawLine(innerPen, r.Right - 4, r.Top + 4, r.Left + 4, r.Bottom - 4);
        }
    }

    private static void DrawArenaBorder(Graphics g, RectangleF arenaRect, ThemePalette palette, GameEngine engine)
    {
        Color borderColor = engine.IsFeverActive
            ? Color.FromArgb(255, (int)(120 + 115 * MathF.Sin(engine.TitleAnimationTime * 10f)), 60)
            : palette.ArenaBorder;

        using var outerGlowPen = new Pen(Color.FromArgb(75, borderColor), 6f);
        g.DrawRectangle(outerGlowPen, arenaRect.X - 1f, arenaRect.Y - 1f, arenaRect.Width + 2f, arenaRect.Height + 2f);

        using var crispPen = new Pen(borderColor, 2f);
        g.DrawRectangle(crispPen, arenaRect.X, arenaRect.Y, arenaRect.Width, arenaRect.Height);
    }

    private void DrawTopHud(Graphics g, Size viewport, ThemePalette palette, GameEngine engine)
    {
        var hudRect = new RectangleF(16f, 10f, viewport.Width - 32f, TopHudHeight - 16f);
        using var panelBrush = new SolidBrush(palette.HudPanelBg);
        using var panelPath = CreateRoundedRect(hudRect, 12f);
        g.FillPath(panelBrush, panelPath);
        using var borderPen = new Pen(Color.FromArgb(90, palette.HudAccent), 1.3f);
        g.DrawPath(borderPen, panelPath);

        int highScore = engine.ProfileService.Profile.GetHighScore(engine.SelectedMode);
        using var primaryBrush = new SolidBrush(palette.TextPrimary);
        using var mutedBrush = new SolidBrush(palette.TextMuted);
        using var accentBrush = new SolidBrush(palette.HudAccent);

        g.DrawString("Score", _hudLabelFont, mutedBrush, hudRect.X + 18f, hudRect.Y + 8f);
        g.DrawString(engine.PrimarySnake.Score.ToString("N0"), _hudBigFont, primaryBrush, hudRect.X + 16f, hudRect.Y + 25f);

        g.DrawString($"Best ({GetFriendlyModeName(engine.SelectedMode)})", _hudLabelFont, mutedBrush, hudRect.X + 132f, hudRect.Y + 8f);
        g.DrawString(Math.Max(highScore, engine.PrimarySnake.Score).ToString("N0"), _hudBigFont, accentBrush, hudRect.X + 130f, hudRect.Y + 25f);

        float centerX = hudRect.X + hudRect.Width * 0.50f;
        if (engine.SelectedMode == GameMode.CyberDuel && engine.SecondarySnake != null)
        {
            using var p2Brush = new SolidBrush(palette.Snake2Head);
            g.DrawString(engine.SecondarySnake.Name, _hudLabelFont, p2Brush, centerX - 105f, hudRect.Y + 8f);
            g.DrawString($"{engine.SecondarySnake.Score:N0} pts  ·  Length {engine.SecondarySnake.Length}", _cardTitleFont, primaryBrush, centerX - 105f, hudRect.Y + 29f);
        }
        else if (engine.SelectedMode == GameMode.SurvivalBlitz)
        {
            Color clockColor = engine.RemainingBlitzTime <= 15f ? Color.FromArgb(255, 85, 95) : Color.Gold;
            g.DrawString("Time Left", _hudLabelFont, mutedBrush, centerX - 80f, hudRect.Y + 8f);
            using var clockBrush = new SolidBrush(clockColor);
            g.DrawString($"{engine.RemainingBlitzTime:0.0}s", _hudBigFont, clockBrush, centerX - 80f, hudRect.Y + 25f);
        }
        else if (engine.SelectedMode == GameMode.Campaign)
        {
            g.DrawString(engine.StageInfo.Title, _hudLabelFont, accentBrush, centerX - 130f, hudRect.Y + 8f);
            float pct = Math.Clamp(engine.PrimarySnake.ApplesEaten / (float)engine.StageInfo.TargetApples, 0f, 1f);
            DrawProgressMeter(g, new RectangleF(centerX - 130f, hudRect.Y + 30f, 220f, 18f), pct, palette.HudAccent, $"Apples {engine.PrimarySnake.ApplesEaten} / {engine.StageInfo.TargetApples}");
        }
        else
        {
            string comboLabel = engine.IsFeverActive ? $"Fever x{engine.ComboCount}!" : $"Combo x{engine.ComboCount}";
            Color comboColor = engine.IsFeverActive ? Color.Gold : palette.HudAccent;
            using var comboBrush = new SolidBrush(comboColor);
            g.DrawString(comboLabel, _hudLabelFont, comboBrush, centerX - 135f, hudRect.Y + 8f);
            float comboRatio = engine.ComboTimer > 0f ? Math.Clamp(engine.ComboTimer / GameConfig.ComboWindowSeconds, 0f, 1f) : 0f;
            DrawProgressMeter(g, new RectangleF(centerX - 135f, hudRect.Y + 30f, 120f, 14f), comboRatio, comboColor, string.Empty);

            if (engine.SelectedMode != GameMode.Classic)
            {
                g.DrawString("Dash (Shift)", _hudLabelFont, mutedBrush, centerX + 5f, hudRect.Y + 8f);
                DrawProgressMeter(g, new RectangleF(centerX + 5f, hudRect.Y + 30f, 155f, 14f), engine.PrimarySnake.OverdriveEnergy / GameConfig.MaxOverdriveEnergy, Color.FromArgb(0, 238, 255), $"{(int)engine.PrimarySnake.OverdriveEnergy}%");
            }
            else
            {
                g.DrawString("Length", _hudLabelFont, mutedBrush, centerX + 20f, hudRect.Y + 8f);
                g.DrawString($"{engine.PrimarySnake.Length}", _hudBigFont, primaryBrush, centerX + 20f, hudRect.Y + 25f);
            }
        }

        float rightX = hudRect.Right - 270f;
        DrawActivePowerUpPills(g, new PointF(rightX, hudRect.Y + 15f), engine.PrimarySnake);

        var pauseBtn = new RectangleF(hudRect.Right - 102f, hudRect.Y + 14f, 88f, 36f);
        string pauseLabel = engine.State == GameState.Playing ? "Pause" : (engine.State == GameState.Paused ? "Resume" : "Menu");
        DrawActionButton(g, pauseBtn, pauseLabel, "HUD_PAUSE", palette, primary: false);
    }

    private void DrawProgressMeter(Graphics g, RectangleF rect, float ratio, Color fillColor, string overlayText)
    {
        using var trackBrush = new SolidBrush(Color.FromArgb(40, 255, 255, 255));
        using var trackPath = CreateRoundedRect(rect, rect.Height * 0.45f);
        g.FillPath(trackBrush, trackPath);

        float fillW = Math.Max(0f, rect.Width * Math.Clamp(ratio, 0f, 1f));
        if (fillW > 2f)
        {
            var fillRect = new RectangleF(rect.X, rect.Y, fillW, rect.Height);
            using var fillBrush = new SolidBrush(fillColor);
            using var fillPath = CreateRoundedRect(fillRect, rect.Height * 0.45f);
            g.FillPath(fillBrush, fillPath);
        }

        if (!string.IsNullOrEmpty(overlayText))
        {
            using var textBrush = new SolidBrush(Color.White);
            g.DrawString(overlayText, _smallBoldFont, textBrush, rect, _centerFormat);
        }
    }

    private void DrawActivePowerUpPills(Graphics g, PointF origin, SnakeEntity snake)
    {
        float x = origin.X;
        if (snake.HasShield)
        {
            DrawMiniPill(g, new RectangleF(x, origin.Y, 68f, 24f), Color.Cyan, "Shield");
            x -= 74f;
        }
        if (snake.GhostTimer > 0f)
        {
            DrawMiniPill(g, new RectangleF(x, origin.Y, 74f, 24f), Color.FromArgb(200, 130, 255), $"Ghost {snake.GhostTimer:0.0}s");
            x -= 80f;
        }
        if (snake.MagnetTimer > 0f)
        {
            DrawMiniPill(g, new RectangleF(x, origin.Y, 76f, 24f), Color.FromArgb(255, 168, 70), $"Magnet {snake.MagnetTimer:0.0}s");
            x -= 82f;
        }
        if (snake.ChronoTimer > 0f)
        {
            DrawMiniPill(g, new RectangleF(x, origin.Y, 72f, 24f), Color.FromArgb(95, 255, 185), $"Slow {snake.ChronoTimer:0.0}s");
        }
    }

    private void DrawMiniPill(Graphics g, RectangleF rect, Color color, string text)
    {
        using var bgBrush = new SolidBrush(Color.FromArgb(45, color));
        using var borderPen = new Pen(color, 1.3f);
        using var path = CreateRoundedRect(rect, 8f);
        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);
        using var textBrush = new SolidBrush(Color.White);
        g.DrawString(text, _smallBoldFont, textBrush, rect, _centerFormat);
    }

    private void DrawPortals(Graphics g, int cellSize, GameEngine engine)
    {
        float time = engine.TitleAnimationTime;
        foreach (var portal in engine.Portals)
        {
            DrawSinglePortal(g, cellSize, portal.EntryA, portal.AccentColor, time + portal.PulseOffset);
            DrawSinglePortal(g, cellSize, portal.EntryB, portal.AccentColor, time + portal.PulseOffset + 0.8f);
        }
    }

    private static void DrawSinglePortal(Graphics g, int cellSize, GridPoint cell, Color color, float time)
    {
        PointF c = cell.ToCenterPointF(cellSize);
        float rOuter = cellSize * 0.44f;
        float rInner = cellSize * (0.24f + 0.05f * MathF.Sin(time * 6f));

        using var glowBrush = new SolidBrush(Color.FromArgb(55, color));
        g.FillEllipse(glowBrush, c.X - rOuter, c.Y - rOuter, rOuter * 2, rOuter * 2);

        using var ringPen = new Pen(color, 2.2f);
        float startAngle = (time * 160f) % 360f;
        g.DrawArc(ringPen, c.X - rOuter, c.Y - rOuter, rOuter * 2, rOuter * 2, startAngle, 250f);

        using var innerPen = new Pen(Color.White, 1.6f);
        g.DrawArc(innerPen, c.X - rInner, c.Y - rInner, rInner * 2, rInner * 2, -startAngle * 1.4f, 210f);
    }

    private static void DrawHazards(Graphics g, int cellSize, GameEngine engine)
    {
        foreach (var hazard in engine.Hazards)
        {
            if (!hazard.HasImpacted)
            {
                float pulse = 0.5f + 0.5f * MathF.Sin(engine.ElapsedGameTime * 18f);
                int alpha = (int)(85 + 115 * pulse);
                using var warnBrush = new SolidBrush(Color.FromArgb(alpha, 255, 55, 75));
                using var warnPen = new Pen(Color.FromArgb(220, 255, 90, 90), 1.8f);

                foreach (var cell in hazard.GetFootprint())
                {
                    var r = new RectangleF(cell.X * cellSize + 2f, cell.Y * cellSize + 2f, cellSize - 4f, cellSize - 4f);
                    g.FillRectangle(warnBrush, r);
                    g.DrawRectangle(warnPen, r.X, r.Y, r.Width, r.Height);
                }

                PointF c = hazard.Center.ToCenterPointF(cellSize);
                float t = Math.Clamp(hazard.WarningTimer / GameConfig.MeteorWarningDuration, 0f, 1f);
                float rad = cellSize * (0.4f + t * 1.4f);
                g.DrawEllipse(warnPen, c.X - rad, c.Y - rad, rad * 2, rad * 2);
            }
            else
            {
                using var craterBrush = new SolidBrush(Color.FromArgb(195, 72, 26, 22));
                using var lavaPen = new Pen(Color.FromArgb(255, 130, 50), 2f);
                foreach (var cell in hazard.GetFootprint())
                {
                    var r = new RectangleF(cell.X * cellSize + 1.5f, cell.Y * cellSize + 1.5f, cellSize - 3f, cellSize - 3f);
                    g.FillRectangle(craterBrush, r);
                    g.DrawRectangle(lavaPen, r.X, r.Y, r.Width, r.Height);
                }
            }
        }
    }

    private void DrawFoodsList(Graphics g, int cellSize, ThemePalette palette, IReadOnlyList<FoodItem> foods, float time)
    {
        foreach (var food in foods)
        {
            float slide = food.MagnetSlideProgress;
            float gx = food.VisualPrevPos.X + (food.Position.X - food.VisualPrevPos.X) * slide;
            float gy = food.VisualPrevPos.Y + (food.Position.Y - food.VisualPrevPos.Y) * slide;
            PointF center = new((gx + 0.5f) * cellSize, (gy + 0.5f) * cellSize);
            float pulse = 1f + 0.09f * MathF.Sin(time * 6.5f + food.SpawnTime);

            switch (food.Kind)
            {
                case FoodKind.StandardApple:
                {
                    float r = cellSize * 0.34f * pulse;
                    using var glow = new SolidBrush(palette.AppleGlow);
                    g.FillEllipse(glow, center.X - r * 1.45f, center.Y - r * 1.45f, r * 2.9f, r * 2.9f);
                    using var body = new SolidBrush(palette.ApplePrimary);
                    g.FillEllipse(body, center.X - r, center.Y - r, r * 2f, r * 2f);
                    using var highlight = new SolidBrush(Color.FromArgb(180, Color.White));
                    g.FillEllipse(highlight, center.X - r * 0.45f, center.Y - r * 0.55f, r * 0.45f, r * 0.45f);
                    using var stemPen = new Pen(Color.FromArgb(110, 235, 130), 2f);
                    g.DrawLine(stemPen, center.X, center.Y - r * 0.9f, center.X + r * 0.35f, center.Y - r * 1.3f);
                    break;
                }

                case FoodKind.GoldenApple:
                {
                    float r = cellSize * 0.38f * pulse;
                    using var glow = new SolidBrush(Color.FromArgb(95, 255, 215, 0));
                    g.FillEllipse(glow, center.X - r * 1.65f, center.Y - r * 1.65f, r * 3.3f, r * 3.3f);
                    using var body = new SolidBrush(Color.FromArgb(255, 215, 45));
                    g.FillEllipse(body, center.X - r, center.Y - r, r * 2f, r * 2f);
                    using var rim = new Pen(Color.White, 1.5f);
                    g.DrawEllipse(rim, center.X - r, center.Y - r, r * 2f, r * 2f);
                    break;
                }

                default:
                {
                    (Color badgeColor, string code) = food.Kind switch
                    {
                        FoodKind.PowerShield => (Color.Cyan, "SH"),
                        FoodKind.PowerGhost => (Color.FromArgb(200, 125, 255), "GH"),
                        FoodKind.PowerMagnet => (Color.FromArgb(255, 165, 65), "MG"),
                        FoodKind.PowerChrono => (Color.FromArgb(95, 255, 185), "CR"),
                        _ => (Color.FromArgb(115, 240, 120), "TR")
                    };

                    float r = cellSize * 0.38f * pulse;
                    var box = new RectangleF(center.X - r, center.Y - r, r * 2f, r * 2f);
                    using var fill = new SolidBrush(Color.FromArgb(215, 18, 26, 44));
                    using var pen = new Pen(badgeColor, 2.1f);
                    using var path = CreateRoundedRect(box, r * 0.45f);
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);

                    using var textBrush = new SolidBrush(badgeColor);
                    g.DrawString(code, _smallBoldFont, textBrush, box, _centerFormat);
                    break;
                }
            }

            if (food.TimeRemaining.HasValue && food.Kind != FoodKind.StandardApple)
            {
                float maxLife = food.Kind == FoodKind.GoldenApple ? 9.5f : 11.5f;
                float frac = Math.Clamp(food.TimeRemaining.Value / maxLife, 0f, 1f);
                float ringR = cellSize * 0.46f;
                using var timerPen = new Pen(Color.FromArgb(180, Color.White), 1.5f);
                g.DrawArc(timerPen, center.X - ringR, center.Y - ringR, ringR * 2f, ringR * 2f, -90f, 360f * frac);
            }
        }
    }

    private static void DrawAfterimages(Graphics g, int cellSize, GameEngine engine)
    {
        foreach (var node in engine.Effects.Afterimages)
        {
            float alphaFrac = Math.Clamp(node.Life / node.MaxLife, 0f, 1f);
            int alpha = (int)(110 * alphaFrac);
            float r = cellSize * node.RadiusRatio * (0.6f + 0.4f * alphaFrac);
            float cx = node.CellCenter.X * cellSize;
            float cy = node.CellCenter.Y * cellSize;

            using var brush = new SolidBrush(Color.FromArgb(alpha, node.Color));
            g.FillEllipse(brush, cx - r, cy - r, r * 2f, r * 2f);
        }
    }

    private void DrawSnake(
        Graphics g,
        int cellSize,
        SnakeEntity snake,
        Color headColor,
        Color bodyStart,
        Color bodyEnd,
        GameEngine engine,
        float alpha)
    {
        if (snake.Segments.Count == 0) return;

        bool ghosted = snake.GhostTimer > 0f;
        bool graceFlicker = snake.InvulnerableGraceTimer > 0f && ((int)(engine.ElapsedGameTime * 16f) % 2 == 0);
        int baseAlpha = ghosted ? 135 : (graceFlicker ? 115 : 255);

        var points = new PointF[snake.Segments.Count];
        var warpedFlags = new bool[snake.Segments.Count];

        for (int i = 0; i < snake.Segments.Count; i++)
        {
            var seg = snake.Segments[i];
            warpedFlags[i] = seg.WarpedThisTick;

            float gx = seg.WarpedThisTick
                ? seg.Current.X
                : seg.Previous.X + (seg.Current.X - seg.Previous.X) * alpha;
            float gy = seg.WarpedThisTick
                ? seg.Current.Y
                : seg.Previous.Y + (seg.Current.Y - seg.Previous.Y) * alpha;

            points[i] = new PointF((gx + 0.5f) * cellSize, (gy + 0.5f) * cellSize);
        }

        for (int i = points.Length - 1; i >= 1; i--)
        {
            float t = i / (float)Math.Max(1, points.Length - 1);
            Color segColor = LerpColor(bodyStart, bodyEnd, t);
            float thickness = cellSize * (0.72f - 0.24f * t);

            if (!warpedFlags[i - 1])
            {
                using var spinePen = new Pen(Color.FromArgb(baseAlpha, segColor), thickness)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawLine(spinePen, points[i], points[i - 1]);
            }
            else
            {
                using var capBrush = new SolidBrush(Color.FromArgb(baseAlpha, segColor));
                g.FillEllipse(capBrush, points[i].X - thickness * 0.5f, points[i].Y - thickness * 0.5f, thickness, thickness);
            }
        }

        for (int i = points.Length - 1; i >= 1; i -= 2)
        {
            float t = i / (float)Math.Max(1, points.Length - 1);
            float r = cellSize * (0.14f - 0.04f * t);
            using var scaleBrush = new SolidBrush(Color.FromArgb((int)(baseAlpha * 0.35f), Color.White));
            g.FillEllipse(scaleBrush, points[i].X - r, points[i].Y - r, r * 2f, r * 2f);
        }

        PointF headPt = points[0];
        float headR = cellSize * 0.44f;

        if (snake.HasShield)
        {
            float shieldR = cellSize * 0.64f;
            using var shieldBrush = new SolidBrush(Color.FromArgb(40, Color.Cyan));
            using var shieldPen = new Pen(Color.FromArgb(215, Color.Cyan), 2f);
            g.FillEllipse(shieldBrush, headPt.X - shieldR, headPt.Y - shieldR, shieldR * 2f, shieldR * 2f);
            g.DrawEllipse(shieldPen, headPt.X - shieldR, headPt.Y - shieldR, shieldR * 2f, shieldR * 2f);
        }

        using (var headBrush = new SolidBrush(Color.FromArgb(baseAlpha, headColor)))
        {
            g.FillEllipse(headBrush, headPt.X - headR, headPt.Y - headR, headR * 2f, headR * 2f);
        }

        float tongueCycle = (engine.TitleAnimationTime * 2.2f) % 1.0f;
        GridPoint dirVec = GridPoint.FromDirection(snake.CurrentDirection);
        if (tongueCycle < 0.35f)
        {
            float reach = headR * (0.95f + 0.45f * MathF.Sin(tongueCycle / 0.35f * MathF.PI));
            PointF mouth = new(headPt.X + dirVec.X * headR * 0.8f, headPt.Y + dirVec.Y * headR * 0.8f);
            PointF tip = new(headPt.X + dirVec.X * reach, headPt.Y + dirVec.Y * reach);
            PointF perp = new(-dirVec.Y, dirVec.X);
            float fork = cellSize * 0.12f;

            using var tonguePen = new Pen(Color.FromArgb(baseAlpha, 255, 68, 108), 1.8f);
            g.DrawLine(tonguePen, mouth, tip);
            g.DrawLine(tonguePen, tip, new PointF(tip.X + dirVec.X * fork + perp.X * fork, tip.Y + dirVec.Y * fork + perp.Y * fork));
            g.DrawLine(tonguePen, tip, new PointF(tip.X + dirVec.X * fork - perp.X * fork, tip.Y + dirVec.Y * fork - perp.Y * fork));
        }

        PointF perpEye = new(-dirVec.Y, dirVec.X);
        float forwardOffset = headR * 0.25f;
        float sideOffset = headR * 0.46f;
        float eyeR = Math.Max(2f, cellSize * 0.12f);

        PointF leftEye = new(headPt.X + dirVec.X * forwardOffset + perpEye.X * sideOffset, headPt.Y + dirVec.Y * forwardOffset + perpEye.Y * sideOffset);
        PointF rightEye = new(headPt.X + dirVec.X * forwardOffset - perpEye.X * sideOffset, headPt.Y + dirVec.Y * forwardOffset - perpEye.Y * sideOffset);

        using var scleraBrush = new SolidBrush(Color.FromArgb(baseAlpha, Color.White));
        using var pupilBrush = new SolidBrush(Color.FromArgb(baseAlpha, 12, 16, 26));
        g.FillEllipse(scleraBrush, leftEye.X - eyeR, leftEye.Y - eyeR, eyeR * 2f, eyeR * 2f);
        g.FillEllipse(scleraBrush, rightEye.X - eyeR, rightEye.Y - eyeR, eyeR * 2f, eyeR * 2f);

        float pupilR = eyeR * 0.55f;
        g.FillEllipse(pupilBrush, leftEye.X + dirVec.X * 1.2f - pupilR, leftEye.Y + dirVec.Y * 1.2f - pupilR, pupilR * 2f, pupilR * 2f);
        g.FillEllipse(pupilBrush, rightEye.X + dirVec.X * 1.2f - pupilR, rightEye.Y + dirVec.Y * 1.2f - pupilR, pupilR * 2f, pupilR * 2f);
    }

    private static void DrawParticlesAndShockwaves(Graphics g, int cellSize, GameEngine engine)
    {
        foreach (var ring in engine.Effects.Shockwaves)
        {
            float frac = Math.Clamp(ring.Life / ring.MaxLife, 0f, 1f);
            int alpha = (int)(220 * frac);
            float rad = ring.Radius * cellSize;
            float cx = ring.Center.X * cellSize;
            float cy = ring.Center.Y * cellSize;

            using var pen = new Pen(Color.FromArgb(alpha, ring.Color), Math.Max(1f, ring.Thickness * frac));
            g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2f, rad * 2f);
        }

        foreach (var p in engine.Effects.Particles)
        {
            float frac = Math.Clamp(p.Life / p.MaxLife, 0f, 1f);
            int alpha = (int)(245 * frac);
            float size = Math.Max(1.5f, p.Size * frac);
            float px = p.Position.X * cellSize;
            float py = p.Position.Y * cellSize;

            using var brush = new SolidBrush(Color.FromArgb(alpha, p.Color));
            if (p.IsSquare)
            {
                g.FillRectangle(brush, px - size * 0.5f, py - size * 0.5f, size, size);
            }
            else
            {
                g.FillEllipse(brush, px - size * 0.5f, py - size * 0.5f, size, size);
            }
        }
    }

    private void DrawFloatingTexts(Graphics g, int cellSize, GameEngine engine)
    {
        foreach (var ft in engine.Effects.FloatingTexts)
        {
            float frac = Math.Clamp(ft.Life / ft.MaxLife, 0f, 1f);
            int alpha = (int)(255 * Math.Min(1f, frac * 1.4f));
            float px = ft.Position.X * cellSize;
            float py = ft.Position.Y * cellSize;

            using var shadowBrush = new SolidBrush(Color.FromArgb(alpha, 8, 12, 20));
            using var textBrush = new SolidBrush(Color.FromArgb(alpha, ft.Color));
            g.DrawString(ft.Text, _floatingFont, shadowBrush, px + 1f, py + 1f, _centerFormat);
            g.DrawString(ft.Text, _floatingFont, textBrush, px, py, _centerFormat);
        }
    }

    private static void DrawAiDebugVector(Graphics g, int cellSize, GridPoint head, GridPoint target)
    {
        PointF a = head.ToCenterPointF(cellSize);
        PointF b = target.ToCenterPointF(cellSize);
        using var pen = new Pen(Color.FromArgb(190, Color.Yellow), 1.8f) { DashStyle = DashStyle.Dash };
        g.DrawLine(pen, a, b);
        g.DrawRectangle(pen, target.X * cellSize + 3f, target.Y * cellSize + 3f, cellSize - 6f, cellSize - 6f);
    }

    private void DrawBottomStatusStrip(Graphics g, Size viewport, ThemePalette palette)
    {
        using var mutedBrush = new SolidBrush(Color.FromArgb(190, palette.TextMuted));
        string info = "P: Pause   ·   R: Restart   ·   T: Theme   ·   M: Sound   ·   V: Screen Shake   ·   F11: Fullscreen";
        var rect = new RectangleF(16f, viewport.Height - BottomStripHeight, viewport.Width - 32f, BottomStripHeight - 2f);
        g.DrawString(info, _smallMutedFont, mutedBrush, rect, _centerFormat);
    }

    private void DrawAchievementToast(Graphics g, Size viewport, ThemePalette palette, string text, bool isMenuScreen)
    {
        float w = 360f;
        float h = 36f;
        float y = isMenuScreen ? 18f : TopHudHeight + 12f;
        var rect = new RectangleF((viewport.Width - w) * 0.5f, y, w, h);
        using var bg = new SolidBrush(Color.FromArgb(238, 16, 26, 48));
        using var border = new Pen(Color.Gold, 1.8f);
        using var path = CreateRoundedRect(rect, 10f);
        g.FillPath(bg, path);
        g.DrawPath(border, path);
        using var textBrush = new SolidBrush(Color.Gold);
        g.DrawString(text, _smallBoldFont, textBrush, rect, _centerFormat);
    }

    private void DrawTitleMenu(Graphics g, Size viewport, ThemePalette palette, GameEngine engine)
    {
        // Soft translucent vignette over the living attract-mode snake backdrop
        using var backdrop = new SolidBrush(Color.FromArgb(168, 8, 12, 22));
        g.FillRectangle(backdrop, 0, 0, viewport.Width, viewport.Height);

        float panelW = Math.Min(920f, viewport.Width - 48f);
        float panelH = Math.Min(600f, viewport.Height - 40f);
        var panel = new RectangleF((viewport.Width - panelW) * 0.5f, (viewport.Height - panelH) * 0.5f, panelW, panelH);

        using var cardBg = new SolidBrush(Color.FromArgb(240, 15, 21, 36));
        using var cardBorder = new Pen(Color.FromArgb(115, palette.HudAccent), 1.8f);
        using var cardPath = CreateRoundedRect(panel, 20f);
        g.FillPath(cardBg, cardPath);
        g.DrawPath(cardBorder, cardPath);

        // Header with handcrafted Snake & Apple emblem
        float padX = 32f;
        DrawMenuEmblem(g, new RectangleF(panel.X + padX, panel.Y + 24f, 52f, 52f), palette);

        using var primaryBrush = new SolidBrush(palette.TextPrimary);
        using var mutedBrush = new SolidBrush(palette.TextMuted);
        using var accentBrush = new SolidBrush(palette.HudAccent);

        g.DrawString("Snake", _titleHeroFont, primaryBrush, panel.X + padX + 66f, panel.Y + 20f);

        // Warm pill badge next to title
        var editionRect = new RectangleF(panel.X + padX + 164f, panel.Y + 27f, 126f, 24f);
        using (var badgeFill = new SolidBrush(Color.FromArgb(42, palette.HudAccent)))
        using (var badgePen = new Pen(Color.FromArgb(155, palette.HudAccent), 1.2f))
        using (var badgePath = CreateRoundedRect(editionRect, 12f))
        {
            g.FillPath(badgeFill, badgePath);
            g.DrawPath(badgePen, badgePath);
            g.DrawString("Overdrive Edition", _smallBoldFont, accentBrush, editionRect, _centerFormat);
        }

        g.DrawString("Pick a mode below — play the classic rules or try an arcade twist.", _bodyFont, mutedBrush, panel.X + padX + 68f, panel.Y + 58f);

        // Main two-column split
        float contentTop = panel.Y + 98f;
        float contentBottom = panel.Bottom - 68f;
        float contentH = contentBottom - contentTop;

        float leftColW = MathF.Round((panel.Width - padX * 2f) * 0.39f);
        float colGap = 22f;
        float rightColX = panel.X + padX + leftColW + colGap;
        float rightColW = panel.Right - padX - rightColX;

        // Left Column: 5 stacked tactile mode buttons
        var modes = new (GameMode Mode, string Title, string Tagline)[]
        {
            (GameMode.Classic, "Classic Snake", "The original rules"),
            (GameMode.Overdrive, "Overdrive", "Dash, portals & power-ups"),
            (GameMode.Campaign, "Campaign", "5 handcrafted stages"),
            (GameMode.SurvivalBlitz, "Time Attack", "90-second score rush"),
            (GameMode.CyberDuel, "Versus", "vs CPU or 2 Players")
        };

        float rowGap = 10f;
        float rowH = (contentH - rowGap * (modes.Length - 1)) / modes.Length;

        for (int i = 0; i < modes.Length; i++)
        {
            var rect = new RectangleF(panel.X + padX, contentTop + i * (rowH + rowGap), leftColW, rowH);
            bool selected = engine.SelectedMode == modes[i].Mode;
            bool hovered = rect.Contains(HoverPoint);

            Color fillCol = selected
                ? Color.FromArgb(52, palette.HudAccent)
                : (hovered ? Color.FromArgb(225, 26, 36, 58) : Color.FromArgb(185, 20, 28, 46));
            Color borderCol = selected
                ? palette.HudAccent
                : (hovered ? Color.FromArgb(150, palette.TextPrimary) : Color.FromArgb(55, palette.TextMuted));

            using var rBg = new SolidBrush(fillCol);
            using var rPen = new Pen(borderCol, selected ? 1.8f : 1.1f);
            using var rPath = CreateRoundedRect(rect, 12f);
            g.FillPath(rBg, rPath);
            g.DrawPath(rPen, rPath);

            if (selected)
            {
                var bar = new RectangleF(rect.X + 4f, rect.Y + 10f, 4f, rect.Height - 20f);
                using var barPath = CreateRoundedRect(bar, 2f);
                g.FillPath(accentBrush, barPath);
            }

            using var titleCol = new SolidBrush(selected ? palette.TextPrimary : Color.FromArgb(220, palette.TextPrimary));
            g.DrawString(modes[i].Title, _cardTitleFont, titleCol, new RectangleF(rect.X + 18f, rect.Y + 10f, rect.Width - 46f, 22f), _leftCenterFormat);
            g.DrawString(modes[i].Tagline, _smallMutedFont, mutedBrush, new RectangleF(rect.X + 18f, rect.Y + 34f, rect.Width - 46f, 20f), _leftCenterFormat);

            // Subtle right chevron
            using var chevBrush = new SolidBrush(selected ? palette.HudAccent : Color.FromArgb(110, palette.TextMuted));
            g.DrawString("›", _hudBigFont, chevBrush, new RectangleF(rect.Right - 28f, rect.Y, 20f, rect.Height), _centerFormat);

            HitRegions.Add(new UiHitRegion(rect, "SELECT_MODE", modes[i].Mode));
        }

        // Right Column: Spotlight Detail & Launch Card
        var detailRect = new RectangleF(rightColX, contentTop, rightColW, contentH);
        using (var dBg = new SolidBrush(Color.FromArgb(205, 19, 27, 45)))
        using (var dPen = new Pen(Color.FromArgb(65, palette.TextMuted), 1.2f))
        using (var dPath = CreateRoundedRect(detailRect, 16f))
        {
            g.FillPath(dBg, dPath);
            g.DrawPath(dPen, dPath);
        }

        float dPad = 24f;
        var artRect = new RectangleF(detailRect.X + dPad, detailRect.Y + 20f, detailRect.Width - dPad * 2f, 118f);
        DrawModeSpotlightArtwork(g, artRect, engine.SelectedMode, palette, engine);

        string friendlyName = GetFriendlyModeName(engine.SelectedMode);
        string fullDescription = engine.SelectedMode switch
        {
            GameMode.Classic => "Pure traditional Snake. Eat apples to grow longer and beat your high score while avoiding the walls and your own tail.",
            GameMode.Overdrive => "Hold Shift to dash, chain quick pickups for combo multipliers, slip through portals, dodge meteors, and grab five tactical power-ups.",
            GameMode.Campaign => "Clear five handcrafted arena stages with escalating layouts, warp portals, and apple quotas culminating in The Citadel.",
            GameMode.SurvivalBlitz => "Race a 90-second countdown clock. Standard apples add +2s and golden apples add +5s — keep your streak alive!",
            GameMode.CyberDuel => "Go head-to-head for apples and space. Trap your opponent into crashing or finish ahead on points.",
            _ => string.Empty
        };

        float textY = artRect.Bottom + 16f;
        g.DrawString(friendlyName, _hudBigFont, primaryBrush, detailRect.X + dPad, textY);
        g.DrawString(fullDescription, _bodyFont, mutedBrush, new RectangleF(detailRect.X + dPad, textY + 34f, detailRect.Width - dPad * 2f, 64f));

        // Versus opponent segmented toggle when CyberDuel is selected
        if (engine.SelectedMode == GameMode.CyberDuel)
        {
            float segY = textY + 96f;
            float segW = (detailRect.Width - dPad * 2f - 10f) * 0.5f;
            var aiRect = new RectangleF(detailRect.X + dPad, segY, segW, 34f);
            var p2Rect = new RectangleF(aiRect.Right + 10f, segY, segW, 34f);

            DrawSegmentChoice(g, aiRect, "Solo vs CPU", engine.DuelMode == DuelOpponentMode.AiRival, "SELECT_DUEL_AI", palette);
            DrawSegmentChoice(g, p2Rect, "2 Players", engine.DuelMode == DuelOpponentMode.LocalPlayer2, "SELECT_DUEL_2P", palette);
        }

        // Personal best line above Play button
        int best = engine.ProfileService.Profile.GetHighScore(engine.SelectedMode);
        string bestLabel = best > 0 ? $"Personal best: {best:N0}" : "No score set yet";
        float playBtnY = detailRect.Bottom - 70f;
        g.DrawString(bestLabel, _smallBoldFont, new SolidBrush(best > 0 ? Color.Gold : palette.TextMuted), detailRect.X + dPad, playBtnY - 28f);

        string playCta = engine.SelectedMode switch
        {
            GameMode.Classic => "Play Classic Snake",
            GameMode.Overdrive => "Play Overdrive",
            GameMode.Campaign => "Start Campaign",
            GameMode.SurvivalBlitz => "Start Time Attack",
            GameMode.CyberDuel => "Start Versus Match",
            _ => "Play"
        };

        var playRect = new RectangleF(detailRect.X + dPad, playBtnY, detailRect.Width - dPad * 2f, 48f);
        DrawPrimaryPlayButton(g, playRect, playCta, "START_GAME", palette);

        // Bottom Utility Pill Bar
        float barY = panel.Bottom - 50f;
        float btnGap = 10f;
        float quitW = 76f;
        float remainingW = panel.Width - padX * 2f - quitW - btnGap * 4f;
        float utilW = remainingW / 4f;
        float bx = panel.X + padX;

        DrawActionButton(g, new RectangleF(bx, barY, utilW, 34f), $"Theme: {palette.DisplayName}", "CYCLE_THEME", palette, primary: false);
        bx += utilW + btnGap;
        DrawActionButton(g, new RectangleF(bx, barY, utilW, 34f), engine.ProfileService.Profile.SoundEnabled ? "Sound: On" : "Sound: Off", "TOGGLE_AUDIO", palette, primary: false);
        bx += utilW + btnGap;
        DrawActionButton(g, new RectangleF(bx, barY, utilW, 34f), $"Achievements ({engine.ProfileService.Profile.UnlockedAchievements.Count}/10)", "OPEN_ACHIEVEMENTS", palette, primary: false);
        bx += utilW + btnGap;
        DrawActionButton(g, new RectangleF(bx, barY, utilW, 34f), "How to Play", "OPEN_CONTROLS", palette, primary: false);
        bx += utilW + btnGap;
        DrawActionButton(g, new RectangleF(bx, barY, quitW, 34f), "Quit", "QUIT_GAME", palette, primary: false);
    }

    private void DrawMenuEmblem(Graphics g, RectangleF rect, ThemePalette palette)
    {
        using var bg = new SolidBrush(Color.FromArgb(40, palette.HudAccent));
        using var border = new Pen(Color.FromArgb(140, palette.HudAccent), 1.5f);
        using var path = CreateRoundedRect(rect, 14f);
        g.FillPath(bg, path);
        g.DrawPath(border, path);

        // Coiled snake inside emblem
        using var bodyPen = new Pen(palette.Snake1BodyStart, 6.5f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        g.DrawLines(bodyPen, [
            new PointF(rect.X + 12f, rect.Y + 37f),
            new PointF(rect.X + 24f, rect.Y + 37f),
            new PointF(rect.X + 32f, rect.Y + 28f),
            new PointF(rect.X + 18f, rect.Y + 22f),
            new PointF(rect.X + 26f, rect.Y + 14f),
            new PointF(rect.X + 35f, rect.Y + 16f)
        ]);

        using var appleBrush = new SolidBrush(palette.ApplePrimary);
        g.FillEllipse(appleBrush, rect.X + 35f, rect.Y + 31f, 8f, 8f);
    }

    private void DrawModeSpotlightArtwork(Graphics g, RectangleF rect, GameMode mode, ThemePalette palette, GameEngine engine)
    {
        using var bg = new SolidBrush(Color.FromArgb(170, 12, 17, 30));
        using var border = new Pen(Color.FromArgb(55, palette.HudAccent), 1f);
        using var path = CreateRoundedRect(rect, 12f);
        g.FillPath(bg, path);
        g.DrawPath(border, path);

        float cy = rect.Y + rect.Height * 0.5f;
        float t = engine.TitleAnimationTime;

        switch (mode)
        {
            case GameMode.Classic:
            {
                // Mini grid lines + snake approaching red apple
                using var gridPen = new Pen(Color.FromArgb(35, palette.TextMuted), 1f);
                for (float gx = rect.X + 28f; gx < rect.Right - 16f; gx += 26f)
                    g.DrawLine(gridPen, gx, rect.Y + 10f, gx, rect.Bottom - 10f);
                for (float gy = rect.Y + 24f; gy < rect.Bottom - 10f; gy += 26f)
                    g.DrawLine(gridPen, rect.X + 16f, gy, rect.Right - 16f, gy);

                using var snakePen = new Pen(palette.Snake1BodyStart, 14f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                float bob = MathF.Sin(t * 2.5f) * 3f;
                g.DrawLines(snakePen, [
                    new PointF(rect.X + 58f, cy + 16f),
                    new PointF(rect.X + 120f, cy + 16f),
                    new PointF(rect.X + 145f, cy - 8f + bob),
                    new PointF(rect.X + 215f, cy - 8f + bob)
                ]);

                using var appleBrush = new SolidBrush(palette.ApplePrimary);
                g.FillEllipse(appleBrush, rect.Right - 96f, cy - 17f, 18f, 18f);
                break;
            }

            case GameMode.Overdrive:
            {
                // Swirling portal ring, golden apple, and shield chip
                float px = rect.X + 76f;
                using var pPen = new Pen(Color.Cyan, 3f);
                g.DrawArc(pPen, px - 24f, cy - 24f, 48f, 48f, (t * 140f) % 360f, 240f);
                using var gBrush = new SolidBrush(Color.Gold);
                g.FillEllipse(gBrush, rect.X + rect.Width * 0.5f - 13f, cy - 13f, 26f, 26f);
                DrawMiniPill(g, new RectangleF(rect.Right - 118f, cy - 15f, 76f, 30f), Color.Cyan, "Shield");
                break;
            }

            case GameMode.Campaign:
            {
                // 5 connected stage nodes highlighting cleared stages
                int cleared = engine.ProfileService.Profile.HighestCampaignStageCleared;
                float span = rect.Width - 110f;
                float startX = rect.X + 55f;
                float step = span / 4f;

                using var linePen = new Pen(Color.FromArgb(90, palette.TextMuted), 3f);
                g.DrawLine(linePen, startX, cy, startX + span, cy);

                for (int s = 1; s <= 5; s++)
                {
                    float nx = startX + (s - 1) * step;
                    bool done = s <= cleared;
                    bool next = s == Math.Min(5, cleared + 1);
                    Color nodeColor = done ? palette.Snake1BodyStart : (next ? palette.HudAccent : Color.FromArgb(40, 52, 78));
                    using var nFill = new SolidBrush(nodeColor);
                    using var nPen = new Pen(next ? Color.White : palette.HudAccent, next ? 2.2f : 1.2f);
                    g.FillEllipse(nFill, nx - 16f, cy - 16f, 32f, 32f);
                    g.DrawEllipse(nPen, nx - 16f, cy - 16f, 32f, 32f);
                    g.DrawString(s.ToString(), _smallBoldFont, new SolidBrush(done || next ? Color.Black : palette.TextPrimary), new RectangleF(nx - 16f, cy - 16f, 32f, 32f), _centerFormat);
                }
                break;
            }

            case GameMode.SurvivalBlitz:
            {
                // Stopwatch dial + +2s / +5s tags
                float sx = rect.X + 90f;
                using var dialPen = new Pen(Color.Gold, 3f);
                g.DrawEllipse(dialPen, sx - 28f, cy - 28f, 56f, 56f);
                float angle = (t * 2.5f) - MathF.PI * 0.5f;
                g.DrawLine(dialPen, sx, cy, sx + MathF.Cos(angle) * 20f, cy + MathF.Sin(angle) * 20f);
                DrawMiniPill(g, new RectangleF(rect.X + 160f, cy - 15f, 92f, 30f), palette.ApplePrimary, "Apple +2s");
                DrawMiniPill(g, new RectangleF(rect.X + 266f, cy - 15f, 96f, 30f), Color.Gold, "Gold +5s");
                break;
            }

            case GameMode.CyberDuel:
            {
                // Two rival snakes facing across center
                using var p1Pen = new Pen(palette.Snake1BodyStart, 11f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                using var p2Pen = new Pen(palette.Snake2BodyStart, 11f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLines(p1Pen, [new PointF(rect.X + 46f, cy - 14f), new PointF(rect.X + 130f, cy - 14f), new PointF(rect.X + 150f, cy)]);
                g.DrawLines(p2Pen, [new PointF(rect.Right - 46f, cy + 14f), new PointF(rect.Right - 130f, cy + 14f), new PointF(rect.Right - 150f, cy)]);
                g.DrawString("VS", _cardTitleFont, new SolidBrush(Color.Gold), rect, _centerFormat);
                break;
            }
        }
    }

    private void DrawSegmentChoice(Graphics g, RectangleF rect, string label, bool active, string actionId, ThemePalette palette)
    {
        bool hovered = rect.Contains(HoverPoint);
        Color fill = active ? Color.FromArgb(65, palette.HudAccent) : (hovered ? Color.FromArgb(45, 255, 255, 255) : Color.FromArgb(180, 24, 34, 56));
        Color border = active ? palette.HudAccent : Color.FromArgb(80, palette.TextMuted);

        using var bg = new SolidBrush(fill);
        using var pen = new Pen(border, active ? 1.8f : 1.1f);
        using var path = CreateRoundedRect(rect, 9f);
        g.FillPath(bg, path);
        g.DrawPath(pen, path);

        using var textBrush = new SolidBrush(active ? palette.TextPrimary : palette.TextMuted);
        g.DrawString(label, _smallBoldFont, textBrush, rect, _centerFormat);
        HitRegions.Add(new UiHitRegion(rect, actionId));
    }

    private void DrawPrimaryPlayButton(Graphics g, RectangleF rect, string label, string actionId, ThemePalette palette)
    {
        bool hovered = rect.Contains(HoverPoint);
        Color fill = hovered ? palette.Snake1Head : palette.HudAccent;

        using var bgBrush = new SolidBrush(fill);
        using var borderPen = new Pen(Color.FromArgb(190, Color.White), 1.5f);
        using var path = CreateRoundedRect(rect, 12f);
        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);

        // Drawn play triangle icon + label
        Color ink = Color.FromArgb(10, 14, 24);
        using var inkBrush = new SolidBrush(ink);
        float textWidth = g.MeasureString(label, _cardTitleFont).Width;
        float groupStart = rect.X + (rect.Width - (textWidth + 22f)) * 0.5f;
        float midY = rect.Y + rect.Height * 0.5f;
        g.FillPolygon(inkBrush, [
            new PointF(groupStart, midY - 7f),
            new PointF(groupStart + 12f, midY),
            new PointF(groupStart, midY + 7f)
        ]);

        g.DrawString(label, _cardTitleFont, inkBrush, new RectangleF(groupStart + 18f, rect.Y, textWidth + 10f, rect.Height), _leftCenterFormat);
        HitRegions.Add(new UiHitRegion(rect, actionId));
    }

    private void DrawPauseOverlay(Graphics g, Size viewport, ThemePalette palette, GameEngine engine)
    {
        var box = DrawModalShell(g, viewport, palette, 400f, 300f, "Paused", $"{GetFriendlyModeName(engine.SelectedMode)}  ·  Score {engine.PrimarySnake.Score:N0}");
        float btnW = 260f;
        float x = box.X + (box.Width - btnW) * 0.5f;
        DrawActionButton(g, new RectangleF(x, box.Y + 106f, btnW, 44f), "Resume", "RESUME_GAME", palette, primary: true);
        DrawActionButton(g, new RectangleF(x, box.Y + 162f, btnW, 40f), "Restart", "RESTART_GAME", palette, primary: false);
        DrawActionButton(g, new RectangleF(x, box.Y + 214f, btnW, 40f), "Back to Menu", "RETURN_MENU", palette, primary: false);
    }

    private void DrawStageClearOverlay(Graphics g, Size viewport, ThemePalette palette, GameEngine engine)
    {
        var box = DrawModalShell(g, viewport, palette, 480f, 285f, engine.OutcomeHeadline, engine.OutcomeSubtext);
        float btnW = 260f;
        float x = box.X + (box.Width - btnW) * 0.5f;
        DrawActionButton(g, new RectangleF(x, box.Y + 126f, btnW, 46f), $"Next Stage (Stage {engine.StageIndex + 1})", "NEXT_STAGE", palette, primary: true);
        DrawActionButton(g, new RectangleF(x, box.Y + 186f, btnW, 40f), "Back to Menu", "RETURN_MENU", palette, primary: false);
    }

    private void DrawEndRunOverlay(Graphics g, Size viewport, ThemePalette palette, GameEngine engine)
    {
        var box = DrawModalShell(g, viewport, palette, 520f, 345f, engine.OutcomeHeadline, engine.OutcomeSubtext);

        if (engine.LastRunIsNewHighScore)
        {
            var badgeRect = new RectangleF(box.X + (box.Width - 170f) * 0.5f, box.Y + 92f, 170f, 26f);
            using var bFill = new SolidBrush(Color.FromArgb(45, Color.Gold));
            using var bPen = new Pen(Color.Gold, 1.2f);
            using var bPath = CreateRoundedRect(badgeRect, 13f);
            g.FillPath(bFill, bPath);
            g.DrawPath(bPen, bPath);
            g.DrawString("New High Score!", _smallBoldFont, new SolidBrush(Color.Gold), badgeRect, _centerFormat);
        }

        // Clean 4-tile stat row
        var stats = new (string Label, string Value)[]
        {
            ("Score", engine.PrimarySnake.Score.ToString("N0")),
            ("Apples", engine.PrimarySnake.ApplesEaten.ToString()),
            ("Max Length", engine.PrimarySnake.MaxLengthReached.ToString()),
            ("Best Combo", $"x{engine.BestComboThisRun}")
        };

        float gap = 12f;
        float tileW = (box.Width - 64f - gap * 3f) / 4f;
        float tileY = box.Y + 132f;
        for (int i = 0; i < stats.Length; i++)
        {
            var tile = new RectangleF(box.X + 32f + i * (tileW + gap), tileY, tileW, 74f);
            using var tBg = new SolidBrush(Color.FromArgb(165, 24, 33, 54));
            using var tPen = new Pen(Color.FromArgb(60, palette.HudAccent), 1f);
            using var tPath = CreateRoundedRect(tile, 10f);
            g.FillPath(tBg, tPath);
            g.DrawPath(tPen, tPath);

            g.DrawString(stats[i].Value, _hudBigFont, new SolidBrush(palette.TextPrimary), new RectangleF(tile.X, tile.Y + 10f, tile.Width, 32f), _centerFormat);
            g.DrawString(stats[i].Label, _smallMutedFont, new SolidBrush(palette.TextMuted), new RectangleF(tile.X, tile.Y + 44f, tile.Width, 20f), _centerFormat);
        }

        float btnW = 205f;
        float y = box.Bottom - 72f;
        DrawActionButton(g, new RectangleF(box.X + 42f, y, btnW, 44f), "Play Again", "RESTART_GAME", palette, primary: true);
        DrawActionButton(g, new RectangleF(box.Right - 42f - btnW, y, btnW, 44f), "Back to Menu", "RETURN_MENU", palette, primary: false);
    }

    private void DrawAchievementsOverlay(Graphics g, Size viewport, ThemePalette palette, GameEngine engine)
    {
        var profile = engine.ProfileService.Profile;
        var box = DrawModalShell(g, viewport, palette, 760f, 560f, "Achievements", $"{profile.UnlockedAchievements.Count} of {AchievementCatalog.All.Count} unlocked");

        // 4 career summary tiles
        var summary = new (string Label, string Val)[]
        {
            ("Apples Eaten", profile.TotalApplesEaten.ToString("N0")),
            ("Games Played", profile.TotalGamesPlayed.ToString("N0")),
            ("Longest Snake", profile.LongestSnakeEver.ToString()),
            ("Best Combo", $"x{profile.HighestComboEver}")
        };

        float sumGap = 12f;
        float sumW = (box.Width - 56f - sumGap * 3f) / 4f;
        for (int i = 0; i < summary.Length; i++)
        {
            var r = new RectangleF(box.X + 28f + i * (sumW + sumGap), box.Y + 94f, sumW, 50f);
            using var sBg = new SolidBrush(Color.FromArgb(165, 22, 31, 52));
            using var sPath = CreateRoundedRect(r, 10f);
            g.FillPath(sBg, sPath);
            g.DrawString(summary[i].Val, _cardTitleFont, new SolidBrush(palette.HudAccent), new RectangleF(r.X, r.Y + 6f, r.Width, 22f), _centerFormat);
            g.DrawString(summary[i].Label, _smallMutedFont, new SolidBrush(palette.TextMuted), new RectangleF(r.X, r.Y + 28f, r.Width, 18f), _centerFormat);
        }

        float startX = box.X + 28f;
        float startY = box.Y + 158f;
        float colW = (box.Width - 72f) * 0.5f;
        float rowH = 58f;

        for (int i = 0; i < AchievementCatalog.All.Count; i++)
        {
            var ach = AchievementCatalog.All[i];
            bool unlocked = profile.UnlockedAchievements.Contains(ach.Id);
            int col = i % 2;
            int row = i / 2;
            var itemRect = new RectangleF(startX + col * (colW + 16f), startY + row * (rowH + 9f), colW, rowH);

            using var bg = new SolidBrush(unlocked ? Color.FromArgb(46, Color.Gold) : Color.FromArgb(145, 22, 30, 48));
            using var pen = new Pen(unlocked ? Color.Gold : Color.FromArgb(65, palette.TextMuted), 1.2f);
            using var path = CreateRoundedRect(itemRect, 10f);
            g.FillPath(bg, path);
            g.DrawPath(pen, path);

            var badgeRect = new RectangleF(itemRect.X + 10f, itemRect.Y + 11f, 36f, 36f);
            using var badgeBg = new SolidBrush(unlocked ? Color.Gold : Color.FromArgb(35, 255, 255, 255));
            g.FillEllipse(badgeBg, badgeRect);
            g.DrawString(ach.BadgeCode, _smallBoldFont, new SolidBrush(unlocked ? Color.Black : palette.TextMuted), badgeRect, _centerFormat);

            g.DrawString(ach.Title, _smallBoldFont, new SolidBrush(unlocked ? Color.Gold : palette.TextPrimary), new RectangleF(itemRect.X + 56f, itemRect.Y + 8f, itemRect.Width - 66f, 20f), _leftCenterFormat);
            g.DrawString(ach.Description, _smallMutedFont, new SolidBrush(palette.TextMuted), new RectangleF(itemRect.X + 56f, itemRect.Y + 28f, itemRect.Width - 66f, 24f), _leftCenterFormat);
        }

        DrawActionButton(g, new RectangleF(box.X + (box.Width - 180f) * 0.5f, box.Bottom - 54f, 180f, 38f), "Back", "RETURN_MENU", palette, primary: true);
    }

    private void DrawControlsOverlay(Graphics g, Size viewport, ThemePalette palette)
    {
        var box = DrawModalShell(g, viewport, palette, 720f, 500f, "How to Play", "Simple controls and helpful power-ups you'll find on the board.");

        float leftX = box.X + 34f;
        float rightX = box.X + box.Width * 0.52f;
        float topY = box.Y + 104f;

        using var sectionBrush = new SolidBrush(palette.HudAccent);
        using var textBrush = new SolidBrush(palette.TextPrimary);
        using var mutedBrush = new SolidBrush(palette.TextMuted);

        // Left side: Controls with rounded keycap badges
        g.DrawString("Controls", _cardTitleFont, sectionBrush, leftX, topY);
        var controls = new (string Keys, string Desc)[]
        {
            ("WASD / Arrows", "Steer your snake"),
            ("Shift / Space", "Hold for Nitro Dash"),
            ("P / Esc", "Pause or resume"),
            ("R", "Quick restart"),
            ("T / M / V", "Theme, Sound, Screen Shake"),
            ("F11", "Toggle fullscreen"),
            ("2P Versus", "P1: WASD+LShift · P2: Arrows+RShift")
        };

        float cy = topY + 34f;
        foreach (var (keys, desc) in controls)
        {
            var capRect = new RectangleF(leftX, cy, 114f, 26f);
            using var capBg = new SolidBrush(Color.FromArgb(195, 28, 38, 62));
            using var capPen = new Pen(Color.FromArgb(110, palette.HudAccent), 1f);
            using var capPath = CreateRoundedRect(capRect, 6f);
            g.FillPath(capBg, capPath);
            g.DrawPath(capPen, capPath);

            g.DrawString(keys, _smallBoldFont, textBrush, capRect, _centerFormat);
            g.DrawString(desc, _smallMutedFont, mutedBrush, new RectangleF(leftX + 124f, cy, 196f, 26f), _leftCenterFormat);
            cy += 38f;
        }

        // Right side: Power-ups with colored chips
        g.DrawString("Power-Ups", _cardTitleFont, sectionBrush, rightX, topY);
        var powerUps = new (string Code, Color Col, string Name, string Desc)[]
        {
            ("SH", Color.Cyan, "Aegis Shield", "Saves you from one fatal crash."),
            ("GH", Color.FromArgb(200, 125, 255), "Phase Ghost", "Pass through obstacles and tails."),
            ("MG", Color.FromArgb(255, 165, 65), "Magnet Pulse", "Pulls nearby apples toward you."),
            ("CR", Color.FromArgb(95, 255, 185), "Chrono Slow", "Slows speed for tight turns."),
            ("TR", Color.FromArgb(115, 240, 120), "Nano-Trim", "Trims up to 3 tail segments.")
        };

        float py = topY + 34f;
        foreach (var (code, col, name, desc) in powerUps)
        {
            var chip = new RectangleF(rightX, py + 2f, 34f, 34f);
            using var cFill = new SolidBrush(Color.FromArgb(40, col));
            using var cPen = new Pen(col, 1.5f);
            using var cPath = CreateRoundedRect(chip, 8f);
            g.FillPath(cFill, cPath);
            g.DrawPath(cPen, cPath);
            g.DrawString(code, _smallBoldFont, new SolidBrush(col), chip, _centerFormat);

            g.DrawString(name, _smallBoldFont, textBrush, rightX + 44f, py);
            g.DrawString(desc, _smallMutedFont, mutedBrush, rightX + 44f, py + 18f);
            py += 50f;
        }

        DrawActionButton(g, new RectangleF(box.X + (box.Width - 180f) * 0.5f, box.Bottom - 54f, 180f, 38f), "Back", "RETURN_MENU", palette, primary: true);
    }

    private RectangleF DrawModalShell(Graphics g, Size viewport, ThemePalette palette, float w, float h, string title, string subtitle)
    {
        using var dim = new SolidBrush(Color.FromArgb(175, 6, 10, 18));
        g.FillRectangle(dim, 0, 0, viewport.Width, viewport.Height);

        var rect = new RectangleF((viewport.Width - w) * 0.5f, (viewport.Height - h) * 0.5f, w, h);
        using var bg = new SolidBrush(Color.FromArgb(242, 16, 23, 40));
        using var pen = new Pen(Color.FromArgb(145, palette.HudAccent), 1.8f);
        using var path = CreateRoundedRect(rect, 18f);
        g.FillPath(bg, path);
        g.DrawPath(pen, path);

        g.DrawString(title, _hudBigFont, new SolidBrush(palette.TextPrimary), new RectangleF(rect.X + 20f, rect.Y + 22f, rect.Width - 40f, 34f), _centerFormat);
        g.DrawString(subtitle, _bodyFont, new SolidBrush(palette.TextMuted), new RectangleF(rect.X + 24f, rect.Y + 56f, rect.Width - 48f, 26f), _centerFormat);
        return rect;
    }

    private void DrawActionButton(Graphics g, RectangleF rect, string label, string actionId, ThemePalette palette, bool primary)
    {
        bool hovered = rect.Contains(HoverPoint);
        Color fill = primary
            ? (hovered ? palette.Snake1Head : palette.HudAccent)
            : (hovered ? Color.FromArgb(70, palette.HudAccent) : Color.FromArgb(200, 23, 32, 54));

        Color border = primary ? Color.FromArgb(200, Color.White) : (hovered ? palette.HudAccent : Color.FromArgb(85, palette.TextMuted));
        Color textCol = primary ? Color.FromArgb(10, 14, 24) : palette.TextPrimary;

        using var bgBrush = new SolidBrush(fill);
        using var borderPen = new Pen(border, primary ? 1.8f : 1.2f);
        using var path = CreateRoundedRect(rect, 10f);
        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);

        using var textBrush = new SolidBrush(textCol);
        g.DrawString(label, _smallBoldFont, textBrush, rect, _centerFormat);

        HitRegions.Add(new UiHitRegion(rect, actionId));
    }

    private void DrawDebugTelemetryPanel(Graphics g, Size viewport, GameEngine engine, DebugTelemetry t)
    {
        var rect = new RectangleF(viewport.Width - 296f, TopHudHeight + 12f, 280f, 152f);
        using var bg = new SolidBrush(Color.FromArgb(205, 8, 12, 20));
        using var pen = new Pen(Color.LimeGreen, 1.2f);
        g.FillRectangle(bg, rect);
        g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);

        string text =
            $"DEV TELEMETRY [F3]\n" +
            $"FPS: {t.Fps:0.0}  ({t.FrameTimeMs:0.00} ms)\n" +
            $"Tick Rate: {t.TickIntervalMs:0.0} ms  |  Alpha: {t.Alpha:0.00}\n" +
            $"Mode: {engine.SelectedMode}  |  State: {engine.State}\n" +
            $"Particles: {t.ParticleCount}  |  Foods: {t.FoodCount}  |  Hazards: {t.HazardCount}\n" +
            $"Snake Len: {engine.PrimarySnake.Length}  |  Head: {engine.PrimarySnake.Head}\n" +
            $"AI Target: {(t.AiTarget.HasValue ? t.AiTarget.Value.ToString() : "N/A")} (Area {t.AiSpaceEstimate})";

        using var brush = new SolidBrush(Color.LimeGreen);
        g.DrawString(text, _smallBoldFont, brush, new RectangleF(rect.X + 10f, rect.Y + 8f, rect.Width - 20f, rect.Height - 16f));
    }

    private static Color LerpColor(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) * 0.5f);
        if (r <= 0.5f)
        {
            path.AddRectangle(rect);
            return path;
        }

        float d = r * 2f;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _arenaCache?.Dispose();
        _titleHeroFont.Dispose();
        _hudBigFont.Dispose();
        _hudLabelFont.Dispose();
        _cardTitleFont.Dispose();
        _bodyFont.Dispose();
        _smallBoldFont.Dispose();
        _smallMutedFont.Dispose();
        _floatingFont.Dispose();
        _centerFormat.Dispose();
        _leftCenterFormat.Dispose();
        _rightCenterFormat.Dispose();
    }
}
