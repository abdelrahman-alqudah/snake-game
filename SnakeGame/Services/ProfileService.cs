using System.Text.Json;
using System.Text.Json.Serialization;
using SnakeGame.Core;

namespace SnakeGame.Services;

public sealed record AchievementDefinition(string Id, string Title, string Description, string BadgeCode);

public static class AchievementCatalog
{
    public static IReadOnlyList<AchievementDefinition> All { get; } =
    [
        new("FIRST_BYTE", "First Byte", "Collect your very first apple.", "01"),
        new("CLASSIC_CENTURY", "Classic Purist", "Score 200+ points in Classic Mode.", "CL"),
        new("COMBO_FRENZY", "Overdrive Fever", "Reach a x6 Combo Multiplier.", "x6"),
        new("APEX_PYTHON", "Apex Python", "Grow your snake to length 25 or longer.", "25"),
        new("PORTAL_RUNNER", "Quantum Slider", "Warp through wormhole portals 10 times.", "WR"),
        new("AEGIS_SURVIVOR", "Second Wind", "Survive a lethal crash with Aegis Shield.", "SH"),
        new("SPEED_DEMON", "Close-Call Ace", "Earn 5 Graze bonuses while Nitro Dashing.", "GZ"),
        new("CAMPAIGN_CONQUEROR", "Citadel Conqueror", "Clear Stage 5 of Campaign Mode.", "C5"),
        new("BLITZ_MASTER", "Chrono Blitz Master", "Score 800+ points in Survival Blitz.", "BZ"),
        new("CYBER_CHAMPION", "Cyber Duel Champion", "Defeat the Rival Viper in Cyber Duel.", "DU")
    ];

    public static AchievementDefinition? FindById(string id)
    {
        foreach (var item in All)
        {
            if (string.Equals(item.Id, id, StringComparison.Ordinal))
                return item;
        }
        return null;
    }
}

public sealed class PlayerProfile
{
    public Dictionary<string, int> HighScoresByMode { get; set; } = new();
    public int TotalApplesEaten { get; set; }
    public int TotalGamesPlayed { get; set; }
    public int LongestSnakeEver { get; set; } = 4;
    public int HighestComboEver { get; set; } = 1;
    public int PortalsUsed { get; set; }
    public int ShieldsBroken { get; set; }
    public int GrazeCountTotal { get; set; }
    public int DuelsWon { get; set; }
    public int HighestCampaignStageCleared { get; set; }
    public ThemeId PreferredTheme { get; set; } = ThemeId.CyberNeon;
    public bool SoundEnabled { get; set; } = true;
    public bool ScreenShakeEnabled { get; set; } = true;
    public HashSet<string> UnlockedAchievements { get; set; } = [];

    public int GetHighScore(GameMode mode)
        => HighScoresByMode.TryGetValue(mode.ToString(), out int value) ? value : 0;

    public bool TryUpdateHighScore(GameMode mode, int score)
    {
        string key = mode.ToString();
        int current = GetHighScore(mode);
        if (score > current)
        {
            HighScoresByMode[key] = score;
            return true;
        }
        return false;
    }
}

/// <summary>
/// Persists high scores, career stats, preferences, and achievements as JSON with sandbox-safe path fallback.
/// </summary>
public sealed class ProfileService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string ActiveSavePath { get; private set; }
    public PlayerProfile Profile { get; private set; } = new();

    public ProfileService(string? customPath = null)
    {
        ActiveSavePath = customPath ?? ResolveDefaultSavePath();
        Load();
    }

    private static string ResolveDefaultSavePath()
    {
        try
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(localAppData))
            {
                string dir = Path.Combine(localAppData, "ViperOverdrive");
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".write_probe");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return Path.Combine(dir, "savegame.json");
            }
        }
        catch
        {
            // Fall back to application directory when running in restricted sandboxes.
        }

        return Path.Combine(AppContext.BaseDirectory, "savegame.json");
    }

    public void Load()
    {
        try
        {
            if (File.Exists(ActiveSavePath))
            {
                string json = File.ReadAllText(ActiveSavePath);
                var loaded = JsonSerializer.Deserialize<PlayerProfile>(json, JsonOptions);
                if (loaded != null)
                {
                    loaded.HighScoresByMode ??= new();
                    loaded.UnlockedAchievements ??= [];
                    Profile = loaded;
                    return;
                }
            }
        }
        catch
        {
            // Corrupted or unreadable save falls back cleanly to fresh profile.
        }

        Profile = new PlayerProfile();
    }

    public void Save()
    {
        try
        {
            string? dir = Path.GetDirectoryName(ActiveSavePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string json = JsonSerializer.Serialize(Profile, JsonOptions);
            File.WriteAllText(ActiveSavePath, json);
        }
        catch
        {
            // If primary path becomes unwritable at runtime, fall back once to base directory.
            try
            {
                string fallback = Path.Combine(AppContext.BaseDirectory, "savegame.json");
                if (!string.Equals(ActiveSavePath, fallback, StringComparison.OrdinalIgnoreCase))
                {
                    ActiveSavePath = fallback;
                    File.WriteAllText(ActiveSavePath, JsonSerializer.Serialize(Profile, JsonOptions));
                }
            }
            catch
            {
                // Non-fatal in headless or read-only environments.
            }
        }
    }

    public bool TryUnlockAchievement(string id)
    {
        if (Profile.UnlockedAchievements.Contains(id))
            return false;

        Profile.UnlockedAchievements.Add(id);
        Save();
        return true;
    }
}
