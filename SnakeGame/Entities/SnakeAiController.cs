using SnakeGame.Core;

namespace SnakeGame.Entities;

/// <summary>
/// Competitive BFS + flood-fill survival AI controller for the Rival Viper in Cyber Duel mode.
/// </summary>
public sealed class SnakeAiController
{
    public GridPoint? CurrentTarget { get; private set; }
    public int ReachableAreaEstimate { get; private set; }

    public void DecideNextMove(
        SnakeEntity aiSnake,
        SnakeEntity playerSnake,
        IReadOnlyCollection<FoodItem> foods,
        HashSet<GridPoint> obstacles,
        IReadOnlyList<PortalPair> portals,
        IReadOnlyList<MeteorHazard> hazards)
    {
        if (!aiSnake.IsAlive) return;

        aiSnake.ClearInputBuffer();
        GridPoint head = aiSnake.Head;
        bool ghostActive = aiSnake.GhostTimer > 0f;

        // Build fast lookup of blocked cells
        bool[,] blocked = BuildBlockedGrid(aiSnake, playerSnake, obstacles, hazards, ghostActive);

        // Pick best reachable food via BFS (prioritizing Golden Apples & power-ups slightly)
        var bestMove = FindBestFoodDirection(head, aiSnake.CurrentDirection, foods, blocked, portals, out GridPoint? target, out int pathDistance);
        CurrentTarget = target;

        if (bestMove.HasValue)
        {
            // Confirm the chosen step still leaves comfortable open space (avoid self-trapping)
            GridPoint nextCell = ResolvePortalStep(head + GridPoint.FromDirection(bestMove.Value), bestMove.Value, portals, blocked);
            int spaceAfterMove = CountReachableCells(nextCell, blocked, maxCount: aiSnake.Length + 14);
            ReachableAreaEstimate = spaceAfterMove;

            if (spaceAfterMove >= Math.Min(aiSnake.Length, 10))
            {
                aiSnake.EnqueueDirection(bestMove.Value);
                aiSnake.WantsDash = pathDistance is >= 4 and <= 12 && aiSnake.OverdriveEnergy > 45f;
                return;
            }
        }

        // Fallback: flood-fill survival heuristic choosing the safest open neighbor
        Direction fallbackDir = aiSnake.CurrentDirection;
        int maxSpace = -1;

        foreach (Direction dir in GridPoint.AllDirections)
        {
            if (GridPoint.IsOpposite(dir, aiSnake.CurrentDirection)) continue;

            GridPoint candidate = head + GridPoint.FromDirection(dir);
            if (!IsInsideArena(candidate)) continue;

            candidate = ResolvePortalStep(candidate, dir, portals, blocked);
            if (!IsInsideArena(candidate) || blocked[candidate.X, candidate.Y]) continue;

            int space = CountReachableCells(candidate, blocked, maxCount: 140);
            if (space > maxSpace)
            {
                maxSpace = space;
                fallbackDir = dir;
            }
        }

        ReachableAreaEstimate = Math.Max(0, maxSpace);
        aiSnake.WantsDash = false;
        aiSnake.EnqueueDirection(fallbackDir);
    }

    private static bool[,] BuildBlockedGrid(
        SnakeEntity aiSnake,
        SnakeEntity playerSnake,
        HashSet<GridPoint> obstacles,
        IReadOnlyList<MeteorHazard> hazards,
        bool ghostActive)
    {
        var blocked = new bool[GameConfig.GridWidth, GameConfig.GridHeight];

        if (!ghostActive)
        {
            foreach (var wall in obstacles)
            {
                if (IsInsideArena(wall)) blocked[wall.X, wall.Y] = true;
            }

            foreach (var hazard in hazards)
            {
                if (hazard.HasImpacted || hazard.WarningTimer < 0.8f)
                {
                    foreach (var cell in hazard.GetFootprint())
                    {
                        if (IsInsideArena(cell)) blocked[cell.X, cell.Y] = true;
                    }
                }
            }

            // Exclude tail tip if not growing
            int aiLimit = aiSnake.PendingGrowth == 0 ? aiSnake.Segments.Count - 1 : aiSnake.Segments.Count;
            for (int i = 0; i < aiLimit; i++)
            {
                var p = aiSnake.Segments[i].Current;
                if (IsInsideArena(p)) blocked[p.X, p.Y] = true;
            }

            if (playerSnake.IsAlive)
            {
                foreach (var seg in playerSnake.Segments)
                {
                    if (IsInsideArena(seg.Current)) blocked[seg.Current.X, seg.Current.Y] = true;
                }
            }
        }

        return blocked;
    }

