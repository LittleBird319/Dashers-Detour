// Dasher's Detour - status messages through the player's screen reader, and the characters' spoken lines.
// Status: JAWS is spoken to directly when it is running; otherwise a standard Windows notification is raised,
// which NVDA and Narrator read. With no screen reader running, a Windows voice reads it instead.
// Characters: a recording in sounds\voice\<key>.wav is used when there is one; until then a Windows voice
// says the line, panned to where the speaker stands.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Windows.Forms;
using System.Windows.Forms.Automation;

namespace DashersDetour
{
    static class Speech
    {
        static Control _target;
        static SpeechSynthesizer _fallback;
        static DateTime _checked = DateTime.MinValue;
        static bool _reader;
        public static Action<string> Shown;
        public static bool Muted;   // for the tests

        public static void Attach(Control target) { _target = target; }

        public static void Say(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (Shown != null) Shown(text);
            if (Muted) return;
            if (TryJaws(text)) return;
            if (ReaderRunning())
            {
                try
                {
                    if (_target != null && _target.IsHandleCreated)
                        _target.AccessibilityObject.RaiseAutomationNotification(
                            AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, text);
                }
                catch (Exception) { }
                return;
            }
            try
            {
                if (_fallback == null) { _fallback = new SpeechSynthesizer(); _fallback.SetOutputToDefaultAudioDevice(); _fallback.Rate = 2; }
                _fallback.SpeakAsyncCancelAll();
                _fallback.SpeakAsync(text);
            }
            catch (Exception) { }
        }

        static bool ReaderRunning()
        {
            if ((DateTime.Now - _checked).TotalSeconds > 5)
            {
                _checked = DateTime.Now;
                _reader = Process.GetProcessesByName("nvda").Length > 0 || Process.GetProcessesByName("Narrator").Length > 0
                    || Process.GetProcessesByName("jfw").Length > 0;
            }
            return _reader;
        }

        static bool TryJaws(string text)
        {
            try
            {
                if (Process.GetProcessesByName("jfw").Length == 0) return false;
                var t = Type.GetTypeFromProgID("FreedomSci.JawsApi");
                if (t == null) return false;
                var jaws = Activator.CreateInstance(t);
                t.InvokeMember("SayString", BindingFlags.InvokeMethod, null, jaws, new object[] { text, true });
                return true;
            }
            catch (Exception) { return false; }
        }
    }

    // A character's way of speaking with the stand-in Windows voices.
    class Speaker
    {
        public string Id;          // used in recording file names: voice\<Id>_<line key>.wav
        public VoiceGender Gender;
        public int Rate;           // -10 .. 10
        public float Pitch = 1;    // playback rate, which also shifts pitch a little
        public Speaker(string id, VoiceGender g, int rate, float pitch) { Id = id; Gender = g; Rate = rate; Pitch = pitch; }
    }

    static class Lines
    {
        static readonly Dictionary<string, float[]> Cache = new Dictionary<string, float[]>();
        static SpeechSynthesizer _synth;
        static readonly object Lock = new object();

        public static bool HasRecording(Speaker who, string key)
        {
            return Audio.Folder != null && File.Exists(Path.Combine(Audio.Folder, "voice", who.Id + "_" + key + ".wav"));
        }

        // The samples for a spoken line: a recording if one exists, else a Windows voice.
        public static float[] Get(Speaker who, string key, string text)
        {
            string id = who.Id + "_" + key;
            lock (Lock)
            {
                float[] d;
                if (Cache.TryGetValue(id + "|" + text, out d)) return d;
                string file = Path.Combine(Audio.Folder, "voice", id + ".wav");
                if (File.Exists(file)) d = Audio.LoadFile(file);
                else d = Render(who, text);
                Cache[id + "|" + text] = d;
                return d;
            }
        }

        static float[] Render(Speaker who, string text)
        {
            try
            {
                if (_synth == null) _synth = new SpeechSynthesizer();
                try { _synth.SelectVoiceByHints(who.Gender, VoiceAge.Adult); } catch (Exception) { }
                _synth.Rate = who.Rate;
                using (var ms = new MemoryStream())
                {
                    _synth.SetOutputToAudioStream(ms, new SpeechAudioFormatInfo(22050, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
                    _synth.Speak(text);
                    _synth.SetOutputToNull();
                    var b = ms.ToArray();
                    // 22 kHz to 44.1 kHz by doubling each sample through a simple average.
                    var o = new float[b.Length];
                    int n = b.Length / 2;
                    for (int i = 0; i < n; i++)
                    {
                        float s = BitConverter.ToInt16(b, i * 2) / 32768f;
                        float next = i + 1 < n ? BitConverter.ToInt16(b, i * 2 + 2) / 32768f : s;
                        o[2 * i] = s; o[2 * i + 1] = (s + next) / 2;
                    }
                    return o;
                }
            }
            catch (Exception) { return new float[100]; }
        }
    }
}
