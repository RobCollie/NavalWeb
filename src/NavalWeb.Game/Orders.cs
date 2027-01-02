using System.Globalization;

namespace NavalWeb.Game;

/// <summary>Reads typed orders.</summary>
public sealed partial class Session
{
    private static readonly HashSet<string> Filler =
        ["to", "the", "at", "and", "then", "bearing", "range", "gun", "guns", "of", "a", "for", "please", "m", "metres", "meters", "degrees", "knots", "kn", "course", "heading"];

    public static readonly (string Order, string Meaning)[] OrderBook =
    [
        ("leave harbour", "Cast off and put to sea"),
        ("course 045", "Steer a compass course, 000 to 359"),
        ("speed 12 / ahead full, half, slow / stop", "Set engine speed"),
        ("plot 045 4000 090 2500", "Follow legs of bearing and distance in metres"),
        ("clear plot", "Forget the plotted course"),
        ("drop anchor / weigh anchor", "Hold position, or get under way"),
        ("fire fore 120 4000", "Fire fore, aft or all guns on a bearing and range"),
        ("fire B, then Tab", "Fill in a firing solution on contact B"),
        ("solve B", "Get a firing solution on contact B, ready to send"),
        ("action stations / stand down", "Keep every hand at their post, or let them eat and sleep"),
        ("ship", "Open or close the ship view at sea"),
        ("assign Toft Moss", "Swap the posts of two sailors"),
        ("report", "State of ship and contacts"),
        ("dock", "Enter a port within 800 m"),
        ("buy 10 shells / sell 5 grain", "Trade in harbour. Powder, fuel and food are sold too"),
        ("resupply", "Fill up on shells, powder, fuel and food"),
        ("repair / upgrade guns", "Yard work in harbour"),
        ("time 1, 2 or 4 / pause / resume", "Control the clock"),
        ("new game", "Start again in new waters"),
    ];

    /// <summary>Set when the player asks for a fresh campaign.</summary>
    public bool NewGameRequested { get; private set; }

    /// <summary>An order the bridge has written out, waiting for the player to send it.</summary>
    public string? Draft { get; private set; }

