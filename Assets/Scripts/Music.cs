using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

// The game's music, once "Import game sounds" has run; without the import there is none (D-012).
// A piece is what one of the game's music events plays: a row of segments, each a recording of its own, a WAV in the
// Sounds folder. The game does not play them end to end. Every segment has an entry and an exit cue, both on a bar
// line: the next segment starts so that its entry cue falls on the exit cue of the one playing, and both play in full,
// the lead-in of the new one over the tail of the old one. After the last segment comes the one the game loops back to.
// Here every segment plays on an AudioSource of its own, started on the audio clock (PlayScheduled).
// ponytail: the recordings are held decoded in memory, which makes the app about 250 MB larger (measured with both
// pieces loaded and with none); read them from the files while they play if that is too much.
public class Music
{
    class Segment
    {
        public uint id;                  // media id of the recording among the game's sound streams
        public float start, entry, exit; // ms into the recording: where the game starts it, and its two cues
    }

    class Piece
    {
        public string name;
        public float db;           // how loud the game mixes it, in dB against the arrow sounds (like Trainer.Mix)
        public int loop;           // the segment that follows the last one
        public Segment[] segments;
        public AudioClip[] clips;  // null until every recording is loaded
    }

    class Voice // one segment that is playing, or is about to
    {
        public AudioSource source;
        public Piece piece; // null: free
        public double ends; // on the audio clock: when its recording has played to the end
        public float level; // 1, going down to 0 once the piece is left
        public bool leaving;
    }

    static Segment Seg(uint id, float start, float entry, float exit) => new Segment { id = id, start = start, entry = entry, exit = exit };

    // The pieces under the game event that starts them, their segments in the order of the event's playlist. The
    // volume is the sum of the offsets on the playlist, on the music's root and on their busses, less the same sum of
    // the arrow sounds.
    static readonly Piece[] Pieces =
    {
        // music_menu_loop_play: an opening, then one long segment over and over
        new Piece { name = "menu", db = -6.5f, loop = 1, segments = new[]
        {
            Seg(92703626, 465.116f, 1395.349f, 10697.674f), Seg(415865442, 0, 116.279f, 156395.349f),
        } },
        // music_loadout_enter, the choice of stratagems before a drop: an opening, then fourteen segments over and over
        new Piece { name = "loadout", db = -13, loop = 1, segments = new[]
        {
            Seg(505909781, 0, 1470.588f, 9313.725f),
            Seg(759347678, 0, 1568.627f, 17254.902f),
            Seg(900718830, 0, 1764.706f, 13529.412f), Seg(383659371, 0, 490.196f, 12254.902f), Seg(367720382, 0, 1764.706f, 13529.412f),
            Seg(130642338, 0, 1568.627f, 9411.765f),
            Seg(240718485, 0, 294.118f, 15980.392f),
            Seg(897155476, 0, 1862.745f, 13627.451f), Seg(42189862, 0, 490.196f, 12254.902f), Seg(325401985, 0, 1960.784f, 13725.490f),
            Seg(249049131, 0, 1568.627f, 9411.765f), Seg(24557526, 0, 784.314f, 8627.451f),
            Seg(511434015, 0, 1960.784f, 13725.490f), Seg(139415885, 0, 490.196f, 12254.902f), Seg(570706391, 0, 1764.706f, 13529.412f),
        } },
    };

    const float Leave = 2;    // seconds a piece takes to fade out when another one takes over
    const double Ahead = 1;   // seconds before its start a segment is handed to the audio clock
    const float Rear = .7071f; // the rear channels of a four-channel recording go to the front ones 3 dB down
    const float Headroom = .75f; // the clips hold the recordings this much quieter, so the sum of front and rear stays within -1..1; Gain makes up for it

    readonly string dir;
    readonly Transform host;
    readonly List<Voice> voices = new List<Voice>();
    readonly Queue<(Piece piece, int index)> toLoad = new Queue<(Piece, int)>();
    AudioClip[] loading; // the clips of the piece that is being loaded
    Task<(float[] samples, int channels, int rate)> reading;
    Piece wanted, playing;
    int next;      // the segment that comes next, and when its recording has to start on the audio clock
    double nextAt;

    public float Volume = 1; // the player's switch: 1 on, 0 off; nothing is loaded while it is 0

    public Music(GameObject owner, string soundDir)
    {
        dir = soundDir;
        host = new GameObject("Music").transform;
        host.SetParent(owner.transform);
        Reload();
    }

    static string FileOf(Piece piece, int index) => $"music_{piece.name}{index + 1}.wav";

    // the piece that is playing or about to: null while there is none, e.g. before the import
    public string Playing => playing?.name;

