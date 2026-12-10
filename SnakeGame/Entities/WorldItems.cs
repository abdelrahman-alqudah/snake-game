using System.Drawing;
using SnakeGame.Core;

namespace SnakeGame.Entities;

/// <summary>
/// Collectible food or tactical power-up on the arena grid.
/// </summary>
public sealed class FoodItem
{
    public GridPoint Position { get; set; }
    public GridPoint VisualPrevPos { get; set; }
    public FoodKind Kind { get; }
    public float SpawnTime { get; }
    public float? TimeRemaining { get; set; }
    public float MagnetSlideProgress { get; set; } = 1f;

    public FoodItem(GridPoint position, FoodKind kind, float spawnTime, float? timeRemaining = null)
    {
        Position = position;
        VisualPrevPos = position;
        Kind = kind;
        SpawnTime = spawnTime;
        TimeRemaining = timeRemaining;
    }
}

/// <summary>
/// Bidirectional wormhole portal linking two arena grid tiles.
/// </summary>
public sealed class PortalPair
{
    public GridPoint EntryA { get; }
    public GridPoint EntryB { get; }
    public Color AccentColor { get; }
    public float PulseOffset { get; }

    public PortalPair(GridPoint entryA, GridPoint entryB, Color accentColor, float pulseOffset = 0f)
    {
        EntryA = entryA;
        EntryB = entryB;
        AccentColor = accentColor;
        PulseOffset = pulseOffset;
    }

    public bool TryGetExit(GridPoint cell, out GridPoint exit)
    {
        if (cell == EntryA)
        {
            exit = EntryB;
            return true;
        }
        if (cell == EntryB)
        {
            exit = EntryA;
            return true;
        }
        exit = default;
        return false;
    }
}

/// <summary>
/// Telegraphed meteor hazard that warns before creating temporary lethal rubble craters.
/// </summary>
public sealed class MeteorHazard
{
    public GridPoint Center { get; }
    public float WarningTimer { get; set; }
    public float ActiveCraterTimer { get; set; }
    public bool HasImpacted { get; set; }

    public MeteorHazard(GridPoint center, float warningSeconds = GameConfig.MeteorWarningDuration)
    {
        Center = center;
        WarningTimer = warningSeconds;
        ActiveCraterTimer = GameConfig.MeteorCraterDuration;
    }

    public IEnumerable<GridPoint> GetFootprint()
    {
        yield return Center;
        yield return new GridPoint(Center.X + 1, Center.Y);
        yield return new GridPoint(Center.X - 1, Center.Y);
        yield return new GridPoint(Center.X, Center.Y + 1);
        yield return new GridPoint(Center.X, Center.Y - 1);
    }

    public bool OccupiesCrater(GridPoint cell)
    {
        if (!HasImpacted) return false;
        return cell == Center ||
               cell == new GridPoint(Center.X + 1, Center.Y) ||
               cell == new GridPoint(Center.X - 1, Center.Y) ||
               cell == new GridPoint(Center.X, Center.Y + 1) ||
               cell == new GridPoint(Center.X, Center.Y - 1);
    }
}
