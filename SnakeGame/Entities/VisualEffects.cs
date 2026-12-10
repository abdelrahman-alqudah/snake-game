using System.Drawing;
using SnakeGame.Core;

namespace SnakeGame.Entities;

public sealed class Particle
{
    public PointF Position;
    public PointF Velocity;
    public Color Color;
    public float Size;
    public float Life;
    public float MaxLife;
    public bool IsSquare;
}

public sealed class ShockwaveRing
{
    public PointF Center;
    public Color Color;
    public float Radius;
    public float MaxRadius;
    public float Life;
    public float MaxLife;
    public float Thickness;
}

public sealed class FloatingText
{
    public PointF Position;
    public string Text = string.Empty;
    public Color Color;
    public float Life;
    public float MaxLife;
    public float Scale = 1f;
}

public sealed class AfterimageNode
{
    public PointF CellCenter;
    public Color Color;
    public float Life;
    public float MaxLife;
    public float RadiusRatio;
}

/// <summary>
/// Manages transient 60 FPS visual juice effects: particles, shockwaves, floating combat text, and camera shake.
/// </summary>
public sealed class VisualEffectsController
{
    private readonly Random _rng = new(1337);

    public List<Particle> Particles { get; } = new(GameConfig.MaxParticles);
    public List<ShockwaveRing> Shockwaves { get; } = new(32);
    public List<FloatingText> FloatingTexts { get; } = new(32);
    public List<AfterimageNode> Afterimages { get; } = new(64);

    public float ScreenShakeTrauma { get; private set; }
    public bool ScreenShakeEnabled { get; set; } = true;
    public float ShakeOffsetX { get; private set; }
    public float ShakeOffsetY { get; private set; }

    private float _elapsed;

    public void Clear()
    {
        Particles.Clear();
        Shockwaves.Clear();
        FloatingTexts.Clear();
        Afterimages.Clear();
        ScreenShakeTrauma = 0f;
        ShakeOffsetX = 0f;
        ShakeOffsetY = 0f;
    }

    public void AddTrauma(float amount)
    {
        if (!ScreenShakeEnabled) return;
        ScreenShakeTrauma = Math.Clamp(ScreenShakeTrauma + amount, 0f, 1f);
    }

    public void SpawnBurst(GridPoint cell, Color color, int count, float speedCells = 6.5f, float size = 5f, bool squares = false)
    {
        var center = cell.ToCenterPointF(1f);
        for (int i = 0; i < count; i++)
        {
            if (Particles.Count >= GameConfig.MaxParticles)
            {
                Particles.RemoveAt(0);
            }

            double angle = _rng.NextDouble() * Math.PI * 2.0;
            float speed = (float)(0.35 + _rng.NextDouble() * 0.85) * speedCells;
            float life = 0.28f + (float)_rng.NextDouble() * 0.36f;
            Particles.Add(new Particle
            {
                Position = center,
                Velocity = new PointF((float)Math.Cos(angle) * speed, (float)Math.Sin(angle) * speed),
                Color = color,
                Size = size * (0.65f + (float)_rng.NextDouble() * 0.65f),
                Life = life,
                MaxLife = life,
                IsSquare = squares
            });
        }
    }

    public void SpawnShockwave(GridPoint cell, Color color, float maxRadiusCells = 3.2f, float duration = 0.42f, float thickness = 3.5f)
    {
        Shockwaves.Add(new ShockwaveRing
        {
            Center = cell.ToCenterPointF(1f),
            Color = color,
            Radius = 0.25f,
            MaxRadius = maxRadiusCells,
            Life = duration,
            MaxLife = duration,
            Thickness = thickness
        });
    }

    public void SpawnFloatingText(GridPoint cell, string text, Color color, float duration = 0.95f, float scale = 1f)
    {
        FloatingTexts.Add(new FloatingText
        {
            Position = new PointF(cell.X + 0.5f, cell.Y + 0.15f),
            Text = text,
            Color = color,
            Life = duration,
            MaxLife = duration,
            Scale = scale
        });
    }

    public void SpawnAfterimage(PointF normalizedCenter, Color color, float radiusRatio = 0.36f)
    {
        if (Afterimages.Count >= 64)
        {
            Afterimages.RemoveAt(0);
        }

        Afterimages.Add(new AfterimageNode
        {
            CellCenter = normalizedCenter,
            Color = color,
            Life = 0.24f,
            MaxLife = 0.24f,
            RadiusRatio = radiusRatio
        });
    }

    public void Update(float dt)
    {
        _elapsed += dt;

        for (int i = Particles.Count - 1; i >= 0; i--)
        {
            var p = Particles[i];
            p.Life -= dt;
            if (p.Life <= 0f)
            {
                Particles.RemoveAt(i);
                continue;
            }

            p.Position = new PointF(
                p.Position.X + p.Velocity.X * dt,
                p.Position.Y + p.Velocity.Y * dt);
            p.Velocity = new PointF(p.Velocity.X * 0.93f, p.Velocity.Y * 0.93f);
        }

        for (int i = Shockwaves.Count - 1; i >= 0; i--)
        {
            var s = Shockwaves[i];
            s.Life -= dt;
            if (s.Life <= 0f)
            {
                Shockwaves.RemoveAt(i);
                continue;
            }

            float progress = 1f - (s.Life / s.MaxLife);
            float eased = 1f - MathF.Pow(1f - progress, 3f);
            s.Radius = 0.2f + (s.MaxRadius - 0.2f) * eased;
        }

        for (int i = FloatingTexts.Count - 1; i >= 0; i--)
        {
            var t = FloatingTexts[i];
            t.Life -= dt;
            if (t.Life <= 0f)
            {
                FloatingTexts.RemoveAt(i);
                continue;
            }

            t.Position = new PointF(t.Position.X, t.Position.Y - dt * 1.45f);
        }

        for (int i = Afterimages.Count - 1; i >= 0; i--)
        {
            var a = Afterimages[i];
            a.Life -= dt;
            if (a.Life <= 0f)
            {
                Afterimages.RemoveAt(i);
            }
        }

        if (ScreenShakeTrauma > 0f && ScreenShakeEnabled)
        {
            float shakeIntensity = ScreenShakeTrauma * ScreenShakeTrauma * 14f;
            ShakeOffsetX = MathF.Sin(_elapsed * 73f) * shakeIntensity;
            ShakeOffsetY = MathF.Cos(_elapsed * 91f) * shakeIntensity;
            ScreenShakeTrauma = Math.Max(0f, ScreenShakeTrauma - dt * 2.15f);
        }
        else
        {
            ShakeOffsetX = 0f;
            ShakeOffsetY = 0f;
            if (!ScreenShakeEnabled) ScreenShakeTrauma = 0f;
        }
    }
}
