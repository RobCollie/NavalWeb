using System.Text.Json;
using System.Text.Json.Serialization;

namespace NavalWeb.Game;

public sealed record EnemyClass(string Name, double Hp, double Knots, double Range, double Damage, double Reload, int Bounty, int Length);

public sealed class Enemy(EnemyClass type, string name, char tag)
{
    public EnemyClass Type { get; } = type;
    public string Name { get; } = name;
    public char Tag { get; } = tag;
    public double X, Y, Heading, Speed, Hp = type.Hp, Reload = type.Reload, GoalX, GoalY, AvoidTimer;
    public bool Sighted;
    /// <summary>Where the lookout last saw this ship, and when.</summary>
    public double SeenX, SeenY, SeenAt = double.NegativeInfinity;
    public string Title => $"{Type.Name} {Name}";
}

public sealed class Shot
{
    public double X, Y, FromX, FromY, ToX, ToY, Age, Flight, Damage;
    public bool Ours;
}

public sealed class Effect
{
    public double X, Y, Age, Life;
    public bool Fire;
}

public enum Tone { Plain, Order, Good, Bad }
public sealed record LogLine(string Text, Tone Tone);

public sealed class SaveData
{
    public int Seed { get; set; }
    public int Port { get; set; }
    public int Money { get; set; }
    public double Hull { get; set; }
    public double Fuel { get; set; }
    public double Food { get; set; }
    public int Shells { get; set; }
    public int Powder { get; set; }
    public int Sunk { get; set; }
    public int[] Cargo { get; set; } = [];
    public int[] Upgrades { get; set; } = [];
    public double[] Sections { get; set; } = [];
    public bool[] KnownPorts { get; set; } = [];
    public bool[] KnownForts { get; set; } = [];
    public double[] FortHp { get; set; } = [];
    public bool[] Explored { get; set; } = [];
}

[JsonSerializable(typeof(SaveData))]
internal sealed partial class SaveJson : JsonSerializerContext;

/// <summary>One campaign: the ship, its crew, the sea and everyone on it.</summary>
public sealed partial class Session
{
    public const double PixelsPerKnotSecond = 0.2;
    public const double ShellSpeed = 70, HitRadius = 4.5, DockRange = 16;
    private const double Step = 0.05;
    private const int EnemyCount = 9;

    private static readonly EnemyClass[] Classes =
    [
        new("gunboat", 30, 9, 72, 6, 7, 120, 7),
        new("destroyer", 60, 13, 96, 9, 6.5, 260, 9),
        new("cruiser", 130, 10, 116, 14, 9, 600, 12),
    ];
    private static readonly string[] EnemyNames =
        ["Adder", "Brute", "Cinder", "Dagger", "Ember", "Falcon", "Gorgon", "Harrier", "Iron Duke", "Jackal", "Kestrel", "Lancer", "Marauder", "Nemesis", "Orca", "Python"];

    private readonly Random _rng;
    private double _accumulator, _spawnTimer;
    private int _enemySerial;
    private bool _warnedFuel, _warnedFood, _toldToAim;
    private double _landWarning = double.NegativeInfinity;

    public World World { get; }
    public Ship Ship { get; } = new();
    public Crew Crew { get; }
    public List<Enemy> Enemies { get; } = [];
    public List<Shot> Shots { get; } = [];
    public List<Effect> Effects { get; } = [];
    public List<LogLine> Log { get; } = [];

    public Port? DockedAt { get; private set; }
    public Port Home => World.Ports[0];
    public bool Sunk { get; private set; }
    public bool Paused { get; set; }
    public int TimeScale { get; private set; } = 1;
    /// <summary>Set while the player is writing an order. Time slows if the enemy is near.</summary>
    public string Writing { get; set; } = "";
    public bool Typing => Writing.Length > 0;
    public bool Slowed => (Typing || Aiming) && InDanger;
    /// <summary>The player has opened the ship view at sea.</summary>
    public bool ShipView { get; set; }
    /// <summary>In harbour, and when she goes down, the ship is always on show.</summary>
    public bool ShipShown => ShipView || DockedAt != null || Sunk;
    public double Clock { get; private set; }
    /// <summary>Seconds of sailing. Stands still in harbour and while paused, unlike Clock.</summary>
    public double SeaTime { get; private set; }
    public int ShipsSunk { get; private set; }
    public bool SaveRequested { get; set; }

