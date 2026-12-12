using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;

// Controller haptics. Every effect is a waveform (like a sound, 48 kHz mono); what is playing gets mixed into one signal
// and a backend takes that signal to the pad the player is using:
//   DualSense on USB     the waveform itself, played to the pad's actuators (DualSenseAudio)
//   Xbox, DualShock 4    its loudness, as the speed of the pad's two rumble motors (Rumble)
//   anything else        nothing (keyboard, DualSense on Bluetooth)
// The effects are the game's own once "Import game sounds" has run: <kind>.haptic files in the Sounds folder, each
// holding the Seismix presets the game plays for that event. Without them a plain pulse stands in, like the beeps do for sounds.
public class Haptics : IDisposable
{
    const int Rate = Seismix.Rate;

    // Seismix presets inside the game's sound banks, under the game event that plays them: preset id and the volume (dB)
    // set on the sound it belongs to. Presets of one kind play together.
    static readonly Dictionary<string, Dictionary<string, (uint id, float db)[]>> GameHaptics = new Dictionary<string, Dictionary<string, (uint, float)[]>>
    {
        { "foley_player", new Dictionary<string, (uint, float)[]> {
            { "input", new[] { (168608859u, 0f) } }, // strat_stratagem_ball_input_correct
            { "error", new[] { (946487602u, 0f) } }, // strat_stratagem_ball_input_incorrect
            // strat_stratagem_ball_input_complete: two patterns and a hum, all running until the throw stops them
            { "complete", new[] { (369218360u, 6f), (897529875u, 5f) } },
            { "armed", new[] { (292591817u, -10f) } },
        } },
        { "ui_mission", new Dictionary<string, (uint, float)[]> {
            { "open", new[] { (380054427u, 0f) } }, { "close", new[] { (499020903u, 0f) } }, // hud_strat_menu_open, hud_strat_menu_close
            { "select", new[] { (670822367u, 0f) } }, { "tab", new[] { (779597605u, 3f) } }, // ui_generic_select, ui_generic_tab
        } },
    };

    // stand-ins while the game's presets are not imported: pitch (Hz), length (s), strength
    static readonly Dictionary<string, (float hz, float seconds, float strength)> Pulses = new Dictionary<string, (float, float, float)>
    {
        { "input", (80, .03f, .6f) }, { "error", (50, .12f, 1) }, { "complete", (80, .2f, 1) },
        { "open", (68, .03f, .5f) }, { "close", (68, .03f, .5f) }, { "select", (82, .02f, .4f) }, { "tab", (75, .02f, .4f) },
    };

    class Voice
    {
        public float[] samples;
        public int at;
        public bool loop;
        public float gain = 1, fade; // fade: how much gain goes away per sample once the voice is being stopped
    }

    interface IBackend : IDisposable
    {
        bool Alive { get; }
        void Update(float dt);
    }

    readonly string dir;
    readonly Dictionary<string, float[]> clips = new Dictionary<string, float[]>();
    readonly List<Voice> voices = new List<Voice>(); // locked: the DualSense backend mixes on its own thread
    IBackend backend;
    Gamepad pad;
    float retryAt;

    public Haptics(string soundDir)
    {
        dir = soundDir;
        Reload();
    }

    // Reads the effects again, e.g. after an import.
    public void Reload()
    {
        Stop();
        clips.Clear();
        foreach (var kind in GameHaptics.Values.SelectMany(bank => bank))
        {
            string file = Path.Combine(dir, kind.Key + ".haptic");
            var presets = File.Exists(file) ? File.ReadAllBytes(file) : new byte[0];
            if (presets.Length == kind.Value.Length * Seismix.Size)
            {
                var layers = kind.Value.Select((preset, i) => Seismix.Render(presets, i * Seismix.Size, preset.db)).ToList();
                var sum = new float[layers.Max(l => l.Length)];
                foreach (var layer in layers)
                    for (int i = 0; i < layer.Length; i++) sum[i] += layer[i];
                clips[kind.Key] = kind.Key == "armed" ? sum : Trim(sum);
            }
            else if (Pulses.TryGetValue(kind.Key, out var pulse))
            {
                var samples = new float[(int)(pulse.seconds * Rate)];
                for (int i = 0; i < samples.Length; i++)
                    samples[i] = Mathf.Sin(2 * Mathf.PI * pulse.hz * i / Rate) * (1 - i / (float)samples.Length) * pulse.strength;
                clips[kind.Key] = samples;
            }
        }
    }

    static float[] Trim(float[] samples) // presets run their full duration, mostly in silence
    {
        int end = samples.Length;
        while (end > 0 && Mathf.Abs(samples[end - 1]) < .001f) end--;
        return samples.Take(end).ToArray();
    }

    public void Play(string kind, bool loop = false)
    {
        if (backend == null || !clips.TryGetValue(kind, out var samples) || samples.Length == 0) return;
        lock (voices) voices.Add(new Voice { samples = samples, loop = loop });
    }

    // Everything that is playing dies away quickly.
    public void Stop()
    {
        lock (voices)
            foreach (var v in voices) v.fade = 1f / (.05f * Rate);
    }

    // Call every frame with the pad the player used last (null: none, e.g. playing on the keyboard).
    public void Update(Gamepad active)
    {
        if (backend != null && !backend.Alive) Close();
        // a DualSense that has no backend may be on Bluetooth, or its cable may get plugged in any moment: look again now and then
        if (active != pad || (backend == null && active is DualSenseGamepadHID && Time.unscaledTime >= retryAt))
        {
            if (active != pad) Close();
            pad = active;
            retryAt = Time.unscaledTime + 2;
            if (backend == null && (backend = Open(active)) != null) Debug.Log($"Haptics: {backend.GetType().Name} for {active.displayName}");
        }
        backend?.Update(Time.unscaledDeltaTime);
    }

