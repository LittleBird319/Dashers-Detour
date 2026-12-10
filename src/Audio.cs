// Dasher's Detour - the sound mixer: many sounds at once, each panned and with its own volume.
// Sounds are read from the sounds folder as name.wav, or one of name1.wav ... name9.wav picked at random.
// A sound with no recording yet gets a simple made-up stand-in from Synth, so the game is always playable.

using System;
using System.Collections.Generic;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace DashersDetour
{
    enum Bus { Fx, Ambience, Voice }

    class Voice
    {
        public float[] Data;
        public double Pos;
        public float Rate = 1;
        public float Volume = 1, Pan;          // targets; the mixer glides toward them
        internal float CurVol = -1, CurPan;
        public bool Loop;
        public Bus Bus;
        public bool Done;
        public float FadeOut = -1;             // seconds left of a fade, or -1
        public object Tag;
        public string Name = "";
        internal double Energy;
        public float Seconds { get { return Data.Length / 44100f / Rate; } }
        public float FadeLength = 0.1f;
        public void Stop(float fade = 0.05f) { if (FadeOut >= 0) return; FadeOut = FadeLength = Math.Max(0.001f, fade); }
    }

    static class Audio
    {
        public const int Rate = 44100;
        static readonly object Lock = new object();
        static readonly List<Voice> Voices = new List<Voice>();
        static readonly Dictionary<string, float[]> Cache = new Dictionary<string, float[]>();
        static readonly Dictionary<string, List<string>> Variants = new Dictionary<string, List<string>>();
        static readonly Random Rng = new Random();
        static WaveOutEvent _out;
        public static string Folder;
        public static float Master = 0.9f, AmbienceVolume = 0.5f;
        public static bool Paused;
        // Debug: set DASHER_DEBUG=1 to play nothing aloud and log what is playing to sound-log.txt.
        public static readonly bool Debug = Environment.GetEnvironmentVariable("DASHER_DEBUG") == "1";
        static StreamWriter _log; static double _logClock; static float _logPeak; static WaveFileWriter _wav;

        public static void Start(string folder)
        {
            Folder = folder;
            _out = new WaveOutEvent { DesiredLatency = 90, NumberOfBuffers = 3 };
            _out.Init(new Mixer());
            _out.Play();
        }

        public static void Shutdown()
        {
            try { if (_out != null) { _out.Stop(); _out.Dispose(); } } catch (Exception) { }
        }

        // The samples for a sound name, choosing among numbered variants.
        public static float[] Get(string name)
        {
            List<string> vars;
            lock (Cache)
            {
                if (!Variants.TryGetValue(name, out vars))
                {
                    vars = new List<string>();
                    if (File.Exists(Path.Combine(Folder, name + ".wav"))) vars.Add(name);
                    else for (int i = 0; i <= 9; i++) if (File.Exists(Path.Combine(Folder, name + i + ".wav"))) vars.Add(name + i);
                    Variants[name] = vars;
                }
            }
            string pick = vars.Count == 0 ? name : vars[Rng.Next(vars.Count)];
            lock (Cache)
            {
                float[] d;
                if (Cache.TryGetValue(pick, out d)) return d;
                d = vars.Count == 0 ? Synth.Make(name) : LoadFile(Path.Combine(Folder, pick + ".wav"));
                Cache[pick] = d;
                return d;
            }
        }

        public static bool HasRecording(string name) { Get(name); lock (Cache) return Variants[name].Count > 0; }

        public static float[] LoadFile(string path)
        {
            using (var r = new WaveFileReader(path))
            {
                ISampleProvider sp = r.ToSampleProvider();
                if (sp.WaveFormat.Channels == 2) sp = new StereoToMonoSampleProvider(sp);
                if (sp.WaveFormat.SampleRate != Rate) sp = new WdlResamplingSampleProvider(sp, Rate);
                var list = new List<float>();
                var buf = new float[8192];
                int n;
                while ((n = sp.Read(buf, 0, buf.Length)) > 0) for (int i = 0; i < n; i++) list.Add(buf[i]);
                return list.ToArray();
            }
        }

        public static Voice Play(string name, float volume = 1, float pan = 0, bool loop = false, Bus bus = Bus.Fx, float rate = 1)
        {
            var v = PlayData(Get(name), volume, pan, loop, bus, rate);
            v.Name = name;
            return v;
        }

        public static Voice PlayData(float[] data, float volume = 1, float pan = 0, bool loop = false, Bus bus = Bus.Fx, float rate = 1)
        {
            var v = new Voice { Data = data, Volume = volume, Pan = pan, Loop = loop, Bus = bus, Rate = rate };
            lock (Lock) Voices.Add(v);
            return v;
        }

        public static void StopAll()
        {
            lock (Lock) { foreach (var v in Voices) v.Stop(0.1f); }
        }

        class Mixer : ISampleProvider
        {
            public WaveFormat WaveFormat { get { return WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2); } }

            public int Read(float[] buffer, int offset, int count)
            {
                // Not Array.Clear: NAudio's buffer is a byte array seen as floats, and Array.Clear
                // would count bytes, clearing only a quarter of it. The rest would keep the last
                // buffer's sound and pile up into a loud rattle.
                for (int i = offset; i < offset + count; i++) buffer[i] = 0;
                if (Paused) return count;
                int frames = count / 2;
                lock (Lock)
                {
                    for (int vi = Voices.Count - 1; vi >= 0; vi--)
                    {
                        var v = Voices[vi];
                        if (v.Done) { Voices.RemoveAt(vi); continue; }
                        float bus = Master * (v.Bus == Bus.Ambience ? AmbienceVolume : 1);
                        float target = Math.Max(0, v.Volume) * bus;
                        if (v.CurVol < 0) { v.CurVol = target; v.CurPan = v.Pan; }
                        float vol0 = v.CurVol, pan0 = v.CurPan;
                        float dv = (target - vol0) / frames, dp = (v.Pan - pan0) / frames;
                        var d = v.Data;
                        int len = d.Length;
                        if (len < 2) { v.Done = true; continue; }
                        for (int f = 0; f < frames; f++)
                        {
                            int i = (int)v.Pos;
                            if (i >= len - 1)
                            {
                                if (v.Loop) { v.Pos -= len - 1; i = (int)v.Pos; }
                                else { v.Done = true; break; }
                            }
                            float frac = (float)(v.Pos - i);
                            float s = d[i] + (d[i + 1] - d[i]) * frac;
                            float vol = vol0 + dv * f, pan = pan0 + dp * f;
                            if (v.FadeOut >= 0)
                            {
                                v.FadeOut -= 1f / Rate;
                                vol *= Math.Max(0, v.FadeOut / v.FadeLength);
                                if (v.FadeOut <= 0) { v.Done = true; break; }
                            }
                            // Equal-power pan.
                            double a = (pan + 1) * Math.PI / 4;
                            if (Debug) v.Energy = Math.Max(v.Energy, Math.Abs(s * vol));
                            buffer[offset + 2 * f] += s * vol * (float)Math.Cos(a);
                            buffer[offset + 2 * f + 1] += s * vol * (float)Math.Sin(a);
                            v.Pos += v.Rate;
                        }
                        v.CurVol = target; v.CurPan = v.Pan;
                    }
                }
                if (Debug) { LogMix(buffer, offset, count, frames); for (int i = offset; i < offset + count; i++) buffer[i] = 0; return count; }
                // A gentle limiter so many sounds together don't crackle.
                for (int i = offset; i < offset + count; i++)
                {
                    float x = buffer[i];
                    float ax = Math.Abs(x);
                    if (ax > 0.9f) buffer[i] = Math.Sign(x) * (0.9f + 0.1f * (float)Math.Tanh((ax - 0.9f) / 0.1f));
                }
                return count;
            }
        }

        // Debug log: twice a second, the loudest moment of the mix and the six loudest sounds.
        static void LogMix(float[] buffer, int offset, int count, int frames)
        {
            for (int i = offset; i < offset + count; i++) _logPeak = Math.Max(_logPeak, Math.Abs(buffer[i]));
            if (_wav == null) _wav = new WaveFileWriter(Path.Combine(Folder, "..", "sound-log.wav"), WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2));
            if (_wav.Length < Rate * 8 * 30) { _wav.WriteSamples(buffer, offset, count); _wav.Flush(); }
            _logClock += (double)frames / Rate;
            if (_logClock < 0.5) return;
            if (_log == null) _log = new StreamWriter(Path.Combine(Folder, "..", "sound-log.txt")) { AutoFlush = true };
            var top = new List<Voice>(Voices);
            top.Sort((x, y) => y.Energy.CompareTo(x.Energy));
            var sb = new System.Text.StringBuilder();
            sb.Append(DateTime.Now.ToString("HH:mm:ss.f")).Append(" peak ").Append(_logPeak.ToString("0.00")).Append(" voices ").Append(Voices.Count).Append(" |");
            for (int i = 0; i < Math.Min(6, top.Count); i++)
                sb.Append(' ').Append(top[i].Name == "" ? "(line)" : top[i].Name).Append('=').Append(top[i].Energy.ToString("0.000")).Append(top[i].FadeOut >= 0 ? "(fading)" : "");
            _log.WriteLine(sb.ToString());
            foreach (var v in Voices) v.Energy = 0;
            _logClock = 0; _logPeak = 0;
        }

        // Pan and volume for a sound at 'src' heard by a listener at 'ear' facing north.
        public static void Place(Voice v, Vec ear, Vec src, float baseVolume, float range = 30)
        {
            if (v == null) return;
            var d = src - ear;
            float dist = d.Length;
            v.Pan = Math.Max(-0.95f, Math.Min(0.95f, d.X / 10f));
            float near = Math.Max(0, 1 - dist / range);
            float vol = baseVolume * (0.08f + 0.92f * near * near);
            if (dist > range) vol = 0;
            if (d.Y > 2) vol *= 0.8f; // behind sounds a little softer
            v.Volume = vol;
        }

        public static float RandomRate(float spread = 0.06f) { return 1 + (float)(Rng.NextDouble() * 2 - 1) * spread; }
    }

    // Made-up stand-ins for sounds that have no recording yet.
    static class Synth
    {
        const int R = Audio.Rate;
        static readonly Random Rng = new Random(7);

        static float N() { return (float)(Rng.NextDouble() * 2 - 1); }

        public static float[] Make(string name)
        {
            switch (name)
            {
                case "sniff": return Concat(NoiseBurst(0.07f, 3000, 0.5f), Silence(0.07f), NoiseBurst(0.07f, 3000, 0.5f));
                case "huff": return NoiseBurst(0.18f, 900, 0.6f);
                case "growl": return Growl(1.5f);
                case "burp": return Burp();
                case "hiss": return Hiss(0.9f);
                case "meow": return Meow(0.6f, 520, 820, 450);
                case "meow_slow": return Meow(1.5f, 420, 700, 360);
                case "squirrel": return Chitter();
                case "ducks": return Quacks();
                case "frog": return Frog();
                case "swings": return Swing();
                case "sizzle": return Sizzle(4);
                case "radio": return Radio();
                case "mower": return Mower(3);
                case "traffic": return Traffic(6);
                case "sprinkler": return Sprinkler();
                case "amb_home": return Brown(8, 0.25f);
                case "amb_main": return Traffic(8);
                case "amb_bbq": return Brown(8, 0.2f);
                case "phone": return Phone();
                case "engine": return Engine(2.2f, true);
                case "van": return Engine(3, false);
                case "warning": return Concat(Tone(0.15f, 880, 0.4f), Silence(0.05f), Tone(0.25f, 660, 0.4f));
                case "stamp": return Concat(Thump(), Silence(0.15f), Thump(), Silence(0.15f), Thump());
                case "giggle": return Giggle();
                case "grunt": return Grunt();
                case "pickup": return Concat(Tone(0.06f, 700, 0.3f), Tone(0.08f, 1050, 0.3f));
                case "nope": return Tone(0.2f, 300, 0.3f);
                case "tick": return Tone(0.05f, 1200, 0.25f);
                case "spray": return NoiseBurst(1.2f, 2500, 0.7f);
                case "toddler": return Concat(Giggle(), Silence(0.1f), Tone(0.35f, 900, 0.4f));
                default: return Tone(0.15f, 500, 0.3f);
            }
        }

        static float[] Concat(params float[][] parts)
        {
            int n = 0; foreach (var p in parts) n += p.Length;
            var o = new float[n]; int k = 0;
            foreach (var p in parts) { Array.Copy(p, 0, o, k, p.Length); k += p.Length; }
            return o;
        }

        static float[] Silence(float s) { return new float[(int)(s * R)]; }

        static float Env(int i, int n, float attack = 0.01f)
        {
            int a = Math.Max(1, (int)(attack * R));
            if (i < a) return (float)i / a;
            return (float)Math.Pow(1 - (double)(i - a) / Math.Max(1, n - a), 1.5);
        }

        static float[] Tone(float s, float hz, float amp)
        {
            int n = (int)(s * R); var o = new float[n];
            for (int i = 0; i < n; i++) o[i] = amp * (float)Math.Sin(2 * Math.PI * hz * i / R) * Env(i, n, 0.005f);
            return o;
        }

        // Noise through a one-pole filter: high cutoff = hissy, low = rumbly.
        static float[] NoiseBurst(float s, float cutoff, float amp)
        {
            int n = (int)(s * R); var o = new float[n];
            float a = (float)Math.Exp(-2 * Math.PI * cutoff / R), lp = 0;
            for (int i = 0; i < n; i++) { float x = N(); lp = a * lp + (1 - a) * x; o[i] = amp * (x - lp * 0.6f) * Env(i, n, 0.01f); }
            return o;
        }

        static float[] Brown(float s, float amp)
        {
            int n = (int)(s * R); var o = new float[n]; float b = 0;
            for (int i = 0; i < n; i++) { b = (b + 0.02f * N()) * 0.998f; o[i] = amp * b * 3; }
            return LoopFade(o);
        }

        static float[] LoopFade(float[] o)
        {
            int f = Math.Min(o.Length / 4, R / 2);
            for (int i = 0; i < f; i++) { float g = (float)i / f; o[i] = o[i] * g + o[o.Length - f + i] * (1 - g); }
            Array.Resize(ref o, o.Length - f);
            return o;
        }

        static float[] Growl(float s)
        {
            int n = (int)(s * R); var o = new float[n]; double ph = 0; float lp = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / R;
                double hz = 85 + 10 * Math.Sin(t * 3);
                ph += hz / R;
                float saw = (float)(2 * (ph - Math.Floor(ph)) - 1);
                float am = 0.6f + 0.4f * (float)Math.Sin(2 * Math.PI * 28 * t);
                lp = 0.9f * lp + 0.1f * (saw * 0.7f + N() * 0.3f);
                o[i] = 0.8f * lp * am;
            }
            return LoopFade(o);
        }

        static float[] Burp()
        {
            int n = (int)(0.55f * R); var o = new float[n]; double ph = 0; float lp = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n;
                ph += (120 - 50 * t) / R;
                float saw = (float)(2 * (ph - Math.Floor(ph)) - 1);
                lp = 0.8f * lp + 0.2f * saw;
                o[i] = 0.9f * lp * (0.7f + 0.3f * (float)Math.Sin(2 * Math.PI * 35 * i / R)) * Env(i, n, 0.03f);
            }
            return o;
        }

        static float[] Hiss(float s) { return NoiseBurst(s, 4000, 0.6f); }

        static float[] Meow(float s, float f0, float f1, float f2)
        {
            int n = (int)(s * R); var o = new float[n]; double ph = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n;
                double hz = t < 0.3 ? f0 + (f1 - f0) * t / 0.3 : f1 + (f2 - f1) * (t - 0.3) / 0.7;
                ph += hz / R;
                double x = Math.Sin(2 * Math.PI * ph) + 0.5 * Math.Sin(4 * Math.PI * ph) + 0.25 * Math.Sin(6 * Math.PI * ph);
                o[i] = 0.3f * (float)x * Env(i, n, 0.08f);
            }
            return o;
        }

        static float[] Chitter()
        {
            var parts = new List<float[]>();
            for (int k = 0; k < 9; k++) { parts.Add(Tone(0.025f, 2400 + Rng.Next(800), 0.35f)); parts.Add(Silence(0.03f + 0.02f * (float)Rng.NextDouble())); }
            return Concat(parts.ToArray());
        }

        static float[] Quack()
        {
            int n = (int)(0.18f * R); var o = new float[n]; double ph = 0;
            for (int i = 0; i < n; i++) { ph += 260.0 / R; float saw = (float)(2 * (ph - Math.Floor(ph)) - 1); o[i] = 0.35f * saw * Env(i, n, 0.01f); }
            return o;
        }

        static float[] Quacks() { return Concat(Quack(), Silence(0.12f), Quack(), Silence(0.1f), Quack(), Silence(1.5f)); }

        static float[] Frog()
        {
            int n = (int)(0.12f * R); var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = 0.4f * (float)Math.Sign(Math.Sin(2 * Math.PI * 140 * i / R)) * (float)Math.Sin(Math.PI * i / n);
            return Concat(a, Silence(0.08f), a, Silence(2));
        }

        static float[] Swing()
        {
            int n = (int)(0.35f * R); var a = new float[n]; double ph = 0;
            for (int i = 0; i < n; i++) { ph += (1300 - 400.0 * i / n) / R; a[i] = 0.15f * (float)Math.Sin(2 * Math.PI * ph) * (float)Math.Sin(Math.PI * i / n); }
            var b = (float[])a.Clone(); Array.Reverse(b);
            return Concat(a, Silence(0.9f), b, Silence(0.9f));
        }

        static float[] Sizzle(float s)
        {
            int n = (int)(s * R); var o = new float[n];
            for (int i = 0; i < n; i++) o[i] = 0.12f * N() * (Rng.NextDouble() < 0.002 ? 4 : 1);
            return LoopFade(o);
        }

        static float[] Radio()
        {
            float[] notes = { 392, 440, 494, 523, 494, 440, 392, 330, 349, 392, 440, 392 };
            var parts = new List<float[]>();
            foreach (var hz in notes)
            {
                int n = (int)(0.3f * R); var a = new float[n];
                for (int i = 0; i < n; i++) a[i] = 0.18f * (float)(Math.Sin(2 * Math.PI * hz * i / R) + 0.3 * Math.Sin(2 * Math.PI * hz / 2 * i / R)) * Env(i, n, 0.02f) + 0.02f * N();
                parts.Add(a);
            }
            return Concat(parts.ToArray());
        }

        static float[] Mower(float s)
        {
            int n = (int)(s * R); var o = new float[n]; double ph = 0;
            for (int i = 0; i < n; i++) { ph += (110 + 4 * Math.Sin(i * 0.0004)) / R; o[i] = 0.25f * (float)(2 * (ph - Math.Floor(ph)) - 1) + 0.05f * N(); }
            return LoopFade(o);
        }

        static float[] Traffic(float s)
        {
            int n = (int)(s * R); var o = new float[n]; float b = 0;
            for (int i = 0; i < n; i++) { b = (b + 0.02f * N()) * 0.997f; float swell = 0.6f + 0.4f * (float)Math.Sin(2 * Math.PI * i / n * 2); o[i] = b * 3.5f * swell * 0.3f; }
            return LoopFade(o);
        }

        static float[] Sprinkler()
        {
            var parts = new List<float[]>();
            for (int k = 0; k < 14; k++) { parts.Add(NoiseBurst(0.03f, 5000, 0.4f)); parts.Add(Silence(0.09f)); }
            parts.Add(NoiseBurst(0.8f, 3000, 0.3f));
            return Concat(parts.ToArray());
        }

        static float[] Phone()
        {
            int n = (int)(0.4f * R); var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = 0.2f * (float)(Math.Sin(2 * Math.PI * 440 * i / R) + Math.Sin(2 * Math.PI * 480 * i / R)) * (0.5f + 0.5f * (float)Math.Sign(Math.Sin(2 * Math.PI * 20 * i / R)));
            return Concat(a, Silence(0.2f), a, Silence(1.2f), a, Silence(0.2f), a);
        }

        static float[] Engine(float s, bool start)
        {
            int n = (int)(s * R); var o = new float[n]; double ph = 0; float lp = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n;
                double hz = start ? (t < 0.3 ? 20 + 60 * t : 45) : 38;
                ph += hz / R;
                float saw = (float)(2 * (ph - Math.Floor(ph)) - 1);
                lp = 0.85f * lp + 0.15f * (saw + 0.3f * N());
                o[i] = 0.6f * lp * (start ? Env(i, n, 0.2f) * 1.2f : 1);
            }
            return start ? o : LoopFade(o);
        }

        static float[] Thump()
        {
            int n = (int)(0.12f * R); var o = new float[n];
            for (int i = 0; i < n; i++) o[i] = 0.6f * (float)Math.Sin(2 * Math.PI * (60 - 20.0 * i / n) * i / R) * Env(i, n, 0.003f);
            return o;
        }

        static float[] Giggle()
        {
            var parts = new List<float[]>();
            for (int k = 0; k < 4; k++) { parts.Add(Meow(0.09f, 700, 900, 650)); parts.Add(Silence(0.05f)); }
            return Concat(parts.ToArray());
        }

        static float[] Grunt()
        {
            int n = (int)(0.22f * R); var o = new float[n]; double ph = 0; float lp = 0;
            for (int i = 0; i < n; i++) { ph += 130.0 / R; float saw = (float)(2 * (ph - Math.Floor(ph)) - 1); lp = 0.7f * lp + 0.3f * (saw + 0.4f * N()); o[i] = 0.7f * lp * Env(i, n, 0.02f); }
            return o;
        }
    }
}
