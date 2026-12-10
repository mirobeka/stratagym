using System;

// Renders the game's controller haptics. Helldivers 2 does not ship them as recordings: each effect is a 774-byte preset
// for Seismix, a modular synth Sony's audio tools add to Wwise (two oscillators, two envelopes, two LFOs, filters, an
// arpeggiator and a modulation matrix). The presets come from the player's own install (see Haptics.Import); this is a
// reading of the synth itself, worked out from the parameter names in the game's wwise plug-in and from the presets.
//
// Known from the data: the layout below, pitch in Hz, envelope points, the modulation matrix (row = what is changed,
// column = by Lfo1, Lfo2, Env1, Env2; every preset has Env1 on row 1, the level).
// ponytail: guessed, until checked against what the game really sends to a controller: which number is which wave
// shape, and how far a full modulation bends the pitch. Left out because no preset of the events used here has them:
// LFOs, filters, arpeggiator, saturation, bit crush.
public static class Seismix
{
    public const uint PluginId = 0x00830402;
    public const int Size = 774, Rate = 48000;

    const int Osc1 = 48, Osc2 = 72; // each: shape (int), 8 bytes for a custom wave, pitch, amplitude, pulse width
    const int Env1 = 96, Env2 = 296; // each: 16 x, 16 y, 16 curve types (-1: point not used), duration, sync
    const int Matrix = 681, Duration = 745, Gain = 758;

    // One preset as mono samples at Rate. db is added to the preset's own gain.
    public static float[] Render(byte[] p, int at, float db)
    {
        float F(int o) => BitConverter.ToSingle(p, at + o);
        float seconds = F(Duration);
        if (seconds <= 0) seconds = Math.Max(F(Env1 + 192), F(Env2 + 192)); // 0: plays until stopped
        var samples = new float[(int)(Math.Min(seconds, 60) * Rate)];
        float gain = (float)Math.Pow(10, (F(Gain) + db) / 20);
        var noise = new Random(1);
        double phase1 = 0, phase2 = 0;
        float Roll() => (float)(noise.NextDouble() * 2 - 1);
        float held1 = Roll(), held2 = Roll(), next1 = Roll(), next2 = Roll();

        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)Rate;
            float e1 = Envelope(p, at + Env1, t), e2 = Envelope(p, at + Env2, t);
            float bend = F(Matrix + 8) * e1 + F(Matrix + 12) * e2; // row 0: pitch, in octaves
            float level = F(Matrix + 24) * e1 + F(Matrix + 28) * e2; // row 1: level
            double k = Math.Pow(2, bend) / Rate;

            float a = Wave(BitConverter.ToInt32(p, at + Osc1), ref phase1, F(Osc1 + 12) * k, F(Osc1 + 20), noise, ref held1, ref next1);
            float b = Wave(BitConverter.ToInt32(p, at + Osc2), ref phase2, F(Osc2 + 12) * k, F(Osc2 + 20), noise, ref held2, ref next2);
            samples[i] = Math.Max(-1, Math.Min(1, (a * F(Osc1 + 16) + b * F(Osc2 + 16)) * level * gain));
        }
        return samples;
    }

    // One sample of an oscillator; step is how far its phase moves (cycles per sample).
    static float Wave(int shape, ref double phase, double step, float pulseWidth, Random noise, ref float held, ref float next)
    {
        float x = (float)phase, y;
        switch (shape)
        {
            case 1: y = x < .25f ? 4 * x : x < .75f ? 2 - 4 * x : 4 * x - 4; break; // triangle
            case 2: y = x < pulseWidth / 100 ? 1 : -1; break; // pulse: the only shape whose presets change the pulse width
            case 3: y = 2 * x - 1; break; // saw
            case 4: y = 1 - 2 * x; break;
            case 5: y = held; break; // stepped noise, a new value every cycle
            case 6: y = held + (next - held) * x; break; // the same, gliding
            default: y = (float)Math.Sin(2 * Math.PI * x); break; // 0: sine
        }
        phase += step;
        if (phase >= 1)
        {
            phase -= Math.Floor(phase);
            held = next;
            next = (float)(noise.NextDouble() * 2 - 1);
        }
        return y;
    }

    // Straight lines through the envelope's points; x runs 0..1 over its duration, the last point's value holds after it.
    static float Envelope(byte[] p, int at, float t)
    {
        float duration = BitConverter.ToSingle(p, at + 192);
        float u = duration > 0 ? Math.Min(1, t / duration) : 1;
        int last = -1; // the last point at or before u
        for (int j = 0; j < 16 && BitConverter.ToInt32(p, at + 128 + j * 4) != -1; j++)
        {
            if (BitConverter.ToSingle(p, at + j * 4) > u)
            {
                if (last < 0) return BitConverter.ToSingle(p, at + 64 + j * 4);
                float x0 = BitConverter.ToSingle(p, at + last * 4), x1 = BitConverter.ToSingle(p, at + j * 4);
                float y0 = BitConverter.ToSingle(p, at + 64 + last * 4), y1 = BitConverter.ToSingle(p, at + 64 + j * 4);
                return y0 + (y1 - y0) * (u - x0) / (x1 - x0);
            }
            last = j;
        }
        return last < 0 ? 0 : BitConverter.ToSingle(p, at + 64 + last * 4);
    }
}