    public IEnumerable<Enemy> Contacts => Enemies.Where(CanSee).OrderBy(e => Nav.Dist(Ship.X, Ship.Y, e.X, e.Y));
    public IEnumerable<Enemy> Sightings => Enemies.Where(e => SeaTime - e.SeenAt <= SightingKept)
        .OrderByDescending(CanSee).ThenBy(e => CanSee(e) ? Nav.Dist(Ship.X, Ship.Y, e.X, e.Y) : SeaTime - e.SeenAt);
    public bool InDanger => DockedAt == null && !Sunk &&
        (Enemies.Any(CanSee) || Shots.Count > 0 || World.Forts.Any(f => f.Alive && f.Known && Nav.Dist(Ship.X, Ship.Y, f.X, f.Y) < 130));

    public Session(int seed)
    {
        World = new World(seed);
        _rng = new Random(seed ^ 0x5EA);
        Crew = new Crew(Ship, _rng);
        foreach (var port in World.Ports.OrderBy(p => Nav.Dist(p.X, p.Y, Home.X, Home.Y)).Take(3)) port.Known = true;
        Moor(Home);
        foreach (var gun in Ship.Guns) { gun.Loaded = true; gun.ShellsUp = 1; gun.PowderUp = 1; }
        for (int i = 0; i < EnemyCount; i++) Spawn();
        Say($"Bearing 045. Alongside at {Home.Name}. The crew of ten is aboard.", Tone.Good);
        Say("Type \"leave harbour\" to put to sea, or \"help\" for the order book.");
    }

    public void Say(string text, Tone tone = Tone.Plain)
    {
        Log.Add(new(text, tone));
        if (Log.Count > 200) Log.RemoveRange(0, 50);
    }

    public bool CanSee(Enemy e) => Nav.Dist(Ship.X, Ship.Y, e.X, e.Y) <= SightNow;
    public double SightNow => Ship.Sight * (Crew.BridgeManned ? 1 : 0.75);

    public double TopSpeed
    {
        get
        {
            if (Ship.Fuel <= 0) return 3;
            double hands = Crew.EngineersOnDuty switch { 0 => 0.45, 1 => 0.75, _ => 1 };
            return Ship.DesignSpeed * hands * (0.3 + 0.7 * Ship[SectionId.Engines].Hp);
        }
    }

    // ---- Time ----

    public void Update(double realSeconds)
    {
        Clock += realSeconds;
        if (Paused || Sunk) return;
        double scale = Slowed ? 0.12 : TimeScale;
        _accumulator += Math.Min(realSeconds, 0.25) * scale;
        while (_accumulator >= Step)
        {
            _accumulator -= Step;
            Tick(Step);
            if (Sunk) return;
        }
    }

    private void Tick(double dt)
    {
        Crew.Update(dt);
        foreach (var s in Ship.Sections) s.Flash = Math.Max(0, s.Flash - dt);
        if (DockedAt != null) return;

        SeaTime += dt;
        Steer(dt);
        World.Reveal(Ship.X, Ship.Y, SightNow);
        Lookout();
        foreach (var e in Enemies) Drive(e, dt);
        foreach (var f in World.Forts) Garrison(f, dt);
        for (int i = Shots.Count - 1; i >= 0; i--) Fly(Shots[i], i, dt);
        for (int i = Effects.Count - 1; i >= 0; i--)
        {
            Effects[i].Age += dt;
            if (Effects[i].Age > Effects[i].Life) Effects.RemoveAt(i);
        }
        _spawnTimer += dt;
        if (_spawnTimer > 40)
        {
            _spawnTimer = 0;
            if (Enemies.Count < EnemyCount) Spawn();
        }
    }

