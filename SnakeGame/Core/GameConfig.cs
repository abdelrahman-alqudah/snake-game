namespace SnakeGame.Core;

/// <summary>
/// Centralized gameplay tuning constants for Viper Overdrive.
/// </summary>
public static class GameConfig
{
    public const int GridWidth = 32;
    public const int GridHeight = 22;

    public const float BaseTickInterval = 0.125f;
    public const float MinTickInterval = 0.068f;
    public const float ClassicSpeedStepPerApple = 0.0014f;
    public const float ArcadeSpeedStepPerApple = 0.0018f;

    public const float DashSpeedMultiplier = 0.52f;
    public const float ChronoSpeedMultiplier = 1.55f;

    public const float MaxOverdriveEnergy = 100f;
    public const float StartingOverdriveEnergy = 50f;
    public const float DashDrainPerSecond = 34f;
    public const float EnergyPerApple = 18f;
    public const float EnergyPerGoldenApple = 35f;
    public const float EnergyPerGraze = 2.5f;

    public const float ComboWindowSeconds = 4.2f;
    public const int MaxComboMultiplier = 8;
    public const int FeverComboThreshold = 6;

    public const float GhostDuration = 6.5f;
    public const float MagnetDuration = 8.0f;
    public const float ChronoDuration = 6.5f;
    public const float ShieldGraceDuration = 1.2f;

    public const float SurvivalBlitzStartSeconds = 90.0f;
    public const float BlitzAppleTimeBonus = 2.0f;
    public const float BlitzGoldenTimeBonus = 5.0f;

    public const float MeteorWarningDuration = 2.6f;
    public const float MeteorCraterDuration = 6.0f;

    public const int MaxParticles = 450;
}
