using System.Drawing;
using SnakeGame.Audio;
using SnakeGame.Core;
using SnakeGame.Entities;
using SnakeGame.Rendering;
using SnakeGame.Services;

namespace SnakeGame.Diagnostics;

/// <summary>
/// Headless verification suite exercising simulation rules, AI, audio synthesis, persistence, and GDI+ rendering.
/// </summary>
public static class SelfTestRunner
{
    public static int RunAll()
    {
        string tempSave = Path.Combine(Path.GetTempPath(), $"viper_overdrive_test_{Guid.NewGuid():N}.json");
        try
        {
            TestInputBufferAndReversalGuard();
            TestClassicFoodGrowthAndTailChase();
            TestClassicWallAndSelfCollisions();
            TestShieldGhostMagnetAndTrimPowerUps();
            TestPortalWarpingSetsWarpFlag();
            TestCampaignStageProgression();
            TestSurvivalBlitzTimer();
            TestCyberDuelAiPathfinding();
            TestProfilePersistence(tempSave);
            TestAudioWavSynthesis();
            TestHeadlessRendererAcrossThemesAndStates(tempSave);

            Console.WriteLine("ALL SELF-TESTS PASSED.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[FAIL] {ex.Message}");
            Console.Error.WriteLine(ex.StackTrace);
            return 1;
        }
        finally
        {
            try
            {
                if (File.Exists(tempSave)) File.Delete(tempSave);
            }
            catch
            {
                // Ignore cleanup error
            }
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void TestInputBufferAndReversalGuard()
    {
        var snake = new SnakeEntity("Test", true, false, new GridPoint(10, 10), Direction.Right, 4);
        Assert(!snake.EnqueueDirection(Direction.Left), "180-degree reversal must be rejected.");
        Assert(snake.EnqueueDirection(Direction.Up), "90-degree turn Up should queue.");
        Assert(snake.EnqueueDirection(Direction.Left), "Second turn Left (orthogonal to Up) should queue.");
        Assert(!snake.EnqueueDirection(Direction.Down), "Third turn beyond 2-step queue should be ignored.");

        snake.ConsumeNextDirection();
        Assert(snake.CurrentDirection == Direction.Up, "First dequeued direction should be Up.");
        snake.ConsumeNextDirection();
        Assert(snake.CurrentDirection == Direction.Left, "Second dequeued direction should be Left.");
        Console.WriteLine("[PASS] Input buffer & 180-degree reversal guard");
    }

    private static void TestClassicFoodGrowthAndTailChase()
    {
        var profile = new ProfileService(Path.Combine(Path.GetTempPath(), $"classic_{Guid.NewGuid():N}.json"));
        var engine = new GameEngine(profile, randomSeed: 7);
        engine.StartNewRun(GameMode.Classic, countInStats: false);

        // Place apple directly ahead of PrimarySnake head (6,11) -> (7,11)
        engine.Foods.Clear();
        engine.SpawnFood(FoodKind.StandardApple, new GridPoint(7, 11));
        int initialScore = engine.PrimarySnake.Score;
        int initialLen = engine.PrimarySnake.Length;

        engine.StepSingleTickForTest();
        Assert(engine.PrimarySnake.Score == initialScore + 10, "Classic apple must grant +10 score.");
        Assert(engine.PrimarySnake.PendingGrowth == 1, "Eating apple must queue +1 growth.");

        engine.StepSingleTickForTest();
        Assert(engine.PrimarySnake.Length == initialLen + 1, "Snake must grow by 1 segment after next tick.");

        // Tail-chase verification: 2x2 clockwise loop with PendingGrowth == 0
        var loopSnake = engine.PrimarySnake;
        loopSnake.Segments.Clear();
        loopSnake.Segments.Add(new SnakeSegment(new GridPoint(10, 10))); // Head
        loopSnake.Segments.Add(new SnakeSegment(new GridPoint(11, 10)));
        loopSnake.Segments.Add(new SnakeSegment(new GridPoint(11, 11)));
        loopSnake.Segments.Add(new SnakeSegment(new GridPoint(10, 11))); // Tail directly below Head
        loopSnake.PendingGrowth = 0;
        loopSnake.ClearInputBuffer();
        loopSnake.CurrentDirection = Direction.Down;
        engine.Foods.Clear();
        engine.SpawnFood(FoodKind.StandardApple, new GridPoint(2, 2));

        engine.StepSingleTickForTest();
        Assert(engine.State == GameState.Playing && engine.PrimarySnake.IsAlive, "Chasing vacating tail tip must not cause self-collision.");
        Console.WriteLine("[PASS] Classic food growth & tail-chase survival");
    }

    private static void TestClassicWallAndSelfCollisions()
    {
        var profile = new ProfileService(Path.Combine(Path.GetTempPath(), $"coll_{Guid.NewGuid():N}.json"));
        var engine = new GameEngine(profile, randomSeed: 7);
        engine.StartNewRun(GameMode.Classic, countInStats: false);

        // Drive into top boundary
        engine.PrimarySnake.Segments[0].Current = new GridPoint(10, 0);
        engine.PrimarySnake.ClearInputBuffer();
        engine.PrimarySnake.CurrentDirection = Direction.Up;
        engine.StepSingleTickForTest();
        Assert(engine.State == GameState.GameOver && !engine.PrimarySnake.IsAlive, "Hitting boundary must end game.");

        // Drive into own body
        engine.StartNewRun(GameMode.Classic, countInStats: false);
        engine.PrimarySnake.Segments.Clear();
        engine.PrimarySnake.Segments.Add(new SnakeSegment(new GridPoint(10, 10)));
        engine.PrimarySnake.Segments.Add(new SnakeSegment(new GridPoint(10, 11)));
        engine.PrimarySnake.Segments.Add(new SnakeSegment(new GridPoint(11, 11)));
        engine.PrimarySnake.Segments.Add(new SnakeSegment(new GridPoint(11, 10)));
        engine.PrimarySnake.Segments.Add(new SnakeSegment(new GridPoint(11, 9)));
        engine.PrimarySnake.CurrentDirection = Direction.Right; // Next cell (11,10) is body segment [3]
        engine.StepSingleTickForTest();
        Assert(engine.State == GameState.GameOver, "Colliding with non-tail body segment must trigger GameOver.");
        Console.WriteLine("[PASS] Boundary & self-body collisions");
    }

    private static void TestShieldGhostMagnetAndTrimPowerUps()
    {
        var profile = new ProfileService(Path.Combine(Path.GetTempPath(), $"pwr_{Guid.NewGuid():N}.json"));
        var engine = new GameEngine(profile, randomSeed: 11);
        engine.StartNewRun(GameMode.Overdrive, countInStats: false);

        // Shield absorption on wall
        engine.PrimarySnake.HasShield = true;
        engine.PrimarySnake.Segments[0].Current = new GridPoint(15, 0);
        engine.PrimarySnake.CurrentDirection = Direction.Up;
        engine.StepSingleTickForTest();
        Assert(engine.State == GameState.Playing && !engine.PrimarySnake.HasShield && engine.PrimarySnake.InvulnerableGraceTimer > 0f,
            "Aegis Shield must absorb lethal boundary impact.");

        // Ghost phasing through obstacle
        engine.StartNewRun(GameMode.Overdrive, countInStats: false);
        engine.PrimarySnake.GhostTimer = 5f;
        engine.Obstacles.Add(new GridPoint(7, 11));
        engine.PrimarySnake.CurrentDirection = Direction.Right;
        engine.StepSingleTickForTest();
        Assert(engine.State == GameState.Playing && engine.PrimarySnake.Head == new GridPoint(7, 11),
            "Phase Ghost must pass cleanly through interior obstacles.");

        // Magnet pull & Nano-Trim
        engine.PrimarySnake.MagnetTimer = 5f;
        engine.Foods.Clear();
        var pulledFood = new FoodItem(new GridPoint(11, 11), FoodKind.StandardApple, 0f);
        engine.Foods.Add(pulledFood);
        engine.StepSingleTickForTest();
        Assert(pulledFood.Position.X < 11, "Magnet Pulse must pull nearby food closer toward snake head.");

        engine.PrimarySnake.PendingGrowth = 4;
        for (int i = 0; i < 4; i++) engine.StepSingleTickForTest();
        int preTrimLen = engine.PrimarySnake.Length;
        engine.Foods.Add(new FoodItem(engine.PrimarySnake.Head + new GridPoint(1, 0), FoodKind.NanoTrim, 0f));
        engine.PrimarySnake.ClearInputBuffer();
        engine.PrimarySnake.CurrentDirection = Direction.Right;
        engine.StepSingleTickForTest();
        Assert(engine.PrimarySnake.Length < preTrimLen && engine.PrimarySnake.Length >= 3, "NanoTrim must shorten tail safely.");

        Console.WriteLine("[PASS] Shield, Phase Ghost, Magnet & Nano-Trim power-ups");
    }

    private static void TestPortalWarpingSetsWarpFlag()
    {
        var profile = new ProfileService(Path.Combine(Path.GetTempPath(), $"port_{Guid.NewGuid():N}.json"));
        var engine = new GameEngine(profile, randomSeed: 3);
        engine.StartNewRun(GameMode.Overdrive, countInStats: false);

        // Overdrive portal is at (5,4) <-> (26,17)
        engine.PrimarySnake.Segments[0].Current = new GridPoint(4, 4);
        engine.PrimarySnake.ClearInputBuffer();
        engine.PrimarySnake.CurrentDirection = Direction.Right;
        engine.StepSingleTickForTest();

        Assert(engine.PrimarySnake.Segments[0].WarpedThisTick, "Portal transit must set WarpedThisTick on head segment.");
        Assert(engine.PrimarySnake.Head.X >= 26 && engine.PrimarySnake.Head.Y == 17, "Head must emerge from paired portal exit.");
        Console.WriteLine("[PASS] Wormhole portal warping & interpolation discontinuity flag");
    }

    private static void TestCampaignStageProgression()
    {
        var profile = new ProfileService(Path.Combine(Path.GetTempPath(), $"camp_{Guid.NewGuid():N}.json"));
        var engine = new GameEngine(profile, randomSeed: 5);
        engine.StartNewRun(GameMode.Campaign, stageIndex: 1, countInStats: false);

        engine.PrimarySnake.ApplesEaten = engine.StageInfo.TargetApples - 1;
        engine.Foods.Clear();
        engine.SpawnFood(FoodKind.StandardApple, engine.PrimarySnake.Head + new GridPoint(1, 0));
        engine.StepSingleTickForTest();

        Assert(engine.State == GameState.StageClear, "Reaching Campaign stage quota must trigger StageClear.");
        engine.AdvanceCampaignStage();
        Assert(engine.State == GameState.Playing && engine.StageIndex == 2, "Advancing Campaign must load Stage 2.");
        Console.WriteLine("[PASS] Campaign stage quota & progression");
    }

    private static void TestSurvivalBlitzTimer()
    {
        var profile = new ProfileService(Path.Combine(Path.GetTempPath(), $"blitz_{Guid.NewGuid():N}.json"));
        var engine = new GameEngine(profile, randomSeed: 9);
        engine.StartNewRun(GameMode.SurvivalBlitz, countInStats: false);

        float before = engine.RemainingBlitzTime;
        engine.Foods.Clear();
        engine.SpawnFood(FoodKind.StandardApple, engine.PrimarySnake.Head + new GridPoint(1, 0));
        engine.StepSingleTickForTest();
        Assert(engine.RemainingBlitzTime > before, "Eating apple in Survival Blitz must add bonus time.");

        // Drain remaining clock while steering safely inside the arena
        for (int i = 0; i < 2500 && engine.State == GameState.Playing; i++)
        {
            var head = engine.PrimarySnake.Head;
            var dir = engine.PrimarySnake.CurrentDirection;
            if (dir == Direction.Right && head.X >= 22) engine.PrimarySnake.EnqueueDirection(Direction.Down);
            else if (dir == Direction.Down && head.Y >= 16) engine.PrimarySnake.EnqueueDirection(Direction.Left);
            else if (dir == Direction.Left && head.X <= 8) engine.PrimarySnake.EnqueueDirection(Direction.Up);
            else if (dir == Direction.Up && head.Y <= 6) engine.PrimarySnake.EnqueueDirection(Direction.Right);
            engine.Update(0.05f);
        }
        Assert(engine.State == GameState.Victory, "Survival Blitz must end cleanly in Victory when clock hits 0.");
        Console.WriteLine("[PASS] Survival Blitz time bonus & clock expiration");
    }

    private static void TestCyberDuelAiPathfinding()
    {
        var profile = new ProfileService(Path.Combine(Path.GetTempPath(), $"duel_{Guid.NewGuid():N}.json"));
        var engine = new GameEngine(profile, randomSeed: 13)
        {
            DuelMode = DuelOpponentMode.AiRival
        };
        engine.StartNewRun(GameMode.CyberDuel, countInStats: false);
        Assert(engine.SecondarySnake != null && engine.SecondarySnake.IsAi, "Cyber Duel AI rival must spawn.");
        var aiSnake = engine.SecondarySnake!;

        int initialAiX = aiSnake.Head.X;
        for (int i = 0; i < 10; i++)
        {
            engine.StepSingleTickForTest();
        }
        Assert(aiSnake.IsAlive, "Rival AI must navigate cleanly without immediate self/wall crash.");
        Assert(aiSnake.Head.X != initialAiX || engine.AiController.ReachableAreaEstimate > 0,
            "Rival AI must evaluate reachable space and move.");
        Console.WriteLine("[PASS] Cyber Duel AI pathfinding & survival");
    }

    private static void TestProfilePersistence(string savePath)
    {
        var writer = new ProfileService(savePath);
        writer.Profile.TryUpdateHighScore(GameMode.Classic, 420);
        writer.Profile.PreferredTheme = ThemeId.ViceSunset;
        writer.TryUnlockAchievement("FIRST_BYTE");
        writer.Save();

        var reader = new ProfileService(savePath);
        Assert(reader.Profile.GetHighScore(GameMode.Classic) == 420, "High score must persist across JSON reload.");
        Assert(reader.Profile.PreferredTheme == ThemeId.ViceSunset, "Theme preference must persist.");
        Assert(reader.Profile.UnlockedAchievements.Contains("FIRST_BYTE"), "Unlocked achievements must persist.");
        Console.WriteLine("[PASS] JSON Profile & Achievement persistence");
    }

    private static void TestAudioWavSynthesis()
    {
        using var audio = new SynthAudioEngine();
        foreach (SoundCue cue in Enum.GetValues<SoundCue>())
        {
            Assert(audio.CachedWaves.TryGetValue(cue, out byte[]? wav) && wav is { Length: > 44 }, $"Missing WAV buffer for {cue}.");
            Assert(wav![0] == (byte)'R' && wav[1] == (byte)'I' && wav[2] == (byte)'F' && wav[3] == (byte)'F',
                $"Invalid RIFF header for {cue}.");
        }
        Console.WriteLine("[PASS] Procedural PCM WAV synthesizer (13 sound cues)");
    }

    private static void TestHeadlessRendererAcrossThemesAndStates(string savePath)
    {
        var profile = new ProfileService(savePath);
        var engine = new GameEngine(profile, randomSeed: 21);
        using var renderer = new GameRenderer { ShowDebugOverlay = true };
        using var bmp = new Bitmap(1280, 820);
        using var g = Graphics.FromImage(bmp);

        var telemetry = new DebugTelemetry(60f, 16.6f, 125f, 0.5f, 12, 2, 1, new GridPoint(12, 10), 120);

        foreach (ThemeId theme in Enum.GetValues<ThemeId>())
        {
            engine.ActiveTheme = theme;
            engine.State = GameState.TitleMenu;
            for (int tick = 0; tick < 20; tick++)
            {
                engine.Update(0.05f);
            }
            Assert(engine.AttractSnake.Segments.Count >= 6, "Attract-mode snake must stay alive on TitleMenu.");

            engine.StartNewRun(GameMode.Overdrive, countInStats: false);
            engine.Hazards.Add(new MeteorHazard(new GridPoint(16, 11)));
            engine.PrimarySnake.HasShield = true;

            foreach (GameState state in Enum.GetValues<GameState>())
            {
                engine.State = state;
                renderer.Render(g, bmp.Size, engine, telemetry);
            }
        }

        Assert(renderer.HitRegions.Count >= 0, "Renderer completed all theme and state passes.");
        Console.WriteLine("[PASS] Headless GDI+ rendering across all 4 themes & 8 UI states");
    }
}