    private void Steer(double dt)
    {
        var s = Ship;
        if (s.Plot.Count > 0 && !s.Anchored)
        {
            var (wx, wy) = s.Plot[0];
            if (Nav.Dist(s.X, s.Y, wx, wy) < 4)
            {
                s.Plot.RemoveAt(0);
                if (s.Plot.Count == 0) { s.OrderedSpeed = 0; Say("End of plotted course. Engines stopped.", Tone.Good); }
                else Say($"On the next leg, course {Nav.Deg(Nav.Bearing(s.X, s.Y, s.Plot[0].X, s.Plot[0].Y))}.");
            }
            else s.OrderedCourse = Nav.Bearing(s.X, s.Y, wx, wy);
        }
        double want = s.Anchored ? 0 : Math.Min(s.OrderedSpeed, TopSpeed);
        double change = (s.Anchored ? 6 : 2.5) * dt;
        s.Speed += Math.Clamp(want - s.Speed, -change, change);
        if (s.Speed < 0.05) { s.Speed = 0; return; }

        double rudder = (Crew.BridgeManned ? 12 : 6) * Math.Min(1, 0.25 + s.Speed / 10) * dt;
        s.Heading = Nav.Norm(s.Heading + Math.Clamp(Nav.Turn(s.Heading, s.OrderedCourse), -rudder, rudder));
        double d = s.Speed * PixelsPerKnotSecond * dt;
        double nx = s.X + Nav.Dx(s.Heading) * d, ny = s.Y + Nav.Dy(s.Heading) * d;
        if (!World.InBounds(nx, ny))
        {
            s.Speed = s.OrderedSpeed = 0;
            s.Plot.Clear();
            Say("That is the edge of the chart. Engines stopped.", Tone.Bad);
            FaceOpenWater();
            return;
        }
        if (World.IsLand(nx, ny))
        {
            bool hard = s.Speed > 4;
            s.Speed = s.OrderedSpeed = 0;
            s.Plot.Clear();
            if (hard)
            {
                s.Hull -= 4;
                s[SectionId.Bow].Flash = 0.6;
                Say("Aground! Hull scraped. Set a course for open water and order speed.", Tone.Bad);
                CheckHull();
            }
            else Say("Shoal water ahead. Engines stopped. Choose another course.", Tone.Bad);
            FaceOpenWater();
            return;
        }
        s.X = nx;
        s.Y = ny;
        s.Fuel = Math.Max(0, s.Fuel - d / 45 * (s.Speed > 12 ? 1.3 : 1));
        if (s.Fuel < 20 && !_warnedFuel) { _warnedFuel = true; Say("Fuel is below 20 percent.", Tone.Bad); }
        if (s.Food < 5 && !_warnedFood) { _warnedFood = true; Say("The canteen is almost out of food.", Tone.Bad); }
    }

    private void FaceOpenWater()
    {
        double best = -1, course = Ship.Heading;
        for (int b = 0; b < 360; b += 15)
        {
            // Look down a narrow cone, so a course that only just misses a headland loses.
            double clear = Math.Min(World.ClearWater(Ship.X, Ship.Y, b, 120),
                Math.Min(World.ClearWater(Ship.X, Ship.Y, b - 12, 120), World.ClearWater(Ship.X, Ship.Y, b + 12, 120)));
            if (clear > best) { best = clear; course = b; }
        }
        Ship.Heading = Ship.OrderedCourse = course;
    }

