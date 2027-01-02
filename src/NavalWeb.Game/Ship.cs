namespace NavalWeb.Game;

public enum SectionId { Stern, BunkRoom, Bunks, Gun, Engines, Bridge, Castle, Canteen, Bow }

/// <summary>One compartment of the ship, from deck to keel.</summary>
public sealed class Section(SectionId id, string name, int width)
{
    public SectionId Id { get; } = id;
    public string Name { get; } = name;
    public int Width { get; } = width;
    /// <summary>Set by the ship when it is laid out.</summary>
    public int Left { get; set; }
    public int Right => Left + Width;
    public double Hp { get; set; } = 1;
    public double Flash { get; set; }
    public double Middle => (Left + Right) / 2.0;
}

/// <summary>A turret and the stack beneath it: loader, shell room, powder room.</summary>
public sealed class Gun(bool fore, bool upper)
{
    public const int RackSize = 2;
    public bool IsFore { get; } = fore;
    /// <summary>An upper gun stands inboard and fires over the lower one.</summary>
    public bool IsUpper { get; } = upper;
    public string Side => IsFore ? "fore" : "aft";
    public string Name => IsUpper ? "upper " + Side : Side;
    public Section Room { get; } = new(SectionId.Gun, (upper ? "upper " : "") + (fore ? "fore gun" : "aft gun"), 50);
    public int ShellsUp { get; set; }
    public int PowderUp { get; set; }
    public double Ramming { get; set; }
    public bool Loaded { get; set; }
    public double Recoil { get; set; }
    public Target? Target { get; set; }
    public GunState State { get; set; }

    public void Fill() => (Loaded, ShellsUp, PowderUp) = (true, 1, 1);
}

public static class Deck
{
    public const int BridgeFloor = 0, LoaderFloor = 1, ShellFloor = 2, PowderFloor = 3;
}

/// <summary>Something the yard can build into the ship. Each one makes her longer, apart from the castle's extra height.</summary>
public sealed record Compartment(string Name, int Price, string Note);

public sealed class Ship
{
    public double X, Y, Heading, Speed;
    public double OrderedCourse, OrderedSpeed;
    public bool Anchored;
    public double Hull = 100;
    public double Fuel = 100, Food = 40;
    public int Shells = 30, Powder = 30, Money = 250;
    public int[] Cargo = new int[Goods.All.Length];
    public int[] Upgrades = new int[UpgradeNames.Length];

    public static readonly string[] UpgradeNames = ["guns", "engines", "armour", "hold", "optics"];
    public const int MaxUpgrade = 3;

    public List<(double X, double Y)> Plot { get; } = [];

    // ---- Compartments ----

    public const int BaseLength = 392, FirstFrame = 44;
    public static readonly Compartment[] Yard =
    [
        new("fore gun", 900, "Fires over the fore gun. Crew of three"),
        new("aft gun", 900, "Fires over the aft gun. Crew of three"),
        new("castle", 700, "Taller bridge, sees 2250 m further"),
        new("bunk room", 600, "Beds for a second hand at every post"),
    ];

    private readonly Section _stern = new(SectionId.Stern, "stern", 26), _bunks = new(SectionId.Bunks, "bunks", 48),
        _engines = new(SectionId.Engines, "engine room", 70), _canteen = new(SectionId.Canteen, "canteen", 50),
        _bow = new(SectionId.Bow, "bow", 52), _bunkRoom = new(SectionId.BunkRoom, "bunk room", 48);
    private Section _bridge = new(SectionId.Bridge, "bridge", 46);

    public Gun Aft { get; } = new(false, false);
    public Gun Fore { get; } = new(true, false);
    public Gun? UpperAft { get; private set; }
    public Gun? UpperFore { get; private set; }
    public bool HasCastle => _bridge.Id == SectionId.Castle;
    public bool HasBunkRoom { get; private set; }

    /// <summary>From stern to bow.</summary>
    public Section[] Sections { get; private set; } = [];
    public Gun[] Guns { get; private set; } = [];
    /// <summary>How much longer she is than when she was built.</summary>
    public int Extra { get; private set; }

    public Ship() => LayOut();

    public bool Has(string compartment) => compartment switch
    {
        "fore gun" => UpperFore != null, "aft gun" => UpperAft != null, "castle" => HasCastle, _ => HasBunkRoom,
    };

    public void Build(string compartment)
    {
        switch (compartment)
        {
            case "fore gun": UpperFore ??= new(true, true); break;
            case "aft gun": UpperAft ??= new(false, true); break;
            case "castle": if (!HasCastle) _bridge = new(SectionId.Castle, "castle", 64); break;
            default: HasBunkRoom = true; break;
        }
        LayOut();
    }

    private void LayOut()
    {
        Section?[] plan =
        [
            _stern, HasBunkRoom ? _bunkRoom : null, _bunks, Aft.Room, UpperAft?.Room, _engines,
            _bridge, UpperFore?.Room, Fore.Room, _canteen, _bow,
        ];
        Sections = plan.OfType<Section>().ToArray();
        int x = FirstFrame;
        foreach (var section in Sections)
        {
            section.Left = x;
            x += section.Width;
        }
        Extra = x - FirstFrame - BaseLength;
        Guns = new[] { Fore, UpperFore, Aft, UpperAft }.OfType<Gun>().ToArray();

        var ladders = new List<(double, int, int)>();
        foreach (var gun in Guns) ladders.Add((gun.Room.Left + (gun.IsFore ? 44 : 6), 1, 3));
        ladders.Add((_engines.Left + 64, 1, 3));
        ladders.Add((_bridge.Left + (HasCastle ? 32 : 23), 0, 3));
        ladders.Add((_canteen.Left + 46, 1, 3));
        Ladders = ladders.ToArray();
    }

