namespace NavalWeb.Game;

/// <summary>A possible completion. Text that ends in a space needs more words before it can be sent.</summary>
public sealed record Suggestion(string Text, string Note)
{
    public bool Complete => !Text.EndsWith(' ');
}

/// <summary>Completes half-typed orders from what the bridge knows.</summary>
public sealed partial class Session
{
    public const double SightingKept = 120;
    private const int MaxSuggestions = 5;

    private sealed record Mark(string Bearing, int Range, string Note, string[] Words);

    public List<Suggestion> Suggest(string typed)
    {
        string text = typed.TrimStart().ToLowerInvariant();
        if (text.Length == 0) return [];
        return Candidates(text)
            .Where(c => c.Text != text && c.Text.StartsWith(text, StringComparison.Ordinal))
            .Concat(ByName(text))
            .DistinctBy(c => c.Text)
            .Take(MaxSuggestions)
            .ToList();
    }

    /// <summary>Ships seen within the last two minutes, freshest information first, then known forts.</summary>
    private IEnumerable<Mark> Targets()
    {
        foreach (var e in Sightings)
        {
            string[] words = [e.Tag.ToString().ToLowerInvariant(), e.Type.Name, e.Name.ToLowerInvariant()];
            string who = $"{e.Tag} {e.Type.Name}";
            if (CanSee(e))
            {
                var (bearing, range) = Solution(e);
                yield return new(Nav.Deg(bearing), Nav.Metres(range), $"{who}, firing solution", words);
            }
            yield return Fix(e.SeenX, e.SeenY, $"{who}, {(CanSee(e) ? "in sight" : "last seen" + Ago(e.SeenAt))}", words);
        }
        foreach (var f in World.Forts.Where(f => f.Alive && f.Known).OrderBy(f => Nav.Dist(Ship.X, Ship.Y, f.X, f.Y)))
            if (Nav.Dist(Ship.X, Ship.Y, f.X, f.Y) <= Ship.GunRange) yield return Fix(f.X, f.Y, f.Name, [.. f.Name.ToLowerInvariant().Split(' ')]);
    }

    private IEnumerable<Mark> Places() => World.Ports.Where(p => p.Known)
        .OrderBy(p => Nav.Dist(Ship.X, Ship.Y, p.X, p.Y))
        .Select(p => Fix(p.X, p.Y, p.Name, [p.Name.ToLowerInvariant()]));

    private Mark Fix(double x, double y, string note, string[] words) =>
        new(Nav.Deg(Nav.Bearing(Ship.X, Ship.Y, x, y)), Nav.Metres(Nav.Dist(Ship.X, Ship.Y, x, y)), note, words);

    /// <summary>A straight plot that stops 400 m off the quay, which is close enough to dock.</summary>
    private Suggestion PlotTo(Mark place)
    {
        int range = Math.Max(200, place.Range - 400);
        double bearing = double.Parse(place.Bearing, System.Globalization.CultureInfo.InvariantCulture), d = range / Nav.MetresPerPixel;
        bool open = World.ClearWater(Ship.X, Ship.Y, bearing, d) >= d;
        return new($"plot {place.Bearing} {range}", open ? $"Straight to {place.Note}" : $"{place.Note}, land in the way");
    }

    private string Ago(double at) => SeaTime - at < 1 ? "" : $" {SeaTime - at:0} s ago";

    private IEnumerable<Suggestion> FireOrders(string gun) => Targets().Select(t => new Suggestion($"fire {gun} {t.Bearing} {t.Range}",
        t.Range > Nav.Metres(Ship.GunRange) ? t.Note + ", out of reach" : t.Note));

    /// <summary>Lets a name stand in for the numbers: "fire aft b" or "course ravn".</summary>
    private IEnumerable<Suggestion> ByName(string text)
    {
        if (DockedAt != null || Sunk) return [];
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return [];
        string name = words[^1], head = words[0];
        bool Named(Mark m) => m.Words.Any(w => w.StartsWith(name, StringComparison.Ordinal));
        switch (head)
        {
            case "fire":
                string gun = words.Length > 2 ? words[1] : "all";
                if (gun is not ("all" or "fore" or "aft")) return [];
                return Targets().Where(Named).Select(t => new Suggestion($"fire {gun} {t.Bearing} {t.Range}", t.Note));
            case "course" when words.Length == 2:
                return Places().Concat(Targets()).Where(Named).Select(p => new Suggestion($"course {p.Bearing}", p.Note));
            case "plot" when words.Length == 2:
                return Places().Where(Named).Select(PlotTo);
            default: return [];
        }
    }

