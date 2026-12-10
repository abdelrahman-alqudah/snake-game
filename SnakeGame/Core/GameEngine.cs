using System.Drawing;
using SnakeGame.Entities;
using SnakeGame.Services;

namespace SnakeGame.Core;

/// <summary>
/// Fixed-timestep arcade simulation engine supporting Classic, Overdrive, Campaign, Survival Blitz, and Cyber Duel.
/// </summary>
public sealed class GameEngine
{
    private readonly Random _rng;
    private readonly ProfileService _profileService;

    public ProfileService ProfileService => _profileService;
    public VisualEffectsController Effects { get; } = new();
    public SnakeAiController AiController { get; } = new();

    public GameMode SelectedMode { get; set; } = GameMode.Overdrive;
    public DuelOpponentMode DuelMode { get; set; } = DuelOpponentMode.AiRival;
    public GameState State { get; set; } = GameState.TitleMenu;
    public ThemeId ActiveTheme
    {
        get => _profileService.Profile.PreferredTheme;
        set
        {
            _profileService.Profile.PreferredTheme = value;
            _profileService.Save();
        }
    }

    public int StageIndex { get; private set; } = 1;
    public ArenaStageDefinition StageInfo { get; private set; } = ArenaMaps.BuildForMode(GameMode.Overdrive);
    public HashSet<GridPoint> Obstacles { get; } = [];
    public List<PortalPair> Portals { get; } = [];
    public List<FoodItem> Foods { get; } = [];
    public List<MeteorHazard> Hazards { get; } = [];

    public SnakeEntity PrimarySnake { get; private set; }
    public SnakeEntity? SecondarySnake { get; private set; }

    public int ComboCount { get; private set; } = 1;
    public float ComboTimer { get; private set; }
    public int BestComboThisRun { get; private set; } = 1;
    public bool IsFeverActive => SelectedMode != GameMode.Classic && ComboCount >= GameConfig.FeverComboThreshold;

    public float RemainingBlitzTime { get; private set; } = GameConfig.SurvivalBlitzStartSeconds;
    public float ElapsedGameTime { get; private set; }
    public float TitleAnimationTime { get; private set; }
    public float TickAccumulator { get; private set; }
    public float CurrentTickInterval { get; private set; } = GameConfig.BaseTickInterval;
    public float InterpolationAlpha { get; private set; } = 1f;

    public bool LastRunIsNewHighScore { get; private set; }
    public string OutcomeHeadline { get; private set; } = string.Empty;
    public string OutcomeSubtext { get; private set; } = string.Empty;

    public string? AchievementToastText { get; private set; }
    public float AchievementToastTimer { get; private set; }

    private float _meteorSpawnCooldown = 7.5f;
    private float _bonusItemCooldown = 6.5f;
    private float _afterimageCooldown;
    private int _tickCounter;

    private SnakeEntity _attractSnake = null!;
    private readonly SnakeEntity _attractDummyOpponent = new("Dummy", false, true, new GridPoint(0, 0), Direction.Right, 1) { IsAlive = false };
    private readonly List<FoodItem> _attractFoods = [];
    private readonly HashSet<GridPoint> _emptyObstacles = [];
    private float _attractTickAccum;

    public SnakeEntity AttractSnake => _attractSnake;
    public IReadOnlyList<FoodItem> AttractFoods => _attractFoods;
    public float AttractAlpha { get; private set; } = 1f;

    public event Action<SoundCue>? OnSound;
    public event Action<AchievementDefinition>? OnAchievementUnlocked;

    public GameEngine(ProfileService profileService, int? randomSeed = null)
    {
        _profileService = profileService;
        _rng = randomSeed.HasValue ? new Random(randomSeed.Value) : new Random();
        Effects.ScreenShakeEnabled = _profileService.Profile.ScreenShakeEnabled;
        PrimarySnake = CreatePrimarySnake();
        ResetAttractDemo();
    }

    private static SnakeEntity CreatePrimarySnake()
        => new("Player 1", isPlayerOne: true, isAi: false, new GridPoint(6, 11), Direction.Right, 4);

