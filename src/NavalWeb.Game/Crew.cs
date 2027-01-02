namespace NavalWeb.Game;

/// <summary>Runs the people aboard: ammunition supply, meals, sleep, wounds and repairs.</summary>
public sealed class Crew
{
    private static readonly string[] Names =
    [
        "Holm", "Bech", "Juhl", "Krogh", "Lind", "Moss", "Ness", "Ravn", "Skov", "Toft", "Dahl", "Friis", "Gram", "Hauge", "Iver",
        "Kjær", "Lund", "Munk", "Nyrup", "Olsen", "Pagh", "Riis", "Sand", "Tang", "Ulrik", "Vang", "Wium", "Bach", "Vind",
        "Storm", "Ager", "Birk",
    ];

    /// <summary>Seconds for one fresh loader to load a gun. This sets the pace of our fire.</summary>
    private const double RamTime = 9;

    private readonly Ship _ship;
    private readonly Random _rng;
    public List<Sailor> Hands { get; } = [];
    public bool ActionStations { get; set; }

    public Crew(Ship ship, Random rng)
    {
        (_ship, _rng) = (ship, rng);
        Muster();
    }

    /// <summary>Puts a hand at every post the ship has now, and a second one if there are bunk beds for them.</summary>
    public void Muster()
    {
        foreach (var h in Hands) StowLoad(h);
        Hands.Clear();
        for (int watch = 0; watch < (_ship.HasBunkRoom ? 2 : 1); watch++)
        {
            int aside = watch * -7;
            var bridge = _ship[SectionId.Bridge];
            int engines = _ship[SectionId.Engines].Left;
            Sign(Role.Captain, null, bridge.Right - 12 + aside, Deck.BridgeFloor);
            Sign(Role.Engineer, null, engines + 20 + aside, Deck.PowderFloor);
            Sign(Role.Engineer, null, engines + 44 + aside, Deck.PowderFloor);
            foreach (var gun in new[] { _ship.Aft, _ship.Fore, _ship.UpperAft, _ship.UpperFore }.OfType<Gun>())
            {
                int x = gun.Room.Left, magazine = gun.IsFore ? x + 18 : x + 34;
                Sign(Role.Loader, gun, x + 26 + aside, Deck.LoaderFloor);
                Sign(Role.ShellHand, gun, magazine + aside, Deck.ShellFloor);
                Sign(Role.PowderHand, gun, magazine + aside, Deck.PowderFloor);
            }
            Sign(Role.Cook, null, _ship[SectionId.Canteen].Left + 24 + aside, Deck.ShellFloor);
        }

        void Sign(Role role, Gun? gun, double x, int floor) => Hands.Add(new(_ship, Names[Hands.Count % Names.Length], role, gun, x, floor)
        {
            Bunk = Hands.Count, Hunger = _rng.NextDouble() * 0.5, Fatigue = _rng.NextDouble() * 0.5,
        });
    }

    /// <summary>Anything in hand goes back to the magazine.</summary>
    private void StowLoad(Sailor h)
    {
        if (h.Carrying == Load.Shell) _ship.Shells++;
        if (h.Carrying == Load.Powder) _ship.Powder++;
        h.Carrying = Load.None;
    }

    public int EngineersOnDuty => Hands.Count(h => h.Role == Role.Engineer && h.AtPost);
    public bool BridgeManned => Hands.Any(h => h.Role == Role.Captain && h.AtPost);
    public int Wounded => Hands.Count(h => !h.Fit);

    public void Rest()
    {
        foreach (var h in Hands)
        {
            h.Hunger = 0; h.Fatigue = 0; h.Health = 1; h.Duty = Duty.Station; h.Timer = 0;
        }
    }

    /// <summary>In harbour nobody tires, and meals are had ashore.</summary>
    public void Update(double dt, bool inHarbour = false)
    {
        double wear = inHarbour ? 0 : dt;
        foreach (var h in Hands)
        {
            h.Moving = false;
            if (h.Duty != Duty.Sleeping && h.Duty != Duty.Sickbay) h.Fatigue = Math.Min(1, h.Fatigue + wear / 420);
            h.Hunger = Math.Min(1, h.Hunger + wear / 300);
            ChooseDuty(h);
            switch (h.Duty)
            {
                case Duty.Station: Work(h, dt); break;
                case Duty.Eating: Eat(h, dt); break;
                case Duty.Repairing: Repair(h, dt); break;
                default: LieDown(h, dt); break;
            }
        }
        foreach (var g in _ship.Guns) g.Recoil = Math.Max(0, g.Recoil - dt * 2);
    }

    private void ChooseDuty(Sailor h)
    {
        if (!h.Fit) { SetDuty(h, Duty.Sickbay); return; }
        if (h.Duty == Duty.Sickbay) { if (h.Health >= 1) SetDuty(h, Duty.Station); return; }
        if (ActionStations) { SetDuty(h, Duty.Station); return; }
        if (h.Duty is Duty.Eating or Duty.Sleeping) return;
        if (h.Fatigue > 0.8) SetDuty(h, Duty.Sleeping);
        else if (h.Hunger > 0.7 && _ship.Food >= 1) SetDuty(h, Duty.Eating);
        else if (h.Gun is { } gun && GunIdle(gun) && h.Carrying == Load.None && WorstDamage() != null) SetDuty(h, Duty.Repairing);
        else if (h.Duty == Duty.Repairing) SetDuty(h, Duty.Station);
    }

