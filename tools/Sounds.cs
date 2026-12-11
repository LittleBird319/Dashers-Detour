// Dasher's Detour - sound preparation tool, run by hand, not part of the game.
//   tools.exe scan <file>...                     lists the separate takes in each recording
//   tools.exe cut <in> <out.wav> <start> <end> [gain] [fade]   cuts a take out as 16-bit 44.1 kHz mono
//   tools.exe split <in> <folder> <prefix> <key>...   one file per line of a multi-line recording: <folder>\<prefix>_<key>.wav
//   tools.exe grains <in> <folder> <prefix> <first> <count> <length>   cuts single hits (footfalls) out as <prefix><n>.wav
// Seconds may have decimals. The gain multiplies the level; the result is also normalised to -3 dB peak
// unless the gain is given. OGG files are read with NVorbis.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

static class SoundTool
{
    static CultureInfo Inv = CultureInfo.InvariantCulture;

    static int Main(string[] args)
    {
        try
        {
            if (args.Length >= 2 && args[0] == "scan") { for (int i = 1; i < args.Length; i++) Scan(args[i]); return 0; }
            if (args.Length >= 5 && args[0] == "cut")
            {
                float gain = args.Length > 5 ? float.Parse(args[5], Inv) : 0;
                float fade = args.Length > 6 ? float.Parse(args[6], Inv) : 0.01f;
                Cut(args[1], args[2], double.Parse(args[3], Inv), double.Parse(args[4], Inv), gain, fade);
                return 0;
            }
            if (args.Length >= 7 && args[0] == "grains")
            {
                Grains(args[1], args[2], args[3], int.Parse(args[4]), int.Parse(args[5]), double.Parse(args[6], Inv));
                return 0;
            }
            if (args.Length >= 5 && args[0] == "split")
            {
                var keys = new string[args.Length - 4];
                Array.Copy(args, 4, keys, 0, keys.Length);
                Split(args[1], args[2], args[3], keys);
                return 0;
            }
            Console.Error.WriteLine("usage: scan <files> | cut <in> <out> <start> <end> [gain] [fade] | split <in> <folder> <prefix> <keys...>");
            return 2;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }

    // The whole file as mono floats at 44.1 kHz.
    public static float[] Load(string path)
    {
        ISampleProvider sp;
        IDisposable owner;
        if (path.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
        {
            var v = new NVorbis.VorbisReader(path);
            owner = v;
            sp = new VorbisProvider(v);
        }
        else if (path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
        {
            var m = new Mp3FileReaderBase(path, wf => new AcmMp3FrameDecompressor(wf));
            owner = m;
            sp = m.ToSampleProvider();
        }
        else
        {
            var r = new WaveFileReader(path);
            owner = r;
            bool pcm = r.WaveFormat.Encoding == WaveFormatEncoding.Pcm ||
                (r.WaveFormat.Encoding == WaveFormatEncoding.Extensible && r.WaveFormat.ToString().Contains("PCM"));
            if (pcm && r.WaveFormat.BitsPerSample == 32) sp = new Pcm32Provider(r);
            else sp = r.ToSampleProvider();
        }
        using (owner)
        {
            if (sp.WaveFormat.Channels == 2) sp = new StereoToMonoSampleProvider(sp);
            if (sp.WaveFormat.SampleRate != 44100) sp = new WdlResamplingSampleProvider(sp, 44100);
            var list = new List<float>();
            var buf = new float[44100];
            int n;
            while ((n = sp.Read(buf, 0, buf.Length)) > 0) for (int i = 0; i < n; i++) list.Add(buf[i]);
            return list.ToArray();
        }
    }

    class VorbisProvider : ISampleProvider
    {
        NVorbis.VorbisReader _r;
        public VorbisProvider(NVorbis.VorbisReader r) { _r = r; WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(r.SampleRate, r.Channels); }
        public WaveFormat WaveFormat { get; private set; }
        public int Read(float[] buffer, int offset, int count) { return _r.ReadSamples(buffer, offset, count); }
    }

    class Pcm32Provider : ISampleProvider
    {
        WaveStream _s; byte[] _b = new byte[0];
        public Pcm32Provider(WaveStream s) { _s = s; WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(s.WaveFormat.SampleRate, s.WaveFormat.Channels); }
        public WaveFormat WaveFormat { get; private set; }
        public int Read(float[] buffer, int offset, int count)
        {
            if (_b.Length < count * 4) _b = new byte[count * 4];
            int n = _s.Read(_b, 0, count * 4) / 4;
            for (int i = 0; i < n; i++) buffer[offset + i] = BitConverter.ToInt32(_b, i * 4) / 2147483648f;
            return n;
        }
    }

    static void Scan(string path)
    {
        var s = Load(path);
        int win = 441; // 10 ms
        int nw = s.Length / win;
        var rms = new double[nw];
        double peak = 1e-9;
        for (int w = 0; w < nw; w++)
        {
            double sum = 0;
            for (int i = 0; i < win; i++) { double x = s[w * win + i]; sum += x * x; }
            rms[w] = Math.Sqrt(sum / win);
            if (rms[w] > peak) peak = rms[w];
        }
        double thr = peak * 0.06; // about -24 dB under the loudest moment
        Console.WriteLine("== " + Path.GetFileName(path) + string.Format(Inv, "  {0:0.0}s", s.Length / 44100.0));
        int start = -1, quiet = 0;
        for (int w = 0; w <= nw; w++)
        {
            bool loud = w < nw && rms[w] > thr;
            if (loud) { if (start < 0) start = w; quiet = 0; }
            else if (start >= 0)
            {
                quiet++;
                if (quiet > 15 || w == nw)
                {
                    int end = w - quiet + 1;
                    double top = 0;
                    for (int k = start; k < end; k++) top = Math.Max(top, rms[k]);
                    if (end - start >= 3)
                        Console.WriteLine(string.Format(Inv, "  {0,6:0.00} - {1,6:0.00}  ({2:0.00}s)  level {3:0}%", start / 100.0, end / 100.0, (end - start) / 100.0, 100 * top / peak));
                    start = -1; quiet = 0;
                }
            }
        }
    }

    // Splits a recording of several lines into one file per line, at the longest silences
    // (as many as needed for the keys given). One gain for all, so shouts stay louder than murmurs.
    static void Split(string input, string folder, string prefix, string[] keys)
    {
        var s = Load(input);
        int win = 441, nw = s.Length / win;
        var rms = new double[nw];
        double peak = 1e-9, top = 1e-9;
        for (int w = 0; w < nw; w++)
        {
            double sum = 0;
            for (int i = 0; i < win; i++) { double x = s[w * win + i]; sum += x * x; }
            rms[w] = Math.Sqrt(sum / win);
            peak = Math.Max(peak, rms[w]);
        }
        foreach (var x in s) top = Math.Max(top, Math.Abs(x));
        double thr = peak * 0.02;   // about -34 dB: breaths count as quiet
        int first = 0, last = nw - 1;
        while (first < nw && rms[first] <= thr) first++;
        while (last > first && rms[last] <= thr) last--;
        // Quiet runs inside the speech: (start window, length).
        var gaps = new List<int[]>();
        for (int w = first; w <= last; w++)
            if (rms[w] <= thr) { int a = w; while (w <= last && rms[w] <= thr) w++; gaps.Add(new[] { a, w - a }); }
        gaps.Sort((x, y) => y[1].CompareTo(x[1]));
        int need = keys.Length - 1;
        if (gaps.Count < need) throw new Exception("only " + (gaps.Count + 1) + " pieces for " + keys.Length + " lines");
        var cuts = gaps.GetRange(0, need);
        Console.WriteLine(string.Format(Inv, "shortest gap used {0:0.00}s, longest gap not used {1:0.00}s",
            need > 0 ? cuts[need - 1][1] / 100.0 : 0, gaps.Count > need ? gaps[need][1] / 100.0 : 0));
        cuts.Sort((x, y) => x[0].CompareTo(y[0]));
        float gain = (float)(0.89 / top);
        int pad = 4;   // 40 ms either side
        for (int k = 0; k < keys.Length; k++)
        {
            int a = k == 0 ? first : cuts[k - 1][0] + cuts[k - 1][1];
            int b = k == need ? last + 1 : cuts[k][0];
            int sa = Math.Max(0, (a - pad) * win), sb = Math.Min(s.Length, (b + pad) * win);
            var o = new float[sb - sa];
            // Quiet lines (a murmur, a sigh) are lifted to at least half volume, at most 4 times.
            float lp = 1e-6f;
            for (int i = sa; i < sb; i++) lp = Math.Max(lp, Math.Abs(s[i]));
            float lineGain = Math.Min(gain * 4, Math.Max(gain, 0.5f / lp));
            for (int i = 0; i < o.Length; i++)
            {
                float g = lineGain;
                int f = 220;
                if (i < f) g *= (float)i / f;
                if (i >= o.Length - f) g *= (float)(o.Length - 1 - i) / f;
                o[i] = s[sa + i] * g;
            }
            string output = Path.Combine(folder, prefix + "_" + keys[k] + ".wav");
            using (var wr = new WaveFileWriter(output, new WaveFormat(44100, 16, 1)))
                wr.WriteSamples(o, 0, o.Length);
            Console.WriteLine(string.Format(Inv, "{0,-28} {1,6:0.00} - {2,6:0.00}  ({3:0.00}s)", Path.GetFileName(output), sa / 44100.0, sb / 44100.0, o.Length / 44100.0));
        }
    }

    // Cuts the strongest separate hits (footfalls, taps) out of a recording, one file each:
    // <folder>\<prefix><n>.wav, numbered from <first>. Each starts 10 ms before the hit and lasts <length> seconds.
    static void Grains(string input, string folder, string prefix, int first, int count, double length)
    {
        var s = Load(input);
        int win = 220, nw = s.Length / win;   // 5 ms windows
        var e = new double[nw];
        for (int w = 0; w < nw; w++) { double sum = 0; for (int i = 0; i < win; i++) sum += s[w * win + i] * s[w * win + i]; e[w] = Math.Sqrt(sum / win); }
        // A hit: a window much louder than the 30 ms before it.
        var hits = new List<int[]>();   // window, strength (x1000)
        for (int w = 6; w < nw - 1; w++)
        {
            double before = 1e-6; for (int k = w - 6; k < w; k++) before = Math.Max(before, e[k]);
            if (e[w] > before * 2.5 && e[w] >= e[w + 1] * 0.7) hits.Add(new[] { w, (int)(e[w] * 100000) });
        }
        hits.Sort((x, y) => y[1].CompareTo(x[1]));
        var chosen = new List<int>();
        int gap = (int)(0.15 * 44100 / win), len = (int)(length * 44100);
        foreach (var h in hits)
        {
            if (chosen.Count >= count) break;
            bool clear = true; foreach (var c in chosen) if (Math.Abs(c - h[0]) < gap) clear = false;
            if (clear && h[0] * win + len < s.Length) chosen.Add(h[0]);
        }
        chosen.Sort();
        int n = first;
        foreach (var c in chosen)
        {
            int a = Math.Max(0, c * win - 441);
            var o = new float[len];
            float pk = 1e-6f;
            for (int i = 0; i < len; i++) { o[i] = s[a + i]; pk = Math.Max(pk, Math.Abs(o[i])); }
            int f = len / 3;
            for (int i = 0; i < len; i++)
            {
                float g = 0.8f / pk;
                if (i < 44) g *= i / 44f;
                if (i >= len - f) g *= (float)(len - 1 - i) / f;
                o[i] *= g;
            }
            string output = Path.Combine(folder, prefix + n + ".wav");
            using (var wr = new WaveFileWriter(output, new WaveFormat(44100, 16, 1))) wr.WriteSamples(o, 0, o.Length);
            Console.WriteLine(string.Format(Inv, "{0}  from {1:0.00}s", Path.GetFileName(output), a / 44100.0));
            n++;
        }
    }

    static void Cut(string input, string output, double t0, double t1, float gain, float fade)
    {
        var s = Load(input);
        int a = Math.Max(0, (int)(t0 * 44100)), b = Math.Min(s.Length, (int)(t1 * 44100));
        var o = new float[Math.Max(0, b - a)];
        Array.Copy(s, a, o, 0, o.Length);
        if (gain <= 0)
        {
            float pk = 1e-6f;
            foreach (var x in o) pk = Math.Max(pk, Math.Abs(x));
            gain = 0.7f / pk;
        }
        int f = Math.Min(o.Length / 2, (int)(fade * 44100));
        for (int i = 0; i < o.Length; i++)
        {
            float g = gain;
            if (i < f) g *= (float)i / f;
            if (i >= o.Length - f) g *= (float)(o.Length - 1 - i) / f;
            o[i] = Math.Max(-1, Math.Min(1, o[i] * g));
        }
        using (var wr = new WaveFileWriter(output, new WaveFormat(44100, 16, 1)))
            wr.WriteSamples(o, 0, o.Length);
        Console.WriteLine(string.Format(Inv, "{0}  {1:0.00}s", Path.GetFileName(output), o.Length / 44100.0));
    }
}