    private IEnumerable<Suggestion> Candidates(string text)
    {
        if (Sunk) return [new("new game", "Start again")];
        IEnumerable<Suggestion> list = DockedAt != null ? HarbourOrders() : SeaOrders();
        return list.Concat(AssignOrders(text)).Concat(
        [
            new("report", "State of ship and contacts"), new("help", "The order book"), new("new game", "Start again in new waters"),
        ]);
    }

    private IEnumerable<Suggestion> SeaOrders()
    {
        foreach (string gun in new[] { "all", "fore", "aft" })
            foreach (var shot in FireOrders(gun)) yield return shot;
        if (!Targets().Any()) yield return new("fire ", "Gun, bearing and metres");
        foreach (var e in Contacts) yield return new($"solve {char.ToLowerInvariant(e.Tag)}", $"Firing solution on {e.Title}");

        foreach (var p in Places()) yield return new($"course {p.Bearing}", $"{p.Note}, {p.Range} m");
        yield return new("speed ", "Knots");
        yield return new("ahead full", $"{Ship.DesignSpeed:0} knots");
        yield return new("ahead half", $"{Ship.DesignSpeed / 2:0} knots");
        yield return new("ahead slow", "4 knots");
        yield return new("stop", "Engines stopped");
        foreach (var p in Places()) yield return PlotTo(p);
        if (Ship.Plot.Count > 0) yield return new("clear plot", "Forget the plotted course");
        if (Ship.Anchored) yield return new("weigh anchor", "Get under way"); else yield return new("drop anchor", "Hold position");
        if (Crew.ActionStations) yield return new("stand down", "Let the crew eat and sleep");
        else yield return new("action stations", "Keep every hand at their post");
        if (World.Ports.Any(p => Nav.Dist(p.X, p.Y, Ship.X, Ship.Y) <= DockRange)) yield return new("dock", "Enter port");
        if (CanZoomOut) yield return new("zoom out", "Show more of the chart");
        if (CanZoomIn) yield return new("zoom in", "Look closer");
        yield return new("ship", ShipView ? "Close the ship view" : "Open the ship view");
        foreach (int t in new[] { 1, 2, 4 }) yield return new($"time {t}", "Clock speed");
        yield return Paused ? new("resume", "Start the clock") : new("pause", "Stop the clock");
    }

    private IEnumerable<Suggestion> HarbourOrders()
    {
        yield return new("leave harbour", "Put to sea");
        yield return new("resupply", "Fill every store");
        foreach (var (name, price) in Stores) yield return new($"buy max {name}", $"{price} each");
        for (int i = 0; i < Goods.All.Length; i++) yield return new($"buy max {Goods.All[i].Name}", $"{Price(i)} each");
        for (int i = 0; i < Goods.All.Length; i++)
            if (Ship.Cargo[i] > 0) yield return new($"sell all {Goods.All[i].Name}", $"{Ship.Cargo[i]} at {SellPrice(i)} each");
        yield return new("repair", $"{RepairCost} crowns");
        for (int i = 0; i < Ship.UpgradeNames.Length; i++)
            if (Ship.Upgrades[i] < Ship.MaxUpgrade) yield return new($"upgrade {Ship.UpgradeNames[i]}", $"{Ship.UpgradeCost(i)} crowns");
    }

    private IEnumerable<Suggestion> AssignOrders(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = words.Length > 1 ? Crew.Hands.FirstOrDefault(h => h.Name.ToLowerInvariant() == words[1]) : null;
        if (first == null) return Crew.Hands.Select(h => new Suggestion($"assign {h.Name.ToLowerInvariant()} ", Post(h)));
        return Crew.Hands.Where(h => h != first)
            .Select(h => new Suggestion($"assign {words[1]} {h.Name.ToLowerInvariant()}", $"Swap with the {Post(h)}"));
    }

    /// <summary>A sailor's job in words, such as "fore loader".</summary>
    public string Post(Sailor h)
    {
        string where = h.Gun == null ? "" : h.Gun.Name + " ";
        return h.Role switch
        {
            Role.Captain => "captain", Role.Engineer => "engineer", Role.Cook => "cook",
            Role.Loader => where + "loader", Role.ShellHand => where + "shells", _ => where + "powder",
        };
    }
}
