namespace NavalWeb.Game;

/// <summary>Anything a gun can be told to shoot at.</summary>
public abstract class Target(double hp)
{
    public double X, Y, Hp = hp;
    public double FullHp { get; } = hp;
    public bool Alive => Hp > 0;
    public int Percent => (int)Math.Ceiling(100 * Math.Max(0, Hp) / FullHp);
    /// <summary>The full name, such as "gunboat Gorgon".</summary>
    public abstract string Title { get; }
    /// <summary>What to type in an order: a contact's letter or the last word of a fort's name.</summary>
    public abstract string Call { get; }
    /// <summary>Everything else it answers to, in lower case.</summary>
    public abstract string[] Names { get; }
    /// <summary>How far from the middle a shell still counts as a hit.</summary>
    public abstract double Size { get; }
}

public enum GunState { Idle, Engaging, CannotBear, OutOfReach, Hidden, Disabled }

/// <summary>Shells fired together. Their hits are reported as one.</summary>
public sealed class Salvo(bool ours, string gun)
{
    public bool Ours { get; } = ours;
    public string Gun { get; } = gun;
    public int InFlight, Hits;
    public Target? Struck;
    public List<string> Sections { get; } = [];
}

public sealed class Shot
{
    public double X, Y, FromX, FromY, ToX, ToY, Age, Flight, Damage;
    public required Salvo Salvo { get; init; }
    public bool Ours => Salvo.Ours;
}

/// <summary>Guns are given a target and keep firing at it. Steering the ship so that they can is the player's job.</summary>
public sealed partial class Session
{
    public const double ShellSpeed = 70, HitRadius = 4.5;
    /// <summary>Degrees either side of dead ahead that the fore gun covers, and of dead astern for the aft gun.</summary>
    public const double Arc = 145;
    private const int SalvoSize = 3;

    // ---- Giving targets ----

    /// <summary>What can be given as a target now: recent contacts, nearest first, then forts on the chart.</summary>
    public IEnumerable<Target> Targets => Sightings.Cast<Target>()
        .Concat(World.Forts.Where(f => f.Alive && f.Known).OrderBy(f => Nav.Dist(Ship.X, Ship.Y, f.X, f.Y)));

    private Target? FindTarget(string[] words) => words.Length == 0
        ? Contacts.FirstOrDefault()
        : Targets.FirstOrDefault(t => t.Call.Equals(words[^1], StringComparison.OrdinalIgnoreCase))
            ?? Targets.FirstOrDefault(t => t.Names.Contains(words[^1]));

    private Gun[]? FindGuns(string word) => word switch
    {
        "fore" or "forward" or "front" or "bow" => Ship.Guns.Where(g => g.IsFore).ToArray(),
        "aft" or "rear" or "back" or "stern" => Ship.Guns.Where(g => !g.IsFore).ToArray(),
        "all" or "both" or "broadside" => Ship.Guns,
        _ => null,
    };

    private void Fire(string[] args)
    {
        if (!AtSea()) return;
        var guns = args.Length > 0 ? FindGuns(args[0]) : null;
        string[] name = guns == null ? args : args[1..];
        if (name.Any(w => char.IsDigit(w[0])))
        {
            Say("The guns take a target now, not a bearing. Try \"fire fore b\" for contact B.", Tone.Bad);
            return;
        }
        if (FindTarget(name) is not { } target)
        {
            Say(name.Length == 0 ? "There is no enemy in sight to fire at." : $"We see no \"{string.Join(' ', name)}\".", Tone.Bad);
            return;
        }
        foreach (var gun in guns ?? Ship.Guns)
        {
            gun.Target = target;
            gun.State = GunState.Idle;
            Report(gun, Judge(gun, target));
        }
    }

    private void HoldFire(string[] args)
    {
        var guns = args.Select(FindGuns).FirstOrDefault(g => g != null) ?? Ship.Guns;
        foreach (var gun in guns) Release(gun);
        Say(guns.Length == Ship.Guns.Length ? "All guns holding fire." : $"Holding fire {guns[0].Side}.");
    }

    private static void Release(Gun gun)
    {
        gun.Target = null;
        gun.State = GunState.Idle;
    }

    // ---- Following targets ----

    private GunState Judge(Gun gun, Target target)
    {
        // A little slack, so that a target on the very edge does not come and go every second.
        bool held = gun.State == GunState.Engaging;
        if (gun.Room.Hp < 0.25) return GunState.Disabled;
        if (target is Enemy e && !CanSee(e)) return GunState.Hidden;
        if (Nav.Dist(Ship.X, Ship.Y, target.X, target.Y) > Ship.GunRange - (held ? 0 : 3)) return GunState.OutOfReach;
        return Off(gun, Nav.Bearing(Ship.X, Ship.Y, target.X, target.Y)) > Arc - (held ? 0 : 4) ? GunState.CannotBear : GunState.Engaging;
    }