    public void StartNewRun(GameMode mode, int stageIndex = 1, bool countInStats = true)
    {
        SelectedMode = mode;
        StageIndex = mode == GameMode.Campaign ? Math.Clamp(stageIndex, 1, 5) : 1;
        StageInfo = ArenaMaps.BuildForMode(mode, StageIndex);

        Obstacles.Clear();
        foreach (var wall in StageInfo.Obstacles)
        {
            Obstacles.Add(wall);
        }

        Portals.Clear();
        Portals.AddRange(StageInfo.Portals);

        Foods.Clear();
        Hazards.Clear();
        Effects.Clear();

        PrimarySnake = CreatePrimarySnake();
        SecondarySnake = mode == GameMode.CyberDuel
            ? new SnakeEntity(
                DuelMode == DuelOpponentMode.AiRival ? "CPU Rival" : "Player 2",
                isPlayerOne: false,
                isAi: DuelMode == DuelOpponentMode.AiRival,
                new GridPoint(25, 11),
                Direction.Left,
                4)
            : null;

        ComboCount = 1;
        ComboTimer = 0f;
        BestComboThisRun = 1;
        RemainingBlitzTime = GameConfig.SurvivalBlitzStartSeconds;
        ElapsedGameTime = 0f;
        TickAccumulator = 0f;
        CurrentTickInterval = GameConfig.BaseTickInterval;
        InterpolationAlpha = 0f;
        LastRunIsNewHighScore = false;
        OutcomeHeadline = string.Empty;
        OutcomeSubtext = string.Empty;
        _meteorSpawnCooldown = 7.5f;
        _bonusItemCooldown = mode == GameMode.Overdrive ? 5.5f : 8.5f;
        _tickCounter = 0;

        SpawnFood(FoodKind.StandardApple);
        if (mode == GameMode.CyberDuel)
        {
            SpawnFood(FoodKind.StandardApple);
        }

        State = GameState.Playing;

        if (countInStats)
        {
            _profileService.Profile.TotalGamesPlayed++;
            _profileService.Save();
        }
    }

    public void AdvanceCampaignStage()
    {
        if (SelectedMode != GameMode.Campaign) return;
        int carryScore = PrimarySnake.Score;
        int carryApples = PrimarySnake.ApplesEaten;
        int nextStage = StageIndex + 1;
        StartNewRun(GameMode.Campaign, nextStage, countInStats: false);
        PrimarySnake.Score = carryScore;
        PrimarySnake.ApplesEaten = carryApples;
    }

    public void TogglePause()
    {
        if (State == GameState.Playing)
        {
            State = GameState.Paused;
            OnSound?.Invoke(SoundCue.MenuMove);
        }
        else if (State == GameState.Paused)
        {
            State = GameState.Playing;
            OnSound?.Invoke(SoundCue.MenuSelect);
        }
    }

    public void Update(float dt)
    {
        dt = Math.Clamp(dt, 0f, 0.05f);
        TitleAnimationTime += dt;

        if (AchievementToastTimer > 0f)
        {
            AchievementToastTimer = Math.Max(0f, AchievementToastTimer - dt);
            if (AchievementToastTimer <= 0f) AchievementToastText = null;
        }

        Effects.Update(dt);

        if (State != GameState.Playing)
        {
            if (State is GameState.TitleMenu or GameState.AchievementsView or GameState.ControlsHelp)
            {
                UpdateAttractDemo(dt);
            }
            return;
        }

        ElapsedGameTime += dt;

        bool allowDash = SelectedMode != GameMode.Classic;
        bool wasDashing = PrimarySnake.IsDashing;
        PrimarySnake.UpdateTimers(dt, allowDash);
        if (!wasDashing && PrimarySnake.IsDashing)
        {
            OnSound?.Invoke(SoundCue.DashStart);
        }

        SecondarySnake?.UpdateTimers(dt, allowDash: true);

        if (ComboTimer > 0f)
        {
            ComboTimer = Math.Max(0f, ComboTimer - dt);
            if (ComboTimer <= 0f)
            {
                ComboCount = 1;
            }
        }

        if (SelectedMode == GameMode.SurvivalBlitz)
        {
            RemainingBlitzTime = Math.Max(0f, RemainingBlitzTime - dt);
            if (RemainingBlitzTime <= 0f)
            {
                EndRun(
                    victory: true,
                    headline: "Time's Up!",
                    subtext: $"Final Score: {PrimarySnake.Score:N0} · {PrimarySnake.ApplesEaten} apples eaten");
                return;
            }
        }

        UpdateFoods(dt);
        UpdateHazards(dt);
        UpdateBonusSpawns(dt);
        UpdateDashAfterimages(dt);

        CurrentTickInterval = ComputeTickInterval();
        TickAccumulator += dt;

        int steps = 0;
        while (TickAccumulator >= CurrentTickInterval && State == GameState.Playing && steps < 3)
        {
            TickAccumulator -= CurrentTickInterval;
            ExecuteSimulationTick();
            steps++;
        }

        InterpolationAlpha = Math.Clamp(TickAccumulator / Math.Max(0.001f, CurrentTickInterval), 0f, 1f);
    }

    /// <summary>
    /// Executes a single deterministic grid tick (exposed for automated verification).
    /// </summary>
    public void StepSingleTickForTest()
    {
        if (State != GameState.Playing) return;
        ExecuteSimulationTick();
        InterpolationAlpha = 1f;
    }

    private float ComputeTickInterval()
    {
        float stepReduction = SelectedMode == GameMode.Classic
            ? PrimarySnake.ApplesEaten * GameConfig.ClassicSpeedStepPerApple
            : PrimarySnake.ApplesEaten * GameConfig.ArcadeSpeedStepPerApple;

        float interval = Math.Max(GameConfig.MinTickInterval, GameConfig.BaseTickInterval - stepReduction);

        if (SelectedMode == GameMode.Campaign)
        {
            interval = Math.Max(GameConfig.MinTickInterval, interval - (StageIndex - 1) * 0.005f);
        }

        if (PrimarySnake.ChronoTimer > 0f)
        {
            interval *= GameConfig.ChronoSpeedMultiplier;
        }
        else if (PrimarySnake.IsDashing)
        {
            interval *= GameConfig.DashSpeedMultiplier;
        }

        return interval;
    }

