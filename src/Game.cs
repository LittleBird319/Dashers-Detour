// Dasher's Detour - the game itself: Dasher, the chasers, the animals, snacks and the clock.
// One in-game hour is 12 real minutes, so one game minute is 12 real seconds.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Speech.Synthesis;
using System.Windows.Forms;

namespace DashersDetour
{
    enum Phase { Opening, Playing, Won, Lost }

    class Snack
    {
        public Vec Pos; public string Name; public bool Bad, Bait, Cracker, Taken;
        public Chaser BaitBy;
        public float WarnedAt = -99;
    }

    class Chaser
    {
        public string Name, Kind; public Speaker Voice; public Vec Pos, LastKnown, Wander; public float Speed;
        public float KnowsFor;       // seconds left of knowing where Dasher is
        public float Stunned, LineTimer, StepTimer, WanderTimer, HuffTimer, TreatTimer, RecoilTimer;
        public float Lunge = -1;     // windup seconds left, or -1
        public const float LungeWindup = 0.9f;   // from the grunt to the grab: the time to press Space
        public int Dodged; public bool Arrived;
        public Snack Bait; public float GiveawayTimer, BaitTime;
        public Voice Van;
    }

    class Animal
    {
        public string Kind; public Vec Pos, Home; public float Timer, Cooldown, Follow, Gone; public Voice Loop;
        public string Name
        {
            get
            {
                switch (Kind)
                {
                    case "beagle": return "the friendly beagle";
                    case "yappy": return "the yappy little dog";
                    case "snooty": return "the snooty cat";
                    case "grumpy": return "the grumpy cat";
                    case "porch": return "the big old porch dog";
                    case "skunk": return "a skunk";
                    default: return "a squirrel";
                }
            }
        }
        public bool IsCat { get { return Kind == "snooty" || Kind == "grumpy"; } }
    }

    class Ripple { public Vec Pos; public float Age, Size; public string Kind; }

    class Temptation { public string Kind; public Func<Vec> Where; public float StartDist, Left; public bool Forced; public float ForceLeft; public object Source; }

    class Game
    {
        public const float RealSecondsPerGameMinute = 12f, GameMinutes = 60f;
        static readonly Random Rng = new Random();

        public Phase Phase = Phase.Opening;
        public float Time;                 // real seconds since the chase began
        public float Clock;                // real seconds since this game was created, for animation
        public bool Paused;
        public float ResumeCount = -1;
        public bool OwnerIsWoman; public string Appointment;
        public Speaker OwnerVoice;

        // Dasher
        public Vec Pos = World.Start;
        public float Energy = 100, Grumble;
        public bool Collar = true;
        public HidingSpot Hidden;
        public bool PorchFriendly; float _porchCalm;
        public float Stinky, Skunked, SkunkedFor, Wet, Flopped, Stunned, Eating, Showdown, Burst;
        public float BowAt = -99; public Vec BurstDir;
        public Snack Carrying, Pending;
        public Chaser GrabbedBy; public float GrabLeft; int _wiggles; Keys _lastWiggle;
        public bool Moving, Running, HoldingG;
        public float Facing;               // for drawing: -1 left, 1 right
        bool _whinedHalf;
        float _stepTimer, _noiseTimer, _sniffTimer, _bumpTimer, _snackTimer, _temptTimer, _doorTimer, _bellTimer;
        Obstacle _lastBump;
        public Temptation Tempt;
        public string Ending = "";
        public float EndAt;

        public readonly List<Chaser> Chasers = new List<Chaser>();
        public readonly List<Animal> Animals = new List<Animal>();
        public readonly List<Snack> Snacks = new List<Snack>();
        public readonly List<Ripple> Ripples = new List<Ripple>();
        public readonly HashSet<Keys> Held = new HashSet<Keys>();
        readonly List<KeyValuePair<float, Action>> _script = new List<KeyValuePair<float, Action>>();
        float _scriptClock;
        readonly Dictionary<Place, Voice> _amb = new Dictionary<Place, Voice>();
        readonly Dictionary<Place, float> _ambVol = new Dictionary<Place, float>();
        readonly List<Voice> _emitters = new List<Voice>();
        Voice _pant, _panting2, _growl;
        int _nextSpawn;
        public Stats Stats;
        public Action<string, string> Caption;   // speaker, words

        static readonly string[][] Spawns =
        {
            new[] { "0", "owner" }, new[] { "4", "family" }, new[] { "14", "neighbor" },
            new[] { "24", "neighbor2" }, new[] { "34", "mail" }, new[] { "48", "control" },
        };

        public float GameMinute { get { return Time / RealSecondsPerGameMinute; } }

        public Game(Stats stats)
        {
            Stats = stats;
            OwnerIsWoman = Rng.Next(2) == 0;
            Appointment = Rng.Next(2) == 0 ? "vet" : "groomer";
            OwnerVoice = OwnerIsWoman ? new Speaker("owner_woman", VoiceGender.Female, 0, 1.04f) : new Speaker("owner_man", VoiceGender.Male, -1, 1f);
            SetUpAnimals();
            for (int i = 0; i < 9; i++) AddSnack();
            AddBadSnacks();
            Snacks.Add(new Snack { Pos = World.Toddler + new Vec(1, 0), Name = "a cracker", Cracker = true });
            StartSounds();
            Opening();
        }

        // ---------- set-up ----------

        void SetUpAnimals()
        {
            Animals.Add(new Animal { Kind = "beagle", Pos = new Vec(40, 52), Home = new Vec(40, 52) });
            Animals.Add(new Animal { Kind = "yappy", Pos = World.YappyDog, Home = World.YappyDog });
            Animals.Add(new Animal { Kind = "snooty", Pos = new Vec(42, 32), Home = new Vec(42, 32) });
            Animals.Add(new Animal { Kind = "grumpy", Pos = new Vec(80, 25), Home = new Vec(80, 25) });
            Animals.Add(new Animal { Kind = "porch", Pos = World.PorchDog, Home = World.PorchDog });
            Animals.Add(new Animal { Kind = "skunk", Pos = new Vec(6, 26), Home = new Vec(6, 26) });
        }

        static readonly string[] Finds = { "a baby carrot", "an apple slice", "some blueberries", "a piece of plain chicken", "some dropped crackers" };

        void AddSnack()
        {
            var free = World.SnackSpots.Where(p => !Snacks.Any(s => !s.Taken && Vec.Dist(s.Pos, p) < 2) && Vec.Dist(p, Pos) > 6).ToList();
            if (free.Count == 0) return;
            Snacks.Add(new Snack { Pos = free[Rng.Next(free.Count)], Name = Finds[Rng.Next(Finds.Length)] });
        }

        void AddBadSnacks()
        {
            foreach (var n in new[] { "grapes", "raisins", "chocolate" })
            {
                var free = World.SnackSpots.Where(p => !Snacks.Any(s => Vec.Dist(s.Pos, p) < 2)).ToList();
                if (free.Count > 0) Snacks.Add(new Snack { Pos = free[Rng.Next(free.Count)], Name = n, Bad = true });
            }
        }

        void StartSounds()
        {
            foreach (var p in World.Places)
            {
                _amb[p] = Audio.Play(World.Ambience(p), 0, 0, true, Bus.Ambience);
                _ambVol[p] = 0;
            }
            foreach (var e in World.Emitters)
            {
                var v = Audio.Play(e.Sound, 0, 0, true, Bus.Ambience, Audio.RandomRate(0.03f));
                v.Pos = Rng.Next(Math.Max(1, v.Data.Length - 2));
                v.Tag = e;
                _emitters.Add(v);
            }
            _pant = Audio.Play("pant", 0, 0, true);
            _panting2 = Audio.Play("pant_heavy", 0, 0, true);
            _growl = Audio.Play("growl", 0, 0, true);
        }

        public void StopSounds() { Audio.StopAll(); }

        // ---------- scripted moments ----------

        void At(float delay, Action a) { _script.Add(new KeyValuePair<float, Action>(_scriptClock + delay, a)); }

