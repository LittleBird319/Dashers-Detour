// Dasher's Detour - the neighborhood: places, buildings, hiding spots and other fixed things.
// Units are steps. North is up (smaller Y). The listener always faces north, so up is "ahead".

using System;
using System.Collections.Generic;

namespace DashersDetour
{
    struct Vec
    {
        public float X, Y;
        public Vec(float x, float y) { X = x; Y = y; }
        public static Vec operator +(Vec a, Vec b) { return new Vec(a.X + b.X, a.Y + b.Y); }
        public static Vec operator -(Vec a, Vec b) { return new Vec(a.X - b.X, a.Y - b.Y); }
        public static Vec operator *(Vec a, float k) { return new Vec(a.X * k, a.Y * k); }
        public float Length { get { return (float)Math.Sqrt(X * X + Y * Y); } }
        public Vec Normal { get { float l = Length; return l < 1e-4f ? new Vec(0, 0) : new Vec(X / l, Y / l); } }
        public static float Dist(Vec a, Vec b) { return (a - b).Length; }
        public override string ToString() { return X.ToString("0.0") + "," + Y.ToString("0.0"); }
    }

    struct Box
    {
        public float X0, Y0, X1, Y1;
        public Box(float x0, float y0, float x1, float y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
        public bool Contains(Vec p) { return p.X >= X0 && p.X <= X1 && p.Y >= Y0 && p.Y <= Y1; }
        public Vec Center { get { return new Vec((X0 + X1) / 2, (Y0 + Y1) / 2); } }
        public Vec Nearest(Vec p) { return new Vec(Math.Max(X0, Math.Min(X1, p.X)), Math.Max(Y0, Math.Min(Y1, p.Y))); }
        public float Width { get { return X1 - X0; } }
        public float Height { get { return Y1 - Y0; } }
    }

    enum Place { HomeStreet, Park, Barbecue, MainStreet, Pond }

    class Obstacle
    {
        public Box Box; public string Name; public string Kind; // house, shop, car, grill, fence, shed, tree
        public Obstacle(string name, string kind, Box b) { Name = name; Kind = kind; Box = b; }
    }

    class HidingSpot
    {
        public Vec Pos; public string Name; public string Phrase; public bool Chair;
        public HidingSpot(string name, string phrase, Vec pos, bool chair = false) { Name = name; Phrase = phrase; Pos = pos; Chair = chair; }
    }

    class Emitter
    {
        public Vec Pos; public string Sound; public float Volume; public string Label;
        public Emitter(string label, string sound, Vec pos, float volume) { Label = label; Sound = sound; Pos = pos; Volume = volume; }
    }

    static class World
    {
        public const float Width = 92, Height = 62;

        public static readonly Place[] Places = { Place.HomeStreet, Place.Park, Place.Barbecue, Place.MainStreet, Place.Pond };

        public static Box Area(Place p)
        {
            switch (p)
            {
                case Place.Pond: return new Box(0, 0, 30, 28);
                case Place.MainStreet: return new Box(30, 0, 62, 28);
                case Place.Barbecue: return new Box(62, 0, 92, 28);
                case Place.Park: return new Box(0, 28, 46, 62);
                default: return new Box(46, 28, 92, 62);
            }
        }

        public static string Name(Place p)
        {
            switch (p)
            {
                case Place.Pond: return "the pond";
                case Place.MainStreet: return "Main Street";
                case Place.Barbecue: return "the backyard barbecue";
                case Place.Park: return "the park";
                default: return "the home street";
            }
        }

        public static string Title(Place p)
        {
            string n = Name(p);
            return n.StartsWith("the ") ? char.ToUpper(n[4]) + n.Substring(5) : n;
        }

        public static string Ambience(Place p)
        {
            switch (p)
            {
                case Place.Pond: return "amb_pond";
                case Place.MainStreet: return "amb_main";
                case Place.Barbecue: return "amb_bbq";
                case Place.Park: return "amb_park";
                default: return "amb_home";
            }
        }

        public static Place At(Vec v)
        {
            foreach (var p in Places) if (Area(p).Contains(v)) return p;
            return Place.HomeStreet;
        }

        // The pond's water: an ellipse. Dasher can wade in to rinse off.
        public static readonly Vec PondCenter = new Vec(13, 13);
        public const float PondRX = 9, PondRY = 7;
        public static bool InWater(Vec v)
        {
            float dx = (v.X - PondCenter.X) / PondRX, dy = (v.Y - PondCenter.Y) / PondRY;
            return dx * dx + dy * dy <= 1;
        }

        public static readonly Box Road = new Box(30, 12, 62, 18);   // Main Street's road

        public static readonly List<Obstacle> Obstacles = new List<Obstacle>
        {
            new Obstacle("the bakery", "shop", new Box(33, 1, 44, 7)),
            new Obstacle("the butcher's shop", "shop", new Box(48, 1, 59, 7)),
            new Obstacle("the barbecue house", "house", new Box(66, 1, 88, 8)),
            new Obstacle("the grill", "grill", new Box(74, 16, 77, 18)),
            new Obstacle("the garden shed", "shed", new Box(84, 18, 90, 22)),
            new Obstacle("your house", "house", new Box(50, 53, 60, 61)),
            new Obstacle("the car", "car", new Box(61, 52, 64, 57)),
            new Obstacle("a neighbor's house", "house", new Box(68, 53, 78, 61)),
            new Obstacle("a neighbor's house", "house", new Box(82, 53, 91, 61)),
            new Obstacle("the yappy dog's fence", "fence", new Box(79, 31, 91, 39)),
            new Obstacle("the porch house", "house", new Box(48, 29, 58, 35)),
            new Obstacle("a big oak tree", "tree", new Box(36, 46, 39, 49)),
            new Obstacle("a big oak tree", "tree", new Box(4, 30, 7, 33)),
        };