    private void ExecuteSimulationTick()
    {
        _tickCounter++;

        if (SecondarySnake != null && SecondarySnake.IsAlive && SecondarySnake.IsAi)
        {
            AiController.DecideNextMove(SecondarySnake, PrimarySnake, Foods, Obstacles, Portals, Hazards);
        }

        StepSnake(PrimarySnake, SecondarySnake);
        if (State != GameState.Playing) return;

        if (SecondarySnake != null && SecondarySnake.IsAlive)
        {
            StepSnake(SecondarySnake, PrimarySnake);
        }

        if (State != GameState.Playing) return;

        EvaluateDuelOutcome();
    }

    private void StepSnake(SnakeEntity snake, SnakeEntity? opponent)
    {
        if (!snake.IsAlive) return;

        snake.ConsumeNextDirection();
        GridPoint stepOffset = GridPoint.FromDirection(snake.CurrentDirection);
        GridPoint candidate = snake.Head + stepOffset;
        bool warped = false;

        // Portal check before collision check
        foreach (var portal in Portals)
        {
            if (portal.TryGetExit(candidate, out GridPoint exit))
            {
                GridPoint forward = exit + stepOffset;
                candidate = IsInsideArena(forward) && !IsBlockedCell(forward, snake, opponent, ignoreSelfAndObstacles: snake.GhostTimer > 0f)
                    ? forward
                    : exit;
                warped = true;
                OnSound?.Invoke(SoundCue.PortalWarp);
                Effects.SpawnShockwave(exit, portal.AccentColor, 2.8f, 0.35f, 3f);
                Effects.SpawnBurst(exit, portal.AccentColor, 14, 5.5f, 4.5f);

                if (snake.IsPlayerOne)
                {
                    _profileService.Profile.PortalsUsed++;
                    if (_profileService.Profile.PortalsUsed >= 10)
                    {
                        UnlockAchievement("PORTAL_RUNNER");
                    }
                }
                break;
            }
        }

        // 1. Outer arena boundary collision
        if (!IsInsideArena(candidate))
        {
            if (TryAbsorbWithShield(snake, opponent, isBoundary: true))
            {
                return;
            }

            HandleSnakeCrash(snake, opponent, "Ran into the outer wall.");
            return;
        }

        bool ignoreInternalCollisions = snake.GhostTimer > 0f || snake.InvulnerableGraceTimer > 0f;

        // 2. Interior walls & active meteor craters
        if (!ignoreInternalCollisions && (Obstacles.Contains(candidate) || IsOccupiedByActiveCrater(candidate)))
        {
            if (TryAbsorbWithShield(snake, opponent, isBoundary: false, crashCell: candidate))
            {
                snake.AdvanceHead(candidate, warped);
                return;
            }

            HandleSnakeCrash(snake, opponent, "Hit an arena barrier.");
            return;
        }

        // 3. Self-body collision (tail tip vacates simultaneously if PendingGrowth == 0)
        if (!ignoreInternalCollisions)
        {
            bool includeTail = snake.PendingGrowth > 0;
            if (snake.OccupiesCell(candidate, includeTailTip: includeTail))
            {
                if (TryAbsorbWithShield(snake, opponent, isBoundary: false, crashCell: candidate))
                {
                    snake.AdvanceHead(candidate, warped);
                    return;
                }

                HandleSnakeCrash(snake, opponent, "Tangled into your own tail.");
                return;
            }

            // 4. Opponent body collision (Cyber Duel)
            if (opponent != null && opponent.IsAlive)
            {
                bool includeOpponentTail = opponent.PendingGrowth > 0;
                if (opponent.OccupiesCell(candidate, includeTailTip: includeOpponentTail))
                {
                    if (TryAbsorbWithShield(snake, opponent, isBoundary: false, crashCell: candidate))
                    {
                        snake.AdvanceHead(candidate, warped);
                        return;
                    }

                    HandleSnakeCrash(snake, opponent, $"Cut off by {opponent.Name}!");
                    return;
                }
            }
        }

        // 5. Close-Call Graze Bonus (while dashing in Overdrive)
        if (SelectedMode == GameMode.Overdrive && snake.IsPlayerOne && snake.IsDashing && snake.GrazeCooldown <= 0f)
        {
            if (HasCloseCallNeighbor(candidate, snake))
            {
                snake.GrazeCounter++;
                snake.GrazeCooldown = 0.55f;
                snake.OverdriveEnergy = Math.Min(GameConfig.MaxOverdriveEnergy, snake.OverdriveEnergy + GameConfig.EnergyPerGraze);
                snake.Score += 15 * ComboCount;
                Effects.SpawnFloatingText(candidate, "+15 GRAZE!", Color.FromArgb(0, 240, 255), 0.75f, 0.92f);

                _profileService.Profile.GrazeCountTotal++;
                if (snake.GrazeCounter >= 5)
                {
                    UnlockAchievement("SPEED_DEMON");
                }
            }
        }

        // 6. Advance segments
        snake.AdvanceHead(candidate, warped);

        if (snake.IsPlayerOne && snake.Length >= 25)
        {
            UnlockAchievement("APEX_PYTHON");
        }

        // 7. Magnet pull
        if (snake.MagnetTimer > 0f)
        {
            PullNearbyFoodsToward(snake.Head);
        }

        // 8. Check food pickup
        CheckFoodConsumption(snake);
    }

