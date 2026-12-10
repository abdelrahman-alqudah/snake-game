using SnakeGame.Core;

namespace SnakeGame.Entities;

public sealed class SnakeSegment
{
    public GridPoint Previous { get; set; }
    public GridPoint Current { get; set; }
    public bool WarpedThisTick { get; set; }

    public SnakeSegment(GridPoint position)
    {
        Previous = position;
        Current = position;
    }

    public SnakeSegment(GridPoint previous, GridPoint current, bool warped = false)
    {
        Previous = previous;
        Current = current;
        WarpedThisTick = warped;
    }
}

/// <summary>
/// Represents a player or AI viper including buffered inputs, interpolation history, and active power-ups.
/// </summary>
public sealed class SnakeEntity
{
    private readonly Queue<Direction> _inputBuffer = new(2);

    public string Name { get; }
    public bool IsPlayerOne { get; }
    public bool IsAi { get; }

    public List<SnakeSegment> Segments { get; } = [];
    public Direction CurrentDirection { get; set; }
    public int PendingGrowth { get; set; }

    public int Score { get; set; }
    public int ApplesEaten { get; set; }
    public int MaxLengthReached { get; set; }
    public bool IsAlive { get; set; } = true;
    public string DeathReason { get; set; } = string.Empty;

    public float OverdriveEnergy { get; set; } = GameConfig.StartingOverdriveEnergy;
    public bool WantsDash { get; set; }
    public bool IsDashing { get; set; }

    public bool HasShield { get; set; }
    public float GhostTimer { get; set; }
    public float MagnetTimer { get; set; }
    public float ChronoTimer { get; set; }
    public float InvulnerableGraceTimer { get; set; }
    public int GrazeCounter { get; set; }
    public float GrazeCooldown { get; set; }

    public GridPoint Head => Segments[0].Current;
    public int Length => Segments.Count;
    public IReadOnlyCollection<Direction> BufferedDirections => _inputBuffer;

    public SnakeEntity(string name, bool isPlayerOne, bool isAi, GridPoint startHead, Direction startDirection, int initialLength = 4)
    {
        Name = name;
        IsPlayerOne = isPlayerOne;
        IsAi = isAi;
        CurrentDirection = startDirection;

        var reverseStep = GridPoint.FromDirection(startDirection);
        for (int i = 0; i < initialLength; i++)
        {
            var cell = new GridPoint(startHead.X - reverseStep.X * i, startHead.Y - reverseStep.Y * i);
            Segments.Add(new SnakeSegment(cell));
        }

        MaxLengthReached = initialLength;
    }

    /// <summary>
    /// Enqueues up to 2 directional turns while blocking invalid 180-degree reversals.
    /// </summary>
    public bool EnqueueDirection(Direction requested)
    {
        if (_inputBuffer.Count >= 2)
        {
            return false;
        }

        Direction reference = _inputBuffer.Count > 0 ? _inputBuffer.Last() : CurrentDirection;
        if (requested == reference || GridPoint.IsOpposite(requested, reference))
        {
            return false;
        }

        _inputBuffer.Enqueue(requested);
        return true;
    }

    public void ClearInputBuffer() => _inputBuffer.Clear();

    public void ConsumeNextDirection()
    {
        if (_inputBuffer.Count > 0)
        {
            CurrentDirection = _inputBuffer.Dequeue();
        }
    }

    /// <summary>
    /// Advances the snake head onto <paramref name="nextHead"/> and propagates segment history for smooth interpolation.
    /// </summary>
    public void AdvanceHead(GridPoint nextHead, bool warped)
    {
        if (Segments.Count == 0) return;

        var oldTailPos = Segments[^1].Current;
        var carryPos = nextHead;
        bool carryWarp = warped;

        for (int i = 0; i < Segments.Count; i++)
        {
            var seg = Segments[i];
            var prevCurrent = seg.Current;
            seg.Previous = prevCurrent;
            seg.Current = carryPos;
            seg.WarpedThisTick = carryWarp;

            carryPos = prevCurrent;
            carryWarp = false;
        }

        if (PendingGrowth > 0)
        {
            Segments.Add(new SnakeSegment(oldTailPos, oldTailPos, false));
            PendingGrowth--;
        }

        if (Segments.Count > MaxLengthReached)
        {
            MaxLengthReached = Segments.Count;
        }
    }

    public int TrimTail(int count, int minLength = 3)
    {
        int removed = 0;
        while (removed < count && Segments.Count > minLength)
        {
            Segments.RemoveAt(Segments.Count - 1);
            removed++;
        }
        return removed;
    }

    public bool OccupiesCell(GridPoint cell, bool includeTailTip = true)
    {
        int limit = includeTailTip ? Segments.Count : Math.Max(0, Segments.Count - 1);
        for (int i = 0; i < limit; i++)
        {
            if (Segments[i].Current == cell)
            {
                return true;
            }
        }
        return false;
    }

    public void UpdateTimers(float dt, bool allowDash)
    {
        if (GhostTimer > 0f) GhostTimer = Math.Max(0f, GhostTimer - dt);
        if (MagnetTimer > 0f) MagnetTimer = Math.Max(0f, MagnetTimer - dt);
        if (ChronoTimer > 0f) ChronoTimer = Math.Max(0f, ChronoTimer - dt);
        if (InvulnerableGraceTimer > 0f) InvulnerableGraceTimer = Math.Max(0f, InvulnerableGraceTimer - dt);
        if (GrazeCooldown > 0f) GrazeCooldown = Math.Max(0f, GrazeCooldown - dt);

        if (allowDash && WantsDash && OverdriveEnergy > 2f)
        {
            IsDashing = true;
            OverdriveEnergy = Math.Max(0f, OverdriveEnergy - GameConfig.DashDrainPerSecond * dt);
            if (OverdriveEnergy <= 0.1f)
            {
                IsDashing = false;
            }
        }
        else
        {
            IsDashing = false;
            // Slow passive trickle regeneration in Overdrive/Duel modes
            OverdriveEnergy = Math.Min(GameConfig.MaxOverdriveEnergy, OverdriveEnergy + 2.2f * dt);
        }
    }
}
