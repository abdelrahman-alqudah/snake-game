using System.Drawing;
using SnakeGame.Core;
using SnakeGame.Entities;

namespace SnakeGame.Core;

public sealed record ArenaStageDefinition(
    int StageNumber,
    string Title,
    string Subtitle,
    int TargetApples,
    bool HasMeteors,
    HashSet<GridPoint> Obstacles,
    List<PortalPair> Portals);

/// <summary>
/// Builds handcrafted arena layouts, obstacles, and portals for every game mode and Campaign stage.
/// </summary>
public static class ArenaMaps
{
    private static readonly Color PortalCyan = Color.FromArgb(0, 238, 255);
    private static readonly Color PortalMagenta = Color.FromArgb(255, 62, 181);

    public static ArenaStageDefinition BuildForMode(GameMode mode, int stageIndex = 1)
    {
        return mode switch
        {
            GameMode.Classic => new ArenaStageDefinition(
                1,
                "Classic Grid",
                "Pure traditional Snake rules. No walls, no portals — just you and the grid.",
                int.MaxValue,
                false,
                [],
                []),

            GameMode.Overdrive => new ArenaStageDefinition(
                1,
                "Overdrive",
                "Nitro dash, combo multipliers, portals, power-ups, and meteor hazards.",
                int.MaxValue,
                true,
                BuildOverdrivePillars(),
                [
                    new PortalPair(new GridPoint(5, 4), new GridPoint(26, 17), PortalCyan, 0f)
                ]),

            GameMode.SurvivalBlitz => new ArenaStageDefinition(
                1,
                "Time Attack",
                "90 seconds on the clock. Apples add +2s and golden apples add +5s.",
                int.MaxValue,
                false,
                [],
                [
                    new PortalPair(new GridPoint(4, 4), new GridPoint(27, 17), PortalCyan, 0f),
                    new PortalPair(new GridPoint(27, 4), new GridPoint(4, 17), PortalMagenta, 1.5f)
                ]),

            GameMode.CyberDuel => new ArenaStageDefinition(
                1,
                "Versus Arena",
                "Outlast or outscore your opponent across symmetric pillars.",
                int.MaxValue,
                false,
                BuildDuelArena(),
                [
                    new PortalPair(new GridPoint(15, 2), new GridPoint(16, 19), PortalCyan, 0f)
                ]),

            GameMode.Campaign => BuildCampaignStage(Math.Clamp(stageIndex, 1, 5)),

            _ => BuildCampaignStage(1)
        };
    }

    public static ArenaStageDefinition BuildCampaignStage(int stage)
    {
        var walls = new HashSet<GridPoint>();
        var portals = new List<PortalPair>();

        switch (stage)
        {
            case 1:
                return new ArenaStageDefinition(
                    1,
                    "Stage 1: Open Courtyard",
                    "Warm up your reflexes. Eat 10 apples to unlock Stage 2.",
                    10,
                    false,
                    walls,
                    portals);

            case 2:
                for (int y = 4; y <= 17; y++)
                {
                    if (y is >= 9 and <= 12) continue;
                    walls.Add(new GridPoint(10, y));
                    walls.Add(new GridPoint(21, y));
                }
                portals.Add(new PortalPair(new GridPoint(4, 10), new GridPoint(27, 10), PortalCyan, 0f));
                return new ArenaStageDefinition(
                    2,
                    "Stage 2: Twin Pillars",
                    "Weave past twin stone pillars and use the warp link.",
                    14,
                    false,
                    walls,
                    portals);

            case 3:
                // Crosshair Vault
                for (int x = 11; x <= 20; x++)
                {
                    if (x is 15 or 16) continue;
                    walls.Add(new GridPoint(x, 6));
                    walls.Add(new GridPoint(x, 15));
                }
                for (int y = 6; y <= 15; y++)
                {
                    if (y is 10 or 11) continue;
                    walls.Add(new GridPoint(11, y));
                    walls.Add(new GridPoint(20, y));
                }
                portals.Add(new PortalPair(new GridPoint(3, 3), new GridPoint(28, 18), PortalCyan, 0f));
                return new ArenaStageDefinition(
                    3,
                    "Stage 3: Vault Gates",
                    "Thread the central vault gates. Collect 18 apples.",
                    18,
                    false,
                    walls,
                    portals);

            case 4:
                // Wormhole Nexus
                for (int x = 5; x <= 11; x++)
                {
                    walls.Add(new GridPoint(x, 5));
                    walls.Add(new GridPoint(31 - x, 16));
                }
                for (int y = 14; y <= 18; y++)
                {
                    walls.Add(new GridPoint(8, y));
                    walls.Add(new GridPoint(23, 21 - y));
                }
                portals.Add(new PortalPair(new GridPoint(3, 18), new GridPoint(28, 3), PortalCyan, 0f));
                portals.Add(new PortalPair(new GridPoint(15, 3), new GridPoint(16, 18), PortalMagenta, 1.4f));
                return new ArenaStageDefinition(
                    4,
                    "Stage 4: Portal Crossing",
                    "Master dual portals across staggered sectors. 22 apples.",
                    22,
                    false,
                    walls,
                    portals);

            case 5:
            default:
                // The Citadel + Meteor Showers
                for (int x = 8; x <= 23; x++)
                {
                    if (x is 14 or 15 or 16 or 17) continue;
                    walls.Add(new GridPoint(x, 4));
                    walls.Add(new GridPoint(x, 17));
                }
                for (int y = 7; y <= 14; y++)
                {
                    if (y is 10 or 11) continue;
                    walls.Add(new GridPoint(8, y));
                    walls.Add(new GridPoint(23, y));
                }
                walls.Add(new GridPoint(15, 10));
                walls.Add(new GridPoint(16, 11));
                portals.Add(new PortalPair(new GridPoint(3, 3), new GridPoint(28, 18), PortalCyan, 0f));
                portals.Add(new PortalPair(new GridPoint(28, 3), new GridPoint(3, 18), PortalMagenta, 1.1f));
                return new ArenaStageDefinition(
                    5,
                    "Stage 5: The Citadel",
                    "Final gauntlet with meteors and twin portals. Eat 26 apples!",
                    26,
                    true,
                    walls,
                    portals);
        }
    }

    private static HashSet<GridPoint> BuildOverdrivePillars()
    {
        var walls = new HashSet<GridPoint>();
        // Four sleek 2x1 tactical corner chevrons, leaving plenty of room in center and spawn lanes
        walls.Add(new GridPoint(9, 6));
        walls.Add(new GridPoint(10, 6));
        walls.Add(new GridPoint(21, 6));
        walls.Add(new GridPoint(22, 6));
        walls.Add(new GridPoint(9, 15));
        walls.Add(new GridPoint(10, 15));
        walls.Add(new GridPoint(21, 15));
        walls.Add(new GridPoint(22, 15));
        return walls;
    }

    private static HashSet<GridPoint> BuildDuelArena()
    {
        var walls = new HashSet<GridPoint>();
        for (int y = 5; y <= 8; y++)
        {
            walls.Add(new GridPoint(15, y));
            walls.Add(new GridPoint(16, y));
        }
        for (int y = 13; y <= 16; y++)
        {
            walls.Add(new GridPoint(15, y));
            walls.Add(new GridPoint(16, y));
        }
        return walls;
    }
}
