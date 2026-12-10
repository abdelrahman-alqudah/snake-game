using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SnakeGame.Audio;
using SnakeGame.Core;
using SnakeGame.Rendering;
using SnakeGame.Services;

namespace SnakeGame.UI;

/// <summary>
/// Primary application window hosting the 60 FPS Stopwatch loop, input routing, audio, and WinForms shell.
/// </summary>
public sealed class MainForm : Form
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const int VkLShift = 0xA0;
    private const int VkRShift = 0xA1;

    private readonly ProfileService _profileService;
    private readonly SynthAudioEngine _audioEngine;
    private readonly GameEngine _engine;
    private readonly GameRenderer _renderer;
    private readonly GameCanvas _canvas;
    private readonly System.Windows.Forms.Timer _frameTimer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private double _lastFrameSeconds;
    private float _smoothedFps = 60f;
    private float _lastFrameMs = 16.6f;
    private bool _isFullscreen;
    private FormBorderStyle _savedBorderStyle;
    private FormWindowState _savedWindowState;
    private Rectangle _savedBounds;

    private int _smokeFramesRemaining = -1;

    public MainForm(bool smokeTestMode = false)
    {
        _profileService = new ProfileService();
        _audioEngine = new SynthAudioEngine { Enabled = _profileService.Profile.SoundEnabled };
        _engine = new GameEngine(_profileService);
        _renderer = new GameRenderer();

        _engine.OnSound += cue => _audioEngine.Play(cue);

        Text = "Snake — Classic & Overdrive";
        ClientSize = new Size(1280, 820);
        MinimumSize = new Size(960, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(10, 14, 24);
        KeyPreview = true;

        try
        {
            Icon = IconFactory.CreateViperIcon();
        }
        catch
        {
            // Non-fatal if icon handle creation is restricted.
        }

        _canvas = new GameCanvas { Dock = DockStyle.Fill };
        _canvas.RenderFrame += OnRenderFrame;
        _canvas.PointerMoved += pt => _renderer.HoverPoint = pt;
        _canvas.PointerClicked += OnCanvasClicked;
        Controls.Add(_canvas);

        KeyDown += OnFormKeyDown;
        KeyUp += OnFormKeyUp;
        Deactivate += (_, _) => ResetHeldInput();
        Shown += (_, _) =>
        {
            if (!smokeTestMode)
            {
                TopMost = true;
                TopMost = false;
            }
            Activate();
            _canvas.Focus();
        };

        _lastFrameSeconds = _clock.Elapsed.TotalSeconds;
        _frameTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _frameTimer.Tick += OnFrameTick;
        _frameTimer.Start();

        if (smokeTestMode)
        {
            _engine.StartNewRun(GameMode.Overdrive, countInStats: false);
            _smokeFramesRemaining = 18;
        }
    }

    private void OnFrameTick(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds;
        float dt = (float)(now - _lastFrameSeconds);
        _lastFrameSeconds = now;

        if (dt > 0.0005f)
        {
            float instantFps = 1f / dt;
            _smoothedFps = _smoothedFps * 0.9f + instantFps * 0.1f;
            _lastFrameMs = dt * 1000f;
        }

        UpdateHeldDashKeys();
        _engine.Update(dt);
        _canvas.Invalidate();

        if (_smokeFramesRemaining > 0)
        {
            _smokeFramesRemaining--;
            if (_smokeFramesRemaining == 0)
            {
                Close();
            }
        }
    }

    private void OnRenderFrame(Graphics g, Size size)
    {
        var telemetry = new DebugTelemetry(
            Fps: _smoothedFps,
            FrameTimeMs: _lastFrameMs,
            TickIntervalMs: _engine.CurrentTickInterval * 1000f,
            Alpha: _engine.InterpolationAlpha,
            ParticleCount: _engine.Effects.Particles.Count,
            FoodCount: _engine.Foods.Count,
            HazardCount: _engine.Hazards.Count,
            AiTarget: _engine.AiController.CurrentTarget,
            AiSpaceEstimate: _engine.AiController.ReachableAreaEstimate);

        _renderer.Render(g, size, _engine, telemetry);
    }

    private void OnCanvasClicked(PointF point, bool isDoubleClick)
    {
        for (int i = _renderer.HitRegions.Count - 1; i >= 0; i--)
        {
            var region = _renderer.HitRegions[i];
            if (!region.Bounds.Contains(point)) continue;

            ExecuteUiAction(region.ActionId, region.Payload, isDoubleClick);
            return;
        }
    }

    private void ExecuteUiAction(string actionId, object? payload, bool isDoubleClick = false)
    {
        switch (actionId)
        {
            case "SELECT_MODE":
                if (payload is GameMode mode)
                {
                    _engine.SelectedMode = mode;
                    _audioEngine.Play(SoundCue.MenuMove);
                    if (isDoubleClick)
                    {
                        _audioEngine.Play(SoundCue.MenuSelect);
                        _engine.StartNewRun(mode);
                    }
                }
                break;

            case "SELECT_DUEL_AI":
                _engine.DuelMode = DuelOpponentMode.AiRival;
                _audioEngine.Play(SoundCue.MenuMove);
                break;

            case "SELECT_DUEL_2P":
                _engine.DuelMode = DuelOpponentMode.LocalPlayer2;
                _audioEngine.Play(SoundCue.MenuMove);
                break;

            case "TOGGLE_DUEL_MODE":
                _engine.DuelMode = _engine.DuelMode == DuelOpponentMode.AiRival
                    ? DuelOpponentMode.LocalPlayer2
                    : DuelOpponentMode.AiRival;
                _audioEngine.Play(SoundCue.MenuMove);
                break;

            case "START_GAME":
                _audioEngine.Play(SoundCue.MenuSelect);
                _engine.StartNewRun(_engine.SelectedMode);
                break;

            case "HUD_PAUSE":
                if (_engine.State == GameState.Playing || _engine.State == GameState.Paused)
                {
                    _engine.TogglePause();
                }
                else
                {
                    _engine.State = GameState.TitleMenu;
                    _audioEngine.Play(SoundCue.MenuMove);
                }
                break;

            case "RESUME_GAME":
                if (_engine.State == GameState.Paused)
                {
                    _engine.TogglePause();
                }
                break;

            case "RESTART_GAME":
                _audioEngine.Play(SoundCue.MenuSelect);
                _engine.StartNewRun(_engine.SelectedMode, _engine.SelectedMode == GameMode.Campaign ? _engine.StageIndex : 1);
                break;

            case "NEXT_STAGE":
                _audioEngine.Play(SoundCue.MenuSelect);
                _engine.AdvanceCampaignStage();
                break;

            case "RETURN_MENU":
                _audioEngine.Play(SoundCue.MenuMove);
                _engine.State = GameState.TitleMenu;
                break;

            case "CYCLE_THEME":
                _engine.ActiveTheme = ThemePalette.NextTheme(_engine.ActiveTheme);
                _audioEngine.Play(SoundCue.MenuMove);
                break;

            case "TOGGLE_AUDIO":
                bool nextSound = !_profileService.Profile.SoundEnabled;
                _profileService.Profile.SoundEnabled = nextSound;
                _audioEngine.Enabled = nextSound;
                _profileService.Save();
                if (nextSound) _audioEngine.Play(SoundCue.MenuSelect);
                break;

            case "OPEN_ACHIEVEMENTS":
                _audioEngine.Play(SoundCue.MenuSelect);
                _engine.State = GameState.AchievementsView;
                break;

            case "OPEN_CONTROLS":
                _audioEngine.Play(SoundCue.MenuSelect);
                _engine.State = GameState.ControlsHelp;
                break;

            case "QUIT_GAME":
                Close();
                break;
        }
    }

    private void OnFormKeyDown(object? sender, KeyEventArgs e)
    {
        // Global shortcuts
        switch (e.KeyCode)
        {
            case Keys.T:
                ExecuteUiAction("CYCLE_THEME", null);
                e.Handled = true;
                return;
            case Keys.M:
                ExecuteUiAction("TOGGLE_AUDIO", null);
                e.Handled = true;
                return;
            case Keys.V:
                _engine.Effects.ScreenShakeEnabled = !_engine.Effects.ScreenShakeEnabled;
                _profileService.Profile.ScreenShakeEnabled = _engine.Effects.ScreenShakeEnabled;
                _profileService.Save();
                e.Handled = true;
                return;
            case Keys.F3:
                _renderer.ShowDebugOverlay = !_renderer.ShowDebugOverlay;
                e.Handled = true;
                return;
            case Keys.F11:
                ToggleFullscreen();
                e.Handled = true;
                return;
        }

        if (_engine.State == GameState.TitleMenu)
        {
            HandleTitleMenuKey(e);
            return;
        }

        if (_engine.State is GameState.AchievementsView or GameState.ControlsHelp)
        {
            if (e.KeyCode is Keys.Escape or Keys.Enter or Keys.Back)
            {
                _engine.State = GameState.TitleMenu;
                _audioEngine.Play(SoundCue.MenuMove);
                e.Handled = true;
            }
            return;
        }

        if (_engine.State == GameState.StageClear)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                ExecuteUiAction("NEXT_STAGE", null);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                ExecuteUiAction("RETURN_MENU", null);
                e.Handled = true;
            }
            return;
        }

        if (_engine.State is GameState.GameOver or GameState.Victory)
        {
            if (e.KeyCode is Keys.Enter or Keys.R)
            {
                ExecuteUiAction("RESTART_GAME", null);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                ExecuteUiAction("RETURN_MENU", null);
                e.Handled = true;
            }
            return;
        }

        if (e.KeyCode is Keys.P or Keys.Escape)
        {
            _engine.TogglePause();
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.R)
        {
            ExecuteUiAction("RESTART_GAME", null);
            e.Handled = true;
            return;
        }

        if (_engine.State != GameState.Playing) return;

        bool isTwoPlayerLocal = _engine.SelectedMode == GameMode.CyberDuel && _engine.DuelMode == DuelOpponentMode.LocalPlayer2;

        // Player 1 WASD
        Direction? p1Dir = e.KeyCode switch
        {
            Keys.W => Direction.Up,
            Keys.S => Direction.Down,
            Keys.A => Direction.Left,
            Keys.D => Direction.Right,
            _ => null
        };

        if (!isTwoPlayerLocal && !p1Dir.HasValue)
        {
            p1Dir = e.KeyCode switch
            {
                Keys.Up => Direction.Up,
                Keys.Down => Direction.Down,
                Keys.Left => Direction.Left,
                Keys.Right => Direction.Right,
                _ => null
            };
        }

        if (p1Dir.HasValue)
        {
            _engine.PrimarySnake.EnqueueDirection(p1Dir.Value);
            e.Handled = true;
            return;
        }

        // Player 2 Arrow keys in Local 2P Cyber Duel
        if (isTwoPlayerLocal && _engine.SecondarySnake != null)
        {
            Direction? p2Dir = e.KeyCode switch
            {
                Keys.Up => Direction.Up,
                Keys.Down => Direction.Down,
                Keys.Left => Direction.Left,
                Keys.Right => Direction.Right,
                _ => null
            };
            if (p2Dir.HasValue)
            {
                _engine.SecondarySnake.EnqueueDirection(p2Dir.Value);
                e.Handled = true;
            }
        }
    }

    private void OnFormKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.ShiftKey)
        {
            UpdateHeldDashKeys();
        }
    }

    private void UpdateHeldDashKeys()
    {
        if (_engine.State != GameState.Playing)
        {
            ResetHeldInput();
            return;
        }

        bool isTwoPlayerLocal = _engine.SelectedMode == GameMode.CyberDuel && _engine.DuelMode == DuelOpponentMode.LocalPlayer2;
        bool lShift = (GetAsyncKeyState(VkLShift) & 0x8000) != 0;
        bool rShift = (GetAsyncKeyState(VkRShift) & 0x8000) != 0;
        bool space = (GetAsyncKeyState((int)Keys.Space) & 0x8000) != 0;
        bool num0 = (GetAsyncKeyState((int)Keys.NumPad0) & 0x8000) != 0;

        if (isTwoPlayerLocal)
        {
            _engine.PrimarySnake.WantsDash = lShift || space;
            if (_engine.SecondarySnake != null)
            {
                _engine.SecondarySnake.WantsDash = rShift || num0;
            }
        }
        else
        {
            _engine.PrimarySnake.WantsDash = lShift || rShift || space;
        }
    }

    private void ResetHeldInput()
    {
        _engine.PrimarySnake.WantsDash = false;
        if (_engine.SecondarySnake != null)
        {
            _engine.SecondarySnake.WantsDash = false;
        }
    }

    private void HandleTitleMenuKey(KeyEventArgs e)
    {
        GameMode[] order =
        [
            GameMode.Classic,
            GameMode.Overdrive,
            GameMode.Campaign,
            GameMode.SurvivalBlitz,
            GameMode.CyberDuel
        ];

        int idx = Array.IndexOf(order, _engine.SelectedMode);
        if (idx < 0) idx = 0;

        switch (e.KeyCode)
        {
            case Keys.Up or Keys.W:
                _engine.SelectedMode = order[(idx + order.Length - 1) % order.Length];
                _audioEngine.Play(SoundCue.MenuMove);
                e.Handled = true;
                break;
            case Keys.Down or Keys.S:
                _engine.SelectedMode = order[(idx + 1) % order.Length];
                _audioEngine.Play(SoundCue.MenuMove);
                e.Handled = true;
                break;
            case Keys.Left or Keys.A:
                if (_engine.SelectedMode == GameMode.CyberDuel)
                {
                    _engine.DuelMode = DuelOpponentMode.AiRival;
                    _audioEngine.Play(SoundCue.MenuMove);
                }
                e.Handled = true;
                break;
            case Keys.Right or Keys.D:
                if (_engine.SelectedMode == GameMode.CyberDuel)
                {
                    _engine.DuelMode = DuelOpponentMode.LocalPlayer2;
                    _audioEngine.Play(SoundCue.MenuMove);
                }
                e.Handled = true;
                break;
            case Keys.D1:
                _engine.SelectedMode = GameMode.Classic;
                _audioEngine.Play(SoundCue.MenuMove);
                e.Handled = true;
                break;
            case Keys.D2:
                _engine.SelectedMode = GameMode.Overdrive;
                _audioEngine.Play(SoundCue.MenuMove);
                e.Handled = true;
                break;
            case Keys.D3:
                _engine.SelectedMode = GameMode.Campaign;
                _audioEngine.Play(SoundCue.MenuMove);
                e.Handled = true;
                break;
            case Keys.D4:
                _engine.SelectedMode = GameMode.SurvivalBlitz;
                _audioEngine.Play(SoundCue.MenuMove);
                e.Handled = true;
                break;
            case Keys.D5:
                _engine.SelectedMode = GameMode.CyberDuel;
                _audioEngine.Play(SoundCue.MenuMove);
                e.Handled = true;
                break;
            case Keys.Enter or Keys.Space:
                ExecuteUiAction("START_GAME", null);
                e.Handled = true;
                break;
        }
    }

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            _savedBorderStyle = FormBorderStyle;
            _savedWindowState = WindowState;
            _savedBounds = Bounds;

            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
            _isFullscreen = true;
        }
        else
        {
            FormBorderStyle = _savedBorderStyle;
            WindowState = _savedWindowState;
            Bounds = _savedBounds;
            _isFullscreen = false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _frameTimer.Stop();
            _frameTimer.Dispose();
            _renderer.Dispose();
            _audioEngine.Dispose();
            _canvas.Dispose();
        }
        base.Dispose(disposing);
    }
}