    private bool TryAbsorbWithShield(SnakeEntity snake, SnakeEntity? opponent, bool isBoundary, GridPoint? crashCell = null)
    {
        if (!snake.HasShield) return false;

        snake.HasShield = false;
        snake.InvulnerableGraceTimer = GameConfig.ShieldGraceDuration;
        OnSound?.Invoke(SoundCue.ShieldBreak);
        Effects.AddTrauma(0.55f);
        Effects.SpawnShockwave(snake.Head, Color.FromArgb(0, 229, 255), 3.6f, 0.45f, 4f);
        Effects.SpawnBurst(snake.Head, Color.FromArgb(140, 245, 255), 22, 7.5f, 5f, squares: true);
        Effects.SpawnFloatingText(snake.Head, "AEGIS SAVE!", Color.FromArgb(120, 245, 255), 1.05f, 1.15f);

        if (snake.IsPlayerOne)
        {
            _profileService.Profile.ShieldsBroken++;
            UnlockAchievement("AEGIS_SURVIVOR");
        }

        if (isBoundary)
        {
            // Deflect perpendicular along a safe in-bounds direction
            Direction? safeDir = FindSafeDeflectionDirection(snake, opponent);
            if (safeDir.HasValue)
            {
                snake.ClearInputBuffer();
                snake.CurrentDirection = safeDir.Value;
                GridPoint deflected = snake.Head + GridPoint.FromDirection(safeDir.Value);
                snake.AdvanceHead(deflected, warped: false);
            }
        }
        else if (crashCell.HasValue)
        {
            // Clear any meteor crater hit by the shield
            for (int i = Hazards.Count - 1; i >= 0; i--)
            {
                if (Hazards[i].OccupiesCrater(crashCell.Value))
                {
                    Hazards.RemoveAt(i);
                }
            }
        }

        return true;
    }

    private Direction? FindSafeDeflectionDirection(SnakeEntity snake, SnakeEntity? opponent)
    {
        Direction? fallback = null;
        foreach (Direction dir in GridPoint.AllDirections)
        {
            if (GridPoint.IsOpposite(dir, snake.CurrentDirection)) continue;
            GridPoint next = snake.Head + GridPoint.FromDirection(dir);
            if (!IsInsideArena(next)) continue;

            fallback ??= dir;
            if (!IsBlockedCell(next, snake, opponent, ignoreSelfAndObstacles: false))
            {
                return dir;
            }
        }
        return fallback;
    }

    private void HandleSnakeCrash(SnakeEntity snake, SnakeEntity? opponent, string reason)
    {
        snake.IsAlive = false;
        snake.DeathReason = reason;
        OnSound?.Invoke(SoundCue.GameOver);
        Effects.AddTrauma(0.92f);
        Effects.SpawnShockwave(snake.Head, Color.FromArgb(255, 70, 95), 4.5f, 0.6f, 4.5f);
        Effects.SpawnBurst(snake.Head, Color.FromArgb(255, 90, 60), 34, 9f, 5.5f, squares: true);

        if (SelectedMode != GameMode.CyberDuel)
        {
            EndRun(victory: false, headline: "Game Over", subtext: reason);
        }
        else if (opponent != null && opponent.IsAlive)
        {
            if (snake.IsPlayerOne)
            {
                EndRun(victory: false, headline: $"{opponent.Name} Wins!", subtext: reason);
            }
            else
            {
                PrimarySnake.Score += 150;
                if (DuelMode == DuelOpponentMode.AiRival)
                {
                    _profileService.Profile.DuelsWon++;
                    UnlockAchievement("CYBER_CHAMPION");
                }
                EndRun(
                    victory: true,
                    headline: "You Won the Match!",
                    subtext: $"{opponent.Name} crashed! +150 bonus points.");
            }
        }
    }

    private void EvaluateDuelOutcome()
    {
        if (SelectedMode != GameMode.CyberDuel || SecondarySnake == null) return;
        if (!PrimarySnake.IsAlive && !SecondarySnake.IsAlive)
        {
            bool p1Wins = PrimarySnake.Score >= SecondarySnake.Score;
            EndRun(
                victory: p1Wins,
                headline: p1Wins ? "Draw — You Win on Points!" : $"Draw — {SecondarySnake.Name} Wins!",
                subtext: $"Player 1: {PrimarySnake.Score:N0} vs {SecondarySnake.Name}: {SecondarySnake.Score:N0}");
        }
    }