    private void Lookout()
    {
        WatchForLand();
        foreach (var e in Enemies)
        {
            bool visible = CanSee(e);
            if (visible && !e.Sighted)
            {
                TimeScale = 1;
                if (!_toldToAim) Say("To aim by hand, press on our ship, drag to a yellow mark and let go.");
                _toldToAim = true;
                Say($"Contact {e.Tag}: {e.Title}, bearing {Nav.Deg(Nav.Bearing(Ship.X, Ship.Y, e.X, e.Y))}, range {Nav.Metres(Nav.Dist(Ship.X, Ship.Y, e.X, e.Y))} m.", Tone.Bad);
            }
            else if (!visible && e.Sighted) Say($"Lost sight of {e.Title}.");
            e.Sighted = visible;
            if (visible) (e.SeenX, e.SeenY, e.SeenAt) = (e.X, e.Y, SeaTime);
        }
        foreach (var f in World.Forts.Where(f => !f.Known && Nav.Dist(Ship.X, Ship.Y, f.X, f.Y) <= SightNow))
        {
            f.Known = true;
            Say($"{f.Name} sighted, bearing {Nav.Deg(Nav.Bearing(Ship.X, Ship.Y, f.X, f.Y))}. Its guns reach 5000 m.", Tone.Bad);
        }
        foreach (var p in World.Ports.Where(p => !p.Known && Nav.Dist(Ship.X, Ship.Y, p.X, p.Y) <= SightNow))
        {
            p.Known = true;
            Say($"Found the port of {p.Name}, bearing {Nav.Deg(Nav.Bearing(Ship.X, Ship.Y, p.X, p.Y))}.", Tone.Good);
        }
    }

    private void WatchForLand()
    {
        const double warning = 34;
        double steering = Math.Abs(Nav.Turn(Ship.Heading, Ship.OrderedCourse)) > 5 ? Ship.OrderedCourse : Ship.Heading;
        double reach = Ship.Plot.Count > 0 ? Math.Min(warning, Nav.Dist(Ship.X, Ship.Y, Ship.Plot[0].X, Ship.Plot[0].Y)) : warning;
        double clear = World.ClearWater(Ship.X, Ship.Y, steering, reach);
        // One call is enough for a while. A turning ship sweeps past many headlands.
        if (clear >= reach || Ship.Speed < 1 || SeaTime - _landWarning < 15) return;
        _landWarning = SeaTime;
        TimeScale = 1;
        bool land = World.IsLand(Ship.X + Nav.Dx(steering) * clear, Ship.Y + Nav.Dy(steering) * clear);
        Say($"{(land ? "Land" : "Edge of the chart")} ahead, {Nav.Metres(clear)} m! Change course or stop.", Tone.Bad);
    }

    // ---- Opponents ----

    private void Spawn()
    {
        int roll = _rng.Next(10) + Math.Min(3, ShipsSunk / 3);
        var type = Classes[roll < 6 ? 0 : roll < 9 ? 1 : 2];
        var e = new Enemy(type, EnemyNames[_enemySerial % EnemyNames.Length], (char)('A' + _enemySerial % 26));
        _enemySerial++;
        for (int i = 0; i < 200; i++)
        {
            (e.X, e.Y) = World.RandomSea(_rng);
            if (Nav.Dist(e.X, e.Y, Ship.X, Ship.Y) > 200 && World.Ports.All(p => Nav.Dist(e.X, e.Y, p.X, p.Y) > 110)) break;
        }
        (e.GoalX, e.GoalY) = World.RandomSea(_rng);
        e.Heading = _rng.Next(360);
        Enemies.Add(e);
    }