    private static void SetDuty(Sailor h, Duty duty)
    {
        if (h.Duty == duty) return;
        h.Duty = duty;
        h.Timer = 0;
    }

    private bool GunIdle(Gun g) =>
        g.Loaded && (g.ShellsUp >= Gun.RackSize || _ship.Shells == 0) && (g.PowderUp >= Gun.RackSize || _ship.Powder == 0);

    private Section? WorstDamage() => _ship.Sections.Where(s => s.Hp < 0.6).MinBy(s => s.Hp);

    private void Work(Sailor h, double dt)
    {
        switch (h.Role)
        {
            case Role.Loader: Ram(h, dt); break;
            case Role.ShellHand: Fetch(h, Load.Shell, dt); break;
            case Role.PowderHand: Fetch(h, Load.Powder, dt); break;
            default: h.MoveTo(h.PostX, h.PostFloor, dt); break;
        }
    }

    private void Ram(Sailor h, double dt)
    {
        var g = h.Gun!;
        if (!h.MoveTo(h.PostX, h.PostFloor, dt) || g.Loaded || g.Room.Hp < 0.25) return;
        if (g.Ramming <= 0)
        {
            if (g.ShellsUp == 0 || g.PowderUp == 0) return;
            g.ShellsUp--;
            g.PowderUp--;
            g.Ramming = RamTime;
        }
        g.Ramming -= dt * h.Vigour;
        if (g.Ramming <= 0) { g.Ramming = 0; g.Loaded = true; }
    }

    private void Fetch(Sailor h, Load kind, double dt)
    {
        var g = h.Gun!;
        if (h.Carrying == kind)
        {
            bool full = (kind == Load.Shell ? g.ShellsUp : g.PowderUp) >= Gun.RackSize;
            double rackX = g.Room.Middle + (kind == Load.Shell ? -12 : 12);
            if (!h.MoveTo(rackX, Deck.LoaderFloor, dt) || full) return;
            if (kind == Load.Shell) g.ShellsUp++; else g.PowderUp++;
            h.Carrying = Load.None;
            return;
        }
        if (!h.MoveTo(h.PostX, h.PostFloor, dt)) return;
        int up = kind == Load.Shell ? g.ShellsUp : g.PowderUp;
        int stock = kind == Load.Shell ? _ship.Shells : _ship.Powder;
        if (up >= Gun.RackSize || stock == 0) return;
        h.Timer += dt * h.Vigour;
        if (h.Timer < 0.6) return;
        h.Timer = 0;
        h.Carrying = kind;
        if (kind == Load.Shell) _ship.Shells--; else _ship.Powder--;
    }

    private void Eat(Sailor h, double dt)
    {
        if (!h.MoveTo(_ship[SectionId.Canteen].Left + 6 + h.Bunk % 5 * 8, Deck.LoaderFloor, dt)) return;
        h.Timer += dt * (_ship[SectionId.Canteen].Hp < 0.25 ? 0.4 : 1);
        if (h.Timer < 6) return;
        if (_ship.Food >= 1) { _ship.Food -= 1; h.Hunger = 0; }
        SetDuty(h, Duty.Station);
    }

    private void LieDown(Sailor h, double dt)
    {
        var (x, floor, _) = _ship.Berth(h.Bunk);
        if (!h.MoveTo(x, floor, dt)) return;
        double comfort = _ship[SectionId.Bunks].Hp < 0.25 ? 0.4 : 1;
        h.Fatigue = Math.Max(0, h.Fatigue - dt / 22 * comfort);
        if (h.Duty == Duty.Sickbay) h.Health = Math.Min(1, h.Health + dt / 60 * comfort);
        else if (h.Fatigue <= 0) SetDuty(h, Duty.Station);
    }

    private void Repair(Sailor h, double dt)
    {
        var s = WorstDamage();
        if (s == null) { SetDuty(h, Duty.Station); return; }
        if (h.MoveTo(s.Middle + h.Bunk % 3 * 6 - 6, Deck.LoaderFloor + h.Bunk % 2, dt))
            s.Hp = Math.Min(0.6, s.Hp + dt * 0.015 * h.Vigour);
    }

    public void Reassign(Sailor a, Sailor b)
    {
        (a.Role, b.Role) = (b.Role, a.Role);
        (a.Gun, b.Gun) = (b.Gun, a.Gun);
        (a.PostX, b.PostX) = (b.PostX, a.PostX);
        (a.PostFloor, b.PostFloor) = (b.PostFloor, a.PostFloor);
        foreach (var h in new[] { a, b })
        {
            StowLoad(h);
            h.Timer = 0;
        }
    }
}