    /// <summary>Degrees between where a gun points at rest and a bearing.</summary>
    private double Off(Gun gun, double bearing)
    {
        double turn = Math.Abs(Nav.Turn(Ship.Heading, bearing));
        return gun.IsFore ? turn : 180 - turn;
    }

    /// <summary>Whether the bridge leaves a gun free to fire on a bearing.</summary>
    public bool Bears(Gun gun, double bearing) => Off(gun, bearing) <= Arc;

    /// <summary>The smallest change of course that lets a gun bear comfortably.</summary>
    private double CourseToBear(Gun gun, double bearing)
    {
        double side = Nav.Turn(Ship.Heading, bearing) < 0 ? -1 : 1, clear = Arc - 15;
        return Nav.Norm(bearing - side * (gun.IsFore ? clear : 180 - clear));
    }

    /// <summary>Notes a gun's new state, and tells the bridge if it matters.</summary>
    private void Report(Gun gun, GunState now)
    {
        var was = gun.State;
        if (now == was || gun.Target is not { } target) return;
        gun.State = now;
        // Guns on the same side see the same things. The first one speaks for both.
        bool alone = !Ship.Guns.Any(o => o != gun && o.IsFore == gun.IsFore);
        if (now != GunState.Disabled && Ship.Guns.Any(o => o != gun && o.IsFore == gun.IsFore && o.Target == target && o.State == now)) return;
        string called = now == GunState.Disabled || alone ? gun.Name + " gun" : gun.Side + " guns";
        string name = char.ToUpperInvariant(called[0]) + called[1..], has = called.EndsWith('s') ? "have" : "has", the = target is Fort ? target.Title : $"the {target.Title}";
        switch (now)
        {
            case GunState.Engaging:
                Say(was switch
                {
                    GunState.Idle => $"{name} engaging {the}.",
                    GunState.CannotBear => $"{name} can bear on {the}. Opening fire.",
                    _ => $"{name} {has} {the} in range. Opening fire.",
                }, Tone.Good);
                break;
            case GunState.CannotBear:
                double course = CourseToBear(gun, Nav.Bearing(Ship.X, Ship.Y, target.X, target.Y));
                Say($"{name} {(was == GunState.Engaging ? "can no longer" : "cannot")} bear on {the}. Course {Nav.Deg(course)} would clear it.", Tone.Bad);
                break;
            case GunState.OutOfReach: Say($"{name} cannot reach {the}. Close to {Nav.Metres(Ship.GunRange)} m.", Tone.Bad); break;
            case GunState.Disabled: Say($"{name} is out of action.", Tone.Bad); break;
            case GunState.Hidden when was == GunState.Idle: Say($"{name} will open fire when {the} is back in sight."); break;
        }
    }

    private void Serve(Gun gun)
    {
        if (gun.Target is not { } target) return;
        if (!target.Alive || target is Enemy e && !Sightings.Contains(e))
        {
            if (target.Alive) Say($"The {gun.Name} gun has given up on the {target.Title}.");
            Release(gun);
            return;
        }
        Report(gun, Judge(gun, target));
        if (gun.State != GunState.Engaging || !gun.Loaded) return;
        gun.Loaded = false;
        gun.Recoil = 1;
        var (bearing, range) = Lead(target);
        double steady = 1 - 0.2 * Ship.Upgrades[4];
        FireSalvo(new(true, gun.Name), Ship.X, Ship.Y, bearing, range, SalvoSize, Ship.GunDamage / SalvoSize * 1.25,
            (2 + range * 0.07) * steady, (1 + range * 0.03) * steady);
    }

    /// <summary>Where a shell fired now would meet the target.</summary>
    public (double Bearing, double Range) Lead(Target target)
    {
        double x = target.X, y = target.Y;
        for (int i = 0; i < 4 && target is Enemy; i++)
        {
            var e = (Enemy)target;
            double lead = e.Speed * PixelsPerKnotSecond * Nav.Dist(Ship.X, Ship.Y, x, y) / ShellSpeed;
            x = e.X + Nav.Dx(e.Heading) * lead;
            y = e.Y + Nav.Dy(e.Heading) * lead;
        }
        return (Nav.Bearing(Ship.X, Ship.Y, x, y), Nav.Dist(Ship.X, Ship.Y, x, y));
    }

    // ---- Shells ----

