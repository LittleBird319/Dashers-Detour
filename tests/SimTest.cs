// Dasher's Detour - silent tests: plays games with scripted keys and checks what happens.
//   tests.exe   (run from the build folder, so the sounds are found)

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace DashersDetour
{
    static class SimTest
    {
        static int _fail;
        static readonly List<string> Said = new List<string>();

        static void Check(bool ok, string what) { Console.WriteLine((ok ? "pass  " : "FAIL  ") + what); if (!ok) _fail++; }

        static Game NewGame()
        {
            Said.Clear();
            var g = new Game(new Stats());
            g.Stats.NoSave = true;
            return g;
        }

        static void Run(Game g, float seconds, Action<Game, float> each = null)
        {
            for (float t = 0; t < seconds; t += 1 / 60f)
            {
                if (each != null) each(g, t);
                g.Update(1 / 60f);
            }
        }

        static void GrabbedSquirrelGoes()
        {
            var g = NewGame(); g.SkipOpening(); Run(g, 3);
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var sq = new Animal { Kind = "squirrel", Pos = g.Pos + new Vec(3, 0) }; g.Animals.Add(sq);
            g.Tempt = new Temptation { Kind = "squirrel", Where = () => sq.Pos, Source = sq, Left = 3 };
            g.GetType().GetMethod("DropTemptation", flags).Invoke(g, null);
            Run(g, 5);
            Check(!g.Animals.Contains(sq), "a squirrel from a cut-off temptation leaves");
        }

                [STAThread]
        static int Main()
        {
            Speech.Muted = true;
            Speech.Shown = s => Said.Add(s);
            Audio.Start(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sounds"));
            Audio.Master = 0;
            try
            {
                Plurals();
                OpeningAndHeadStart();
                IdleGetsCaught();
                BowDodges();
                LateBowDodges();
                CollarWiggle();
                StatusKeys();
                PauseFreezes();
                HelpPauses();
                HelpArrows();
                SnackChoices();
                LeaveIt();
                Hiding();
                RunningForAnHourWins();
                GrabbedSquirrelGoes();
            }
            catch (Exception e) { Console.WriteLine("FAIL  crashed: " + e); _fail++; }
            Audio.Shutdown();
            Console.WriteLine(_fail == 0 ? "All tests passed." : _fail + " failed.");
            return _fail == 0 ? 0 : 1;
        }

        static void Plurals()
        {
            Check(Game.Plural(1, "minute", "minutes") == "1 minute", "one minute is singular");
            Check(Game.Plural(2, "minute", "minutes") == "2 minutes", "two minutes is plural");
        }

        static void OpeningAndHeadStart()
        {
            var g = NewGame();
            Check(g.Phase == Phase.Opening, "starts with the opening");
            Run(g, 8);
            Check(g.Phase == Phase.Playing, "Dasher bolts after the opening");
            Check(g.Chasers.Count == 1 && g.Chasers[0].Kind == "owner", "the owner chases first");
            Check(Vec.Dist(g.Pos, g.Chasers[0].Pos) > 5, "Dasher gets a head start");
        }

        static void IdleGetsCaught()
        {
            var g = NewGame();
            g.SkipOpening();
            Run(g, 60, (x, t) => x.Held.Clear());
            Check(g.Phase == Phase.Lost || g.GrabbedBy != null, "standing still, Dasher is caught within a minute");
            Console.WriteLine("      phase " + g.Phase + ", grabbed " + (g.GrabbedBy != null) + ", grab left " + g.GrabLeft + ", paused " + g.Paused + ", flopped " + g.Flopped);
            Run(g, 20);
            Console.WriteLine("      phase " + g.Phase + ", grabbed " + (g.GrabbedBy != null) + ", grab left " + g.GrabLeft + ", end ready " + g.EndReady);
            Check(g.Phase == Phase.Lost, "without wiggling, a grab ends the game");
            Check(g.EndReady && g.Ending.Contains("Dasher lasted"), "the end screen says how long he lasted: " + g.Ending);
        }

        static void LateBowDodges()
        {
            var g = NewGame();
            g.SkipOpening();
            bool bowed = false; float lateBy = 0;
            Run(g, 40, (x, t) =>
            {
                if (x.Chasers.Count == 0) return;
                var c = x.Chasers[0];
                if (!bowed && c.Lunge >= 0 && c.Lunge < 0.1f) { lateBy = Chaser.LungeWindup - c.Lunge; x.KeyDown(Keys.Space, false); bowed = true; }
            });
            Check(bowed && lateBy > 0.75f, "a lunge came, and Space was pressed " + lateBy.ToString("0.00") + " s after the grunt");
            Check(g.Chasers[0].Dodged >= 1, "a play bow that late still makes the owner miss");
        }

        static void BowDodges()
        {
            var g = NewGame();
            g.SkipOpening();
            bool bowed = false;
            Run(g, 40, (x, t) =>
            {
                if (x.Chasers.Count == 0) return;
                var c = x.Chasers[0];
                if (!bowed && c.Lunge >= 0 && c.Lunge < 0.3f) { x.KeyDown(Keys.Space, false); bowed = true; }
            });
            Check(bowed, "a lunge came");
            Check(g.Chasers[0].Dodged >= 1, "a well-timed play bow makes the owner miss");
        }

        static void CollarWiggle()
        {
            var g = NewGame();
            g.SkipOpening();
            Run(g, 60, (x, t) =>
            {
                if (x.GrabbedBy != null) { var k = ((int)(t * 30)) % 2 == 0 ? Keys.Left : Keys.Right; x.KeyDown(k, false); }
            });
            Check(!g.Collar, "tapping left and right slips the collar");
        }

        static void StatusKeys()
        {
            var g = NewGame();
            g.SkipOpening();
            Run(g, 12 * 23 + 1, (x, t) => { x.Pos = new Vec(10, 40); foreach (var c in x.Chasers) c.Stunned = 1; });
            Said.Clear();
            g.KeyDown(Keys.T, false); g.KeyDown(Keys.R, false); g.KeyDown(Keys.E, false); g.KeyDown(Keys.W, false);
            Check(Said.Contains("Dasher has been free for 23 minutes"), "T: " + Said.ElementAtOrDefault(0));
            Check(Said.Contains("37 minutes to go"), "R: " + Said.ElementAtOrDefault(1));
            Check(Said.Any(s => s.StartsWith("Energy ")), "E: " + Said.ElementAtOrDefault(2));
            Check(Said.Any(s => s.StartsWith("You're at the park")), "W: " + Said.ElementAtOrDefault(3));
        }

        static void HelpArrows()
        {
            var g = NewGame();
            g.SkipOpening();
            Run(g, 2);
            var start = g.Pos;
            g.ShowHelp();
            Said.Clear();
            g.HelpKey(Keys.Down); g.HelpKey(Keys.Down);
            Check(Said.Count == 2 && Said[0] == Game.HelpLines[0] && Said[1] == Game.HelpLines[1], "down arrow reads the keys in order: " + Said.LastOrDefault());
            g.HelpKey(Keys.Up);
            Check(Said.Last() == Game.HelpLines[0], "up arrow goes back");
            g.HelpKey(Keys.Up);
            Check(Said.Last() == Game.HelpLines[0], "up at the top stays on the first key");
            g.HelpKey(Keys.End);
            Check(Said.Last() == Game.HelpLines[Game.HelpLines.Length - 1], "End reads the last key");
            g.HelpKey(Keys.Down);
            Check(Said.Last() == Game.HelpLines[Game.HelpLines.Length - 1], "down at the bottom stays on the last key");
            Run(g, 3);
            Check(Vec.Dist(start, g.Pos) < 0.01f, "Dasher doesn't move while the arrows read the keys");
            Check(g.HelpKey(Keys.Escape) && !g.HelpOpen && g.Paused, "Escape closes the list and the game stays paused");
            Check(!g.HelpKey(Keys.Down), "after Escape the arrows are Dasher's again");
            g.ShowHelp();
            g.KeyDown(Keys.P, false);
            Check(!g.HelpOpen, "P closes the list and resumes");
        }

        static void HelpPauses()
        {
            var g = NewGame();
            g.SkipOpening();
            Run(g, 2);
            float before = g.Time;
            Said.Clear();
            g.ShowHelp();
            Run(g, 5);
            Check(g.Paused && g.Time == before, "F1 pauses the game");
            Check(Said.Count > 0 && Said[0].StartsWith("Game paused. Arrow keys: move.") && Said[0].EndsWith("Press P to keep playing."), "F1 says: " + Said.ElementAtOrDefault(0)?.Substring(0, 40) + "...");
            Said.Clear();
            g.ShowHelp();
            Check(g.Paused && Said[0].StartsWith("Arrow keys: move."), "F1 again keeps it paused and doesn't repeat Game paused");
            g.KeyDown(Keys.P, false);
            Run(g, 4);
            Check(!g.Paused && g.Time > before, "P resumes after F1");
        }

        static void PauseFreezes()
        {
            var g = NewGame();
            g.SkipOpening();
            Run(g, 2);
            float before = g.Time; var cp = g.Chasers[0].Pos;
            g.KeyDown(Keys.P, false);
            Run(g, 10);
            Check(g.Time == before && Vec.Dist(cp, g.Chasers[0].Pos) < 0.01f, "pause freezes the clock and chasers");
            g.KeyDown(Keys.P, false);
            Run(g, 2);
            Check(g.Time == before, "nothing moves during the 3, 2, 1");
            Run(g, 2);
            Check(g.Time > before, "the game resumes after the countdown");
        }

        static void SnackChoices()
        {
            var g = NewGame();
            g.SkipOpening();
            foreach (var c in g.Chasers) c.Stunned = 99;
            var s = new Snack { Pos = new Vec(20, 50), Name = "some blueberries" };
            g.Snacks.Add(s);
            g.Pos = s.Pos; g.Energy = 40;
            Run(g, 0.2f, (x, t) => { foreach (var c in x.Chasers) c.Stunned = 99; });
            Check(g.Pending == s, "reaching a snack offers the choices");
            g.KeyDown(Keys.D2, false);
            Check(g.Energy >= 69 && g.Eating > 0, "savoring gives the full boost and keeps him there");
        }

        static void LeaveIt()
        {
            var g = NewGame();
            g.SkipOpening();
            var s = new Snack { Pos = new Vec(20, 50), Name = "grapes", Bad = true };
            g.Snacks.Add(s);
            g.Pos = s.Pos; Said.Clear();
            Run(g, 0.2f, (x, t) => { foreach (var c in x.Chasers) c.Stunned = 99; });
            Check(g.Pending == null && Said.Any(x => x.StartsWith("Leave it! Grapes are dangerous")), "grapes get a Leave it warning");
        }

        static void Hiding()
        {
            var g = NewGame();
            g.SkipOpening();
            g.Pos = new Vec(10.5f, 36.5f);
            g.KeyDown(Keys.H, false);
            Check(g.Hidden != null && g.Hidden.Name == "a bush", "H hides in a nearby bush");
        }

        static void RunningForAnHourWins()
        {
            var g = NewGame();
            g.SkipOpening();
            // Keep the chasers away so the clock can run out.
            Run(g, 12 * 60 + 2, (x, t) => { foreach (var c in x.Chasers) { c.Stunned = 1; c.Pos = new Vec(90, 2); } x.Energy = 100; });
            Check(g.Phase == Phase.Won, "staying free for an hour wins");
            Run(g, 30);
            Check(g.EndReady && g.Ending.Contains("whole hour"), "the win screen: " + g.Ending);
        }
    }
}