    private void Drive(Enemy e, double dt)
    {
        double range = Nav.Dist(e.X, e.Y, Ship.X, Ship.Y);
        bool sanctuary = World.Ports.Any(p => Nav.Dist(p.X, p.Y, Ship.X, Ship.Y) < 45);
        bool engaged = range < 125 && !sanctuary;
        double course;
        if (engaged)
        {
            double to = Nav.Bearing(e.X, e.Y, Ship.X, Ship.Y);
            // Close in, then turn to show the broadside.
            course = range > e.Type.Range * 0.75 ? to : to + 90;
            e.Reload -= dt;
            if (e.Reload <= 0 && range <= e.Type.Range)
            {
                e.Reload = e.Type.Reload * (0.85 + _rng.NextDouble() * 0.3);
                EnemyFire(e.X, e.Y, range, e.Type.Damage);
            }
        }
        else
        {
            if (Nav.Dist(e.X, e.Y, e.GoalX, e.GoalY) < 15) (e.GoalX, e.GoalY) = World.RandomSea(_rng);
            course = Nav.Bearing(e.X, e.Y, e.GoalX, e.GoalY);
        }
        e.AvoidTimer -= dt;
        if (World.ClearWater(e.X, e.Y, course, 18) < 18 || e.AvoidTimer > 0)
        {
            if (e.AvoidTimer <= 0) e.AvoidTimer = 3;
            for (int off = 30; off <= 180; off += 30)
            {
                if (World.ClearWater(e.X, e.Y, course + off, 22) >= 22) { course += off; break; }
                if (World.ClearWater(e.X, e.Y, course - off, 22) >= 22) { course -= off; break; }
            }
        }
        double wanted = e.Type.Knots * (engaged ? 1 : 0.6);
        e.Speed += Math.Clamp(wanted - e.Speed, -2 * dt, 2 * dt);
        e.Heading = Nav.Norm(e.Heading + Math.Clamp(Nav.Turn(e.Heading, course), -11 * dt, 11 * dt));
        double d = e.Speed * PixelsPerKnotSecond * dt;
        double nx = e.X + Nav.Dx(e.Heading) * d, ny = e.Y + Nav.Dy(e.Heading) * d;
        if (World.InBounds(nx, ny) && !World.IsLand(nx, ny)) { e.X = nx; e.Y = ny; }
        else
        {
            e.Speed = 0;
            e.Heading = Nav.Norm(e.Heading + 60 * dt);
            (e.GoalX, e.GoalY) = World.RandomSea(_rng);
        }
    }

    private void Garrison(Fort f, double dt)
    {
        if (!f.Alive) return;
        double range = Nav.Dist(f.X, f.Y, Ship.X, Ship.Y);
        if (range > 100) return;
        f.Reload -= dt;
        if (f.Reload > 0) return;
        f.Reload = 6 + _rng.NextDouble() * 2;
        EnemyFire(f.X, f.Y, range, 9);
    }

    private void EnemyFire(double x, double y, double range, double damage)
    {
        double flight = range / ShellSpeed;
        double lead = Ship.Speed * PixelsPerKnotSecond * flight;
        double scatter = 3 + range * 0.07;
        Launch(x, y, Ship.X + Nav.Dx(Ship.Heading) * lead + Gauss() * scatter,
            Ship.Y + Nav.Dy(Ship.Heading) * lead + Gauss() * scatter, damage, false);
    }

    private void Launch(double x, double y, double tx, double ty, double damage, bool ours)
    {
        Shots.Add(new Shot
        {
            X = x, Y = y, FromX = x, FromY = y, ToX = tx, ToY = ty, Damage = damage, Ours = ours,
            Flight = Math.Max(0.3, Nav.Dist(x, y, tx, ty) / ShellSpeed),
        });
        Effects.Add(new Effect { X = x, Y = y, Life = 0.35, Fire = true });
    }

    private double Gauss() =>
        Math.Sqrt(-2 * Math.Log(1 - _rng.NextDouble())) * Math.Cos(2 * Math.PI * _rng.NextDouble());

    private void Fly(Shot s, int index, double dt)
    {
        s.Age += dt;
        double t = Math.Min(1, s.Age / s.Flight);
        s.X = s.FromX + (s.ToX - s.FromX) * t;
        s.Y = s.FromY + (s.ToY - s.FromY) * t;
        if (t < 1) return;
        Shots.RemoveAt(index);
        bool hit = s.Ours ? OurShellLands(s) : TheirShellLands(s);
        Effects.Add(new Effect { X = s.ToX, Y = s.ToY, Life = hit ? 1.2 : 0.9, Fire = hit || World.IsLand(s.ToX, s.ToY) });
    }