    private static Direction? FindBestFoodDirection(
        GridPoint head,
        Direction currentDir,
        IReadOnlyCollection<FoodItem> foods,
        bool[,] blocked,
        IReadOnlyList<PortalPair> portals,
        out GridPoint? chosenTarget,
        out int chosenDistance)
    {
        chosenTarget = null;
        chosenDistance = int.MaxValue;
        if (foods.Count == 0) return null;

        var foodLookup = new Dictionary<GridPoint, FoodItem>(foods.Count);
        foreach (var f in foods)
        {
            foodLookup.TryAdd(f.Position, f);
        }

        var firstDir = new Direction?[GameConfig.GridWidth, GameConfig.GridHeight];
        var distance = new int[GameConfig.GridWidth, GameConfig.GridHeight];
        for (int x = 0; x < GameConfig.GridWidth; x++)
            for (int y = 0; y < GameConfig.GridHeight; y++)
                distance[x, y] = -1;

        var queue = new Queue<GridPoint>();
        distance[head.X, head.Y] = 0;

        foreach (Direction dir in GridPoint.AllDirections)
        {
            if (GridPoint.IsOpposite(dir, currentDir)) continue;
            GridPoint step = head + GridPoint.FromDirection(dir);
            if (!IsInsideArena(step)) continue;

            step = ResolvePortalStep(step, dir, portals, blocked);
            if (!IsInsideArena(step) || blocked[step.X, step.Y]) continue;

            if (distance[step.X, step.Y] == -1)
            {
                distance[step.X, step.Y] = 1;
                firstDir[step.X, step.Y] = dir;
                queue.Enqueue(step);
            }
        }

        float bestScore = float.NegativeInfinity;
        Direction? bestFirstDir = null;

        while (queue.Count > 0)
        {
            var curr = queue.Dequeue();
            int dist = distance[curr.X, curr.Y];

            if (foodLookup.TryGetValue(curr, out var food))
            {
                float valueWeight = food.Kind switch
                {
                    FoodKind.GoldenApple => 28f,
                    FoodKind.PowerShield or FoodKind.PowerGhost => 16f,
                    _ => 10f
                };
                float score = valueWeight - dist * 1.15f;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestFirstDir = firstDir[curr.X, curr.Y];
                    chosenTarget = curr;
                    chosenDistance = dist;
                }
            }

            foreach (Direction dir in GridPoint.AllDirections)
            {
                var next = curr + GridPoint.FromDirection(dir);
                if (!IsInsideArena(next) || blocked[next.X, next.Y] || distance[next.X, next.Y] != -1)
                    continue;

                distance[next.X, next.Y] = dist + 1;
                firstDir[next.X, next.Y] = firstDir[curr.X, curr.Y];
                queue.Enqueue(next);
            }
        }

        return bestFirstDir;
    }

    private static int CountReachableCells(GridPoint start, bool[,] blocked, int maxCount)
    {
        if (!IsInsideArena(start) || blocked[start.X, start.Y]) return 0;

        var visited = new bool[GameConfig.GridWidth, GameConfig.GridHeight];
        var queue = new Queue<GridPoint>();
        visited[start.X, start.Y] = true;
        queue.Enqueue(start);
        int count = 0;

        while (queue.Count > 0 && count < maxCount)
        {
            var curr = queue.Dequeue();
            count++;

            foreach (Direction dir in GridPoint.AllDirections)
            {
                var next = curr + GridPoint.FromDirection(dir);
                if (IsInsideArena(next) && !blocked[next.X, next.Y] && !visited[next.X, next.Y])
                {
                    visited[next.X, next.Y] = true;
                    queue.Enqueue(next);
                }
            }
        }

        return count;
    }

    private static GridPoint ResolvePortalStep(GridPoint candidate, Direction dir, IReadOnlyList<PortalPair> portals, bool[,] blocked)
    {
        foreach (var portal in portals)
        {
            if (portal.TryGetExit(candidate, out GridPoint exit))
            {
                GridPoint forward = exit + GridPoint.FromDirection(dir);
                if (IsInsideArena(forward) && !blocked[forward.X, forward.Y])
                {
                    return forward;
                }
                return exit;
            }
        }
        return candidate;
    }

    private static bool IsInsideArena(GridPoint p)
        => p.X >= 0 && p.X < GameConfig.GridWidth && p.Y >= 0 && p.Y < GameConfig.GridHeight;
}