    // Reads the recordings again, e.g. after an import, or when the app comes back from the tray. The piece that was
    // asked for plays from its beginning once it is read.
    public void Reload()
    {
        Unload();
        foreach (var piece in Pieces)
            if (Has(dir, piece))
                for (int i = 0; i < piece.segments.Length; i++) toLoad.Enqueue((piece, i));
    }

    // Stops the music and gives up its recordings, at once: the app is going to the tray, where it stands still and
    // is not to hold a quarter of a gigabyte (D-025). Reload brings them back.
    public void Unload()
    {
        foreach (var v in voices)
        {
            v.source.Stop();
            v.source.clip = null;
            v.piece = null;
        }
        toLoad.Clear();
        reading = null; // what is still being read is dropped when it arrives
        if (loading != null)
            foreach (var clip in loading)
                if (clip != null) UnityEngine.Object.DestroyImmediate(clip);
        loading = null;
        playing = null;
        foreach (var piece in Pieces)
        {
            if (piece.clips != null)
                foreach (var clip in piece.clips) UnityEngine.Object.DestroyImmediate(clip);
            piece.clips = null;
        }
    }

    // Changes over to a piece ("menu", "loadout"), from its beginning; null: no music.
    public void Play(string name)
    {
        var piece = Pieces.FirstOrDefault(p => p.name == name);
        if (piece == wanted) return;
        wanted = piece;
        playing = null;
        foreach (var v in voices) v.leaving = true;
    }

    // Call every frame.
    public void Update()
    {
        // one recording at a time: read off the main thread, made into a clip here
        if (reading != null && reading.IsCompleted)
        {
            var (piece, index) = toLoad.Dequeue();
            var (samples, channels, rate) = reading.Status == TaskStatus.RanToCompletion ? reading.Result : default;
            reading = null;
            if (samples == null) // not a WAV we can read: the piece stays silent
            {
                while (toLoad.Count > 0 && toLoad.Peek().piece == piece) toLoad.Dequeue();
                loading = null;
            }
            else
            {
                if (index == 0) loading = new AudioClip[piece.segments.Length];
                loading[index] = AudioClip.Create(FileOf(piece, index), samples.Length / channels, channels, rate, false);
                loading[index].SetData(samples, 0);
                if (index == piece.segments.Length - 1)
                {
                    piece.clips = loading;
                    loading = null;
                }
            }
        }
        if (reading == null && toLoad.Count > 0 && Volume > 0)
        {
            string path = Path.Combine(dir, FileOf(toLoad.Peek().piece, toLoad.Peek().index));
            reading = Task.Run(() => Read(path));
        }

        if (playing == null && wanted != null && wanted.clips != null)
        {
            playing = wanted;
            next = 0;
            nextAt = AudioSettings.dspTime + .1;
            Debug.Log("Music: " + playing.name);
        }
        if (playing != null && AudioSettings.dspTime > nextAt - Ahead) Schedule();

        foreach (var v in voices)
        {
            if (v.piece == null) continue;
            if (v.leaving) v.level -= Time.unscaledDeltaTime / Leave;
            // Faded out, or played to its end. The end is read off the audio clock as well: while the window is out of
            // focus Unity holds all sound, isPlaying says no, and a recording given up then is missing when the sound
            // comes back (the menu's long one left over two minutes of silence).
            if (v.level <= 0 || (!v.source.isPlaying && AudioSettings.dspTime > v.ends))
            {
                v.source.Stop();
                v.source.clip = null;
                v.piece = null;
            }
            else v.source.volume = Gain(v);
        }
    }

    float Gain(Voice v) => Mathf.Clamp01(Volume * Mathf.Pow(10, v.piece.db / 20) / Headroom * v.level);

    // Hands the next segment to the audio clock and works out when the one after it is due.
    void Schedule()
    {
        var segment = playing.segments[next];
        var clip = playing.clips[next];
        // late, e.g. after the app stood still: the music slips by that much instead of losing its place
        double at = Math.Max(nextAt, AudioSettings.dspTime + .05);
        var voice = voices.FirstOrDefault(v => v.piece == null);
        if (voice == null) voices.Add(voice = new Voice { source = host.gameObject.AddComponent<AudioSource>() });
        voice.piece = playing;
        voice.level = 1;
        voice.leaving = false;
        voice.source.clip = clip;
        voice.source.timeSamples = Mathf.Min((int)(segment.start / 1000 * clip.frequency), clip.samples - 1);
        voice.source.volume = Gain(voice);
        voice.source.PlayScheduled(at);
        voice.ends = at + (clip.samples - voice.source.timeSamples) / (double)clip.frequency;

        int after = next + 1 < playing.segments.Length ? next + 1 : playing.loop;
        var then = playing.segments[after];
        nextAt = at + (segment.exit - segment.start) / 1000.0 - (then.entry - then.start) / 1000.0;
        next = after;
    }

