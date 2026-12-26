#nullable enable
using System;
using Godot;

namespace Hookt.Audio;

/// <summary>
/// Lightweight procedural 16-bit PCM AudioStreamWav generator for ambience loops and gameplay SFX.
/// All generated sounds are warm, low-fatigue, and can be overridden anytime by placing a matching
/// .wav/.ogg file under res://audio/.
/// </summary>
public static class SynthAudio
{
    private const int SampleRate = 22050;

    public static AudioStreamWav WaterLoop()
    {
        int n = SampleRate * 4;
        var buf = new float[n];
        var rng = new Random(101);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += 0.045f * (white - lp1);
            lp2 += 0.018f * (lp1 - lp2);
            // Slow shore wave swell (exact 2 cycles over 4s so loop is seamless).
            float swell = 0.55f + 0.45f * MathF.Sin(t * MathF.Tau * 2f);
            float foam = (lp1 - lp2) * (0.35f + 0.65f * swell);
            buf[i] = (lp2 * 1.4f + foam * 0.7f) * 0.55f;
        }
        CrossfadeLoop(buf, SampleRate / 2);
        return ToWav(buf, loop: true);
    }

    public static AudioStreamWav RainLoop()
    {
        int n = SampleRate * 3;
        var buf = new float[n];
        var rng = new Random(202);
        float lp = 0f, hp = 0f, prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            // Soft band-passed rain hiss.
            lp += 0.24f * (white - lp);
            hp = 0.92f * (hp + lp - prev);
            prev = lp;
            // Occasional tiny droplet tick.
            float drop = rng.NextDouble() < 0.0018 ? (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f : 0f;
            buf[i] = (hp * 0.42f + lp * 0.18f + drop) * 0.52f;
        }
        CrossfadeLoop(buf, SampleRate / 3);
        return ToWav(buf, loop: true);
    }

    public static AudioStreamWav WindLoop()
    {
        int n = SampleRate * 4;
        var buf = new float[n];
        var rng = new Random(303);
        float lp1 = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            float cutoff = 0.025f + 0.020f * (0.5f + 0.5f * MathF.Sin(t * MathF.Tau));
            lp1 += cutoff * (white - lp1);
            lp2 += cutoff * 0.8f * (lp1 - lp2);
            float gust = 0.55f + 0.45f * MathF.Sin(t * MathF.Tau + 0.8f);
            buf[i] = lp2 * 1.6f * gust * 0.55f;
        }
        CrossfadeLoop(buf, SampleRate / 2);
        return ToWav(buf, loop: true);
    }

    public static AudioStreamWav FireLoop()
    {
        int n = SampleRate * 3;
        var buf = new float[n];
        var rng = new Random(404);
        float rumble = 0f;
        float popEnv = 0f;
        for (int i = 0; i < n; i++)
        {
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            rumble += 0.03f * (white - rumble);
            if (rng.NextDouble() < 0.0022)
                popEnv = 0.45f + (float)rng.NextDouble() * 0.55f;
            float crackle = white * popEnv;
            popEnv *= 0.965f;
            buf[i] = (rumble * 1.3f + crackle * 0.55f) * 0.55f;
        }
        CrossfadeLoop(buf, SampleRate / 3);
        return ToWav(buf, loop: true);
    }

    public static AudioStreamWav CastWhoosh()
    {
        int n = (int)(SampleRate * 0.28f);
        var buf = new float[n];
        var rng = new Random(501);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float env = MathF.Sin(u * MathF.PI) * MathF.Pow(1f - u, 0.4f);
            float cutoff = 0.08f + 0.32f * MathF.Sin(u * MathF.PI);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += cutoff * (white - lp);
            buf[i] = lp * env * 0.65f;
        }
        return ToWav(buf, loop: false);
    }

    public static AudioStreamWav WaterSplash()
    {
        int n = (int)(SampleRate * 0.36f);
        var buf = new float[n];
        var rng = new Random(502);
        float lp = 0f, phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            // Bubble plop (rising-then-settling pitch) + water spray noise.
            float freq = 180f + 420f * MathF.Pow(u, 0.55f) * MathF.Exp(-u * 3.5f);
            phase += MathF.Tau * freq / SampleRate;
            float plop = MathF.Sin(phase) * MathF.Exp(-u * 14f) * 0.65f;

            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (0.28f * (1f - u * 0.7f)) * (white - lp);
            float spray = lp * MathF.Sin(MathF.Min(1f, u * 5f) * MathF.PI * 0.5f) * MathF.Exp(-u * 6.5f) * 0.65f;
            buf[i] = (plop + spray) * 0.75f;
        }
        return ToWav(buf, loop: false);
    }

    public static AudioStreamWav NibbleTap()
    {
        int n = (int)(SampleRate * 0.14f);
        var buf = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float freq = 340f + 220f * (1f - u);
            phase += MathF.Tau * freq / SampleRate;
            buf[i] = MathF.Sin(phase) * MathF.Exp(-u * 16f) * 0.45f;
        }
        return ToWav(buf, loop: false);
    }

    public static AudioStreamWav BiteAlert()
    {
        int n = (int)(SampleRate * 0.34f);
        var buf = new float[n];
        var rng = new Random(503);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            // Crisp two-tone urgent bell/chime + small splash burst.
            float note1 = MathF.Sin(MathF.Tau * 660f * t) * MathF.Exp(-t * 14f);
            float t2 = MathF.Max(0f, t - 0.085f);
            float note2 = t >= 0.085f ? MathF.Sin(MathF.Tau * 990f * t2) * MathF.Exp(-t2 * 11f) : 0f;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += 0.25f * (white - lp);
            float splash = lp * MathF.Exp(-t * 10f) * 0.35f;
            buf[i] = (note1 * 0.42f + note2 * 0.48f + splash) * 0.78f;
        }
        return ToWav(buf, loop: false);
    }

    public static AudioStreamWav HookSet()
    {
        int n = (int)(SampleRate * 0.16f);
        var buf = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float freq = 260f + 520f * u;
            phase += MathF.Tau * freq / SampleRate;
            buf[i] = MathF.Sin(phase) * MathF.Exp(-u * 11f) * 0.55f;
        }
        return ToWav(buf, loop: false);
    }

    public static AudioStreamWav ReelTick()
    {
        int n = (int)(SampleRate * 0.045f);
        var buf = new float[n];
        var rng = new Random(504);
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float tone = MathF.Sin(MathF.Tau * 1150f * (i / (float)SampleRate));
            float click = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f;
            buf[i] = (tone * 0.5f + click) * MathF.Exp(-u * 18f) * 0.36f;
        }
        return ToWav(buf, loop: false);
    }

    public static AudioStreamWav CatchStinger(bool rare)
        => CatchRarityStinger(rare ? 2 : 0);

    /// <summary>Rarity-tiered catch fanfare (0=Common, 1=Uncommon, 2=Rare, 3=Epic, 4=Legendary/Mythic).</summary>
    public static AudioStreamWav CatchRarityStinger(int tier)
    {
        float[] notes = tier switch
        {
            0 => [440f, 554.37f, 659.25f],
            1 => [493.88f, 622.25f, 739.99f, 987.77f],
            2 => [523.25f, 659.25f, 783.99f, 1046.50f],
            3 => [523.25f, 659.25f, 783.99f, 987.77f, 1318.51f],
            _ => [523.25f, 659.25f, 783.99f, 1046.50f, 1318.51f, 1567.98f],
        };
        float step = tier >= 3 ? 0.075f : 0.088f;
        int n = (int)(SampleRate * (notes.Length * step + (tier >= 3 ? 0.65f : 0.45f)));
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float s = 0f;
            for (int k = 0; k < notes.Length; k++)
            {
                float nt = t - k * step;
                if (nt < 0f) continue;
                float env = MathF.Min(1f, nt * 80f) * MathF.Exp(-nt * (tier >= 3 ? 4.8f : 6.5f));
                float f = notes[k];
                float shimmer = tier >= 2 ? 0.16f * MathF.Sin(MathF.Tau * f * 3f * nt) : 0f;
                s += (MathF.Sin(MathF.Tau * f * nt) + 0.30f * MathF.Sin(MathF.Tau * f * 2f * nt) + shimmer) * env;
            }
            buf[i] = s * 0.28f;
        }
        return ToWav(buf, loop: false);
    }

    public static AudioStreamWav LevelUpChime()
    {
        float[] notes = [587.33f, 739.99f, 880f, 1174.66f];
        const float step = 0.07f;
        int n = (int)(SampleRate * (notes.Length * step + 0.55f));
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float s = 0f;
            for (int k = 0; k < notes.Length; k++)
            {
                float nt = t - k * step;
                if (nt < 0f) continue;
                float env = MathF.Min(1f, nt * 90f) * MathF.Exp(-nt * 5.2f);
                float f = notes[k];
                s += (MathF.Sin(MathF.Tau * f * nt) + 0.25f * MathF.Sin(MathF.Tau * f * 2f * nt)) * env;
            }
            buf[i] = s * 0.30f;
        }
        return ToWav(buf, loop: false);
    }

    public static AudioStreamWav EscapeSfx()
    {
        int n = (int)(SampleRate * 0.28f);
        var buf = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float freq = 360f - 190f * u;
            phase += MathF.Tau * freq / SampleRate;
            buf[i] = MathF.Sin(phase) * MathF.Exp(-u * 7.5f) * 0.45f;
        }
        return ToWav(buf, loop: false);
    }

    public static AudioStreamWav UiClick()
    {
        int n = (int)(SampleRate * 0.04f);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float t = i / (float)SampleRate;
            buf[i] = MathF.Sin(MathF.Tau * 880f * t) * MathF.Exp(-u * 20f) * 0.32f;
        }
        return ToWav(buf, loop: false);
    }

    public static AudioStreamWav CoinChime()
    {
        int n = (int)(SampleRate * 0.30f);
        var buf = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float n1 = MathF.Sin(MathF.Tau * 987.77f * t) * MathF.Exp(-t * 14f);
            float t2 = MathF.Max(0f, t - 0.065f);
            float n2 = t >= 0.065f ? MathF.Sin(MathF.Tau * 1318.51f * t2) * MathF.Exp(-t2 * 9.5f) : 0f;
            buf[i] = (n1 * 0.4f + n2 * 0.45f) * 0.55f;
        }
        return ToWav(buf, loop: false);
    }

    private static void CrossfadeLoop(float[] buf, int fadeSamples)
    {
        int n = buf.Length;
        fadeSamples = Math.Min(fadeSamples, n / 4);
        for (int i = 0; i < fadeSamples; i++)
        {
            float w = i / (float)fadeSamples;
            int tail = n - fadeSamples + i;
            buf[i] = buf[i] * w + buf[tail] * (1f - w);
        }
    }

    private static AudioStreamWav ToWav(float[] samples, bool loop)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            float clamped = Math.Clamp(samples[i], -0.98f, 0.98f);
            short pcm = (short)(clamped * short.MaxValue);
            bytes[i * 2] = (byte)(pcm & 0xFF);
            bytes[i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = SampleRate,
            Stereo = false,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopBegin = 0,
            LoopEnd = samples.Length,
            Data = bytes,
        };
    }
}