        void Opening()
        {
            float t = 0.4f;
            At(t, () => { Audio.Play("keys", 0.8f, 0.4f); Ripple(World.CarDoor, "owner"); });
            At(t += 1.1f, () => { Audio.Play("car_door_open", 0.8f, 0.45f); Ripple(World.CarDoor, "owner"); });
            At(t += 1.0f, () => SayLine(null, OwnerVoice, "ride", "Who wants to go for a ride?", World.CarDoor));
            At(t += 2.4f, () => SayLine(null, OwnerVoice, Appointment, Appointment == "vet" ? "We're going to the vet!" : "We're going to the groomer!", World.CarDoor));
            At(t += 2.2f, () => Bolt());
        }

        public void SkipOpening()
        {
            if (Phase != Phase.Opening) return;
            _script.Clear();
            Bolt();
        }

        void Bolt()
        {
            if (Phase != Phase.Opening) return;
            Phase = Phase.Playing;
            Audio.Play("whoosh", 0.8f);
            Audio.Play("bark", 0.8f);
            Burst = 1.2f; BurstDir = new Vec(-1, -0.3f).Normal;
            Speech.Say("Dasher bolts! Stay free for one hour so he misses the " + Appointment + ". Press F1 for keys.");
        }

        // ---------- helpers ----------

        public void Ripple(Vec p, string kind, float size = 3) { Ripples.Add(new Ripple { Pos = p, Kind = kind, Size = size }); }

        Voice PlayAt(string name, Vec where, float vol = 1, float range = 30, float rate = 1)
        {
            var v = Audio.Play(name, 0, 0, false, Bus.Fx, rate);
            Audio.Place(v, Pos, where, vol, range);
            return v;
        }

        // A chaser's effort grunt as they lunge or fall: their own recorded grunt if there is one,
        // else the stock grunt, pitched down for a man.
        void Grunt(Chaser c, float vol, float range = 30)
        {
            if (Lines.HasRecording(c.Voice, "grunt"))
            {
                var g = Audio.PlayData(Lines.Get(c.Voice, "grunt", ""), 0, 0, false, Bus.Fx, Audio.RandomRate());
                Audio.Place(g, Pos, c.Pos, vol, range);
            }
            else PlayAt("grunt", c.Pos, vol, range, c.Voice.Gender == VoiceGender.Male ? 0.72f : 1);
        }

        public void SayLine(Chaser c, Speaker who, string key, string text, Vec where)
        {
            var data = Lines.Get(who, key, text);
            var v = Audio.PlayData(data, 0, 0, false, Bus.Voice, Lines.HasRecording(who, key) ? 1 : who.Pitch);
            Audio.Place(v, Pos, where, 1.0f, 45);
            v.Volume = Math.Max(v.Volume, 0.25f);   // a call is always heard, if faintly
            string name = c != null ? c.Name : (who == OwnerVoice ? (OwnerIsWoman ? "Owner (her)" : "Owner (him)") : "");
            if (Caption != null) Caption(Cap(name), text);
            Ripple(where, "voice", 5);
        }