    private void CheckFoodConsumption(SnakeEntity snake)
    {
        for (int i = Foods.Count - 1; i >= 0; i--)
        {
            FoodItem food = Foods[i];
            if (food.Position != snake.Head) continue;

            Foods.RemoveAt(i);
            ApplyFoodReward(snake, food);
            break;
        }

        // Guarantee at least one StandardApple exists
        bool hasStandard = false;
        foreach (var f in Foods)
        {
            if (f.Kind == FoodKind.StandardApple)
            {
                hasStandard = true;
                break;
            }
        }
        if (!hasStandard)
        {
            if (!SpawnFood(FoodKind.StandardApple))
            {
                // Arena completely filled!
                EndRun(victory: true, headline: "Board Cleared!", subtext: "Every single tile filled — incredible run!");
            }
        }
    }

    private void ApplyFoodReward(SnakeEntity snake, FoodItem food)
    {
        if (SelectedMode != GameMode.Classic && snake.IsPlayerOne)
        {
            if (ComboTimer > 0f)
            {
                int increment = food.Kind == FoodKind.GoldenApple ? 2 : 1;
                ComboCount = Math.Min(GameConfig.MaxComboMultiplier, ComboCount + increment);
            }
            else
            {
                ComboCount = 1;
            }
            ComboTimer = GameConfig.ComboWindowSeconds;
            if (ComboCount > BestComboThisRun) BestComboThisRun = ComboCount;
            if (ComboCount >= GameConfig.FeverComboThreshold)
            {
                UnlockAchievement("COMBO_FRENZY");
            }
        }

        int multiplier = snake.IsPlayerOne ? ComboCount : 1;
        if (IsFeverActive && snake.IsPlayerOne)
        {
            multiplier = Math.Min(10, multiplier + 1);
        }

        switch (food.Kind)
        {
            case FoodKind.StandardApple:
                snake.PendingGrowth += 1;
                snake.ApplesEaten += 1;
                int stdPoints = 10 * multiplier;
                snake.Score += stdPoints;
                snake.OverdriveEnergy = Math.Min(GameConfig.MaxOverdriveEnergy, snake.OverdriveEnergy + GameConfig.EnergyPerApple);
                if (SelectedMode == GameMode.SurvivalBlitz && snake.IsPlayerOne)
                {
                    RemainingBlitzTime += GameConfig.BlitzAppleTimeBonus;
                }
                OnSound?.Invoke(SoundCue.EatApple);
                Effects.SpawnBurst(food.Position, Color.FromArgb(255, 82, 108), 14, 6.2f, 4.5f);
                Effects.SpawnFloatingText(food.Position, multiplier > 1 ? $"+{stdPoints} x{multiplier}" : $"+{stdPoints}", Color.White, 0.8f);
                break;

            case FoodKind.GoldenApple:
                snake.PendingGrowth += 2;
                snake.ApplesEaten += 1;
                int goldPoints = 50 * multiplier;
                snake.Score += goldPoints;
                snake.OverdriveEnergy = Math.Min(GameConfig.MaxOverdriveEnergy, snake.OverdriveEnergy + GameConfig.EnergyPerGoldenApple);
                if (SelectedMode == GameMode.SurvivalBlitz && snake.IsPlayerOne)
                {
                    RemainingBlitzTime += GameConfig.BlitzGoldenTimeBonus;
                }
                OnSound?.Invoke(SoundCue.EatGolden);
                Effects.AddTrauma(0.28f);
                Effects.SpawnShockwave(food.Position, Color.Gold, 3.2f, 0.45f, 3.2f);
                Effects.SpawnBurst(food.Position, Color.Gold, 24, 8f, 5f);
                Effects.SpawnFloatingText(food.Position, $"GOLDEN +{goldPoints}!", Color.Gold, 1.05f, 1.15f);
                break;

            case FoodKind.PowerShield:
                snake.HasShield = true;
                snake.Score += 25 * multiplier;
                OnSound?.Invoke(SoundCue.PowerUp);
                Effects.SpawnShockwave(food.Position, Color.Cyan, 3.0f, 0.4f, 3f);
                Effects.SpawnFloatingText(food.Position, "AEGIS SHIELD!", Color.Cyan, 1.0f, 1.1f);
                break;

            case FoodKind.PowerGhost:
                snake.GhostTimer = GameConfig.GhostDuration;
                snake.Score += 25 * multiplier;
                OnSound?.Invoke(SoundCue.PowerUp);
                Effects.SpawnShockwave(food.Position, Color.FromArgb(196, 130, 255), 3.0f, 0.4f, 3f);
                Effects.SpawnFloatingText(food.Position, "PHASE GHOST!", Color.FromArgb(215, 165, 255), 1.0f, 1.1f);
                break;

            case FoodKind.PowerMagnet:
                snake.MagnetTimer = GameConfig.MagnetDuration;
                snake.Score += 25 * multiplier;
                OnSound?.Invoke(SoundCue.PowerUp);
                Effects.SpawnShockwave(food.Position, Color.FromArgb(255, 158, 68), 3.0f, 0.4f, 3f);
                Effects.SpawnFloatingText(food.Position, "MAGNET PULSE!", Color.FromArgb(255, 185, 95), 1.0f, 1.1f);
                break;

            case FoodKind.PowerChrono:
                snake.ChronoTimer = GameConfig.ChronoDuration;
                snake.Score += 25 * multiplier;
                OnSound?.Invoke(SoundCue.PowerUp);
                Effects.SpawnShockwave(food.Position, Color.FromArgb(95, 255, 185), 3.0f, 0.4f, 3f);
                Effects.SpawnFloatingText(food.Position, "CHRONO SLOW!", Color.FromArgb(120, 255, 200), 1.0f, 1.1f);
                break;

            case FoodKind.NanoTrim:
                int trimmed = snake.TrimTail(3, minLength: 3);
                int trimPts = 35 * multiplier;
                snake.Score += trimPts;
                OnSound?.Invoke(SoundCue.PowerUp);
                Effects.SpawnShockwave(food.Position, Color.FromArgb(110, 240, 120), 2.8f, 0.38f, 3f);
                Effects.SpawnFloatingText(food.Position, trimmed > 0 ? $"NANO-TRIM -{trimmed}!" : $"+{trimPts}", Color.LightGreen, 0.95f);
                break;
        }

        if (snake.IsPlayerOne)
        {
            _profileService.Profile.TotalApplesEaten++;
            UnlockAchievement("FIRST_BYTE");

            if (SelectedMode == GameMode.Classic && snake.Score >= 200)
            {
                UnlockAchievement("CLASSIC_CENTURY");
            }

            if (SelectedMode == GameMode.SurvivalBlitz && snake.Score >= 800)
            {
                UnlockAchievement("BLITZ_MASTER");
            }

            if (SelectedMode == GameMode.Campaign && snake.ApplesEaten >= StageInfo.TargetApples)
            {
                CompleteCampaignStage();
            }
        }
    }