    private void EnemyFire(double x, double y, int shells, double damage)
    {
        double range = Nav.Dist(x, y, Ship.X, Ship.Y), lead = Ship.Speed * PixelsPerKnotSecond * range / ShellSpeed;
        double tx = Ship.X + Nav.Dx(Ship.Heading) * lead, ty = Ship.Y + Nav.Dy(Ship.Heading) * lead;
        FireSalvo(new(false, ""), x, y, Nav.Bearing(x, y, tx, ty), Nav.Dist(x, y, tx, ty), shells, damage, 3 + range * 0.08, 3 + range * 0.05);
    }

    /// <summary>Shells spread more along the line of fire than across it, as naval guns did.</summary>
    private void FireSalvo(Salvo salvo, double x, double y, double bearing, double range, int shells, double damage, double along, double across)
    {
        for (int i = 0; i < shells; i++)
        {
            double far = Math.Max(3, range + Gauss() * along), side = Gauss() * across;
            double tx = x + Nav.Dx(bearing) * far - Nav.Dy(bearing) * side, ty = y + Nav.Dy(bearing) * far + Nav.Dx(bearing) * side;
            Shots.Add(new Shot
            {
                Salvo = salvo, X = x, Y = y, FromX = x, FromY = y, ToX = tx, ToY = ty, Damage = damage,
                Flight = Math.Max(0.3, Nav.Dist(x, y, tx, ty) / ShellSpeed),
            });
            salvo.InFlight++;
        }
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
        bool hit = s.Ours ? StrikeTarget(s) : StrikeUs(s);
        if (hit) s.Salvo.Hits++;
        Effects.Add(new Effect { X = s.ToX, Y = s.ToY, Life = hit ? 1.2 : 0.9, Fire = hit || World.IsLand(s.ToX, s.ToY) });
        if (--s.Salvo.InFlight == 0 && s.Salvo.Hits > 0) Tally(s.Salvo);
    }

    private bool StrikeTarget(Shot s)
    {
        var target = Enemies.Cast<Target>().Concat(World.Forts.Where(f => f.Alive))
            .Where(t => Nav.Dist(t.X, t.Y, s.ToX, s.ToY) <= HitRadius + t.Size)
            .MinBy(t => Nav.Dist(t.X, t.Y, s.ToX, s.ToY));
        if (target == null) return false;
        s.Salvo.Struck = target;
        target.Hp -= s.Damage;
        if (!target.Alive) Destroyed(target);
        return true;
    }

    private void Destroyed(Target target)
    {
        Effects.Add(new Effect { X = target.X, Y = target.Y, Life = 2.5, Fire = true });
        if (target is Enemy e)
        {
            Enemies.Remove(e);
            ShipsSunk++;
            Ship.Money += e.Type.Bounty;
            Say($"The {e.Title} is going down. Prize money: {e.Type.Bounty} crowns.", Tone.Good);
        }
        else
        {
            Ship.Money += 500;
            Say($"{target.Title} is silenced. Reward: 500 crowns.", Tone.Good);
        }
    }

    private bool StrikeUs(Shot s)
    {
        if (DockedAt != null || Sunk || Nav.Dist(Ship.X, Ship.Y, s.ToX, s.ToY) > HitRadius + 1) return false;
        double damage = s.Damage * (1 - 0.15 * Ship.Upgrades[2]) * Ship.BaseLength / (Ship.BaseLength + Ship.Extra);
        var section = Ship.Sections[_rng.Next(Ship.Sections.Length)];
        section.Hp = Math.Max(0, section.Hp - damage * 0.03);
        section.Flash = 1.2;
        Ship.Hull -= damage * 0.8;
        if (!s.Salvo.Sections.Contains(section.Name)) s.Salvo.Sections.Add(section.Name);
        foreach (var h in Crew.Hands.Where(h => h.Fit && h.X >= section.Left && h.X < section.Right))
        {
            if (_rng.NextDouble() > 0.25) continue;
            h.Health = 0.1;
            Say($"{h.Name} is wounded and making for a bunk.", Tone.Bad);
        }
        return true;
    }

    /// <summary>Reports a salvo once its last shell is down.</summary>
    private void Tally(Salvo salvo)
    {
        string hits = salvo.Hits == 1 ? "One hit" : $"{salvo.Hits} hits";
        if (salvo.Ours)
        {
            if (salvo.Struck is { Alive: true } t) Say($"{hits} by the {salvo.Gun} gun on {(t is Fort ? "" : "the ")}{t.Title}. {t.Percent} percent left.", Tone.Good);
            return;
        }
        string where = string.Join(" and the ", salvo.Sections);
        Say($"{hits} on us, in the {where}! Hull at {Math.Max(0, (int)Math.Ceiling(Ship.Hull))} percent.", Tone.Bad);
        CheckHull();
    }
}