    // A recording as the clip takes it: mono or stereo as it is, four channels (the game's music) brought to two. Read
    // a block at a time: a copy of the whole file next to the samples would be as large again as they are.
    static (float[], int, int) Read(string path)
    {
        using (var file = Wav.Open(path, out int channels, out int rate, out int frames))
        {
            if (file == null) return (null, 0, 0);
            int size = channels * 2, outs = channels < 4 ? channels : 2;
            var samples = new float[frames * outs];
            var block = new byte[size * 8192];
            for (int o = 0, got; o < samples.Length && (got = Wav.Fill(file, block)) >= size;)
                for (int i = 0; i + size <= got && o < samples.Length; i += size)
                    if (channels < 4)
                        for (int c = 0; c < channels; c++) samples[o++] = Wav.Sample(block, i + c * 2) * Headroom;
                    else // front left and right, rear left and right
                    {
                        samples[o++] = (Wav.Sample(block, i) + Wav.Sample(block, i + 4) * Rear) * Headroom;
                        samples[o++] = (Wav.Sample(block, i + 2) + Wav.Sample(block, i + 6) * Rear) * Headroom;
                    }
            return (samples, outs, rate);
        }
    }

    // --------------------------------------------------------------- import

    public static int Wanted => Pieces.Length;

    // every recording of the game the pieces are made of, as "Import game sounds" asks filediver for them
    public static IEnumerable<uint> Media => Pieces.SelectMany(p => p.segments).Select(s => s.id);

    static bool Has(string dir, Piece piece) => Enumerable.Range(0, piece.segments.Length).All(i => File.Exists(Path.Combine(dir, FileOf(piece, i))));

    // how many pieces have all their recordings in the Sounds folder
    public static int Found(string dir) => Pieces.Count(p => Has(dir, p));

    // Copies the recordings (<media id>.wav, as extracted by filediver) into the Sounds folder under the names they
    // are played by; returns how many pieces are complete.
    public static int Import(string from, string dest)
    {
        foreach (var piece in Pieces)
            for (int i = 0; i < piece.segments.Length; i++)
            {
                string file = Path.Combine(from, piece.segments[i].id + ".wav");
                if (File.Exists(file)) File.Copy(file, Path.Combine(dest, FileOf(piece, i)), true);
            }
        return Found(dest);
    }
}

// Reads a WAV file. Works off the main thread.
public static class Wav
{
    // The file, open at its first sample; null if it is not there or not 16-bit PCM. frames: the samples per channel.
    public static FileStream Open(string path, out int channels, out int rate, out int frames)
    {
        channels = rate = frames = 0;
        if (!File.Exists(path)) return null;
        var file = File.OpenRead(path);
        var b = new byte[16];
        int bits = 0;
        file.Position = 12;
        while (file.Read(b, 0, 8) == 8)
        {
            string id = System.Text.Encoding.ASCII.GetString(b, 0, 4);
            long size = BitConverter.ToUInt32(b, 4), body = file.Position;
            if (id == "fmt " && file.Read(b, 0, 16) == 16)
            {
                channels = BitConverter.ToInt16(b, 2);
                rate = BitConverter.ToInt32(b, 4);
                bits = BitConverter.ToInt16(b, 14);
            }
            if (id == "data")
            {
                if (bits != 16 || channels < 1 || rate < 1) break; // ponytail: 16-bit PCM only (what filediver writes); convert other files first
                frames = (int)(Math.Min(size, file.Length - body) / 2 / channels);
                return file;
            }
            file.Position = body + size + (size & 1);
        }
        file.Dispose();
        return null;
    }

    // Reads on from the file until the block is full or the file ends; returns how many bytes it got.
    public static int Fill(Stream file, byte[] block)
    {
        int got = 0;
        for (int n; got < block.Length && (n = file.Read(block, got, block.Length - got)) > 0;) got += n;
        return got;
    }

    public static float Sample(byte[] b, int at) => (short)(b[at] | b[at + 1] << 8) / 32768f;

    // The samples of all channels in turn, -1..1; null if the file is not there or not 16-bit PCM.
    public static float[] Read(string path, out int channels, out int rate)
    {
        using (var file = Open(path, out channels, out rate, out int frames))
        {
            if (file == null) return null;
            var b = new byte[frames * channels * 2];
            var samples = new float[Fill(file, b) / 2];
            for (int i = 0; i < samples.Length; i++) samples[i] = Sample(b, i * 2);
            return samples;
        }
    }
}