        static readonly Obstacle Edge = new Obstacle("the neighborhood fence", "fence", new Box(0, 0, 0, 0));

        public static Obstacle Blocker(Vec v)
        {
            if (v.X < 0.5f || v.Y < 0.5f || v.X > Width - 0.5f || v.Y > Height - 0.5f) return Edge;
            foreach (var o in Obstacles)
            {
                var b = o.Box;
                if (v.X > b.X0 - 0.4f && v.X < b.X1 + 0.4f && v.Y > b.Y0 - 0.4f && v.Y < b.Y1 + 0.4f) return o;
            }
            return null;
        }

        public static readonly Vec PorchDog = new Vec(53, 37.5f);
        public static readonly Vec YappyDog = new Vec(80.5f, 40.5f);
        public static readonly Vec Toddler = new Vec(19, 41);
        public static readonly Vec Playground = new Vec(12, 50);
        public static readonly Vec Grill = new Vec(75.5f, 19);
        public static readonly Vec Start = new Vec(57, 49);
        public static readonly Vec CarDoor = new Vec(60.5f, 50.5f);
        public static readonly Vec FrontDoor = new Vec(55, 51.5f);
        public static readonly Vec VanSpot = new Vec(46, 15);

        public static readonly List<HidingSpot> HidingSpots = new List<HidingSpot>
        {
            new HidingSpot("a bush", "in a bush", new Vec(10, 36)),
            new HidingSpot("a bush", "in a bush", new Vec(30, 41)),
            new HidingSpot("a hedge", "in the hedge", new Vec(22, 58)),
            new HidingSpot("the reeds", "in the reeds", new Vec(25, 7)),
            new HidingSpot("the bakery bins", "behind the bakery bins", new Vec(45, 9)),
            new HidingSpot("the garden shed", "behind the garden shed", new Vec(88, 24)),
            new HidingSpot("a hedge", "in the hedge", new Vec(71, 45)),
            new HidingSpot("the porch dog's chair", "behind the porch dog's chair", new Vec(55.5f, 37.5f), true),
        };

        public static readonly Vec[] Sprinklers = { new Vec(70, 48), new Vec(67, 24) };

        public static readonly Vec[] StinkSpots = { new Vec(40, 58), new Vec(56, 22), new Vec(6, 24) };

        public static readonly List<Emitter> Emitters = new List<Emitter>
        {
            new Emitter("swings", "swings", Playground, 0.5f),
            new Emitter("ducks", "ducks", new Vec(13, 11), 0.45f),
            new Emitter("frogs", "frog", new Vec(21, 17), 0.3f),
            new Emitter("children", "children", new Vec(16, 47), 0.3f),
            new Emitter("grill", "sizzle", Grill, 0.5f),
            new Emitter("radio", "radio", new Vec(82, 12), 0.35f),
            new Emitter("lawn mower", "mower", new Vec(86, 47), 0.35f),
            new Emitter("traffic", "traffic", new Vec(46, 15), 0.4f),
            new Emitter("sprinkler", "sprinkler", Sprinklers[0], 0.4f),
            new Emitter("sprinkler", "sprinkler", Sprinklers[1], 0.4f),
        };

        // Where snacks can turn up. The park has the most.
        public static readonly Vec[] SnackSpots =
        {
            new Vec(8, 40), new Vec(15, 35), new Vec(24, 36), new Vec(34, 37), new Vec(42, 42), new Vec(28, 48),
            new Vec(18, 54), new Vec(8, 57), new Vec(33, 55), new Vec(42, 59), new Vec(23, 44),
            new Vec(63, 44), new Vec(74, 42), new Vec(88, 45), new Vec(66, 49),
            new Vec(70, 12), new Vec(80, 20), new Vec(72, 24), new Vec(88, 11),
            new Vec(36, 10), new Vec(52, 9), new Vec(40, 21), new Vec(58, 22),
            new Vec(4, 4), new Vec(27, 18), new Vec(5, 25), new Vec(26, 25),
        };

        // Direction from the listener, who faces north.
        public static string Direction(Vec from, Vec to)
        {
            var d = to - from;
            if (d.Length < 1.5f) return "right here";
            double ang = Math.Atan2(d.X, -d.Y) * 180 / Math.PI; // 0 = ahead, 90 = right
            if (ang < 0) ang += 360;
            string[] names = { "ahead", "ahead and to your right", "to your right", "behind you and to your right",
                               "behind you", "behind you and to your left", "to your left", "ahead and to your left" };
            int i = (int)Math.Round(ang / 45) % 8;
            return names[i];
        }

        public static string Distance(float d)
        {
            if (d < 1.5f) return "";
            if (d < 5) return "close by";
            if (d < 12) return "not far";
            if (d < 25) return "a way off";
            return "far away";
        }
    }
}