        static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1); }

        // A noise Dasher makes (or causes) that chasers within the radius hear.
        void Noise(Vec where, float radius, string kind)
        {
            Ripple(where, kind, Math.Min(8, radius / 3));
            foreach (var c in Chasers)
            {
                if (!c.Arrived) continue;
                if (Vec.Dist(c.Pos, where) <= radius) { c.LastKnown = Pos; c.KnowsFor = Math.Max(c.KnowsFor, 8); }
            }
        }

        public static string Plural(int n, string one, string many) { return n == 1 ? "1 " + one : n + " " + many; }

        // ---------- input ----------

        public void KeyDown(Keys k, bool shift)
        {
            if (Phase == Phase.Opening && (k == Keys.Space || k == Keys.Enter)) { SkipOpening(); return; }
            if (k == Keys.P) { HelpOpen = false; TogglePause(); return; }
            if (k == Keys.E) { Speech.Say("Energy " + (int)Math.Ceiling(Energy)); return; }
            if (k == Keys.T) { Speech.Say(FreeFor()); return; }
            if (k == Keys.R) { Speech.Say(ToGo()); return; }
            if (Paused || Phase != Phase.Playing) return;
            if (k == Keys.W) { Speech.Say(WhereAmI()); return; }

            if (GrabbedBy != null)
            {
                if ((k == Keys.Left || k == Keys.Right) && k != _lastWiggle) { _wiggles++; _lastWiggle = k; Audio.Play("tags", 0.6f, k == Keys.Left ? -0.4f : 0.4f); }
                return;
            }
            if (Pending != null && (k == Keys.D1 || k == Keys.D2 || k == Keys.D3 || k == Keys.NumPad1 || k == Keys.NumPad2 || k == Keys.NumPad3))
            {
                int n = k == Keys.D1 || k == Keys.NumPad1 ? 1 : k == Keys.D2 || k == Keys.NumPad2 ? 2 : 3;
                EatChoice(n);
                return;
            }
            switch (k)
            {
                case Keys.Space: Bow(); break;
                case Keys.S: Sniff(); break;
                case Keys.H: Hide(); break;
                case Keys.B: Bark(); break;
                case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right:
                    if (Hidden != null) { Hidden = null; Speech.Say("Out of hiding"); }
                    break;
            }
        }

        public void TogglePause()
        {
            if (Phase != Phase.Playing && Phase != Phase.Opening) return;
            if (!Paused)
            {
                Paused = true; ResumeCount = -1; Audio.Paused = true;
                Speech.Say("Game paused");
            }
            else if (ResumeCount < 0)
            {
                ResumeCount = 3; Audio.Paused = false;
                foreach (var v in new[] { _pant, _panting2, _growl }) v.Volume = 0;
                Speech.Say("Resuming in 3, 2, 1");
            }
        }

        // The keys, one per line, for F1 and for reading with the up and down arrows.
        public static readonly string[] HelpLines =
        {
            "Arrow keys: move.",
            "Hold either Shift key while moving: run.",
            "Space: play bow, Catch Me If You Can. Press it as a chaser lunges.",
            "S: sniff.",
            "H: hide.",
            "B: bark.",
            "Hold G: swallow a grumble.",
            "At a snack: 1 gulp it, 2 savor it, 3 grab and go.",
            "When grabbed: tap left and right quickly to slip the collar.",
            "E: energy.",
            "T: time free.",
            "R: time remaining.",
            "W: where am I.",
            "P: pause.",
            "F1: the keys. Then up and down arrows read them one at a time, and Escape closes the list.",
            "F2 and F3: background sounds quieter and louder.",
            "F4 and F5: all sounds quieter and louder.",
            "F6: high contrast.",
            "F7 and F8: zoom.",
            "F9: check for updates.",
            "F10: open the help page in your web browser.",
            "Escape: quit.",
        };
        public static readonly string HelpText = string.Join(" ", HelpLines);

        public bool HelpOpen { get; private set; }
        int _helpAt = -1;

        // F1: pauses a game in progress, then lists the keys. The arrows can then read them one by one.
        public void ShowHelp()
        {
            bool pausing = !Paused && (Phase == Phase.Playing || Phase == Phase.Opening);
            if (pausing) { Paused = true; ResumeCount = -1; Audio.Paused = true; }
            HelpOpen = true; _helpAt = -1;
            Speech.Say((pausing ? "Game paused. " : "") + HelpText + (Paused ? " Press P to keep playing." : ""));
        }

        // While the key list is open: up, down, Home and End read it; Escape closes it.
        // Returns true if the key was used by the list.
        public bool HelpKey(Keys k)
        {
            if (!HelpOpen) return false;
            int last = HelpLines.Length - 1;
            switch (k)
            {
                case Keys.Down: _helpAt = Math.Min(last, _helpAt + 1); break;
                case Keys.Up: _helpAt = Math.Max(0, _helpAt < 0 ? 0 : _helpAt - 1); break;
                case Keys.Home: _helpAt = 0; break;
                case Keys.End: _helpAt = last; break;
                case Keys.Escape:
                    HelpOpen = false;
                    Speech.Say(Paused ? "Keys closed. Press P to keep playing." : "Keys closed.");
                    return true;
                default: return false;
            }
            Speech.Say(HelpLines[_helpAt]);
            return true;
        }

        public void AutoPause() { Held.Clear(); if (!Paused && (Phase == Phase.Playing || Phase == Phase.Opening)) TogglePause(); }

        public string FreeFor()
        {
            int m = (int)Math.Floor(GameMinute);
            if (Phase == Phase.Opening || m < 1) return "Dasher has been free for less than a minute";
            return "Dasher has been free for " + Plural(m, "minute", "minutes");
        }

        public string ToGo()
        {
            int left = (int)Math.Ceiling(GameMinutes - GameMinute);
            if (Phase == Phase.Won) return "Dasher made it!";
            if (left <= 1) return "One minute to go. Run, Dasher, run!";
            return Plural(left, "minute", "minutes") + " to go";
        }

        public string WhereAmI()
        {
            var here = World.At(Pos);
            var parts = new List<string>();
            var others = World.Places.Where(p => p != here)
                .Select(p => new { P = p, C = World.Area(p).Nearest(Pos) })
                .OrderBy(x => Vec.Dist(x.C, Pos)).Take(2).ToList();
            foreach (var o in others) parts.Add(Cap(World.Name(o.P)) + " is " + World.Direction(Pos, World.Area(o.P).Center));
            string s = "You're at " + World.Name(here) + ". ";
            if (parts.Count == 2) s += parts[0] + ", and " + Lower(parts[1]) + ".";
            else if (parts.Count == 1) s += parts[0] + ".";
            if (Hidden != null) s += " You're hiding " + Hidden.Phrase + ".";
            else
            {
                var spot = World.HidingSpots.OrderBy(h => Vec.Dist(h.Pos, Pos)).First();
                float d = Vec.Dist(spot.Pos, Pos);
                if (d < 10) s += " " + Cap(spot.Name) + " to hide in is " + Join(World.Distance(d), World.Direction(Pos, spot.Pos)) + ".";
            }
            if (World.InWater(Pos)) s += " You're standing in the pond.";
            return s;
        }

        static string Lower(string s) { return s.StartsWith("Main") ? s : char.ToLower(s[0]) + s.Substring(1); }
        static string Join(string a, string b) { return string.IsNullOrEmpty(a) ? b : a + ", " + b; }

        void Bow()
        {
            if (Clock - BowAt < 1.3f) return;
            BowAt = Clock;
            Hidden = null;
            Audio.Play("rustle", 0.35f, 0, false, Bus.Fx, 1.3f);
        }

        public bool Bowing { get { return Clock - BowAt < 1.3f; } }

        void Sniff()
        {
            Audio.Play("sniff", 0.7f);
            var s = Snacks.Where(x => !x.Taken).OrderBy(x => Vec.Dist(x.Pos, Pos)).FirstOrDefault();
            string msg;
            if (s == null || Vec.Dist(s.Pos, Pos) > 35) msg = "Nothing tasty nearby.";
            else
            {
                float d = Vec.Dist(s.Pos, Pos);
                msg = (d < 1.5f ? "Something tasty right here" : "Something tasty " + Join(World.Distance(d), World.Direction(Pos, s.Pos))) + ".";
            }
            var sk = Animals.FirstOrDefault(a => a.Kind == "skunk" && a.Gone <= 0);
            if (sk != null && Vec.Dist(sk.Pos, Pos) < 14) msg += " You smell a skunk " + World.Direction(Pos, sk.Pos) + ".";
            if (Skunked > 0) msg += " You smell like skunk.";
            else if (Stinky > 0) msg += " You smell wonderful. Chasers think otherwise.";
            Speech.Say(msg);
        }

        void Hide()
        {
            if (Hidden != null) { Hidden = null; Speech.Say("Out of hiding"); return; }
            var spot = World.HidingSpots.OrderBy(h => Vec.Dist(h.Pos, Pos)).First();
            if (Vec.Dist(spot.Pos, Pos) > 2.5f) { Audio.Play("nope", 0.4f); Speech.Say("Nowhere to hide here."); return; }
            if (spot.Chair && !PorchFriendly) { Audio.Play("bark", 0.6f, 0, false, Bus.Fx, 0.65f); Speech.Say("The porch dog grumbles. Not yet. Swallow your grumble near him first."); return; }
            Hidden = spot; Pos = spot.Pos;
            Audio.Play("rustle", 0.6f);
            string msg = "Hiding " + spot.Phrase + ".";
            if (Carrying != null)
            {
                Audio.Play("crunch", 0.5f);
                Energy = Math.Min(100, Energy + 30);
                msg += " Dasher eats " + Carrying.Name + " in peace.";
                Carrying = null;
            }
            Speech.Say(msg);
        }

        void Bark()
        {
            if (Clock - _lastBark < 0.8f) return;
            _lastBark = Clock;
            Hidden = null;
            Audio.Play("bark", 0.9f);
            Noise(Pos, 25, "bark");
            foreach (var a in Animals)
            {
                if (a.Gone > 0 || Vec.Dist(a.Pos, Pos) > 6) continue;
                if (a.IsCat || a.Kind == "squirrel")
                {
                    PlayAt(a.IsCat ? "hiss" : "squirrel", a.Pos, 0.7f);
                    a.Gone = 45; Speech.Say(Cap(a.Name) + " runs off.");
                    if (Tempt != null && Tempt.Source == a) Tempt = null;
                }
                else if (a.Kind == "beagle") { PlayAt("beagle_howl", a.Pos, 0.9f); Noise(a.Pos, 22, "howl"); a.Follow = 12; }
                else if (a.Kind == "skunk") Spray(a);
            }
        }
        float _lastBark = -9;

        void EatChoice(int n)
        {
            var s = Pending; Pending = null;
            if (s == null || s.Taken) return;
            s.Taken = true;
            if (s.Cracker) Toddler();
            if (n == 3)
            {
                Carrying = s;
                Audio.Play("pickup", 0.5f);
                Speech.Say("Got " + s.Name + ". Take it to a hiding spot to eat it.");
            }
            else
            {
                bool full = Energy >= 95;
                if (n == 1) { Audio.Play("crunch", 0.8f, 0, false, Bus.Fx, 1.3f); Energy = Math.Min(100, Energy + 12); }
                else { Eating = 3; Audio.Play("crunch", 0.8f); Energy = Math.Min(100, Energy + 30); }
                if (full) At(n == 1 ? 0.6f : 3.2f, () => { Audio.Play("burp", 0.9f); Noise(Pos, 15, "burp"); });
            }
            if (s.Bait && s.BaitBy != null)
            {
                var c = s.BaitBy; c.Bait = null;
                c.KnowsFor = 10; c.LastKnown = Pos;
                if (c.Lunge < 0 && c.Stunned <= 0) { c.Lunge = Chaser.LungeWindup + 0.1f; Grunt(c, 0.9f); }
            }
        }

        void Toddler()
        {
            var kid = new Speaker("toddler", VoiceGender.Female, 2, 1.35f);
            PlayAt("giggle", World.Toddler, 0.9f);
            At(0.7f, () => SayLine(null, kid, "doggy", "Doggy!", World.Toddler));
            if (Caption != null) Caption("Toddler", "Doggy!");
            Noise(World.Toddler, 30, "toddler");
            At(10 * 60, () => Snacks.Add(new Snack { Pos = World.Toddler + new Vec(1, 0), Name = "a cracker", Cracker = true }));
        }

        // ---------- the main update ----------

        public void Update(float dt)
        {
            Clock += dt;
            for (int i = Ripples.Count - 1; i >= 0; i--) { Ripples[i].Age += dt; if (Ripples[i].Age > 1.2f) Ripples.RemoveAt(i); }
            if (Paused)
            {
                if (ResumeCount >= 0)
                {
                    ResumeCount -= dt;
                    if (ResumeCount <= 0) { Paused = false; ResumeCount = -1; }
                }
                return;
            }
            _scriptClock += dt;
            for (int i = 0; i < _script.Count; i++)
                if (_script[i].Key <= _scriptClock) { var a = _script[i].Value; _script.RemoveAt(i); i--; a(); }

            UpdateAmbience(dt);
            if (Phase == Phase.Opening) return;
            if (Phase != Phase.Playing) { UpdateEnding(dt); return; }

            Time += dt;
            if (GameMinute >= GameMinutes) { Win(); return; }
            if (_nextSpawn < Spawns.Length && GameMinute >= float.Parse(Spawns[_nextSpawn][0])) Spawn(Spawns[_nextSpawn++][1]);

            UpdateDasher(dt);
            if (Phase != Phase.Playing) return;
            UpdateAnimals(dt);
            UpdateChasers(dt);
            UpdateSnacks(dt);
            UpdateTemptation(dt);
        }

        void UpdateAmbience(float dt)
        {
            var here = World.At(Pos);
            foreach (var p in World.Places)
            {
                float target = p == here ? 0.6f : 0;
                _ambVol[p] += (target - _ambVol[p]) * Math.Min(1, dt / 1.2f);
                _amb[p].Volume = Phase == Phase.Lost ? 0 : _ambVol[p];
            }
            foreach (var v in _emitters)
            {
                var e = (Emitter)v.Tag;
                Audio.Place(v, Pos, e.Pos, e.Volume * 1.4f, 22);
            }
            _doorTimer -= dt;
            if (_doorTimer <= 0)
            {
                _doorTimer = 25 + (float)Rng.NextDouble() * 25;
                var houses = World.Obstacles.Where(o => o.Kind == "house").ToList();
                var h = houses[Rng.Next(houses.Count)];
                PlayAt("screen_door", h.Box.Center, 0.35f, 25);
            }
            _bellTimer -= dt;
            if (_bellTimer <= 0)
            {
                _bellTimer = 20 + (float)Rng.NextDouble() * 20;
                PlayAt("bell", new Vec(38.5f, 7.5f), 0.4f, 22);
            }
        }

        void UpdateDasher(float dt)
        {
            // Timers.
            if (Stinky > 0) Stinky -= dt;
            if (Skunked > 0) { Skunked -= dt; SkunkedFor += dt; }
            if (Wet > 0) Wet -= dt;
            if (Stunned > 0) Stunned -= dt;
            if (Eating > 0) { Eating -= dt; if (Eating > 0.5f && (int)(Eating * 3) != (int)((Eating + dt) * 3)) Audio.Play("crunch", 0.5f, 0, false, Bus.Fx, Audio.RandomRate()); }
            if (Showdown > 0) Showdown -= dt;
            if (Burst > 0) Burst -= dt;

            if (GrabbedBy != null)
            {
                GrabLeft -= dt;
                if (_wiggles >= 8)
                {
                    var c = GrabbedBy; GrabbedBy = null; Collar = false;
                    c.Stunned = 3; c.KnowsFor = 0;
                    Audio.Play("latch", 0.8f); Audio.Play("whoosh", 0.8f);
                    Burst = 1.5f; BurstDir = (Pos - c.Pos).Normal;
                    if (BurstDir.Length < 0.5f) BurstDir = new Vec(0, -1);
                    Speech.Say("Dasher wiggles out of his collar! No more jingling tags.");
                    SayLine(c, c.Voice, "collar", "Hey! Come back here!", c.Pos);
                }
                else if (GrabLeft <= 0) Lose(GrabbedBy);
                return;
            }

            // Flopped from tiredness.
            if (Flopped > 0)
            {
                Flopped -= dt; Energy = Math.Min(100, Energy + 3 * dt);
                if (Flopped <= 0) Speech.Say("Dasher gets back up.");
                Moving = false; Running = false;
                UpdatePanting(dt);
                return;
            }

            // Movement.
            var dir = new Vec(0, 0);
            bool forced = Tempt != null && Tempt.Forced;
            if (forced) dir = (Tempt.Where() - Pos).Normal;
            else if (Burst > 0) dir = BurstDir;
            else
            {
                if (Held.Contains(Keys.Left)) dir.X -= 1;
                if (Held.Contains(Keys.Right)) dir.X += 1;
                if (Held.Contains(Keys.Up)) dir.Y -= 1;
                if (Held.Contains(Keys.Down)) dir.Y += 1;
                dir = dir.Normal;
            }
            HoldingG = Held.Contains(Keys.G);
            bool stuck = Bowing || Eating > 0 || Showdown > 0 || Stunned > 0 || (Hidden != null && dir.Length < 0.1f);
            Moving = !stuck && dir.Length > 0.1f;
            Running = Moving && (Held.Contains(Keys.ShiftKey) || forced || Burst > 0) && !HoldingG;
            if (Moving && Hidden != null) { Hidden = null; Speech.Say("Out of hiding"); }
            if (Pending != null && Vec.Dist(Pending.Pos, Pos) > 2) Pending = null;

            float speed = 3.6f;
            if (Running) speed = Energy >= 50 ? 6.5f : Energy >= 25 ? 5.2f : 3.8f;
            else if (Energy < 25) speed = 2.6f;
            if (HoldingG) speed *= 0.6f;
            if (Burst > 0) speed = 9;
            if (World.InWater(Pos)) speed *= 0.6f;

            if (Moving)
            {
                if (Math.Abs(dir.X) > 0.1f) Facing = Math.Sign(dir.X);
                Step(dir * (speed * dt));
                // Paws and tags.
                _stepTimer -= dt;
                if (_stepTimer <= 0)
                {
                    _stepTimer = Running ? 0.17f : 0.3f;
                    bool wet = World.InWater(Pos);
                    var v = Audio.Play(wet ? "wade" : "paw", Running ? 0.6f : 0.45f, 0, false, Bus.Fx, (wet ? 1.5f : 1f) * Audio.RandomRate());
                    if (World.InWater(Pos)) { v.Volume = 0.15f; v.Stop(0.25f); }
                    if (Collar && Rng.Next(2) == 0) Audio.Play("tags", Running ? 0.3f : 0.15f, 0, false, Bus.Fx, Audio.RandomRate(0.1f));
                }
                _noiseTimer -= dt;
                if (_noiseTimer <= 0)
                {
                    _noiseTimer = 0.5f;
                    float r = Running ? 9 : (Collar ? 4 : 2);
                    foreach (var c in Chasers) if (c.Arrived && Vec.Dist(c.Pos, Pos) <= r) { c.LastKnown = Pos; c.KnowsFor = Math.Max(c.KnowsFor, 5); }
                    if (Running) Ripple(Pos, "paws", 2);
                }
                Energy -= (Running && Burst <= 0 ? 2.2f : 0.15f) * dt;
            }
            else
            {
                float rest = Hidden != null ? (Hidden.Chair ? 4 : 2) : 0.4f;
                Energy = Math.Min(100, Energy + rest * dt);
            }

            // Water and sprinklers rinse him off.
            if (World.InWater(Pos) || World.Sprinklers.Any(s => Vec.Dist(s, Pos) < 2))
            {
                if (Skunked > 0 || Stinky > 0)
                {
                    Skunked = 0; Stinky = 0;
                    Audio.Play("wade", 0.6f);
                    Speech.Say("Rinsed off. Nobody can smell him now.");
                }
                if (World.InWater(Pos) && Wet < 19) { Wet = 20; }
            }

            if (Energy < 50 && !_whinedHalf) { _whinedHalf = true; Audio.Play("whine_short", 0.6f); }
            if (Energy >= 60) _whinedHalf = false;
            if (Energy <= 0)
            {
                Energy = 0; Flopped = 6;
                Audio.Play("whine_short", 0.7f, 0, false, Bus.Fx, 0.9f);
                Speech.Say("Dasher flops down, worn out. He needs a rest.");
            }

            UpdateGrumble(dt);
            UpdatePanting(dt);

            // Sniffing gets quicker near food.
            var near = Snacks.Where(s => !s.Taken && !s.Bad).OrderBy(s => Vec.Dist(s.Pos, Pos)).FirstOrDefault();
            if (near != null && Moving)
            {
                float d = Vec.Dist(near.Pos, Pos);
                _sniffTimer -= dt;
                if (d < 8 && _sniffTimer <= 0) { _sniffTimer = 0.35f + d * 0.18f; var v = Audio.Play("sniff", 0.35f); Audio.Place(v, Pos, near.Pos, 0.4f, 10); v.Volume = 0.3f; }
            }
        }

        void Step(Vec move)
        {
            var next = Pos + move;
            var b = World.Blocker(next);
            if (b == null) { Pos = next; return; }
            var nx = new Vec(Pos.X + move.X, Pos.Y);
            var ny = new Vec(Pos.X, Pos.Y + move.Y);
            if (Math.Abs(move.X) > 0.001f && World.Blocker(nx) == null) Pos = nx;
            else if (Math.Abs(move.Y) > 0.001f && World.Blocker(ny) == null) Pos = ny;
            _bumpTimer -= 0.016f;
            if (b != _lastBump || _bumpTimer <= 0)
            {
                _lastBump = b; _bumpTimer = 2;
                Audio.Play("thud", 0.25f, 0, false, Bus.Fx, 1.3f);
                Speech.Say(Cap(b.Name));
            }
        }

        void UpdateGrumble(float dt)
        {
            float rise = 0;
            foreach (var a in Animals)
            {
                if (a.Gone > 0 || a.Kind == "skunk") continue;
                float d = Vec.Dist(a.Pos, Pos);
                if (d > 7) continue;
                float r = 6 + 10 * (1 - d / 7);
                if (a.IsCat) r *= 1.5f;
                rise = Math.Max(rise, r);
            }
            if (HoldingG) Grumble -= 15 * dt;
            else if (rise > 0) Grumble += rise * dt;
            else Grumble -= 5 * dt;
            Grumble = Math.Max(0, Math.Min(100, Grumble));
            _growl.Volume = Showdown > 0 ? 0 : (Grumble / 100f) * 0.7f;

            // The porch dog lets Dasher nap behind his chair if he keeps his grumble down nearby.
            float porch = Vec.Dist(World.PorchDog, Pos);
            if (porch < 6 && HoldingG && !PorchFriendly)
            {
                _porchCalm += dt;
                if (_porchCalm >= 3)
                {
                    PorchFriendly = true;
                    PlayAt("bark", World.PorchDog, 0.4f, 20, 0.6f);
                    Speech.Say("The old porch dog thumps his tail. There's room behind his chair.");
                }
            }
            if (porch > 12) { _porchCalm = 0; }

            if (Grumble >= 100)
            {
                Grumble = 30; Showdown = 3; Hidden = null;
                var a = Animals.Where(x => x.Gone <= 0 && x.Kind != "skunk").OrderBy(x => Vec.Dist(x.Pos, Pos)).FirstOrDefault();
                Audio.Play("showdown", 1);
                if (a != null) PlayAt(a.IsCat ? "hiss" : a.Kind == "yappy" ? "yappy" : "bark", a.Pos, 0.9f, 20, a.Kind == "porch" ? 0.65f : 1);
                Noise(Pos, 30, "showdown");
                Speech.Say("Showdown! " + (a != null ? "Dasher tells " + a.Name + " off. " : "") + "Everyone heard that.");
            }
        }

        void UpdatePanting(float dt)
        {
            float tired = Energy < 50 ? (50 - Energy) / 50 : 0;
            _pant.Volume = Energy < 50 && Energy >= 25 ? 0.15f + 0.3f * tired : 0;
            _panting2.Volume = Energy < 25 ? 0.35f + 0.3f * tired : 0;
        }

        // ---------- animals ----------

        void UpdateAnimals(float dt)
        {
            foreach (var a in Animals.ToList())
            {
                if (a.Gone > 0)
                {
                    a.Gone -= dt;
                    if (a.Gone <= 0) { if (a.Kind == "squirrel") Animals.Remove(a); else a.Pos = a.Home; }
                    continue;
                }
                float d = Vec.Dist(a.Pos, Pos);
                a.Timer -= dt; a.Cooldown -= dt;
                switch (a.Kind)
                {
                    case "beagle":
                        if (a.Follow > 0)
                        {
                            a.Follow -= dt;
                            if (d > 1.5f) MoveAnimal(a, Pos, 3.2f * dt);
                            if (a.Timer <= 0)
                            {
                                a.Timer = 3.5f;
                                PlayAt(Rng.Next(2) == 0 ? "beagle_howl" : "beagle_howl2", a.Pos, 0.9f);
                                Noise(a.Pos, 22, "howl");
                            }
                            if (a.Follow <= 0 || d > 16) { a.Follow = 0; a.Cooldown = 50; }
                        }
                        else if (d < 9 && a.Cooldown <= 0 && Hidden == null)
                        {
                            a.Follow = 18; a.Timer = 0.5f;
                            Speech.Say("The friendly beagle wants to play. How insulting.");
                        }
                        else if (Vec.Dist(a.Pos, a.Home) > 1) MoveAnimal(a, a.Home, 2f * dt);
                        break;
                    case "yappy":
                        float trigger = !Collar && !Running ? 4 : 10;
                        if (d < trigger)
                        {
                            if (a.Loop == null || a.Loop.Done) a.Loop = Audio.Play(Rng.Next(2) == 0 ? "yappy" : "yappy2", 0, 0, false);
                            Audio.Place(a.Loop, Pos, a.Pos, 0.8f, 30);
                            if (a.Timer <= 0) { a.Timer = 3; Noise(a.Pos, 18, "yap"); }
                        }
                        else if (a.Loop != null) { a.Loop.Stop(0.3f); a.Loop = null; }
                        break;
                    case "snooty":
                        if (d < 11 && a.Timer <= 0)
                        {
                            a.Timer = 8;
                            PlayAt("meow_slow", a.Pos, 0.7f, 20);
                            Grumble = Math.Min(100, Grumble + (HoldingG ? 5 : 20));
                            Ripple(a.Pos, "meow");
                        }
                        if (d < 3) MoveAnimal(a, World.Start, 4 * dt);   // just out of reach, leading home
                        break;
                    case "grumpy":
                        if (d < 2 && a.Cooldown <= 0)
                        {
                            a.Cooldown = 6;
                            PlayAt("hiss", a.Pos, 0.9f);
                            Stunned = 2;
                            Pos = Pos + (Pos - a.Pos).Normal * 1.5f;
                            if (World.Blocker(Pos) != null) Pos = Pos - (Pos - a.Pos).Normal * 1.5f;
                            Speech.Say("Swat! The grumpy cat hisses.");
                        }
                        else if (d < 7 && a.Timer <= 0) { a.Timer = 6; PlayAt("meow", a.Pos, 0.5f, 15, 0.8f); }
                        break;
                    case "porch":
                        if (d < 9 && a.Timer <= 0) { a.Timer = 12; PlayAt("bark", a.Pos, 0.35f, 15, 0.62f); }
                        break;
                    case "skunk":
                        if (a.Timer <= 0)
                        {
                            a.Timer = 2.2f;
                            if (d < 6)
                            {
                                PlayAt("rustle", a.Pos, 0.8f, 12);
                                var sp = a.Pos;
                                PlayAt("stamp", sp, 0.6f, 12, 1.5f);
                                At(0.18f, () => PlayAt("stamp", sp, 0.6f, 12, 1.6f));
                                Ripple(a.Pos, "skunk");
                            }
                        }
                        if (d < 2.2f) Spray(a);
                        else if (d > 8) MoveAnimal(a, a.Home + new Vec((float)Math.Sin(Clock * 0.1) * 6, (float)Math.Cos(Clock * 0.13) * 6), 0.8f * dt);
                        break;
                    case "squirrel":
                        if (a.Timer <= 0) { a.Timer = 2.3f; PlayAt("squirrel", a.Pos, 0.8f, 20); }
                        break;
                }
            }
        }

        void MoveAnimal(Animal a, Vec to, float step)
        {
            var dir = (to - a.Pos).Normal;
            var next = a.Pos + dir * step;
            if (World.Blocker(next) == null) a.Pos = next;
        }

        void Spray(Animal skunk)
        {
            PlayAt("spray", skunk.Pos, 1);
            Skunked = 120; SkunkedFor = 0; Stinky = 0;
            skunk.Gone = 90; skunk.Pos = skunk.Home;
            Speech.Say("Sprayed by the skunk! Everyone can smell him. Rinse off in the pond or a sprinkler.");
        }

        // ---------- chasers ----------

        void Spawn(string kind)
        {
            var c = new Chaser { Kind = kind, LineTimer = 3 + (float)Rng.NextDouble() * 3, TreatTimer = 40 + Rng.Next(30) };
            bool woman = OwnerIsWoman;
            switch (kind)
            {
                case "owner": c.Name = "your owner"; c.Voice = OwnerVoice; c.Speed = 3.1f; c.Pos = World.CarDoor; break;
                case "family": c.Name = "the teenager"; c.Voice = woman ? new Speaker("teen_boy", VoiceGender.Male, 1, 1.12f) : new Speaker("teen_girl", VoiceGender.Female, 1, 1.12f); c.Speed = 3.3f; c.Pos = World.FrontDoor; break;
                case "neighbor": c.Name = "Mrs. Henderson"; c.Voice = new Speaker("neighbor", VoiceGender.Female, -2, 0.94f); c.Speed = 2.8f; c.Pos = new Vec(73, 51.5f); break;
                case "neighbor2": c.Name = "Mr. Ortiz"; c.Voice = new Speaker("neighbor2", VoiceGender.Male, 0, 0.92f); c.Speed = 3f; c.Pos = SpawnOpposite(); break;
                case "mail": c.Name = "the mail carrier"; c.Voice = new Speaker("mail", VoiceGender.Male, 1, 1.05f); c.Speed = 3.3f; c.Pos = SpawnOpposite(); break;
                default: c.Name = "animal control"; c.Voice = new Speaker("control", VoiceGender.Male, -2, 0.88f); c.Speed = 3.4f; c.Pos = World.VanSpot + new Vec(0, 2); break;
            }
            c.Arrived = true;
            c.LastKnown = Pos; c.KnowsFor = 4;
            Chasers.Add(c);
            if (kind == "control")
            {
                PlayAt("engine", World.VanSpot, 1, 60);
                At(2.2f, () => { PlayAt("car_door_close", World.VanSpot, 1, 60); c.Van = Audio.Play("van", 0, 0, true); });
                Speech.Say("The animal control van pulls up on Main Street.");
            }
            else if (kind == "owner")
            {
                // A head start: the owner fumbles the keys and the car door first.
                c.Stunned = 4; c.LineTimer = 5;
                At(0.6f, () => SayLine(c, c.Voice, "comeback", "Dasher! Come back here!", c.Pos));
                At(2.0f, () => PlayAt("car_door_close", World.CarDoor, 0.8f, 40));
            }
            else Speech.Say(Cap(c.Name) + " joins the search.");
            if (kind == "mail") PlayAt("latch", c.Pos, 0.8f, 40);
        }

        Vec SpawnOpposite()
        {
            var near = Chasers.OrderBy(c => Vec.Dist(c.Pos, Pos)).FirstOrDefault();
            var away = near == null ? new Vec(1, 0) : (Pos - near.Pos).Normal;
            if (away.Length < 0.5f) away = new Vec(1, 0);
            for (float r = 24; r > 6; r -= 3)
            {
                var p = Pos + away * r;
                p = new Vec(Math.Max(2, Math.Min(World.Width - 2, p.X)), Math.Max(2, Math.Min(World.Height - 2, p.Y)));
                if (World.Blocker(p) == null && !World.InWater(p) && Vec.Dist(p, Pos) > 10) return p;
            }
            return new Vec(4, 60);
        }

        string[] CallsFor(Chaser c)
        {
            float m = GameMinute;
            bool w = OwnerIsWoman;
            switch (c.Kind)
            {
                case "owner":
                    if (m < 20) return w
                        ? new[] { "Dasher! Here, sweetie!", "Who's a good boy? Come here, Dasher!", "Dasher, baby, come on!" }
                        : new[] { "Hey, Dasher. Buddy. No big deal, just come here.", "Dasher! We're just going for a little drive.", "Come on, pal. Nothing scary." };
                    if (m < 40) return w
                        ? new[] { "Dasher! Want a treat? I've got chicken!", "Who wants a cookie? Dasher does!", "Dasher, I have cheese!" }
                        : new[] { "Dasher, I've got bacon. Real bacon.", "Hey buddy, want a cookie?", "Dasher! Cheese, buddy! Cheese!" };
                    return w
                        ? new[] { "Dasher, you come here this instant!", "Dasher! I mean it!" }
                        : new[] { "DASHER! Come here right now!", "Dasher! I'm not kidding!" };
                case "family": return new[] { "Dasher, come on, I'm missing my show!", "Daaasher! " + (w ? "Mom" : "Dad") + " is making me find you!", "Dasher! Here, boy!" };
                case "neighbor": return new[] { "Here, Dasher! Your family is looking for you!", "Dasher! Not my petunias again!", "Yoo-hoo! Dasher!" };
                case "neighbor2": return new[] { "Dasher! Come here, boy!", "Has anyone seen Dasher?", "Dasher, buddy, the game's over!" };
                case "mail": return new[] { "Hey there, Dasher. I've got a biscuit with your name on it.", "Come here, buddy. I won't tell anyone.", "Dasher! Special delivery!" };
                default: return new[] { "Animal control. Easy now, pup.", "Here, doggy. Nobody's in trouble.", "Come on out, Dasher." };
            }
        }

        void UpdateChasers(float dt)
        {
            float crunchDamp = Eating > 0 ? 0.3f : 1;
            float late = GameMinute > 40 ? 0.3f : 0;
            foreach (var c in Chasers)
            {
                if (c.Van != null) Audio.Place(c.Van, Pos, World.VanSpot, 0.35f, 30);
                if (GrabbedBy != null) continue;   // everyone waits while Dasher wiggles
                c.HuffTimer -= dt; c.LineTimer -= dt; c.TreatTimer -= dt; c.RecoilTimer -= dt;
                if (c.Stunned > 0) { c.Stunned -= dt; continue; }
                float d = Vec.Dist(c.Pos, Pos);

                // Senses.
                bool sees = Hidden == null && d < 8;
                bool smells = (Skunked > 0 && d < 22) || (Stinky > 0 && d < 12) || (Wet > 0 && d < 10);
                if (Hidden != null && d < 1.2f && Rng.NextDouble() < 0.03 * dt) sees = true;
                if (sees || smells) { c.LastKnown = Pos; c.KnowsFor = Math.Max(c.KnowsFor, sees ? 6 : 3); }
                if (sees && Carrying != null)
                {
                    Snacks.Add(new Snack { Pos = Pos, Name = Carrying.Name });
                    Speech.Say("Spotted! Dasher drops " + Carrying.Name + ".");
                    Carrying = null;
                }
                c.KnowsFor -= dt;

                // Baiting: a chaser who has lost Dasher may set out a treat and wait beside it.
                if (c.Bait != null)
                {
                    c.GiveawayTimer -= dt;
                    if (c.GiveawayTimer <= 0)
                    {
                        c.GiveawayTimer = 3 + (float)Rng.NextDouble() * 2;
                        PlayAt(c.Kind == "family" ? "giggle" : "creak", c.Pos, 0.5f, 18);
                    }
                    c.BaitTime += dt;
                    if (c.Bait.Taken || c.BaitTime > 30) { c.Bait.Taken = true; c.Bait = null; }
                    else if (!(sees && d < 2.1f)) continue;   // wait quietly beside it
                }

                // Lunging.
                if (c.Lunge >= 0)
                {
                    c.Lunge -= dt;
                    if (c.Lunge < 0) ResolveLunge(c);
                    if (Phase != Phase.Playing || GrabbedBy != null) return;
                    continue;
                }

                bool knows = c.KnowsFor > 0;
                Vec target;
                if (knows) target = c.LastKnown;
                else
                {
                    c.WanderTimer -= dt;
                    if (c.WanderTimer <= 0 || Vec.Dist(c.Pos, c.Wander) < 1.5f)
                    {
                        c.WanderTimer = 12;
                        var p = World.Places[Rng.Next(World.Places.Length)];
                        var b = World.Area(p);
                        for (int tries = 0; tries < 10; tries++)
                        {
                            var w = new Vec(b.X0 + 2 + (float)Rng.NextDouble() * (b.Width - 4), b.Y0 + 2 + (float)Rng.NextDouble() * (b.Height - 4));
                            if (World.Blocker(w) == null && !World.InWater(w)) { c.Wander = w; break; }
                        }
                        // Sometimes set out a treat and wait instead.
                        if (c.Kind != "control" && Rng.NextDouble() < 0.25 && GameMinute > 8 && Chasers.Count(x => x.Bait != null) == 0)
                        {
                            var spot = c.Pos + new Vec(1.2f, 0);
                            if (World.Blocker(spot) == null)
                            {
                                var s = new Snack { Pos = spot, Name = "a treat", Bait = true, BaitBy = c };
                                Snacks.Add(s); c.Bait = s; c.GiveawayTimer = 1; c.BaitTime = 0;
                                continue;
                            }
                        }
                    }
                    target = c.Wander;
                }

                float speed = (c.Speed + late) * (knows ? 1 : 0.7f);
                if (Vec.Dist(c.Pos, target) > 0.8f)
                {
                    MoveChaser(c, target, speed * dt);
                    c.StepTimer -= dt;
                    if (c.StepTimer <= 0)
                    {
                        c.StepTimer = 1.4f / speed;
                        var v = Audio.Play("step", 0, 0, false, Bus.Fx, (c.Kind == "family" ? 1.1f : 0.92f) * Audio.RandomRate());
                        Audio.Place(v, Pos, c.Pos, 0.9f * crunchDamp, 28);
                        if ((c.Kind == "owner" || c.Kind == "control") && Rng.Next(3) == 0)
                        {
                            var l = Audio.Play("leash", 0); Audio.Place(l, Pos, c.Pos, 0.5f * crunchDamp, 20);
                        }
                    }
                }

                // Calling.
                if (c.LineTimer <= 0)
                {
                    c.LineTimer = 7 + (float)Rng.NextDouble() * 5;
                    var calls = CallsFor(c);
                    int i = Rng.Next(calls.Length);
                    SayLine(c, c.Voice, "call" + (c.Kind == "owner" ? (GameMinute < 20 ? "a" : GameMinute < 40 ? "b" : "c") : "") + i, calls[i], c.Pos);
                }

                // "Treat!" calls tempt Dasher toward the caller.
                if (c.TreatTimer <= 0 && !knows && d < 20 && Tempt == null && Hidden == null)
                {
                    c.TreatTimer = 60 + Rng.Next(40);
                    SayLine(c, c.Voice, "treat", "Treat!", c.Pos);
                    var cc = c;
                    StartTemptation("treat", () => cc.Pos, cc);
                }

                // Close: Dasher's playful huff, then the lunge.
                if (knows && Hidden == null)
                {
                    if (Skunked > 0 && SkunkedFor < 8)
                    {
                        if (d < 3 && c.RecoilTimer <= 0) { c.RecoilTimer = 6; SayLine(c, c.Voice, "ew", "Ew! Oh no. Not like that.", c.Pos); }
                        continue;
                    }
                    if (d < 5.5f && c.HuffTimer <= 0) { c.HuffTimer = 4; Audio.Play("huff", 0.7f); Ripple(Pos, "huff", 1.5f); }
                    if (d < 2.1f) { c.Lunge = Chaser.LungeWindup; Grunt(c, 0.9f, 10); }
                }
            }
        }

        void MoveChaser(Chaser c, Vec to, float step)
        {
            var dir = (to - c.Pos).Normal;
            var tries = new[] { dir, new Vec(dir.X, 0).Normal, new Vec(0, dir.Y).Normal, new Vec(-dir.Y, dir.X), new Vec(dir.Y, -dir.X) };
            foreach (var t in tries)
            {
                if (t.Length < 0.5f) continue;
                var next = c.Pos + t * step;
                if (World.Blocker(next) == null && !World.InWater(next)) { c.Pos = next; return; }
            }
        }

        void ResolveLunge(Chaser c)
        {
            float d = Vec.Dist(c.Pos, Pos);
            if (Bowing)
            {
                // A well-timed play bow: the chaser face-plants and Dasher rockets away.
                c.Dodged++; c.Stunned = 4; c.KnowsFor = 0;
                c.Pos = c.Pos + (Pos - c.Pos).Normal * Math.Min(d, 1.2f);
                Grunt(c, 0.9f); At(0.15f, () => PlayAt("thud", c.Pos, 1));
                At(0.5f, () => SayLine(c, c.Voice, "dasher", "DASHER!", c.Pos));
                Audio.Play("whoosh", 0.9f);
                BowAt = -99;
                Burst = 1.6f; BurstDir = (Pos - c.Pos).Normal;
                if (BurstDir.Length < 0.5f) BurstDir = new Vec(0, -1);
                Ripple(c.Pos, "thud", 4);
                return;
            }
            if (d < 2.7f)
            {
                Audio.Play("scuffle", 1);
                if (Collar)
                {
                    GrabbedBy = c; GrabLeft = 2.5f; _wiggles = 0; _lastWiggle = Keys.None;
                    Hidden = null; Pending = null; DropTemptation();
                    Speech.Say("Grabbed by the collar! Tap left and right quickly!");
                }
                else Lose(c);
                return;
            }
            c.Stunned = 1; // missed
            PlayAt("thud", c.Pos, 0.6f);
        }

        // ---------- snacks and temptations ----------

        void UpdateSnacks(float dt)
        {
            _snackTimer -= dt;
            if (_snackTimer <= 0) { _snackTimer = 40; if (Snacks.Count(s => !s.Taken && !s.Bad && !s.Bait) < 9) AddSnack(); }
            if (Pending != null && Pending.Taken) Pending = null;   // a treat picked up again by whoever set it out
            if (Pending != null || Carrying != null || Eating > 0) return;
            foreach (var s in Snacks)
            {
                if (s.Taken || Vec.Dist(s.Pos, Pos) > 1.3f) continue;
                if (s.Bad)
                {
                    if (Clock - s.WarnedAt > 6)
                    {
                        s.WarnedAt = Clock;
                        Audio.Play("warning", 0.6f);
                        Speech.Say("Leave it! " + Cap(s.Name) + (s.Name == "chocolate" ? " is" : " are") + " dangerous for dogs.");
                    }
                    continue;
                }
                Pending = s;
                Audio.Play("sniff", 0.5f);
                Speech.Say(Cap(s.Name) + ". 1 gulp, 2 savor, 3 grab and go.");
                break;
            }
        }

        // A temptation that's cut short (grabbed, or the squirrel chased off) must take its squirrel with it,
        // or the squirrel would sit there chattering for the rest of the game.
        void DropTemptation()
        {
            var squirrel = Tempt == null ? null : Tempt.Source as Animal;
            if (squirrel != null && squirrel.Gone <= 0) squirrel.Gone = 3;
            Tempt = null;
        }

        void StartTemptation(string kind, Func<Vec> where, object source)
        {
            Tempt = new Temptation { Kind = kind, Where = where, StartDist = Vec.Dist(where(), Pos), Left = 3.5f, Source = source };
            string dir = World.Direction(Pos, where());
            if (kind == "squirrel") Speech.Say("A squirrel, " + dir + "! Walk away to resist.");
            else if (kind == "stink") Speech.Say("Something smells amazing " + dir + ". Walk away to resist.");
            else Speech.Say("Treat? Dasher's ears perk up. Walk away to resist.");
        }

        void UpdateTemptation(float dt)
        {
            _temptTimer -= dt;
            if (Tempt == null && _temptTimer <= 0 && Hidden == null && GameMinute > 2)
            {
                _temptTimer = 50 + Rng.Next(30);
                var ang = Rng.NextDouble() * Math.PI * 2;
                var p = Pos + new Vec((float)Math.Cos(ang), (float)Math.Sin(ang)) * 6;
                if (World.Blocker(p) == null && !World.InWater(p))
                {
                    var sq = new Animal { Kind = "squirrel", Pos = p, Home = p, Gone = 0 };
                    Animals.Add(sq);
                    PlayAt("squirrel", p, 0.9f);
                    StartTemptation("squirrel", () => sq.Pos, sq);
                }
            }
            if (Tempt == null)
            {
                foreach (var s in World.StinkSpots)
                    if (Vec.Dist(s, Pos) < 2.5f && Stinky <= 0 && Skunked <= 0 && Clock - _lastStink > 20)
                    { _lastStink = Clock; var sp = s; StartTemptation("stink", () => sp, null); break; }
                return;
            }
            var t = Tempt;
            var at = t.Where();
            if (!t.Forced)
            {
                t.Left -= dt;
                if (Vec.Dist(at, Pos) >= t.StartDist + 2.5f || Hidden != null)
                {
                    Tempt = null;
                    Audio.Play("tick", 0.4f);
                    Speech.Say("Resisted. Good boy.");
                    if (t.Source is Animal) ((Animal)t.Source).Gone = 4;
                }
                else if (t.Left <= 0) { t.Forced = true; t.ForceLeft = t.Kind == "treat" ? 2 : 3; Speech.Say("Dasher's paws take him there!"); }
                return;
            }
            t.ForceLeft -= dt;
            Noise(Pos, 9, "paws");
            if (Vec.Dist(at, Pos) < 1.2f || t.ForceLeft <= 0)
            {
                Tempt = null;
                if (t.Kind == "squirrel")
                {
                    Audio.Play("bark", 0.9f); Audio.Play("bark", 0.8f, 0, false, Bus.Fx, 1.05f);
                    Noise(Pos, 25, "bark");
                    var sq = (Animal)t.Source; sq.Gone = 3;
                    Speech.Say("The squirrel escapes up a tree. Everyone heard the barking.");
                }
                else if (t.Kind == "stink")
                {
                    Stinky = 90;
                    Audio.Play("rustle", 0.8f, 0, false, Bus.Fx, 0.8f);
                    Speech.Say("Dasher rolls in something stinky. Chasers can smell him now.");
                }
            }
        }
        float _lastStink = -99;

        // ---------- winning and losing ----------

        void Win()
        {
            Phase = Phase.Won; EndAt = Clock;
            Hidden = null; Tempt = null; GrabbedBy = null;
            foreach (var c in Chasers) if (c.Van != null) c.Van.Stop(1);
            Stats.Wins++; Stats.Best = Math.Max(Stats.Best, GameMinutes); Stats.Save();
            var owner = Chasers.FirstOrDefault(c => c.Kind == "owner");
            var op = owner != null ? owner.Pos : World.FrontDoor;
            _script.Clear(); _scriptClock = 0;
            float t = 0.3f;
            Voice ring = null;
            At(t, () => { ring = PlayAt("phone", op, 0.9f, 60); Speech.Say("Dasher made it! The hour is up."); });
            At(t += 3.6f, () => { if (ring != null) ring.Stop(0.2f); SayLine(owner, OwnerVoice, "missed", "Hello? ... Yes. I know I missed it.", op); });
            At(t += 3.2f, () => { _walkHome = true; if (owner != null) owner.Pos = World.FrontDoor + new Vec(0, -1); });
            At(t += 4.5f, () => { _walkHome = false; Audio.Play("happy_bark", 1); Audio.Play("happy_bark", 0.8f, 0.1f, false, Bus.Fx, 1.1f); });
            At(t += 1.2f, () => { Audio.Play(OwnerIsWoman ? "sigh_f" : "sigh_m", 0.9f); });
            At(t += 1.6f, () => SayLine(owner, OwnerVoice, "comehere", "Oh, Dasher. Come here, you.", World.FrontDoor));
            if (Skunked > 0 || Stinky > 0) At(t += 2.6f, () => SayLine(owner, OwnerVoice, "groomerback", "... I'm calling the groomer back.", World.FrontDoor));
            At(t += 2.6f, () => { Ending = EndText(true); _endReady = true; Speech.Say(Ending); });
        }
        bool _walkHome; bool _endReady;
        public bool EndReady { get { return _endReady; } }

        void Lose(Chaser c)
        {
            Phase = Phase.Lost; EndAt = Clock;
            GrabbedBy = null; Hidden = null; Tempt = null;
            float lasted = GameMinute;
            bool best = lasted > Stats.Best;
            Stats.Best = Math.Max(Stats.Best, lasted); Stats.Save();
            _pant.Volume = 0; _panting2.Volume = 0; _growl.Volume = 0;
            foreach (var x in Chasers) if (x.Van != null) x.Van.Stop(1);
            _script.Clear(); _scriptClock = 0;
            string got;
            switch (c.Kind)
            {
                case "owner": got = "Gotcha! Oh, thank goodness."; break;
                case "family": got = "Gotcha! Can I go back inside now?"; break;
                case "neighbor": got = "Got... got him! Whew. I'm too old for this."; break;
                case "neighbor2": got = "Gotcha, buddy! Whew!"; break;
                case "mail": got = "Gotcha! Signed, sealed and delivered."; break;
                default: got = "Gotcha. Nice and easy, pup."; break;
            }
            float t = 0.1f;
            At(t, () => { Audio.Play("scuffle", 1); Audio.Play("scuffle", 0.8f, 0, false, Bus.Fx, 0.9f); });
            At(t += 0.5f, () => SayLine(c, c.Voice, "gotcha", got, c.Pos));
            At(t += 2.8f, () => SayLine(c, c.Voice, "timeto" + Appointment, "Time to go to the " + Appointment + "!", c.Pos));
            At(t += 2.2f, () => { Audio.Play("whine_long", 0.9f); _sad = true; });
            At(t += 3.2f, () => Audio.Play("car_door_close", 0.9f));
            At(t += 0.6f, () => Audio.Play("engine", 0.8f));
            At(t += 2.4f, () => { Ending = EndText(false, lasted, best); _endReady = true; Speech.Say(Ending); });
        }
        bool _sad; public bool Sad { get { return _sad; } }
        public bool WalkingHome { get { return _walkHome; } }

        void UpdateEnding(float dt)
        {
            if (_walkHome)
            {
                var to = World.FrontDoor + new Vec(0, -2.5f);
                if (Vec.Dist(Pos, to) > 0.5f)
                {
                    var dir = (to - Pos).Normal;
                    var next = Pos + dir * (4 * dt);
                    if (World.Blocker(next) == null) Pos = next; else Pos = Pos + new Vec(dir.X, 0) * (4 * dt);
                    _stepTimer -= dt;
                    if (_stepTimer <= 0)
                    {
                        _stepTimer = 0.3f;
                        Audio.Play("paw", 0.45f, 0, false, Bus.Fx, Audio.RandomRate());
                        if (Collar) Audio.Play("tags", 0.3f);
                    }
                }
            }
            foreach (var v in new[] { _pant, _panting2, _growl }) v.Volume = 0;
        }

        string EndText(bool won, float lasted = 60, bool best = false)
        {
            string s;
            if (won) s = "Dasher stayed free for the whole hour and missed the " + Appointment + ". Wins: " + Stats.Wins + ".";
            else
            {
                int m = (int)Math.Floor(lasted);
                s = "Dasher lasted " + (m < 1 ? "less than a minute" : Plural(m, "minute", "minutes")) + "." + (best ? " That's a new best!" : "");
            }
            var dodgers = Chasers.Where(c => c.Dodged > 0).ToList();
            foreach (var c in dodgers) s += " You made " + c.Name + " miss " + Plural(c.Dodged, "time", "times") + ".";
            s += " Press Enter to play again, or Escape to quit.";
            return s;
        }
    }
}