    IBackend Open(Gamepad g)
    {
        if (g == null) return null;
        // never the rumble motors on a DualSense: asking for them switches its actuators away from the waveform
        if (g is DualSenseGamepadHID) return DualSense.Open(Mix);
        return new Rumble(g, Mix);
    }

    void Close()
    {
        backend?.Dispose();
        backend = null;
        lock (voices) voices.Clear();
    }

    public void Dispose() => Close();

    // Lets go of the pad, e.g. while the app is in the tray and the pad is the game's: a rumble motor stops, the
    // DualSense's sound device is closed. The next Update takes the pad again.
    public void Release()
    {
        Close();
        pad = null;
        retryAt = 0;
    }

    // The next n samples of everything that is playing.
    void Mix(float[] buffer, int n)
    {
        Array.Clear(buffer, 0, n);
        lock (voices)
            for (int v = voices.Count - 1; v >= 0; v--)
            {
                var x = voices[v];
                bool ended = false;
                for (int i = 0; i < n && !ended; i++)
                {
                    if (x.at >= x.samples.Length)
                    {
                        if (!x.loop) { ended = true; break; }
                        x.at = 0;
                    }
                    buffer[i] += x.samples[x.at++] * x.gain;
                    if (x.fade > 0 && (x.gain -= x.fade) <= 0) ended = true;
                }
                if (ended || (!x.loop && x.at >= x.samples.Length)) voices.RemoveAt(v);
            }
    }

    // ------------------------------------------------------------ backends

    class DualSense : IBackend
    {
        readonly DualSenseAudio audio;
        DualSense(DualSenseAudio audio) => this.audio = audio;
        public static IBackend Open(Action<float[], int> mix)
        {
            var audio = DualSenseAudio.Open(mix);
            return audio == null ? null : new DualSense(audio);
        }
        public bool Alive => audio.Alive;
        public void Update(float dt) { }
        public void Dispose() => audio.Dispose();
    }

    // Rumble motors cannot follow a waveform, only spin faster or slower: they get how strong the waveform currently is.
    // ponytail: both motors get the same speed; split low/high frequencies between the heavy and the light motor if it feels flat
    class Rumble : IBackend
    {
        readonly Gamepad pad;
        readonly Action<float[], int> mix;
        readonly float[] buffer = new float[Rate / 10];
        float level, sent;

        public Rumble(Gamepad pad, Action<float[], int> mix)
        {
            this.pad = pad;
            this.mix = mix;
        }

        public bool Alive => pad.added;

        public void Update(float dt)
        {
            int n = Mathf.Clamp((int)(dt * Rate), 1, buffer.Length);
            mix(buffer, n);
            float peak = 0;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(buffer[i]));
            // motors take a few hundredths of a second to spin up, so a short click is held that long instead of being missed
            level = Mathf.Max(Mathf.Min(1, peak), level - dt / .06f);
            float speed = Mathf.Round(level * 50) / 50; // in steps, so the pad is only told when something changes
            if (speed == sent) return;
            pad.SetMotorSpeeds(sent = speed, speed);
        }

        public void Dispose()
        {
            if (pad.added) pad.SetMotorSpeeds(0, 0);
        }
    }

    // --------------------------------------------------------------- import

    public static int Wanted => GameHaptics.Sum(bank => bank.Value.Count);

    // how many kinds have their presets in the Sounds folder
    public static int Found(string dir) => GameHaptics.Values.SelectMany(bank => bank.Keys).Count(kind => File.Exists(Path.Combine(dir, kind + ".haptic")));

    // Copies the presets named in GameHaptics out of one of the game's sound banks (as extracted by filediver) into
    // <kind>.haptic files; returns how many kinds it found. A bank is a row of sections; its HIRC section lists every
    // object as type, size, id, payload, and a plug-in's settings object holds the plug-in id, a size and the preset.
    public static int Import(string bankFile, string bank, string dest)
    {
        if (!File.Exists(bankFile) || !GameHaptics.TryGetValue(bank, out var kinds)) return 0;
        var b = File.ReadAllBytes(bankFile);
        var presets = new Dictionary<uint, int>(); // id -> where its preset starts
        for (int p = 0; p + 8 <= b.Length; p += 8 + BitConverter.ToInt32(b, p + 4))
        {
            if (System.Text.Encoding.ASCII.GetString(b, p, 4) != "HIRC") continue;
            int count = BitConverter.ToInt32(b, p + 8);
            for (int q = p + 12; count-- > 0; q += 5 + BitConverter.ToInt32(b, q + 1))
                if ((b[q] == 16 || b[q] == 17) && BitConverter.ToUInt32(b, q + 9) == Seismix.PluginId && BitConverter.ToInt32(b, q + 13) == Seismix.Size)
                    presets[BitConverter.ToUInt32(b, q + 5)] = q + 17;
        }

        int found = 0;
        foreach (var kind in kinds)
        {
            if (!kind.Value.All(preset => presets.ContainsKey(preset.id))) continue;
            var data = kind.Value.SelectMany(preset => new ArraySegment<byte>(b, presets[preset.id], Seismix.Size)).ToArray();
            File.WriteAllBytes(Path.Combine(dest, kind.Key + ".haptic"), data);
            found++;
        }
        return found;
    }
}
