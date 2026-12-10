namespace SnakeGame.Core;

public enum GameMode
{
    Classic,
    Overdrive,
    Campaign,
    SurvivalBlitz,
    CyberDuel
}

public enum DuelOpponentMode
{
    AiRival,
    LocalPlayer2
}

public enum GameState
{
    TitleMenu,
    Playing,
    Paused,
    StageClear,
    GameOver,
    Victory,
    AchievementsView,
    ControlsHelp
}

public enum Direction
{
    Up,
    Down,
    Left,
    Right
}

public enum FoodKind
{
    StandardApple,
    GoldenApple,
    PowerShield,
    PowerGhost,
    PowerMagnet,
    PowerChrono,
    NanoTrim
}

public enum ThemeId
{
    CyberNeon,
    RetroNokia,
    ViceSunset,
    EmeraldGarden
}

public enum SoundCue
{
    MenuMove,
    MenuSelect,
    EatApple,
    EatGolden,
    PowerUp,
    PortalWarp,
    ShieldBreak,
    DashStart,
    HazardSpawn,
    HazardImpact,
    StageClear,
    Achievement,
    GameOver
}
