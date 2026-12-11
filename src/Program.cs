// Dasher's Detour - the window: drawing the neighborhood, reading keys, and the saved best time and settings.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DashersDetour
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            string sounds = Path.Combine(dir, "sounds");
            if (!Directory.Exists(sounds)) sounds = Path.Combine(dir, "..", "sounds");
            Speech.Muted = Audio.Debug;
            try { Audio.Start(sounds); }
            catch (Exception e) { MessageBox.Show("Dasher's Detour couldn't open the sound device: " + e.Message, "Dasher's Detour"); return; }
            try { Application.Run(new GameForm()); }
            finally { Audio.Shutdown(); }
        }
    }

    // The best time, number of wins, and settings, kept between games.
    class Stats
    {
        public float Best; public int Wins;
        public float Master = 0.9f, Ambience = 0.5f, Zoom = 1; public bool Contrast;
        public bool NoSave;   // for the tests
        static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dasher's Detour", "stats.txt"); } }

        public static Stats Load()
        {
            var s = new Stats();
            try
            {
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var kv = line.Split(new[] { '=' }, 2);
                    if (kv.Length < 2) continue;
                    var v = kv[1].Trim(); var ci = CultureInfo.InvariantCulture;
                    switch (kv[0].Trim())
                    {
                        case "Best": s.Best = float.Parse(v, ci); break;
                        case "Wins": s.Wins = int.Parse(v, ci); break;
                        case "Master": s.Master = float.Parse(v, ci); break;
                        case "Ambience": s.Ambience = float.Parse(v, ci); break;
                        case "Zoom": s.Zoom = float.Parse(v, ci); break;
                        case "Contrast": s.Contrast = v == "1"; break;
                    }
                }
            }
            catch (Exception) { }
            return s;
        }

        public void Save()
        {
            if (NoSave) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var ci = CultureInfo.InvariantCulture;
                File.WriteAllLines(FilePath, new[]
                {
                    "Best=" + Best.ToString(ci), "Wins=" + Wins.ToString(ci), "Master=" + Master.ToString(ci),
                    "Ambience=" + Ambience.ToString(ci), "Zoom=" + Zoom.ToString(ci), "Contrast=" + (Contrast ? "1" : "0"),
                });
            }
            catch (Exception) { }
        }
    }

    class GameForm : Form
    {
        Game _game;
        readonly Stats _stats = Stats.Load();
        readonly Timer _timer = new Timer { Interval = 15 };
        readonly Stopwatch _watch = Stopwatch.StartNew();
        double _last;
        readonly Label _status = new Label { Dock = DockStyle.Bottom, Height = 1, AccessibleName = "Status" };
        string _capWho = "", _capText = "", _lastStatus = "";
        float _capAt = -99, _statusAt = -99;
        bool _quitAsked;

        public GameForm()
        {
            Text = "Dasher's Detour";
            AccessibleName = "Dasher's Detour";
            AccessibleDescription = "An audio game. Press F1 for keys.";
            ClientSize = new Size(1100, 760);
            WindowState = FormWindowState.Maximized;
            MinimumSize = new Size(640, 480);
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = Color.FromArgb(120, 200, 110);
            Controls.Add(_status);
            Speech.Attach(_status);
            Speech.Shown = t => { _lastStatus = t; _statusAt = Now; };
            Audio.Master = _stats.Master; Audio.AmbienceVolume = _stats.Ambience;
            _timer.Tick += (s, e) => Tick();
            Deactivate += (s, e) => { if (_game != null && !Audio.Debug) _game.AutoPause(); };
            Shown += (s, e) => { NewGame(); _timer.Start(); if (!Audio.Debug) LookForUpdate(); };
        }

        float Now { get { return (float)_watch.Elapsed.TotalSeconds; } }

        void NewGame()
        {
            if (_game != null) _game.StopSounds();
            _game = new Game(_stats);
            _game.Caption = (who, text) => { _capWho = who; _capText = text; _capAt = Now; };
            _quitAsked = false;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

        void Tick()
        {
            double t = _watch.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.05, t - _last);
            _last = t;
            if (_game != null)
            {
                // Shift is read straight from the keyboard each frame: a Shift press doesn't always arrive
                // as a key message (screen readers and Windows treat it as a modifier).
                bool shift = ActiveForm == this && (GetAsyncKeyState(0x10) & 0x8000) != 0;   // 0x10: either Shift
                if (shift) _game.Held.Add(Keys.ShiftKey); else _game.Held.Remove(Keys.ShiftKey);
                _game.Update(dt);
            }
            Invalidate();
        }

        // ---------- keys ----------

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
            if (msg.Msg == WM_KEYDOWN || msg.Msg == WM_SYSKEYDOWN)
            {
                var k = keyData & Keys.KeyCode;
                if (k == Keys.F4 && (keyData & Keys.Alt) != 0) return base.ProcessCmdKey(ref msg, keyData);
                if (HandleKey(k, (keyData & Keys.Shift) != 0)) return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (_game != null) { _game.Held.Remove(e.KeyCode); if (e.KeyCode == Keys.ShiftKey) _game.Held.Remove(Keys.ShiftKey); }
            base.OnKeyUp(e);
        }

        bool HandleKey(Keys k, bool shift)
        {
            if (_game == null) return false;
            if (k == Keys.ShiftKey || k == Keys.LShiftKey || k == Keys.RShiftKey) { _game.Held.Add(Keys.ShiftKey); return true; }
            if (_game.HelpKey(k)) return true;   // the F1 key list, read with the arrows
            bool repeat = _game.Held.Contains(k);
            _game.Held.Add(k);

            switch (k)
            {
                case Keys.F1:
                    _game.ShowHelp(); _quitAsked = false;
                    return true;
                case Keys.F2: case Keys.F3:
                    _stats.Ambience = Clamp(_stats.Ambience + (k == Keys.F3 ? 0.1f : -0.1f)); Audio.AmbienceVolume = _stats.Ambience; _stats.Save();
                    Speech.Say("Background " + (int)Math.Round(_stats.Ambience * 100)); return true;
                case Keys.F4: case Keys.F5:
                    _stats.Master = Clamp(_stats.Master + (k == Keys.F5 ? 0.1f : -0.1f)); Audio.Master = _stats.Master; _stats.Save();
                    Speech.Say("Volume " + (int)Math.Round(_stats.Master * 100)); return true;
                case Keys.F6:
                    _stats.Contrast = !_stats.Contrast; _stats.Save();
                    Speech.Say("High contrast " + (_stats.Contrast ? "on" : "off")); return true;
                case Keys.F7: case Keys.F8:
                    _stats.Zoom = Math.Max(0.6f, Math.Min(1.8f, _stats.Zoom + (k == Keys.F8 ? 0.2f : -0.2f))); _stats.Save();
                    Speech.Say("Zoom " + (int)Math.Round(_stats.Zoom * 100) + " percent"); return true;
                case Keys.F9:
                    InstallUpdate(); return true;
                case Keys.F10:
                    OpenHelpPage(); return true;
                case Keys.Escape:
                    if (_game.Phase == Phase.Won || _game.Phase == Phase.Lost || _quitAsked) { Close(); return true; }
                    if (!_game.Paused) _game.TogglePause();
                    _quitAsked = true;
                    Speech.Say("Press Escape again to quit, or P to keep playing.");
                    return true;
                case Keys.Enter:
                    if ((_game.Phase == Phase.Won || _game.Phase == Phase.Lost) && _game.EndReady) { NewGame(); return true; }
                    break;
            }
            if (k == Keys.P) _quitAsked = false;
            if (repeat && k != Keys.Left && k != Keys.Right && k != Keys.Up && k != Keys.Down) return true; // no auto-repeat for actions
            _game.KeyDown(k, shift);
            return true;
        }

        static float Clamp(float v) { return (float)Math.Round(Math.Max(0, Math.Min(1, v)), 2); }

        // F10: the help page (headings to move between) in the web browser. A game in progress waits, as with F1.
        void OpenHelpPage()
        {
            string page = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Help.html");
            if (!System.IO.File.Exists(page)) { Speech.Say("The help page could not be found."); return; }
            try
            {
                _game.AutoPause();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(new Uri(page).AbsoluteUri) { UseShellExecute = true });
                Speech.Say("The help page is open in your web browser." + (_game.Paused ? " The game is paused. Press P to keep playing." : ""));
            }
            catch (Exception) { Speech.Say("The help page could not be opened."); }
        }

        // ---------- updates ----------

        UpdateInfo _offered;

        // When the game opens: just mention a new version. F9 installs it.
        async void LookForUpdate()
        {
            try
            {
                var info = await Updater.Check();
                if (info != null && Updater.IsNewer(info.Version, Updater.Version))
                {
                    _offered = info;
                    Speech.Say("Version " + info.Version + " of Dasher's Detour is out. Press F9 to install it.");
                }
            }
            catch (Exception) { }
        }

        async void InstallUpdate()
        {
            if (_game != null && !_game.Paused && _game.Phase != Phase.Won && _game.Phase != Phase.Lost) _game.TogglePause();
            try
            {
                var info = _offered ?? await Updater.Check();
                if (info == null || !Updater.IsNewer(info.Version, Updater.Version))
                {
                    MessageBox.Show(this, "You have the newest version, " + Updater.Version + ".", "Dasher's Detour");
                    return;
                }
                if (MessageBox.Show(this, "Install Dasher's Detour " + info.Version + " now? The game will close and open again when it's done. Your best time and settings are kept.",
                        "Dasher's Detour", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Speech.Say("Downloading the update.");
                await Updater.Install(info);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "The update didn't work: " + ex.Message, "Dasher's Detour");
            }
        }

        // ---------- drawing ----------

        bool HC { get { return _stats.Contrast; } }
        float _scale; PointF _origin;

        PointF S(Vec v) { return new PointF(_origin.X + v.X * _scale, _origin.Y + v.Y * _scale); }
        RectangleF S(Box b) { var p = S(new Vec(b.X0, b.Y0)); return new RectangleF(p.X, p.Y, b.Width * _scale, b.Height * _scale); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if (_game == null) return;
            var game = _game;
            int hudH = 92, capH = 70;
            var view = new Rectangle(0, hudH, ClientSize.Width, ClientSize.Height - hudH - capH);
            _scale = 22 * _stats.Zoom;
            _origin = new PointF(view.X + view.Width / 2f - game.Pos.X * _scale, view.Y + view.Height / 2f - game.Pos.Y * _scale);

            g.Clear(HC ? Color.Black : Color.FromArgb(70, 120, 60));
            g.SetClip(view);
            DrawWorld(g, game);
            g.ResetClip();
            DrawHud(g, game, hudH);
            DrawCaption(g, capH);
            if (game.Paused) Banner(g, view, game.ResumeCount >= 0 ? "Resuming in " + Math.Max(1, (int)Math.Ceiling(game.ResumeCount)) : "Paused");
            else if (game.Phase == Phase.Opening) Banner(g, view, "Who wants to go for a ride?   (Space to skip)");
            if ((game.Phase == Phase.Won || game.Phase == Phase.Lost) && game.EndReady) EndPanel(g, view, game);
        }

        Pen Outline(float w = 3) { return new Pen(HC ? Color.White : Color.FromArgb(40, 30, 30), w) { LineJoin = LineJoin.Round }; }
        Brush Fill(Color normal, Color contrast) { return new SolidBrush(HC ? contrast : normal); }

        void DrawWorld(Graphics g, Game game)
        {
            using (var o = Outline())
            {
                var colors = new Dictionary<Place, Color>
                {
                    { Place.Pond, Color.FromArgb(140, 205, 120) }, { Place.MainStreet, Color.FromArgb(222, 214, 196) },
                    { Place.Barbecue, Color.FromArgb(196, 228, 150) }, { Place.Park, Color.FromArgb(118, 196, 104) },
                    { Place.HomeStreet, Color.FromArgb(166, 214, 140) },
                };
                foreach (var p in World.Places)
                {
                    var r = S(World.Area(p));
                    using (var b = Fill(colors[p], Color.FromArgb(20, 20, 20))) g.FillRectangle(b, r);
                    g.DrawRectangle(o, r.X, r.Y, r.Width, r.Height);
                    using (var f = new Font("Segoe UI", 14 * _stats.Zoom, FontStyle.Bold))
                    using (var tb = new SolidBrush(HC ? Color.Yellow : Color.FromArgb(150, 40, 40, 40)))
                        g.DrawString(World.Title(p), f, tb, r.X + 8, r.Y + 6);
                }
                // Roads.
                using (var road = Fill(Color.FromArgb(105, 105, 110), Color.FromArgb(60, 60, 60))) g.FillRectangle(road, S(World.Road));
                using (var dash = new Pen(HC ? Color.Yellow : Color.FromArgb(240, 220, 90), 3) { DashPattern = new[] { 3f, 3f } })
                {
                    var a = S(new Vec(World.Road.X0, 15)); var b = S(new Vec(World.Road.X1, 15));
                    g.DrawLine(dash, a, b);
                }
                // Pond.
                var pc = S(World.PondCenter);
                var pond = new RectangleF(pc.X - World.PondRX * _scale, pc.Y - World.PondRY * _scale, World.PondRX * 2 * _scale, World.PondRY * 2 * _scale);
                using (var w = Fill(Color.FromArgb(90, 160, 230), Color.FromArgb(0, 60, 160))) g.FillEllipse(w, pond);
                g.DrawEllipse(o, pond);
                // Sprinklers and stink spots.
                foreach (var s in World.Sprinklers) Dot(g, s, 0.6f, Color.FromArgb(160, 220, 255), Color.Cyan);
                foreach (var s in World.StinkSpots) Dot(g, s, 0.8f, Color.FromArgb(130, 110, 60), Color.Olive);
                // Obstacles.
                foreach (var ob in World.Obstacles)
                {
                    var r = S(ob.Box);
                    Color c;
                    switch (ob.Kind)
                    {
                        case "house": c = Color.FromArgb(238, 170, 120); break;
                        case "shop": c = Color.FromArgb(250, 210, 100); break;
                        case "car": c = Color.FromArgb(230, 80, 70); break;
                        case "grill": c = Color.FromArgb(80, 80, 80); break;
                        case "fence": c = Color.FromArgb(190, 140, 90); break;
                        case "shed": c = Color.FromArgb(150, 110, 90); break;
                        default: c = Color.FromArgb(50, 130, 60); break;
                    }
                    using (var b = Fill(c, Color.FromArgb(40, 40, 40)))
                    {
                        if (ob.Kind == "tree") g.FillEllipse(b, r); else FillRound(g, b, r, 6);
                    }
                    if (ob.Kind == "tree") g.DrawEllipse(o, r); else DrawRound(g, o, r, 6);
                    if (ob.Kind == "house" || ob.Kind == "shop")
                        using (var f = new Font("Segoe UI", 9 * _stats.Zoom, FontStyle.Bold))
                        using (var tb = new SolidBrush(HC ? Color.White : Color.FromArgb(60, 40, 30)))
                            g.DrawString(Title(ob.Name), f, tb, r, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
                }
                // Hiding spots.
                foreach (var h in World.HidingSpots)
                {
                    if (h.Chair) { Dot(g, h.Pos, 0.9f, Color.FromArgb(140, 90, 60), Color.Magenta); continue; }
                    var p = S(h.Pos);
                    using (var b = Fill(Color.FromArgb(50, 140, 55), Color.FromArgb(0, 120, 0)))
                        for (int i = 0; i < 3; i++)
                        {
                            float rr = 1.1f * _scale;
                            var rc = new RectangleF(p.X - rr + (i - 1) * rr * 0.7f, p.Y - rr + (i == 1 ? -rr * 0.3f : 0), rr * 2, rr * 2);
                            g.FillEllipse(b, rc); g.DrawEllipse(o, rc);
                        }
                }
            }

            // Snacks.
            foreach (var s in game.Snacks.Where(x => !x.Taken))
            {
                Color c = s.Bad ? Color.FromArgb(120, 60, 150) : s.Bait ? Color.FromArgb(200, 140, 70) : SnackColor(s.Name);
                Dot(g, s.Pos, 0.45f, c, s.Bad ? Color.Magenta : Color.Yellow);
                if (s.Bad) using (var p = new Pen(HC ? Color.Red : Color.FromArgb(210, 30, 30), 3)) { var q = S(s.Pos); float r = 0.75f * _scale; g.DrawEllipse(p, q.X - r, q.Y - r, 2 * r, 2 * r); g.DrawLine(p, q.X - r * 0.7f, q.Y - r * 0.7f, q.X + r * 0.7f, q.Y + r * 0.7f); }
            }

            // Ripples where sounds come from.
            foreach (var r in game.Ripples)
            {
                var p = S(r.Pos);
                float rad = (0.5f + r.Age * r.Size) * _scale;
                int alpha = (int)(200 * (1 - r.Age / 1.2f));
                Color c = r.Kind == "voice" ? Color.FromArgb(alpha, 255, 255, 255) : r.Kind == "huff" ? Color.FromArgb(alpha, 255, 200, 0)
                        : r.Kind == "showdown" || r.Kind == "bark" ? Color.FromArgb(alpha, 255, 90, 60) : Color.FromArgb(alpha, 200, 230, 255);
                if (HC) c = Color.FromArgb(alpha, Color.Yellow);
                using (var pen = new Pen(c, 3)) g.DrawEllipse(pen, p.X - rad, p.Y - rad, rad * 2, rad * 2);
            }

            // Animals.
            foreach (var a in game.Animals.Where(x => x.Gone <= 0))
            {
                switch (a.Kind)
                {
                    case "beagle": Critter(g, a.Pos, 0.8f, Color.FromArgb(240, 240, 235), Color.FromArgb(170, 110, 60), "Beagle"); break;
                    case "yappy": Critter(g, a.Pos, 0.55f, Color.White, Color.FromArgb(220, 200, 180), "Yappy dog"); break;
                    case "snooty": Critter(g, a.Pos, 0.6f, Color.FromArgb(170, 170, 180), Color.FromArgb(120, 120, 130), "Snooty cat"); break;
                    case "grumpy": Critter(g, a.Pos, 0.65f, Color.FromArgb(230, 140, 50), Color.FromArgb(180, 90, 30), "Grumpy cat"); break;
                    case "porch": Critter(g, a.Pos, 1.1f, Color.FromArgb(140, 100, 70), Color.FromArgb(100, 70, 50), "Porch dog"); break;
                    case "skunk": Critter(g, a.Pos, 0.6f, Color.FromArgb(30, 30, 30), Color.White, "Skunk"); break;
                    default: Critter(g, a.Pos, 0.4f, Color.FromArgb(150, 100, 60), Color.FromArgb(200, 150, 100), "Squirrel"); break;
                }
            }

            // Chasers.
            foreach (var c in game.Chasers)
            {
                var p = S(c.Pos);
                float r = 0.9f * _scale;
                Color col = ChaserColor(c.Kind);
                using (var b = new SolidBrush(HC ? Color.White : col))
                using (var o = Outline())
                {
                    if (c.Stunned > 0 && c.Dodged > 0 && c.Stunned > 2)
                    {
                        // Face-planted: flat on the ground.
                        var rc = new RectangleF(p.X - r * 1.4f, p.Y - r * 0.5f, r * 2.8f, r);
                        g.FillEllipse(b, rc); g.DrawEllipse(o, rc);
                    }
                    else
                    {
                        float bob = c.Lunge >= 0 ? r * 0.3f : (float)Math.Abs(Math.Sin(game.Clock * 8 + c.Pos.X)) * r * 0.15f;
                        var rc = new RectangleF(p.X - r, p.Y - r - bob, r * 2, r * 2);
                        g.FillEllipse(b, rc); g.DrawEllipse(o, rc);
                        using (var hb = new SolidBrush(HC ? Color.Black : Color.FromArgb(255, 220, 180)))
                        { var hr = new RectangleF(p.X - r * 0.5f, p.Y - r * 1.5f - bob, r, r); g.FillEllipse(hb, hr); g.DrawEllipse(o, hr); }
                    }
                }
                NameTag(g, Title(c.Name), p.X, p.Y + r + 2, HC ? Color.Yellow : Color.White);
            }

            DrawDasher(g, game);
        }

        void DrawDasher(Graphics g, Game game)
        {
            var p = S(game.Pos);
            float r = 0.8f * _scale;
            float bounce = game.Moving ? (float)Math.Abs(Math.Sin(game.Clock * (game.Running ? 18 : 11))) * r * 0.35f : 0;
            float squash = game.Bowing ? 0.6f : game.Flopped > 0 || game.Sad ? 0.55f : 1;
            if (game.Hidden != null && !game.Bowing)
            {
                // Just a nose and eyes peeking out.
                using (var b = new SolidBrush(HC ? Color.White : Color.FromArgb(60, 40, 30))) g.FillEllipse(b, p.X - 4, p.Y - 2, 8, 6);
                NameTag(g, "Dasher (hiding)", p.X, p.Y + r, HC ? Color.Yellow : Color.White);
                return;
            }
            Color fur = game.Skunked > 0 ? Color.FromArgb(150, 160, 90) : game.Stinky > 0 ? Color.FromArgb(160, 130, 80) : Color.FromArgb(205, 150, 90);
            using (var o = Outline())
            using (var b = new SolidBrush(HC ? Color.Orange : fur))
            using (var dark = new SolidBrush(HC ? Color.White : Color.FromArgb(130, 80, 45)))
            {
                float face = game.Facing < 0 ? -1 : 1;
                // Tail: wags hard when he wins.
                float wag = (float)Math.Sin(game.Clock * (game.Phase == Phase.Won ? 25 : 6)) * (game.Phase == Phase.Won ? 0.9f : 0.3f);
                var tailBase = new PointF(p.X - face * r * 1.1f, p.Y - bounce);
                var tailTip = new PointF(tailBase.X - face * r * 0.9f, tailBase.Y - r * 0.6f + wag * r);
                using (var tp = new Pen(HC ? Color.Orange : fur, r * 0.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(tp, tailBase, tailTip);
                // Body.
                var body = new RectangleF(p.X - r * 1.3f, p.Y - r * 0.7f * squash - bounce, r * 2.6f, r * 1.4f * squash);
                g.FillEllipse(b, body); g.DrawEllipse(o, body);
                // Head, lower when play bowing.
                float hy = p.Y - r * 0.9f - bounce + (game.Bowing ? r * 0.6f : 0);
                var head = new RectangleF(p.X + face * r * 0.9f - r * 0.75f, hy - r * 0.75f, r * 1.5f, r * 1.5f);
                g.FillEllipse(b, head); g.DrawEllipse(o, head);
                // Big floppy ears.
                float flop = game.Moving ? (float)Math.Sin(game.Clock * 14) * r * 0.2f : 0;
                var ear1 = new RectangleF(head.X - r * 0.25f, head.Y + r * 0.2f + flop, r * 0.55f, r * 1.1f);
                var ear2 = new RectangleF(head.Right - r * 0.3f, head.Y + r * 0.2f - flop, r * 0.55f, r * 1.1f);
                g.FillEllipse(dark, ear1); g.DrawEllipse(o, ear1);
                g.FillEllipse(dark, ear2); g.DrawEllipse(o, ear2);
                // Eyes: big and sad when caught.
                using (var eye = new SolidBrush(Color.Black))
                {
                    float es = game.Sad ? r * 0.32f : r * 0.2f;
                    g.FillEllipse(eye, head.X + head.Width * 0.3f - es / 2, head.Y + head.Height * 0.38f, es, es);
                    g.FillEllipse(eye, head.X + head.Width * 0.7f - es / 2, head.Y + head.Height * 0.38f, es, es);
                    g.FillEllipse(eye, head.X + head.Width * 0.5f - r * 0.15f, head.Y + head.Height * 0.62f, r * 0.3f, r * 0.22f); // nose
                }
                // Tongue out when panting or grinning.
                if (game.Energy < 50 || game.Phase == Phase.Won)
                    using (var t = new SolidBrush(Color.FromArgb(240, 110, 130))) g.FillEllipse(t, head.X + head.Width * 0.42f, head.Bottom - r * 0.2f, r * 0.3f, r * 0.45f);
                if (game.Collar)
                    using (var c = new Pen(HC ? Color.Cyan : Color.FromArgb(40, 90, 200), r * 0.2f)) g.DrawArc(c, head.X + r * 0.1f, head.Y + r * 0.8f, head.Width - r * 0.2f, r * 0.8f, 20, 140);
            }
            NameTag(g, "Dasher", p.X, p.Y + r + 4, HC ? Color.Yellow : Color.White);
        }

        void Critter(Graphics g, Vec pos, float size, Color body, Color spot, string name)
        {
            var p = S(pos);
            float r = size * _scale;
            using (var o = Outline(2))
            using (var b = new SolidBrush(HC ? Color.LightGreen : body))
            using (var s = new SolidBrush(HC ? Color.Black : spot))
            {
                var rc = new RectangleF(p.X - r, p.Y - r * 0.7f, r * 2, r * 1.4f);
                g.FillEllipse(b, rc);
                g.FillEllipse(s, p.X - r * 0.4f, p.Y - r * 0.5f, r * 0.8f, r * 0.5f);
                g.DrawEllipse(o, rc);
            }
            NameTag(g, name, p.X, p.Y + r + 1, HC ? Color.LightGreen : Color.White, 8);
        }

        void Dot(Graphics g, Vec v, float size, Color c, Color hc)
        {
            var p = S(v); float r = size * _scale;
            using (var b = new SolidBrush(HC ? hc : c)) g.FillEllipse(b, p.X - r, p.Y - r, 2 * r, 2 * r);
            using (var o = Outline(2)) g.DrawEllipse(o, p.X - r, p.Y - r, 2 * r, 2 * r);
        }

        static Color SnackColor(string n)
        {
            if (n.Contains("carrot")) return Color.Orange;
            if (n.Contains("apple")) return Color.FromArgb(230, 60, 60);
            if (n.Contains("blue")) return Color.FromArgb(70, 90, 220);
            if (n.Contains("chicken")) return Color.FromArgb(240, 220, 180);
            return Color.FromArgb(240, 200, 90);
        }

        static Color ChaserColor(string kind)
        {
            switch (kind)
            {
                case "owner": return Color.FromArgb(70, 120, 230);
                case "family": return Color.FromArgb(160, 90, 220);
                case "neighbor": return Color.FromArgb(240, 120, 170);
                case "neighbor2": return Color.FromArgb(60, 170, 150);
                case "mail": return Color.FromArgb(50, 80, 160);
                default: return Color.FromArgb(240, 150, 30);
            }
        }

        static string Title(string s) { return s.Length > 0 ? char.ToUpper(s[0]) + s.Substring(1) : s; }

        void NameTag(Graphics g, string text, float x, float y, Color c, float size = 10)
        {
            using (var f = new Font("Segoe UI", size * Math.Max(0.8f, _stats.Zoom), FontStyle.Bold))
            {
                var sz = g.MeasureString(text, f);
                using (var bg = new SolidBrush(Color.FromArgb(HC ? 255 : 150, 0, 0, 0))) g.FillRectangle(bg, x - sz.Width / 2 - 2, y, sz.Width + 4, sz.Height);
                using (var b = new SolidBrush(c)) g.DrawString(text, f, b, x - sz.Width / 2, y);
            }
        }

        static void FillRound(Graphics g, Brush b, RectangleF r, float rad) { using (var p = Round(r, rad)) g.FillPath(b, p); }
        static void DrawRound(Graphics g, Pen pen, RectangleF r, float rad) { using (var p = Round(r, rad)) g.DrawPath(pen, p); }
        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        void DrawHud(Graphics g, Game game, int h)
        {
            using (var bg = new SolidBrush(HC ? Color.Black : Color.FromArgb(255, 248, 225))) g.FillRectangle(bg, 0, 0, ClientSize.Width, h);
            using (var line = new Pen(HC ? Color.White : Color.FromArgb(40, 30, 30), 3)) g.DrawLine(line, 0, h - 1, ClientSize.Width, h - 1);
            int w = Math.Min(330, (ClientSize.Width - 60) / 3);
            int free = (int)Math.Floor(game.GameMinute), left = (int)Math.Ceiling(Game.GameMinutes - game.GameMinute);
            Bar(g, 15, 12, w, "Energy " + (int)Math.Ceiling(game.Energy), game.Energy / 100, game.Energy < 25 ? Color.FromArgb(220, 70, 50) : game.Energy < 50 ? Color.FromArgb(240, 180, 40) : Color.FromArgb(80, 180, 80));
            Bar(g, 30 + w, 12, w, "Free " + Game.Plural(free, "minute", "minutes") + ", " + Math.Max(0, left) + " to go", game.GameMinute / Game.GameMinutes, Color.FromArgb(80, 140, 230));
            Bar(g, 45 + 2 * w, 12, w, "Grumble " + (int)game.Grumble + (game.HoldingG ? " (swallowing)" : ""), game.Grumble / 100, Color.FromArgb(200, 90, 160));
            var flags = new List<string>();
            if (!game.Collar) flags.Add("No collar");
            if (game.Hidden != null) flags.Add("Hiding " + game.Hidden.Phrase);
            if (game.Carrying != null) flags.Add("Carrying " + game.Carrying.Name);
            if (game.Skunked > 0) flags.Add("Skunked");
            else if (game.Stinky > 0) flags.Add("Stinky");
            if (game.Wet > 0) flags.Add("Wet paws");
            if (game.Flopped > 0) flags.Add("Worn out");
            if (game.GrabbedBy != null) flags.Add("GRABBED! Tap left and right");
            if (game.Pending != null) flags.Add(Title(game.Pending.Name) + ": 1 gulp, 2 savor, 3 grab and go");
            if (Now - _statusAt < 5 && !string.IsNullOrEmpty(_lastStatus) && flags.Count == 0) flags.Add(_lastStatus);
            flags.Add("Best " + Game.Plural((int)_stats.Best, "minute", "minutes") + ", wins " + _stats.Wins);
            using (var f = new Font("Segoe UI", 12, FontStyle.Bold))
            using (var b = new SolidBrush(HC ? Color.Yellow : Color.FromArgb(50, 40, 40)))
                g.DrawString(string.Join("   ·   ", flags), f, b, new RectangleF(15, 56, ClientSize.Width - 30, 30));
        }

        void Bar(Graphics g, int x, int y, int w, string label, float frac, Color c)
        {
            frac = Math.Max(0, Math.Min(1, frac));
            var r = new Rectangle(x, y, w, 36);
            using (var bg = new SolidBrush(HC ? Color.FromArgb(40, 40, 40) : Color.FromArgb(230, 220, 200))) g.FillRectangle(bg, r);
            using (var b = new SolidBrush(HC ? Color.White : c)) g.FillRectangle(b, x, y, (int)(w * frac), 36);
            using (var o = Outline()) g.DrawRectangle(o, r);
            using (var f = new Font("Segoe UI", 12, FontStyle.Bold))
            {
                var sz = g.MeasureString(label, f);
                using (var tb = new SolidBrush(Color.FromArgb(200, HC ? 0 : 255, HC ? 0 : 255, HC ? 0 : 255))) g.FillRectangle(tb, x + 6, y + 18 - sz.Height / 2, sz.Width, sz.Height);
                using (var t = new SolidBrush(HC ? Color.Yellow : Color.Black)) g.DrawString(label, f, t, x + 6, y + 18 - sz.Height / 2);
            }
        }

        void DrawCaption(Graphics g, int h)
        {
            var r = new RectangleF(0, ClientSize.Height - h, ClientSize.Width, h);
            using (var bg = new SolidBrush(Color.Black)) g.FillRectangle(bg, r);
            if (Now - _capAt > 4.5f) return;
            string text = string.IsNullOrEmpty(_capWho) ? _capText : _capWho + ": " + _capText;
            using (var f = new Font("Segoe UI", 20, FontStyle.Bold))
            using (var b = new SolidBrush(HC ? Color.Yellow : Color.White))
                g.DrawString(text, f, b, r, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        }

        void Banner(Graphics g, Rectangle view, string text)
        {
            using (var f = new Font("Segoe UI", 26, FontStyle.Bold))
            {
                var sz = g.MeasureString(text, f);
                var r = new RectangleF(view.X + view.Width / 2 - sz.Width / 2 - 20, view.Y + 30, sz.Width + 40, sz.Height + 16);
                using (var bg = new SolidBrush(Color.FromArgb(HC ? 255 : 220, 0, 0, 0))) FillRound(g, bg, r, 12);
                using (var b = new SolidBrush(HC ? Color.Yellow : Color.White)) g.DrawString(text, f, b, r.X + 20, r.Y + 8);
            }
        }

        void EndPanel(Graphics g, Rectangle view, Game game)
        {
            var r = new RectangleF(view.X + view.Width * 0.12f, view.Y + view.Height * 0.2f, view.Width * 0.76f, view.Height * 0.6f);
            using (var bg = new SolidBrush(Color.FromArgb(HC ? 255 : 235, HC ? 0 : 255, HC ? 0 : 248, HC ? 0 : 225))) FillRound(g, bg, r, 18);
            using (var o = Outline(4)) DrawRound(g, o, r, 18);
            using (var big = new Font("Segoe UI", 30, FontStyle.Bold))
            using (var small = new Font("Segoe UI", 17))
            using (var b = new SolidBrush(HC ? Color.Yellow : Color.FromArgb(50, 40, 40)))
            {
                string head = game.Phase == Phase.Won ? "Dasher made it!" : "Caught!";
                g.DrawString(head, big, b, new RectangleF(r.X, r.Y + 20, r.Width, 60), new StringFormat { Alignment = StringAlignment.Center });
                g.DrawString(game.Ending, small, b, new RectangleF(r.X + 30, r.Y + 95, r.Width - 60, r.Height - 110), new StringFormat { Alignment = StringAlignment.Center });
            }
        }
    }
}