    private void CompleteCampaignStage()
    {
        PrimarySnake.Score += StageIndex * 100;
        OnSound?.Invoke(SoundCue.StageClear);
        Effects.SpawnShockwave(PrimarySnake.Head, Color.Gold, 5f, 0.6f, 4f);

        if (StageIndex > _profileService.Profile.HighestCampaignStageCleared)
        {
            _profileService.Profile.HighestCampaignStageCleared = StageIndex;
        }

        if (StageIndex >= 5)
        {
            UnlockAchievement("CAMPAIGN_CONQUEROR");
            EndRun(
                victory: true,
                headline: "Campaign Complete!",
                subtext: $"All 5 stages cleared · Final Score: {PrimarySnake.Score:N0}");
        }
        else
        {
            CommitProfileStats();
            State = GameState.StageClear;
            OutcomeHeadline = $"Stage {StageIndex} Clear!";
            OutcomeSubtext = $"+{StageIndex * 100} stage bonus · Next up: {ArenaMaps.BuildCampaignStage(StageIndex + 1).Title}";
        }
    }

    private void EndRun(bool victory, string headline, string subtext)
    {
        State = victory ? GameState.Victory : GameState.GameOver;
        OutcomeHeadline = headline;
        OutcomeSubtext = subtext;
        CommitProfileStats();
    }

    private void CommitProfileStats()
    {
        var profile = _profileService.Profile;
        LastRunIsNewHighScore = profile.TryUpdateHighScore(SelectedMode, PrimarySnake.Score);
        if (PrimarySnake.MaxLengthReached > profile.LongestSnakeEver)
        {
            profile.LongestSnakeEver = PrimarySnake.MaxLengthReached;
        }
        if (BestComboThisRun > profile.HighestComboEver)
        {
            profile.HighestComboEver = BestComboThisRun;
        }
        _profileService.Save();
    }

    public bool SpawnFood(FoodKind kind, GridPoint? forcedCell = null)
    {
        GridPoint chosen;
        if (forcedCell.HasValue)
        {
            chosen = forcedCell.Value;
        }
        else
        {
            var freeCells = GatherFreeSpawnCells();
            if (freeCells.Count == 0) return false;
            chosen = freeCells[_rng.Next(freeCells.Count)];
        }

        float? lifetime = kind switch
        {
            FoodKind.StandardApple => null,
            FoodKind.GoldenApple => 9.5f,
            _ => 11.5f
        };

        Foods.Add(new FoodItem(chosen, kind, ElapsedGameTime, lifetime));
        return true;
    }

    private List<GridPoint> GatherFreeSpawnCells()
    {
        var free = new List<GridPoint>(GameConfig.GridWidth * GameConfig.GridHeight);
        for (int x = 0; x < GameConfig.GridWidth; x++)
        {
            for (int y = 0; y < GameConfig.GridHeight; y++)
            {
                var p = new GridPoint(x, y);
                if (Obstacles.Contains(p)) continue;
                if (PrimarySnake.OccupiesCell(p)) continue;
                if (SecondarySnake != null && SecondarySnake.IsAlive && SecondarySnake.OccupiesCell(p)) continue;
                if (IsPortalTile(p) || IsOccupiedByActiveCrater(p)) continue;

                bool hasFood = false;
                foreach (var f in Foods)
                {
                    if (f.Position == p)
                    {
                        hasFood = true;
                        break;
                    }
                }
                if (!hasFood) free.Add(p);
            }
        }
        return free;
    }