    /// <summary>Floors run from the bridge (0) down to the powder rooms (3).</summary>
    public (double X, int Top, int Bottom)[] Ladders { get; private set; } = [];

    private static readonly double[] FloorY = [26, 62, 80, 98];
    /// <summary>How much higher the castle stands than the first bridge.</summary>
    public int Rise => HasCastle ? 14 : 0;

    public double YOf(double floor)
    {
        int i = Math.Clamp((int)Math.Floor(floor), 0, 2);
        double top = FloorY[i] - (i == 0 ? Rise : 0);
        return top + (FloorY[i + 1] - top) * (floor - i);
    }

    public Section this[SectionId id] => id switch
    {
        SectionId.Engines => _engines, SectionId.Bridge or SectionId.Castle => _bridge, SectionId.Canteen => _canteen,
        SectionId.Bow => _bow, SectionId.Stern => _stern, SectionId.BunkRoom => _bunkRoom, _ => _bunks,
    };

    /// <summary>Where a berth is. The bunk room has two beds above each other, and fills first.</summary>
    public (double X, int Floor, bool Upper) Berth(int number)
    {
        int n = number % (HasBunkRoom ? 36 : 12);
        if (HasBunkRoom && n < 24) return (_bunkRoom.Left + 9 + n / 6 * 10, Deck.LoaderFloor + n % 3, n / 3 % 2 == 1);
        n %= 12;
        return (_bunks.Left + 9 + n / 3 * 10, Deck.LoaderFloor + n % 3, false);
    }

    public double GunRange => 120 + Upgrades[0] * 12;
    public double GunDamage => 22 + Upgrades[0] * 6;
    /// <summary>Every 50 frames of extra length costs about a knot.</summary>
    public double DesignSpeed => 16 + Upgrades[1] * 3 - Math.Round(Extra / 50.0);
    public int HoldSize => 20 + Upgrades[3] * 15;
    public int CargoCount => Cargo.Sum();
    public double Sight => 135 + Upgrades[4] * 18 + (HasCastle ? 45 : 0);
    public const int MaxFuel = 100;
    public int MaxFood => HasBunkRoom ? 100 : 60;
    public int MaxAmmo => 30 * Guns.Length;
    public int UpgradeCost(int i) => 220 * (Upgrades[i] + 1);
}

public enum Role { Captain, Engineer, Loader, ShellHand, PowderHand, Cook }
public enum Duty { Station, Eating, Sleeping, Sickbay, Repairing }
public enum Load { None, Shell, Powder }

public sealed class Sailor(Ship ship, string name, Role role, Gun? gun, double postX, int postFloor)
{
    public string Name { get; } = name;
    public Role Role { get; set; } = role;
    public Gun? Gun { get; set; } = gun;
    public double PostX { get; set; } = postX;
    public int PostFloor { get; set; } = postFloor;

    public double X = postX, Floor = postFloor;
    public double Hunger, Fatigue, Health = 1;
    public Duty Duty;
    public Load Carrying;
    public double Timer;
    public bool FacingRight = true, Moving;
    public int Bunk;

    public bool Fit => Health > 0.5;
    public double Vigour => 1 - 0.3 * Math.Clamp(Hunger, 0, 1) - 0.3 * Math.Clamp(Fatigue, 0, 1);
    public bool AtPost => Duty == Duty.Station && At(PostX, PostFloor);
    public bool At(double x, int floor) => Math.Abs(X - x) < 1 && Math.Abs(Floor - floor) < 0.01;

    /// <summary>Walks and climbs towards a spot. Returns true on arrival.</summary>
    public bool MoveTo(double x, int floor, double dt)
    {
        Moving = true;
        bool onLadder = Math.Abs(Floor - Math.Round(Floor)) > 0.001;
        double walk = 26 * Vigour * dt, climb = 1.25 * Vigour * dt;
        if (onLadder)
        {
            // Stay on this ladder until it reaches a deck, even if the order changed on the way.
            var here = ship.Ladders.MinBy(l => Math.Abs(l.X - X));
            Climb(Math.Clamp(floor, here.Top, here.Bottom), climb);
            return false;
        }
        int now = (int)Math.Round(Floor);
        Floor = now;
        if (now != floor)
        {
            int top = Math.Min(now, floor), bottom = Math.Max(now, floor);
            var ladder = ship.Ladders.Where(l => l.Top <= top && l.Bottom >= bottom)
                .MinBy(l => Math.Abs(l.X - X) + Math.Abs(l.X - x));
            if (Walk(ladder.X, walk)) Climb(floor, climb);
            return false;
        }
        if (!Walk(x, walk)) return false;
        Moving = false;
        return true;
    }

    private bool Walk(double x, double step)
    {
        double d = x - X;
        if (Math.Abs(d) > 0.01) FacingRight = d > 0;
        if (Math.Abs(d) <= step) { X = x; return true; }
        X += Math.Sign(d) * step;
        return false;
    }

    private void Climb(int floor, double step)
    {
        double d = floor - Floor;
        Floor = Math.Abs(d) <= step ? floor : Floor + Math.Sign(d) * step;
    }
}
