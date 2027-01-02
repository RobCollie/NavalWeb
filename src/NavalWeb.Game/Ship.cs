namespace NavalWeb.Game;

public enum SectionId { Stern, Bunks, AftGun, Engines, Bridge, ForeGun, Canteen, Bow }

public sealed class Section(SectionId id, string name, int left, int right)
{
    public SectionId Id { get; } = id;
    public string Name { get; } = name;
    public int Left { get; } = left;
    public int Right { get; } = right;
    public double Hp { get; set; } = 1;
    public double Flash { get; set; }
    public double Middle => (Left + Right) / 2.0;
}

/// <summary>A turret and the stack beneath it: loader, shell room, powder room.</summary>
public sealed class Gun(string name, SectionId section)
{
    public const int RackSize = 2;
    public string Name { get; } = name;
    public SectionId Section { get; } = section;
    public int ShellsUp { get; set; }
    public int PowderUp { get; set; }
    public double Ramming { get; set; }
    public bool Loaded { get; set; }
    public double Recoil { get; set; }
    public Target? Target { get; set; }
    public GunState State { get; set; }
}

/// <summary>Deck plan. X runs from stern (left) to bow (right); floors run from the bridge down to the powder rooms.</summary>
public static class Deck
{
    public const int BridgeFloor = 0, LoaderFloor = 1, ShellFloor = 2, PowderFloor = 3;
    private static readonly double[] FloorY = [26, 62, 80, 98];

    public static readonly (double X, int Top, int Bottom)[] Ladders =
    [
        (124, 1, 3), (232, 1, 3), (261, 0, 3), (328, 1, 3), (380, 1, 3),
    ];

    public static double YOf(double floor)
    {
        int i = Math.Clamp((int)Math.Floor(floor), 0, 2);
        return FloorY[i] + (FloorY[i + 1] - FloorY[i]) * (floor - i);
    }
}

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

    public Section[] Sections { get; } =
    [
        new(SectionId.Stern, "stern", 44, 70), new(SectionId.Bunks, "bunks", 70, 118),
        new(SectionId.AftGun, "aft gun", 118, 168), new(SectionId.Engines, "engine room", 168, 238),
        new(SectionId.Bridge, "bridge", 238, 284), new(SectionId.ForeGun, "fore gun", 284, 334),
        new(SectionId.Canteen, "canteen", 334, 384), new(SectionId.Bow, "bow", 384, 436),
    ];

    public Gun Aft { get; } = new("aft", SectionId.AftGun);
    public Gun Fore { get; } = new("fore", SectionId.ForeGun);
    public IEnumerable<Gun> Guns => [Fore, Aft];

    public Section this[SectionId id] => Sections[(int)id];
    public double GunRange => 120 + Upgrades[0] * 12;
    public double GunDamage => 22 + Upgrades[0] * 6;
    public double DesignSpeed => 16 + Upgrades[1] * 3;
    public int HoldSize => 20 + Upgrades[3] * 15;
    public int CargoCount => Cargo.Sum();
    public double Sight => 135 + Upgrades[4] * 18;
    public const int MaxFuel = 100, MaxFood = 60, MaxAmmo = 60;
    public int UpgradeCost(int i) => 220 * (Upgrades[i] + 1);
}

public enum Role { Captain, Engineer, Loader, ShellHand, PowderHand, Cook }
public enum Duty { Station, Eating, Sleeping, Sickbay, Repairing }
public enum Load { None, Shell, Powder }

public sealed class Sailor(string name, Role role, Gun? gun, double postX, int postFloor)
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
            var here = Deck.Ladders.MinBy(l => Math.Abs(l.X - X));
            Climb(Math.Clamp(floor, here.Top, here.Bottom), climb);
            return false;
        }
        int now = (int)Math.Round(Floor);
        Floor = now;
        if (now != floor)
        {
            int top = Math.Min(now, floor), bottom = Math.Max(now, floor);
            var ladder = Deck.Ladders.Where(l => l.Top <= top && l.Bottom >= bottom)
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