    private void PullNearbyFoodsToward(GridPoint targetHead)
    {
        foreach (var food in Foods)
        {
            int dist = food.Position.ManhattanDistance(targetHead);
            if (dist is <= 0 or > 5) continue;

            int dx = Math.Sign(targetHead.X - food.Position.X);
            int dy = Math.Sign(targetHead.Y - food.Position.Y);

            GridPoint candidate = Math.Abs(targetHead.X - food.Position.X) >= Math.Abs(targetHead.Y - food.Position.Y)
                ? new GridPoint(food.Position.X + dx, food.Position.Y)
                : new GridPoint(food.Position.X, food.Position.Y + dy);

            if (!IsInsideArena(candidate) || Obstacles.Contains(candidate))
            {
                candidate = dy != 0
                    ? new GridPoint(food.Position.X, food.Position.Y + dy)
                    : new GridPoint(food.Position.X + dx, food.Position.Y);
            }

            if (IsInsideArena(candidate) && !Obstacles.Contains(candidate))
            {
                food.VisualPrevPos = food.Position;
                food.Position = candidate;
                food.MagnetSlideProgress = 0f;
            }
        }
    }

    private void UpdateFoods(float dt)
    {
        for (int i = Foods.Count - 1; i >= 0; i--)
        {
            var food = Foods[i];
            if (food.MagnetSlideProgress < 1f)
            {
                food.MagnetSlideProgress = Math.Min(1f, food.MagnetSlideProgress + dt * 9f);
            }

            if (food.TimeRemaining.HasValue)
            {
                food.TimeRemaining -= dt;
                if (food.TimeRemaining <= 0f)
                {
                    Foods.RemoveAt(i);
                }
            }
        }
    }

    private void UpdateHazards(float dt)
    {
        for (int i = Hazards.Count - 1; i >= 0; i--)
        {
            var h = Hazards[i];
            if (!h.HasImpacted)
            {
                h.WarningTimer -= dt;
                if (h.WarningTimer <= 0f)
                {
                    h.HasImpacted = true;
                    OnSound?.Invoke(SoundCue.HazardImpact);
                    Effects.AddTrauma(0.38f);
                    Effects.SpawnShockwave(h.Center, Color.FromArgb(255, 95, 55), 3.4f, 0.45f, 3.5f);
                    Effects.SpawnBurst(h.Center, Color.FromArgb(255, 110, 45), 20, 7f, 5f, squares: true);
                }
            }
            else
            {
                h.ActiveCraterTimer -= dt;
                if (h.ActiveCraterTimer <= 0f)
                {
                    Hazards.RemoveAt(i);
                }
            }
        }

        if (!StageInfo.HasMeteors) return;

        _meteorSpawnCooldown -= dt;
        if (_meteorSpawnCooldown <= 0f)
        {
            _meteorSpawnCooldown = SelectedMode == GameMode.Overdrive ? 9.5f : 11.0f;
            if (Hazards.Count < 2)
            {
                TrySpawnMeteorHazard();
            }
        }
    }

    private void TrySpawnMeteorHazard()
    {
        for (int attempt = 0; attempt < 24; attempt++)
        {
            int x = _rng.Next(2, GameConfig.GridWidth - 2);
            int y = _rng.Next(2, GameConfig.GridHeight - 2);
            var center = new GridPoint(x, y);

            if (center.ManhattanDistance(PrimarySnake.Head) < 5) continue;
            if (SecondarySnake != null && center.ManhattanDistance(SecondarySnake.Head) < 5) continue;
            if (Obstacles.Contains(center) || IsPortalTile(center)) continue;

            Hazards.Add(new MeteorHazard(center));
            OnSound?.Invoke(SoundCue.HazardSpawn);
            Effects.SpawnFloatingText(center, "METEOR INCOMING!", Color.FromArgb(255, 110, 90), 1.1f, 0.9f);
            break;
        }
    }

    private void UpdateBonusSpawns(float dt)
    {
        if (SelectedMode == GameMode.Classic) return;

        _bonusItemCooldown -= dt;
        if (_bonusItemCooldown > 0f) return;

        _bonusItemCooldown = SelectedMode == GameMode.Overdrive ? 6.2f : 8.5f;
        if (Foods.Count >= 4) return;

        double roll = _rng.NextDouble();
        FoodKind kind = roll switch
        {
            < 0.34 => FoodKind.GoldenApple,
            < 0.50 => FoodKind.PowerShield,
            < 0.66 => FoodKind.PowerGhost,
            < 0.80 => FoodKind.PowerMagnet,
            < 0.92 => FoodKind.PowerChrono,
            _ => FoodKind.NanoTrim
        };

        SpawnFood(kind);
    }