    public void Order(string input)
    {
        Draft = null;
        input = input.Trim();
        if (input.Length == 0) return;
        Say("> " + input, Tone.Order);
        var words = input.ToLowerInvariant().Split([' ', ',', ';', '.', '/', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 1 && words[0] is ("set" or "make")) words = words[1..];
        string head = words.Length > 0 ? words[0] : "";
        var args = words.Skip(1).Where(w => !Filler.Contains(w)).ToArray();

        switch (head)
        {
            case "new": NewGameRequested = true; return;
            case "help" or "orders" or "?":
                foreach (var (order, meaning) in OrderBook) Say($"{order}: {meaning}.");
                return;
        }
        if (Sunk) { Say("The ship is lost. Type \"new game\" to take another command.", Tone.Bad); return; }

        switch (head)
        {
            case "leave" or "cast" or "depart" or "sail" when DockedAt != null: LeaveHarbour(); break;
            case "course" or "steer" or "heading" or "come" or "helm": SetCourse(args); break;
            case "speed" or "ahead" or "engines": SetSpeed(args); break;
            case "full" or "half" or "slow": SetSpeed([head]); break;
            case "stop" or "halt": SetSpeed(["0"]); break;
            case "plot": PlotCourse(args); break;
            case "clear" or "cancel": Ship.Plot.Clear(); Say("Plot cleared. Holding the present course."); break;
            case "anchor" or "drop" or "lower": Anchor(true); break;
            case "weigh" or "raise" or "up": Anchor(false); break;
            case "fire" or "shoot": Fire(args); break;
            case "solve" or "solution" or "firing": Solve([.. args.Where(a => a != "solution")]); break;
            case "action" or "battle": Crew.ActionStations = true; Say("All hands to action stations.", Tone.Good); break;
            case "stand" or "relax": Crew.ActionStations = false; Say("Standing down. Meals and sleep may resume."); break;
            case "assign" or "swap": Assign(args); break;
            case "report" or "status" or "contacts": Report(); break;
            case "dock" or "moor" or "enter": Dock(); break;
            case "buy": Trade(args, true); break;
            case "sell": Trade(args, false); break;
            case "resupply" or "restock": Resupply(); break;
            case "repair": Repair(); break;
            case "upgrade": Upgrade(words.Skip(1).ToArray()); break;
            case "ship" or "chart":
                ShipView = head == "ship" && !ShipView;
                Say(DockedAt != null ? "The ship stays in view while we are in harbour." : ShipView ? "Ship view open." : "Ship view closed.");
                break;
            case "time": SetTime(args); break;
            case "pause": Paused = true; Say("The clock is stopped. Orders can still be given."); break;
            case "resume" or "unpause": Paused = false; Say("The clock is running."); break;
            default: Say($"\"{head}\" is not in the order book. Type \"help\" to see it.", Tone.Bad); break;
        }
    }

    private static bool Number(string word, out double value)
    {
        double factor = 1;
        if (word.EndsWith("km")) { word = word[..^2]; factor = 1000; }
        else if (word.EndsWith("kn")) word = word[..^2];
        else if (word.EndsWith('m')) word = word[..^1];
        bool ok = double.TryParse(word, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
        value *= factor;
        return ok;
    }

    private bool AtSea()
    {
        if (DockedAt == null) return true;
        Say("We are still in harbour. Type \"leave harbour\" first.", Tone.Bad);
        return false;
    }

    private bool InHarbour()
    {
        if (DockedAt != null) return true;
        Say("That has to wait until we are in harbour.", Tone.Bad);
        return false;
    }

    private void LeaveHarbour()
    {
        string from = DockedAt!.Name;
        DockedAt = null;
        FaceOpenWater();
        // A tug takes the ship clear of the harbour wall.
        double tow = Math.Min(10, World.ClearWater(Ship.X, Ship.Y, Ship.Heading, 20) / 2);
        Ship.X += Nav.Dx(Ship.Heading) * tow;
        Ship.Y += Nav.Dy(Ship.Heading) * tow;
        FaceOpenWater();
        // Enemies that wandered close while we were moored give the harbour mouth some room.
        foreach (var e in Enemies.Where(e => Nav.Dist(e.X, e.Y, Ship.X, Ship.Y) < 150))
        {
            (e.X, e.Y) = World.RandomSea(_rng);
            e.SeenAt = double.NegativeInfinity;
        }
        Ship.OrderedSpeed = 6;
        _warnedFood = _warnedFuel = false;
        Say($"Cast off from {from}. Making 6 knots on {Nav.Deg(Ship.Heading)}, towards open water.", Tone.Good);
    }

    private void SetCourse(string[] args)
    {
        if (!AtSea()) return;
        if (args.Length == 0 || !Number(args[0], out double deg) || deg > 360) { Say("Give a course from 000 to 359, like \"course 045\".", Tone.Bad); return; }
        Ship.Plot.Clear();
        Ship.OrderedCourse = Nav.Norm(deg);
        Say($"Coming to {Nav.Deg(deg)}.{(Ship.Anchored ? " The anchor is still down." : Ship.OrderedSpeed < 0.1 ? " Engines are stopped." : "")}");
    }

    private void SetSpeed(string[] args)
    {
        if (!AtSea()) return;
        double knots;
        switch (args.FirstOrDefault())
        {
            case "full" or null: knots = Ship.DesignSpeed; break;
            case "half": knots = Ship.DesignSpeed / 2; break;
            case "slow": knots = 4; break;
            case "stop": knots = 0; break;
            default:
                if (!Number(args[0], out knots)) { Say("Give a speed in knots, like \"speed 12\".", Tone.Bad); return; }
                break;
        }
        if (Ship.Anchored && knots > 0) { Say("The anchor is down. Type \"weigh anchor\" first.", Tone.Bad); return; }
        Ship.OrderedSpeed = Math.Min(knots, Ship.DesignSpeed);
        Say(knots <= 0 ? "Engines stopped." : $"Making revolutions for {Ship.OrderedSpeed:0} knots.");
    }

    private void PlotCourse(string[] args)
    {
        if (!AtSea()) return;
        if (args.Length < 2 || args.Length % 2 != 0) { Say("A plot is pairs of bearing and metres, like \"plot 045 4000 090 2500\".", Tone.Bad); return; }
        var legs = new List<(double X, double Y)>();
        double x = Ship.X, y = Ship.Y, total = 0;
        bool blocked = false;
        for (int i = 0; i < args.Length; i += 2)
        {
            if (!Number(args[i], out double deg) || !Number(args[i + 1], out double metres) || deg > 360 || metres <= 0)
            {
                Say($"Leg {i / 2 + 1} is unclear: \"{args[i]} {args[i + 1]}\".", Tone.Bad);
                return;
            }
            double d = metres / Nav.MetresPerPixel;
            double ex = x + Nav.Dx(deg) * d, ey = y + Nav.Dy(deg) * d;
            if (!World.InBounds(ex, ey)) { Say($"Leg {i / 2 + 1} runs off the chart.", Tone.Bad); return; }
            // Only warn about land that is already on the chart.
            for (double s = 0; s < d; s += 2)
            {
                double px = x + Nav.Dx(deg) * s, py = y + Nav.Dy(deg) * s;
                blocked |= World.IsLand(px, py) && World.IsExplored(px, py);
            }
            (x, y) = (ex, ey);
            legs.Add((x, y));
            total += metres;
        }
        if (blocked) { Say("That plot crosses charted land. Try another.", Tone.Bad); return; }
        Ship.Plot.Clear();
        Ship.Plot.AddRange(legs);
        if (Ship.OrderedSpeed < 1 && !Ship.Anchored) Ship.OrderedSpeed = Ship.DesignSpeed;
        Say($"Plotted {legs.Count} {(legs.Count == 1 ? "leg" : "legs")}, {total / 1000:0.0} km.{(Ship.Anchored ? " Weigh anchor to begin." : "")}", Tone.Good);
    }

    private void Anchor(bool down)
    {
        if (!AtSea()) return;
        if (Ship.Anchored == down) { Say(down ? "The anchor is already down." : "The anchor is already up."); return; }
        Ship.Anchored = down;
        if (down) { Ship.OrderedSpeed = 0; Say("Let go the anchor. Chain is running out."); }
        else
        {
            if (Ship.Plot.Count > 0) Ship.OrderedSpeed = Ship.DesignSpeed;
            Say("Anchor aweigh." + (Ship.Plot.Count > 0 ? " Following the plot." : ""));
        }
    }

    private void Fire(string[] args)
    {
        if (!AtSea()) return;
        string which = args.Length > 0 && !Number(args[0], out _) ? args[0] : "all";
        var nums = args.Where(a => Number(a, out _)).ToArray();
        if (nums.Length != 2) { Say("Give a bearing and a range, like \"fire fore 120 4000\".", Tone.Bad); return; }
        Number(nums[0], out double bearing);
        Number(nums[1], out double metres);
        double distance = metres / Nav.MetresPerPixel;
        if (distance < 4) { Say("That is too close. Minimum range is 200 m.", Tone.Bad); return; }
        if (distance > Ship.GunRange + 0.01) { Say($"Out of reach. Our guns carry {Nav.Metres(Ship.GunRange)} m.", Tone.Bad); return; }
        Gun[] guns;
        switch (which)
        {
            case "fore" or "forward" or "front" or "bow": guns = [Ship.Fore]; break;
            case "aft" or "rear" or "back" or "stern": guns = [Ship.Aft]; break;
            case "all" or "both" or "broadside": guns = [Ship.Fore, Ship.Aft]; break;
            default: Say($"There is no \"{which}\" gun. Use fore, aft or all.", Tone.Bad); return;
        }
        foreach (var gun in guns)
        {
            double relative = Math.Abs(Nav.Turn(Ship.Heading, bearing));
            if (gun == Ship.Aft) relative = 180 - relative;
            if (Ship[gun.Section].Hp < 0.25) { Say($"The {gun.Name} gun is out of action.", Tone.Bad); continue; }
            if (relative > 145) { Say($"The {gun.Name} gun cannot bear. The bridge is in the way.", Tone.Bad); continue; }
            if (!gun.Loaded) { Say($"The {gun.Name} gun is not loaded.", Tone.Bad); continue; }
            gun.Loaded = false;
            gun.Recoil = 1;
            double steady = 1 - 0.22 * Ship.Upgrades[4];
            double b = bearing + Gauss() * 0.7 * steady, d = distance * (1 + Gauss() * 0.015 * steady);
            Launch(Ship.X, Ship.Y, Ship.X + Nav.Dx(b) * d, Ship.Y + Nav.Dy(b) * d, Ship.GunDamage, true);
            Say($"{char.ToUpperInvariant(gun.Name[0])}{gun.Name[1..]} gun fired, {Nav.Deg(bearing)} at {metres:0} m.");
        }
    }

    public (double Bearing, double Range) Solution(Enemy e)
    {
        double flight = 0, x = e.X, y = e.Y;
        for (int i = 0; i < 4; i++)
        {
            flight = Nav.Dist(Ship.X, Ship.Y, x, y) / ShellSpeed;
            double lead = e.Speed * PixelsPerKnotSecond * flight;
            x = e.X + Nav.Dx(e.Heading) * lead;
            y = e.Y + Nav.Dy(e.Heading) * lead;
        }
        return (Nav.Bearing(Ship.X, Ship.Y, x, y), Nav.Dist(Ship.X, Ship.Y, x, y));
    }

    private void Solve(string[] args)
    {
        if (!AtSea()) return;
        string tag = args.LastOrDefault() ?? "";
        var target = Contacts.FirstOrDefault(e => tag == "" || char.ToLowerInvariant(e.Tag).ToString() == tag || e.Name.ToLowerInvariant() == tag);
        if (target == null) { Say("No such contact in sight.", Tone.Bad); return; }
        var (bearing, range) = Solution(target);
        string answer = $"Solution on {target.Title}: bearing {Nav.Deg(bearing)}, range {Nav.Metres(range)} m.";
        if (Nav.Metres(range) > Nav.Metres(Ship.GunRange)) { Say($"{answer} Out of reach for now.", Tone.Bad); return; }
        Draft = $"fire all {Nav.Deg(bearing)} {Nav.Metres(range)}";
        Say($"{answer} Press Enter to fire.", Tone.Good);
    }

    private void Assign(string[] args)
    {
        if (args.Length != 2) { Say("Name two sailors to swap, like \"assign Toft Moss\".", Tone.Bad); return; }
        var a = Crew.Hands.FirstOrDefault(h => h.Name.Equals(args[0], StringComparison.OrdinalIgnoreCase));
        var b = Crew.Hands.FirstOrDefault(h => h.Name.Equals(args[1], StringComparison.OrdinalIgnoreCase));
        if (a == null || b == null || a == b) { Say("No such pair aboard. The crew list has the names.", Tone.Bad); return; }
        Crew.Reassign(a, b);
        Say($"{a.Name} and {b.Name} are changing posts.");
    }

    private void Report()
    {
        var s = Ship;
        Say($"Hull {s.Hull:0} percent, fuel {s.Fuel:0}, food {s.Food:0}, shells {s.Shells}, powder {s.Powder}. {Crew.Wounded} wounded.");
        if (DockedAt != null) return;
        Say($"Heading {Nav.Deg(s.Heading)} at {s.Speed:0.0} knots{(s.Anchored ? ", at anchor" : "")}.");
        foreach (var e in Contacts)
            Say($"{e.Tag}: {e.Title}, bearing {Nav.Deg(Nav.Bearing(s.X, s.Y, e.X, e.Y))}, range {Nav.Metres(Nav.Dist(s.X, s.Y, e.X, e.Y))} m, course {Nav.Deg(e.Heading)} at {e.Speed:0} knots.");
    }

    private void Dock()
    {
        if (DockedAt != null) { Say($"We are already alongside at {DockedAt.Name}."); return; }
        var port = World.Ports.MinBy(p => Nav.Dist(p.X, p.Y, Ship.X, Ship.Y))!;
        double d = Nav.Dist(port.X, port.Y, Ship.X, Ship.Y);
        if (d > DockRange)
        {
            Say(port.Known ? $"{port.Name} is {Nav.Metres(d)} m away, bearing {Nav.Deg(Nav.Bearing(Ship.X, Ship.Y, port.X, port.Y))}. Come within 800 m." : "No port within 800 m.", Tone.Bad);
            return;
        }
        Moor(port);
        for (int g = 0; g < port.Prices.Length; g++)
            port.Prices[g] = Math.Max(2, (int)Math.Round(port.Prices[g] * (0.92 + _rng.NextDouble() * 0.16)));
        Crew.Rest();
        SaveRequested = true;
        Say($"Alongside at {port.Name}. The crew is rested and the log is saved.", Tone.Good);
    }

    public static readonly (string Name, int Price)[] Stores = [("shells", 4), ("powder", 3), ("fuel", 1), ("food", 2)];

    private int Room(string store) => store switch
    {
        "shells" => Ship.MaxAmmo - Ship.Shells,
        "powder" => Ship.MaxAmmo - Ship.Powder,
        "fuel" => (int)Math.Ceiling(Ship.MaxFuel - Ship.Fuel),
        _ => (int)Math.Ceiling(Ship.MaxFood - Ship.Food),
    };

    private void Trade(string[] args, bool buying)
    {
        if (!InHarbour()) return;
        string item = args.FirstOrDefault(a => !Number(a, out _) && a != "all" && a != "max") ?? "";
        string? amount = args.FirstOrDefault(a => Number(a, out _));
        double parsed = 1;
        if (amount != null) Number(amount, out parsed);
        int count = args.Contains("all") || args.Contains("max") ? int.MaxValue : (int)Math.Floor(Math.Min(parsed, 1e6));
        if (count < 1) { Say("Nothing to trade.", Tone.Bad); return; }

        int store = Array.FindIndex(Stores, s => s.Name == item || s.Name == item + "s");
        if (store >= 0)
        {
            if (!buying) { Say("The port does not buy back stores.", Tone.Bad); return; }
            var (name, price) = Stores[store];
            count = Math.Min(Math.Min(count, Room(name)), Ship.Money / price);
            if (count < 1) { Say(Room(name) < 1 ? $"We have all the {name} we can carry." : "We cannot afford that.", Tone.Bad); return; }
            switch (name)
            {
                case "shells": Ship.Shells += count; break;
                case "powder": Ship.Powder += count; break;
                case "fuel": Ship.Fuel = Math.Min(Ship.MaxFuel, Ship.Fuel + count); break;
                default: Ship.Food = Math.Min(Ship.MaxFood, Ship.Food + count); break;
            }
            Ship.Money -= count * price;
            Settled($"Bought {count} {name} for {count * price} crowns.");
            return;
        }
        int good = Array.FindIndex(Goods.All, g => g.Name == item);
        if (good < 0) { Say("The port does not deal in that.", Tone.Bad); return; }
        if (buying)
        {
            count = Math.Min(Math.Min(count, Ship.HoldSize - Ship.CargoCount), Ship.Money / Price(good));
            if (count < 1) { Say(Ship.CargoCount >= Ship.HoldSize ? "The hold is full." : "We cannot afford that.", Tone.Bad); return; }
            Ship.Cargo[good] += count;
            Ship.Money -= count * Price(good);
            Settled($"Bought {count} {item} for {count * Price(good)} crowns.");
        }
        else
        {
            count = Math.Min(count, Ship.Cargo[good]);
            if (count < 1) { Say($"There is no {item} in the hold.", Tone.Bad); return; }
            Ship.Cargo[good] -= count;
            Ship.Money += count * SellPrice(good);
            Settled($"Sold {count} {item} for {count * SellPrice(good)} crowns.");
        }
    }

    private void Resupply()
    {
        if (!InHarbour()) return;
        if (Stores.All(s => Room(s.Name) < 1)) { Say("Every store is full."); return; }
        foreach (var (name, _) in Stores)
            if (Room(name) > 0) Trade([name, "max"], true);
    }

    private void Settled(string text)
    {
        SaveRequested = true;
        Say(text, Tone.Good);
    }

    private void Repair()
    {
        if (!InHarbour()) return;
        int cost = RepairCost;
        if (cost == 0) { Say("The yard finds nothing to mend."); return; }
        if (Ship.Money <= 0) { Say("The yard wants payment first.", Tone.Bad); return; }
        // With too little money the yard does the share that was paid for.
        double share = Math.Min(1, Ship.Money / (double)cost);
        int paid = Math.Min(cost, Ship.Money);
        Ship.Hull += (100 - Ship.Hull) * share;
        foreach (var s in Ship.Sections) s.Hp += (1 - s.Hp) * share;
        Ship.Money -= paid;
        Settled(share >= 1 ? $"The ship is mended for {paid} crowns." : $"The yard did {paid} crowns of work. More is needed.");
    }

    private void Upgrade(string[] args)
    {
        if (!InHarbour()) return;
        string item = args.FirstOrDefault() ?? "";
        int i = Array.FindIndex(Ship.UpgradeNames, n => n == item || n == item + "s");
        if (i < 0) { Say($"The yard can work on {string.Join(", ", Ship.UpgradeNames)}.", Tone.Bad); return; }
        if (Ship.Upgrades[i] >= Ship.MaxUpgrade) { Say("That is already the best the yard can do.", Tone.Bad); return; }
        int cost = Ship.UpgradeCost(i);
        if (Ship.Money < cost) { Say($"That costs {cost} crowns. We have {Ship.Money}.", Tone.Bad); return; }
        Ship.Money -= cost;
        Ship.Upgrades[i]++;
        Settled($"The yard improved the {Ship.UpgradeNames[i]} for {cost} crowns.");
    }

    private void SetTime(string[] args)
    {
        if (args.Length == 0 || args[0] is not ("1" or "2" or "4")) { Say("The clock runs at 1, 2 or 4.", Tone.Bad); return; }
        TimeScale = int.Parse(args[0], CultureInfo.InvariantCulture);
        Paused = false;
        Say($"Clock at {TimeScale} times.");
    }
}