    private bool OurShellLands(Shot s)
    {
        var e = Enemies.Where(e => Nav.Dist(e.X, e.Y, s.ToX, s.ToY) <= HitRadius + e.Type.Length * 0.15)
            .MinBy(e => Nav.Dist(e.X, e.Y, s.ToX, s.ToY));
        if (e != null)
        {
            e.Hp -= s.Damage;
            if (e.Hp > 0) Say($"Hit on {e.Title}! {(int)Math.Ceiling(100 * e.Hp / e.Type.Hp)} percent afloat.", Tone.Good);
            else
            {
                Enemies.Remove(e);
                ShipsSunk++;
                Ship.Money += e.Type.Bounty;
                Effects.Add(new Effect { X = e.X, Y = e.Y, Life = 2.5, Fire = true });
                Say($"The {e.Title} is going down. Prize money: {e.Type.Bounty} crowns.", Tone.Good);
            }
            return true;
        }
        var f = World.Forts.FirstOrDefault(f => f.Alive && Nav.Dist(f.X, f.Y, s.ToX, s.ToY) <= HitRadius + 1);
        if (f != null)
        {
            f.Hp -= s.Damage;
            if (f.Alive) Say($"Hit on {f.Name}! Its walls stand at {(int)Math.Ceiling(f.Hp / 0.9)} percent.", Tone.Good);
            else { Ship.Money += 500; Say($"{f.Name} is silenced. Reward: 500 crowns.", Tone.Good); }
            return true;
        }
        Say(Spot(s));
        return false;
    }

    /// <summary>Fall-of-shot report against the closest target to where the shell landed.</summary>
    private string Spot(Shot s)
    {
        var targets = Contacts.Select(e => (e.Title, e.X, e.Y))
            .Concat(World.Forts.Where(f => f.Alive && f.Known).Select(f => (Title: f.Name, f.X, f.Y)))
            .Where(t => Nav.Dist(t.X, t.Y, s.ToX, s.ToY) < 45).ToList();
        if (targets.Count == 0) return World.IsLand(s.ToX, s.ToY) ? "Shell burst ashore. No target there." : "Splash. Nothing near it.";
        var t = targets.MinBy(t => Nav.Dist(t.X, t.Y, s.ToX, s.ToY));
        double off = Nav.Dist(s.FromX, s.FromY, s.ToX, s.ToY) - Nav.Dist(s.FromX, s.FromY, t.X, t.Y);
        double turn = Nav.Turn(Nav.Bearing(s.FromX, s.FromY, t.X, t.Y), Nav.Bearing(s.FromX, s.FromY, s.ToX, s.ToY));
        string distance = Nav.Metres(Math.Abs(off)) < 100 ? "range good" : $"{Nav.Metres(Math.Abs(off))} m {(off > 0 ? "over" : "short")}";
        string line = Math.Abs(turn) < 1 ? "on line" : $"{Math.Abs(turn):0} degrees {(turn > 0 ? "right" : "left")}";
        return $"Splash by {t.Title}: {distance}, {line}.";
    }

    private bool TheirShellLands(Shot s)
    {
        if (DockedAt != null || Nav.Dist(Ship.X, Ship.Y, s.ToX, s.ToY) > HitRadius + 1) return false;
        TakeHit(s.Damage);
        return true;
    }