    private void UpdateDashAfterimages(float dt)
    {
        _afterimageCooldown -= dt;
        if (_afterimageCooldown > 0f) return;
        _afterimageCooldown = 0.045f;

        if (PrimarySnake.IsDashing)
        {
            Effects.SpawnAfterimage(PrimarySnake.Head.ToCenterPointF(1f), Color.FromArgb(0, 240, 255), 0.42f);
        }
        if (SecondarySnake != null && SecondarySnake.IsAlive && SecondarySnake.IsDashing)
        {
            Effects.SpawnAfterimage(SecondarySnake.Head.ToCenterPointF(1f), Color.FromArgb(255, 70, 180), 0.42f);
        }
    }

    private bool HasCloseCallNeighbor(GridPoint head, SnakeEntity snake)
    {
        foreach (Direction dir in GridPoint.AllDirections)
        {
            GridPoint n = head + GridPoint.FromDirection(dir);
            if (!IsInsideArena(n) || Obstacles.Contains(n))
            {
                return true;
            }

            // Skip index 0 (head) and 1 (neck directly behind head)
            for (int i = 2; i < snake.Segments.Count; i++)
            {
                if (snake.Segments[i].Current == n)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private bool IsBlockedCell(GridPoint cell, SnakeEntity self, SnakeEntity? opponent, bool ignoreSelfAndObstacles)
    {
        if (!IsInsideArena(cell)) return true;
        if (ignoreSelfAndObstacles) return false;
        if (Obstacles.Contains(cell) || IsOccupiedByActiveCrater(cell)) return true;
        if (self.OccupiesCell(cell, includeTailTip: self.PendingGrowth > 0)) return true;
        if (opponent != null && opponent.IsAlive && opponent.OccupiesCell(cell, includeTailTip: opponent.PendingGrowth > 0)) return true;
        return false;
    }

    private bool IsOccupiedByActiveCrater(GridPoint cell)
    {
        foreach (var h in Hazards)
        {
            if (h.OccupiesCrater(cell)) return true;
        }
        return false;
    }

    private bool IsPortalTile(GridPoint cell)
    {
        foreach (var p in Portals)
        {
            if (p.EntryA == cell || p.EntryB == cell) return true;
        }
        return false;
    }

    private static bool IsInsideArena(GridPoint p)
        => p.X >= 0 && p.X < GameConfig.GridWidth && p.Y >= 0 && p.Y < GameConfig.GridHeight;

    private void UnlockAchievement(string id)
    {
        if (_profileService.TryUnlockAchievement(id))
        {
            var def = AchievementCatalog.FindById(id);
            if (def != null)
            {
                AchievementToastText = $"Unlocked: {def.Title}";
                AchievementToastTimer = 4.0f;
                OnSound?.Invoke(SoundCue.Achievement);
                OnAchievementUnlocked?.Invoke(def);
            }
        }
    }

    private void ResetAttractDemo()
    {
        _attractSnake = new SnakeEntity("Attract", false, true, new GridPoint(8, 11), Direction.Right, 6);
        _attractFoods.Clear();
        SpawnAttractFood();
        _attractTickAccum = 0f;
        AttractAlpha = 1f;
    }

    private void SpawnAttractFood()
    {
        for (int attempt = 0; attempt < 40; attempt++)
        {
            var pt = new GridPoint(_rng.Next(2, GameConfig.GridWidth - 2), _rng.Next(2, GameConfig.GridHeight - 2));
            if (!_attractSnake.OccupiesCell(pt))
            {
                _attractFoods.Add(new FoodItem(pt, FoodKind.StandardApple, TitleAnimationTime));
                return;
            }
        }
        _attractFoods.Add(new FoodItem(new GridPoint(22, 11), FoodKind.StandardApple, TitleAnimationTime));
    }

    private void UpdateAttractDemo(float dt)
    {
        const float attractTickInterval = 0.13f;
        _attractTickAccum += dt;
        while (_attractTickAccum >= attractTickInterval)
        {
            _attractTickAccum -= attractTickInterval;
            AiController.DecideNextMove(_attractSnake, _attractDummyOpponent, _attractFoods, _emptyObstacles, Portals, Hazards);
            _attractSnake.ConsumeNextDirection();

            GridPoint next = _attractSnake.Head + GridPoint.FromDirection(_attractSnake.CurrentDirection);
            bool hitSelf = _attractSnake.OccupiesCell(next, includeTailTip: _attractSnake.PendingGrowth > 0);
            if (!IsInsideArena(next) || hitSelf)
            {
                ResetAttractDemo();
                break;
            }

            _attractSnake.AdvanceHead(next, warped: false);

            for (int i = _attractFoods.Count - 1; i >= 0; i--)
            {
                if (_attractFoods[i].Position == _attractSnake.Head)
                {
                    _attractFoods.RemoveAt(i);
                    if (_attractSnake.Length < 14)
                    {
                        _attractSnake.PendingGrowth++;
                    }
                    Effects.SpawnBurst(next, Color.FromArgb(255, 82, 108), 10, 4.5f, 4f);
                    SpawnAttractFood();
                }
            }
        }
        AttractAlpha = Math.Clamp(_attractTickAccum / attractTickInterval, 0f, 1f);
    }
}
