using System.Media;
using SnakeGame.Core;

namespace SnakeGame.Audio;

/// <summary>
/// Procedural retro-cyber PCM WAV audio synthesizer with zero external audio asset dependencies.
/// </summary>
public sealed class SynthAudioEngine : IDisposable
{
    private const int SampleRate = 22050;
    private readonly Dictionary<SoundCue, byte[]> _wavCache = new();
    private readonly object _playLock = new();
    private SoundPlayer? _activePlayer;
    private MemoryStream? _activeStream;
    private bool _disposed;

    public bool Enabled { get; set; } = true;

    public SynthAudioEngine()
    {
        PreBakeAllCues();
    }

    public IReadOnlyDictionary<SoundCue, byte[]> CachedWaves => _wavCache;

    public void Play(SoundCue cue)
    {
        if (!Enabled || _disposed) return;
        if (!_wavCache.TryGetValue(cue, out byte[]? wavBytes)) return;

        try
        {
            lock (_playLock)
            {
                _activePlayer?.Stop();
                _activePlayer?.Dispose();
                _activeStream?.Dispose();

                _activeStream = new MemoryStream(wavBytes, writable: false);
                _activePlayer = new SoundPlayer(_activeStream);
                _activePlayer.Play();
            }
        }
        catch
        {
            // Ignore audio device absence in headless/sandbox environments.
        }
    }

    private void PreBakeAllCues()
    {
        _wavCache[SoundCue.MenuMove] = RenderToneSequence([(620f, 680f, 0.045f, Waveform.Triangle, 0.22f)]);
        _wavCache[SoundCue.MenuSelect] = RenderToneSequence([
            (520f, 520f, 0.055f, Waveform.Square, 0.20f),
            (780f, 880f, 0.09f, Waveform.Triangle, 0.25f)
        ]);
        _wavCache[SoundCue.EatApple] = RenderToneSequence([
            (540f, 860f, 0.075f, Waveform.Triangle, 0.30f),
            (920f, 1140f, 0.075f, Waveform.Sine, 0.24f)
        ]);
        _wavCache[SoundCue.EatGolden] = RenderToneSequence([
            (660f, 660f, 0.06f, Waveform.Triangle, 0.28f),
            (880f, 880f, 0.06f, Waveform.Triangle, 0.28f),
            (1320f, 1520f, 0.14f, Waveform.Sine, 0.32f)
        ]);
        _wavCache[SoundCue.PowerUp] = RenderToneSequence([
            (440f, 660f, 0.07f, Waveform.Square, 0.20f),
            (660f, 990f, 0.08f, Waveform.Triangle, 0.24f),
            (990f, 1480f, 0.13f, Waveform.Sine, 0.28f)
        ]);
        _wavCache[SoundCue.PortalWarp] = RenderToneSequence([
            (980f, 340f, 0.09f, Waveform.Sine, 0.28f),
            (360f, 1120f, 0.11f, Waveform.Triangle, 0.26f)
        ]);
        _wavCache[SoundCue.ShieldBreak] = RenderToneSequence([
            (720f, 210f, 0.14f, Waveform.Noise, 0.32f),
            (480f, 320f, 0.12f, Waveform.Square, 0.20f)
        ]);
        _wavCache[SoundCue.DashStart] = RenderToneSequence([
            (320f, 760f, 0.08f, Waveform.Triangle, 0.22f)
        ]);
        _wavCache[SoundCue.HazardSpawn] = RenderToneSequence([
            (580f, 460f, 0.08f, Waveform.Square, 0.18f),
            (580f, 460f, 0.08f, Waveform.Square, 0.18f)
        ]);
        _wavCache[SoundCue.HazardImpact] = RenderToneSequence([
            (180f, 55f, 0.22f, Waveform.Noise, 0.36f)
        ]);
        _wavCache[SoundCue.StageClear] = RenderToneSequence([
            (523.25f, 523.25f, 0.08f, Waveform.Triangle, 0.26f),
            (659.25f, 659.25f, 0.08f, Waveform.Triangle, 0.26f),
            (783.99f, 783.99f, 0.08f, Waveform.Triangle, 0.26f),
            (1046.5f, 1046.5f, 0.22f, Waveform.Sine, 0.32f)
        ]);
        _wavCache[SoundCue.Achievement] = RenderToneSequence([
            (659.25f, 659.25f, 0.07f, Waveform.Sine, 0.26f),
            (880.0f, 880.0f, 0.07f, Waveform.Sine, 0.28f),
            (1318.5f, 1318.5f, 0.18f, Waveform.Triangle, 0.30f)
        ]);
        _wavCache[SoundCue.GameOver] = RenderToneSequence([
            (420f, 360f, 0.11f, Waveform.Square, 0.24f),
            (340f, 260f, 0.13f, Waveform.Square, 0.24f),
            (240f, 110f, 0.28f, Waveform.Triangle, 0.28f)
        ]);
    }

    private enum Waveform
    {
        Sine,
        Square,
        Triangle,
        Noise
    }

    private static byte[] RenderToneSequence((float StartHz, float EndHz, float DurationSec, Waveform Wave, float Gain)[] notes)
    {
        int totalSamples = 0;
        foreach (var n in notes)
        {
            totalSamples += Math.Max(1, (int)(n.DurationSec * SampleRate));
        }

        short[] pcm = new short[totalSamples];
        var noiseRng = new Random(42);
        int cursor = 0;

        foreach (var note in notes)
        {
            int count = Math.Max(1, (int)(note.DurationSec * SampleRate));
            double phase = 0.0;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)count;
                float freq = note.StartHz + (note.EndHz - note.StartHz) * t;
                phase += (2.0 * Math.PI * freq) / SampleRate;

                double raw = note.Wave switch
                {
                    Waveform.Sine => Math.Sin(phase),
                    Waveform.Square => Math.Sin(phase) >= 0 ? 0.75 : -0.75,
                    Waveform.Triangle => 2.0 / Math.PI * Math.Asin(Math.Sin(phase)),
                    Waveform.Noise => noiseRng.NextDouble() * 2.0 - 1.0,
                    _ => 0.0
                };

                // Smooth attack/decay envelope to eliminate click artifacts
                float attack = Math.Min(1f, i / (SampleRate * 0.008f));
                float decay = MathF.Pow(1f - t, 0.65f);
                float sample = (float)(raw * note.Gain * attack * decay);
                pcm[cursor + i] = (short)Math.Clamp(sample * short.MaxValue, short.MinValue, short.MaxValue);
            }

            cursor += count;
        }

        return EncodePcmWav(pcm);
    }

    private static byte[] EncodePcmWav(short[] samples)
    {
        int dataBytes = samples.Length * sizeof(short);
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms);

        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16); // PCM chunk size
        bw.Write((short)1); // PCM format
        bw.Write((short)1); // Mono
        bw.Write(SampleRate);
        bw.Write(SampleRate * 2); // Byte rate
        bw.Write((short)2); // Block align
        bw.Write((short)16); // Bits per sample
        bw.Write("data"u8);
        bw.Write(dataBytes);

        foreach (short s in samples)
        {
            bw.Write(s);
        }

        return ms.ToArray();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_playLock)
        {
            _activePlayer?.Stop();
            _activePlayer?.Dispose();
            _activeStream?.Dispose();
        }
    }
}