    public void TakeHit(double damage)
    {
        damage *= 1 - 0.15 * Ship.Upgrades[2];
        var section = Ship.Sections[_rng.Next(Ship.Sections.Length)];
        section.Hp = Math.Max(0, section.Hp - damage * 0.03);
        section.Flash = 1.2;
        Ship.Hull -= damage * 0.8;
        Say($"We are hit in the {section.Name}! Hull at {Math.Max(0, (int)Math.Ceiling(Ship.Hull))} percent.", Tone.Bad);
        foreach (var h in Crew.Hands.Where(h => h.Fit && h.X >= section.Left && h.X < section.Right))
        {
            if (_rng.NextDouble() > 0.35) continue;
            h.Health = 0.1;
            Say($"{h.Name} is wounded and making for a bunk.", Tone.Bad);
        }
        CheckHull();
    }

    private void CheckHull()
    {
        if (Ship.Hull > 0 || Sunk) return;
        Ship.Hull = 0;
        Sunk = true;
        Say($"The ship is lost. {ShipsSunk} enemy {(ShipsSunk == 1 ? "ship" : "ships")} sunk. Type \"new game\" to take another command.", Tone.Bad);
    }

    // ---- Harbour ----

    private void Moor(Port port)
    {
        DockedAt = port;
        port.Known = true;
        Ship.X = port.X;
        Ship.Y = port.Y;
        Ship.Speed = Ship.OrderedSpeed = 0;
        Ship.Anchored = false;
        Ship.Plot.Clear();
        Shots.Clear();
        Effects.Clear();
        Crew.ActionStations = false;
        TimeScale = 1;
        World.Reveal(port.X, port.Y, 90);
    }

    public int Price(int good) => DockedAt?.Prices[good] ?? 0;
    public int SellPrice(int good) => (int)Math.Floor(Price(good) * 0.92);
    public int RepairCost => (int)Math.Ceiling((100 - Ship.Hull) * 2 + Ship.Sections.Sum(s => (1 - s.Hp) * 30));

    public string Save() => JsonSerializer.Serialize(new SaveData
    {
        Seed = World.Seed, Port = DockedAt == null ? 0 : World.Ports.IndexOf(DockedAt), Money = Ship.Money, Hull = Ship.Hull,
        Fuel = Ship.Fuel, Food = Ship.Food, Shells = Ship.Shells, Powder = Ship.Powder, Sunk = ShipsSunk,
        Cargo = Ship.Cargo, Upgrades = Ship.Upgrades, Sections = Ship.Sections.Select(s => s.Hp).ToArray(),
        KnownPorts = World.Ports.Select(p => p.Known).ToArray(), KnownForts = World.Forts.Select(f => f.Known).ToArray(),
        FortHp = World.Forts.Select(f => f.Hp).ToArray(), Explored = World.Explored,
    }, SaveJson.Default.SaveData);

    public static Session? Load(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var d = JsonSerializer.Deserialize(json, SaveJson.Default.SaveData);
            if (d == null) return null;
            var g = new Session(d.Seed);
            var s = g.Ship;
            d.Cargo.CopyTo(s.Cargo, 0);
            d.Upgrades.CopyTo(s.Upgrades, 0);
            d.Explored.CopyTo(g.World.Explored, 0);
            for (int i = 0; i < d.Sections.Length; i++) s.Sections[i].Hp = d.Sections[i];
            for (int i = 0; i < d.KnownPorts.Length; i++) g.World.Ports[i].Known = d.KnownPorts[i];
            for (int i = 0; i < d.KnownForts.Length; i++) { g.World.Forts[i].Known = d.KnownForts[i]; g.World.Forts[i].Hp = d.FortHp[i]; }
            (s.Money, s.Hull, s.Fuel, s.Food) = (d.Money, d.Hull, d.Fuel, d.Food);
            (s.Shells, s.Powder, g.ShipsSunk) = (d.Shells, d.Powder, d.Sunk);
            g.Moor(g.World.Ports[d.Port]);
            g.Log.Clear();
            g.Say($"Welcome back. Alongside at {g.DockedAt!.Name}.", Tone.Good);
            return g;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or IndexOutOfRangeException)
        {
            return null; // A save from an older version is not worth crashing over.
        }
    }
}
