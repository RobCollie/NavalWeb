using NavalWeb.Game;

namespace NavalWeb.Tests;

public class SessionTests
{
    private static Session AtSea(int seed = 7)
    {
        var g = new Session(seed);
        g.Order("leave harbour");
        g.Enemies.Clear();
        return g;
    }

    private static void Run(Session g, double seconds)
    {
        for (double t = 0; t < seconds; t += 0.05) g.Update(0.05);
    }

    private static string Last(Session g) => g.Log[^1].Text;

    [Fact]
    public void Every_seed_has_reachable_ports_and_forts()
    {
        for (int seed = 1; seed <= 25; seed++)
        {
            var w = new World(seed);
            Assert.Equal(6, w.Ports.Count);
            Assert.True(w.Forts.Count >= 3, $"seed {seed} has {w.Forts.Count} forts");
            Assert.All(w.Ports, p => Assert.True(w.IsOpenSea(p.X, p.Y)));
        }
    }

    [Theory]
    [InlineData(0, 0, 0, -10, 0)]
    [InlineData(0, 0, 10, 0, 90)]
    [InlineData(0, 0, 0, 10, 180)]
    [InlineData(0, 0, -10, 0, 270)]
    public void Bearings_follow_the_compass(double x1, double y1, double x2, double y2, double expected) =>
        Assert.Equal(expected, Nav.Bearing(x1, y1, x2, y2), 6);

    [Fact]
    public void Leaving_harbour_gets_the_ship_moving()
    {
        var g = AtSea();
        var (x, y) = (g.Ship.X, g.Ship.Y);
        Run(g, 10);
        Assert.Null(g.DockedAt);
        Assert.True(Nav.Dist(x, y, g.Ship.X, g.Ship.Y) > 5);
    }

    [Fact]
    public void Casting_off_never_runs_the_ship_aground()
    {
        for (int seed = 1; seed <= 40; seed++)
        {
            var g = AtSea(seed);
            Run(g, 12);
            Assert.DoesNotContain(g.Log, l => l.Text.StartsWith("Aground") || l.Text.StartsWith("Shoal"));
            Assert.True(g.Ship.Speed > 4, $"seed {seed} is stuck");
        }
    }

    [Fact]
    public void A_plot_is_followed_to_its_end()
    {
        var g = AtSea();
        Run(g, 8);
        double bearing = Enumerable.Range(0, 24).Select(i => i * 15.0).MaxBy(b => g.World.ClearWater(g.Ship.X, g.Ship.Y, b, 60));
        double tx = g.Ship.X + Nav.Dx(bearing) * 30, ty = g.Ship.Y + Nav.Dy(bearing) * 30;
        g.Order($"plot {Nav.Deg(bearing)} 1500");
        Assert.Single(g.Ship.Plot);
        Run(g, 60);
        Assert.Empty(g.Ship.Plot);
        Assert.InRange(Nav.Dist(g.Ship.X, g.Ship.Y, tx, ty), 0, 12);
    }

    [Fact]
    public void A_half_typed_plot_is_drawn_leg_by_leg()
    {
        var g = AtSea();
        Run(g, 8);
        Assert.Null(g.ReadDraft());
        g.Writing = "plot";
        Assert.Null(g.ReadDraft());
        double open = Enumerable.Range(0, 24).Select(i => i * 15.0).MaxBy(b => g.World.ClearWater(g.Ship.X, g.Ship.Y, b, 300));

        g.Writing = $"plot {Nav.Deg(open)}";
        var d = g.ReadDraft()!;
        Assert.Empty(d.Legs);
        Assert.Equal((g.Ship.X, g.Ship.Y, open), (d.RayX, d.RayY, d.Bearing));

        g.Writing = $"plot {Nav.Deg(open)} 1000 {Nav.Deg(open + 90)}";
        d = g.ReadDraft()!;
        Assert.Single(d.Legs);
        Assert.Equal(20, Nav.Dist(g.Ship.X, g.Ship.Y, d.RayX, d.RayY), 6);
        Assert.Equal(Nav.Norm(open + 90), d.Bearing);

        g.Writing = $"plot {Nav.Deg(open)} 90000";
        Assert.True(g.ReadDraft()!.Legs[0].Blocked);
        g.Writing = $"course {Nav.Deg(open)}";
        Assert.NotNull(g.ReadDraft());
        g.Writing = "fire all 090 3000";
        Assert.Null(g.ReadDraft());
    }

    [Fact]
    public void Plots_over_uncharted_land_are_refused()
    {
        var g = AtSea();
        double b = Enumerable.Range(0, 72).Select(i => i * 5.0).First(b =>
        {
            double d = g.World.ClearWater(g.Ship.X, g.Ship.Y, b, 400);
            double x = g.Ship.X + Nav.Dx(b) * d, y = g.Ship.Y + Nav.Dy(b) * d;
            return d > 2 && g.World.IsLand(x, y) && g.World.InBounds(x + Nav.Dx(b) * 20, y + Nav.Dy(b) * 20);
        });
        double clear = g.World.ClearWater(g.Ship.X, g.Ship.Y, b, 400);
        g.Order($"plot {Nav.Deg(b)} {Nav.Metres(clear + 10)}");
        Assert.Contains("meets land after", Last(g));
        Assert.Empty(g.Ship.Plot);
    }

    [Fact]
    public void Every_zoom_level_draws_and_points_true()
    {
        var g = AtSea();
        g.Writing = "plot 045 2000 120 3000 200";
        var painter = new Painter();
        foreach (var (w, h, x0, y0) in new[] { (1280, 720, 950, 630), (1920, 1080, 10, 10), (390, 844, 950, 10), (1280, 720, 480, 320) })
        {
            (g.Ship.X, g.Ship.Y) = (x0, y0);
            painter.Resize(View.Fit(w, h, 1));
            while (g.CanZoomIn) g.ZoomBy(-1);
            for (; ; g.ZoomBy(1))
            {
                painter.Draw(g);
                Assert.DoesNotContain(0, painter.Surface.Pixels);
                var (px, py) = painter.ToPicture(g.Ship.X, g.Ship.Y);
                Assert.InRange(px, painter.Width * 0.33 - 1, painter.Width * 0.67 + 1);
                Assert.InRange(py, painter.MapHeight * 0.15 - 1, painter.MapHeight * 0.62 + 1);
                var (x, y) = painter.ToWorld(px, py);
                Assert.Equal(0, Nav.Dist(g.Ship.X, g.Ship.Y, x, y), 6);
                Assert.True(g.OverShip(x, y));
                if (!g.CanZoomOut) break;
            }
        }
        g.Order("zoom out");
        Assert.Contains("smallest", Last(g));
        g.Order("zoom in");
        Assert.Equal(2, g.Zoom);
    }

    [Fact]
    public void Anchor_stops_the_ship()
    {
        var g = AtSea();
        Run(g, 5);
        g.Order("drop anchor");
        Run(g, 5);
        Assert.Equal(0, g.Ship.Speed);
        g.Order("speed 10");
        Assert.Contains("weigh anchor", Last(g));
        g.Order("raise the anchor");
        g.Order("speed 10");
        Assert.Equal(10, g.Ship.OrderedSpeed);
    }

    [Fact]
    public void The_lookout_warns_before_the_ship_runs_aground()
    {
        var g = AtSea();
        Run(g, 8);
        double toLand = Enumerable.Range(0, 72).Select(i => i * 5.0)
            .First(b =>
            {
                double d = g.World.ClearWater(g.Ship.X, g.Ship.Y, b, 300);
                return d > 20 && g.World.IsLand(g.Ship.X + Nav.Dx(b) * d, g.Ship.Y + Nav.Dy(b) * d);
            });
        g.Ship.Heading = g.Ship.OrderedCourse = toLand;
        g.Order("ahead full");
        for (int i = 0; i < 2400 && !g.Log.Any(l => l.Text.StartsWith("Aground")); i++) Run(g, 0.05);
        int aground = g.Log.FindIndex(l => l.Text.StartsWith("Aground"));
        int warned = g.Log.FindIndex(l => l.Text.StartsWith("Land ahead"));
        Assert.InRange(warned, 0, aground - 1);
        Assert.InRange(g.Log.Count(l => l.Text.StartsWith("Land ahead")), 1, 3);
    }

    [Fact]
    public void A_gun_keeps_firing_at_its_target_while_the_crew_reload()
    {
        var (g, e) = WithContact();
        g.Order("drop anchor");
        g.Order("action stations");
        e.Hp = 1e6;
        int before = g.Ship.Shells;
        g.Order($"fire all {e.Tag}");
        Hold(g, e, 60);
        Assert.InRange(before - g.Ship.Shells, 7, 16);
        g.Order("hold fire");
        Hold(g, e, 25);
        Assert.Empty(g.Shots);
        Assert.All(g.Ship.Guns, gun => Assert.True(gun.Loaded));
    }

    /// <summary>Keeps the enemy on our beam and both ships afloat.</summary>
    private static void Hold(Session g, Enemy e, double seconds)
    {
        for (double t = 0; t < seconds; t += 0.05)
        {
            (e.X, e.Y) = (g.Ship.X + Nav.Dx(g.Ship.Heading + 90) * 50, g.Ship.Y + Nav.Dy(g.Ship.Heading + 90) * 50);
            g.Ship.Hull = 100;
            foreach (var s in g.Ship.Sections) s.Hp = 1;
            foreach (var h in g.Crew.Hands) h.Health = 1;
            g.Update(0.05);
        }
    }


    [Fact]
    public void Turning_away_silences_a_gun_and_warns()
    {
        var (g, e) = WithContact();
        e.Hp = 1e6;
        g.Ship.Heading = Nav.Norm(Nav.Bearing(g.Ship.X, g.Ship.Y, e.X, e.Y) - 90);
        g.Order("drop anchor");
        g.Order($"fire fore {e.Tag}");
        Assert.Equal(GunState.Engaging, g.Ship.Fore.State);
        g.Ship.Heading = Nav.Norm(g.Ship.Heading - 90);
        g.Update(0.06);
        Assert.Equal(GunState.CannotBear, g.Ship.Fore.State);
        var warning = g.Log.Last(l => l.Text.StartsWith("Fore gun"));
        Assert.Contains("can no longer bear", warning.Text);
        Assert.Equal(Tone.Bad, warning.Tone);

        // The course it suggests is right.
        g.Ship.Heading = double.Parse(System.Text.RegularExpressions.Regex.Match(warning.Text, @"Course (\d+)").Groups[1].Value);
        g.Update(0.06);
        Assert.Equal(GunState.Engaging, g.Ship.Fore.State);

        e.X = g.Ship.X + 130;
        g.Update(0.06);
        Assert.Equal(GunState.OutOfReach, g.Ship.Fore.State);
        Assert.Contains(g.Log, l => l.Text.Contains("cannot reach"));
    }

    [Fact]
    public void Each_gun_can_have_its_own_target()
    {
        var (g, e) = WithContact();
        var fort = g.World.Forts[0];
        fort.Known = true;
        g.Order($"fire fore {e.Name}");
        g.Order($"fire aft at {fort.Name}");
        Assert.Equal((e, (Target)fort), (g.Ship.Fore.Target, g.Ship.Aft.Target));
        new Painter().Draw(g);
        g.Order("hold fire aft");
        Assert.Null(g.Ship.Aft.Target);
        Assert.Equal(e, g.Ship.Fore.Target);
        g.Order("fire fore 120 4000");
        Assert.Contains("target now", Last(g));
        g.Order("fire zeppelin");
        Assert.Equal(Tone.Bad, g.Log[^1].Tone);
    }

    [Fact]
    public void Salvos_scatter_more_at_long_range()
    {
        double Spread(double range)
        {
            var (g, e) = WithContact();
            g.Order("drop anchor");
            var misses = new List<double>();
            for (int i = 0; i < 60; i++)
            {
                e.Hp = 1e6;
                e.Speed = 0;
                (e.X, e.Y) = (g.Ship.X + Nav.Dx(g.Ship.Heading + 90) * range, g.Ship.Y + Nav.Dy(g.Ship.Heading + 90) * range);
                g.Ship.Hull = 100;
                foreach (var s in g.Ship.Sections) s.Hp = 1;
                g.Shots.Clear();
                g.Ship.Fore.Loaded = true;
                g.Order($"fire fore {e.Tag}");
                g.Update(0.06);
                var ours = g.Shots.Where(s => s.Ours).ToList();
                Assert.Equal(3, ours.Count);
                misses.AddRange(ours.Select(s => Nav.Dist(s.ToX, s.ToY, e.X, e.Y)));
            }
            return misses.Average();
        }
        double near = Spread(30), far = Spread(110);
        Assert.InRange(near, 1, 5);
        Assert.True(far > near * 1.5, $"near {near:0.0}, far {far:0.0}");
    }


    [Fact]
    public void Steady_fire_sinks_a_ship_and_frees_the_guns()
    {
        var (g, e) = WithContact();
        g.Order("drop anchor");
        g.Order("action stations");
        g.Order($"fire all {e.Tag}");
        int money = g.Ship.Money;
        for (int i = 0; i < 60 && e.Alive; i++) Hold(g, e, 2);
        Assert.False(e.Alive);
        Assert.Equal(1, g.ShipsSunk);
        Assert.True(g.Ship.Money > money);
        g.Update(0.06);
        Assert.All(g.Ship.Guns, gun => Assert.Null(gun.Target));
    }


    private static (Session, Enemy) WithContact()
    {
        var g = new Session(7);
        g.Order("leave harbour");
        g.Enemies.RemoveRange(1, g.Enemies.Count - 1);
        var e = g.Enemies[0];
        (e.X, e.Y) = (g.Ship.X + 60, g.Ship.Y);
        g.Update(0.06);
        return (g, e);
    }

    [Fact]
    public void Fire_is_completed_with_targets()
    {
        var (g, e) = WithContact();
        string tag = e.Call.ToLowerInvariant();
        Assert.Equal($"fire all {tag}", g.Suggest("f")[0].Text);
        Assert.Equal($"fire aft {tag}", g.Suggest("fire af")[0].Text);
        Assert.Equal($"fire fore {tag}", g.Suggest($"fire fore {e.Name[..3]}")[0].Text);
        Assert.Equal($"fire all {tag}", g.Suggest($"fire {e.Name}")[0].Text);
        Assert.Contains(e.Title, g.Suggest("fire")[0].Note);
    }


    [Fact]
    public void Dragging_from_the_ship_to_an_enemy_gives_the_target()
    {
        var (g, e) = WithContact();
        Assert.False(g.StartAim(g.Ship.X + 40, g.Ship.Y));
        Assert.True(g.StartAim(g.Ship.X + 3, g.Ship.Y - 3));
        Assert.True(g.Slowed);
        g.MoveAim(e.X + 5, e.Y - 5);
        new Painter().Draw(g);
        Assert.Equal(e, g.Picked);
        g.ReleaseAim();
        Assert.False(g.Aiming);
        Assert.All(g.Ship.Guns, gun => Assert.Equal(e, gun.Target));
    }


    [Fact]
    public void Aiming_can_be_abandoned()
    {
        var g = AtSea();
        g.StartAim(g.Ship.X, g.Ship.Y);
        g.MoveAim(g.Ship.X + 50, g.Ship.Y);
        g.MoveAim(g.Ship.X + 4, g.Ship.Y);
        g.ReleaseAim();
        g.StartAim(g.Ship.X, g.Ship.Y);
        g.MoveAim(g.Ship.X + 50, g.Ship.Y);
        g.CancelAim();
        g.ReleaseAim();
        Assert.All(g.Ship.Guns, gun => Assert.Null(gun.Target));
        Assert.False(new Session(7).StartAim(g.Home.X, g.Home.Y));
    }

    [Fact]
    public void A_lost_contact_keeps_its_last_sighting_for_a_while()
    {
        var (g, e) = WithContact();
        var (x, y) = (e.SeenX, e.SeenY);
        g.Order("drop anchor");
        (e.X, e.Y) = (g.Ship.X > 480 ? 20 : 940, g.Ship.Y > 320 ? 20 : 620);
        Run(g, 10);
        Assert.Equal((x, y), (e.SeenX, e.SeenY));
        Assert.Contains("last seen 10 s ago", g.Suggest("fire")[0].Note);
        new Painter().Draw(g);
        e.SeenAt = g.SeaTime - Session.SightingKept - 1;
        Assert.DoesNotContain(g.Suggest("fire"), s => s.Note.Contains("last seen"));
    }


    [Fact]
    public void Suggestions_fit_the_situation_and_are_valid_orders()
    {
        var g = new Session(7);
        Assert.Empty(g.Suggest(""));
        Assert.Equal("leave harbour", g.Suggest("l")[0].Text);
        Assert.Empty(g.Suggest("fire"));
        Assert.Equal("assign toft ", g.Suggest("assign to")[0].Text);
        Assert.Equal("assign toft moss", g.Suggest("assign toft mo")[0].Text);
        g.Order("leave harbour");
        Assert.Contains(g.Home.Name, g.Suggest($"course {g.Home.Name[..4]}")[0].Note);
        foreach (string start in "abcdefghijklmnopqrstuvwxyz".Select(c => c.ToString()))
            foreach (var s in g.Suggest(start).Where(s => s.Complete && s.Text != "new game"))
            {
                g.Order(s.Text);
                Assert.DoesNotContain("order book. Type", g.Log[^1].Text);
            }
    }

    [Fact]
    public void Crew_eat_and_sleep_when_they_need_to()
    {
        var g = AtSea();
        g.Order("drop anchor");
        bool ate = false, slept = false;
        for (int i = 0; i < 3000; i++)
        {
            Run(g, 0.2);
            g.Enemies.Clear();
            g.Ship.Hull = 100;
            ate |= g.Crew.Hands.Any(h => h.Duty == Duty.Eating);
            slept |= g.Crew.Hands.Any(h => h.Duty == Duty.Sleeping && !h.Moving);
            Assert.All(g.Crew.Hands, h => Assert.InRange(h.Floor, 0, 3));
        }
        Assert.True(ate);
        Assert.True(slept);
        Assert.True(g.Ship.Food < 40);
        Assert.All(g.Crew.Hands, h => Assert.InRange(h.Hunger, 0, 0.99));
    }

    [Fact]
    public void Trade_moves_money_and_cargo()
    {
        var g = new Session(7);
        int price = g.Price(0);
        g.Order("buy 5 grain");
        Assert.Equal(5, g.Ship.Cargo[0]);
        Assert.Equal(250 - 5 * price, g.Ship.Money);
        g.Order("sell all grain");
        Assert.Equal(0, g.Ship.Cargo[0]);
        Assert.InRange(g.Ship.Money, 200, 250);
        g.Order("buy 10 shells");
        Assert.Equal(40, g.Ship.Shells);
    }

    [Fact]
    public void Upgrades_need_a_name_and_the_money()
    {
        var g = new Session(7);
        g.Ship.Money = 300;
        g.Order("upgrade");
        Assert.Equal(300, g.Ship.Money);
        g.Order("upgrade guns");
        Assert.Equal((80, 1), (g.Ship.Money, g.Ship.Upgrades[0]));
    }

    [Fact]
    public void Docking_stands_the_crew_down_and_lets_them_rest()
    {
        var g = AtSea();
        g.Order("action stations");
        foreach (var h in g.Crew.Hands) h.Fatigue = h.Hunger = 0.9;
        g.Order("dock");
        Assert.NotNull(g.DockedAt);
        Assert.False(g.Crew.ActionStations);
        Assert.Contains("stood down", Last(g));
        double food = g.Ship.Food;
        Run(g, 600);
        Assert.Equal(food, g.Ship.Food);
        Assert.All(g.Crew.Hands, h => Assert.Equal((0.0, 0.0), (h.Fatigue, h.Hunger)));
        g.Order("action stations");
        Assert.False(g.Crew.ActionStations);
    }

    [Fact]
    public void Compartments_lengthen_the_ship_and_survive_a_save()
    {
        var g = new Session(7);
        var painter = new Painter();
        g.Order("build fore gun");
        Assert.Contains("costs 900", Last(g));
        g.Ship.Money = 5000;
        double speed = g.Ship.DesignSpeed, sight = g.Ship.Sight;
        int length = 0;
        foreach (string what in new[] { "fore gun", "aft gun", "castle", "bunk room" })
        {
            g.Order("build " + what);
            // Bunk beds go where the old bunks were. Everything else needs more ship.
            if (what == "bunk room") Assert.Equal(length, g.Ship.Extra);
            else Assert.True(g.Ship.Extra > length, what);
            length = g.Ship.Extra;
            painter.Draw(g);
        }
        Assert.Equal(5000 - 3100, g.Ship.Money);
        Assert.Equal(4, g.Ship.Guns.Length);
        Assert.Equal(32, g.Crew.Hands.Count);
        Assert.Equal(32, g.Crew.Hands.Select(h => h.Name).Distinct().Count());
        Assert.True(g.Ship.DesignSpeed < speed);
        Assert.Equal(sight + 45, g.Ship.Sight);
        g.Order("build castle");
        Assert.Contains("already", Last(g));

        // Compartments stand in a row without gaps, and everyone is inside the ship.
        var s = g.Ship.Sections;
        for (int i = 1; i < s.Length; i++) Assert.Equal(s[i - 1].Right, s[i].Left);
        Assert.All(g.Crew.Hands, h => Assert.InRange(h.PostX, s[0].Left, s[^1].Right));

        var loaded = Session.Load(g.Save())!;
        Assert.Equal((4, g.Ship.Extra, 32), (loaded.Ship.Guns.Length, loaded.Ship.Extra, loaded.Crew.Hands.Count));
        Assert.All(loaded.Ship.Guns, gun => Assert.True(gun.Loaded));
    }

    [Fact]
    public void A_full_ship_fights_with_every_gun()
    {
        var (g, e) = WithContact();
        foreach (var c in Ship.Yard) g.Ship.Build(c.Name);
        g.Crew.Muster();
        g.Ship.Shells = g.Ship.Powder = 100;
        e.Hp = 1e6;
        g.Order("drop anchor");
        g.Order("action stations");
        g.Order($"fire all {e.Tag}");
        var fired = new HashSet<string>();
        for (int i = 0; i < 160; i++)
        {
            Hold(g, e, 0.25);
            foreach (var shot in g.Shots.Where(x => x.Ours)) fired.Add(shot.Salvo.Gun);
        }
        Assert.Equal(["aft", "fore", "upper aft", "upper fore"], fired.Order());
        Assert.Single(g.Log, l => l.Text.StartsWith("Fore guns engaging"));
        // At rest again, they all find a berth.
        g.Order("hold fire");
        g.Order("stand down");
        foreach (var h in g.Crew.Hands) h.Fatigue = 0.95;
        Hold(g, e, 20);
        Assert.Contains(g.Crew.Hands, h => h.Duty == Duty.Sleeping && !h.Moving);
        var painter = new Painter();
        painter.Resize(View.Fit(1920, 1080, 1));
        g.ShipView = true;
        foreach (int slide in new[] { 0, 900, -1800 }) { painter.Pan(slide); painter.Draw(g); }
        Assert.DoesNotContain(0, painter.Surface.Pixels);
    }

    [Fact]
    public void Saves_round_trip()
    {
        var g = new Session(11);
        g.Order("buy 3 grain");
        g.Ship.Hull = 61;
        var loaded = Session.Load(g.Save());
        Assert.NotNull(loaded);
        Assert.Equal((3, g.Ship.Money, 61.0), (loaded.Ship.Cargo[0], loaded.Ship.Money, loaded.Ship.Hull));
        Assert.Null(Session.Load("{not json"));
        Assert.Null(Session.Load("{}x"));
    }

    [Theory]
    [InlineData("fire")]
    [InlineData("fire fore")]
    [InlineData("plot 045")]
    [InlineData("course north")]
    [InlineData("assign Toft")]
    [InlineData("buy 5 grain")]
    [InlineData("!!! ,,,")]
    [InlineData(",")]
    public void Unclear_orders_get_an_answer(string order)
    {
        var g = AtSea();
        g.Order(order);
        Assert.Equal(Tone.Bad, g.Log[^1].Tone);
    }

    [Theory]
    [InlineData(1920, 1080, 1, true)]
    [InlineData(1440, 900, 2, true)]
    [InlineData(1280, 720, 1, true)]
    [InlineData(2560, 1440, 1, true)]
    [InlineData(3440, 1440, 1, true)]
    [InlineData(1536, 730, 1.25, true)]
    [InlineData(390, 844, 3, false)]
    [InlineData(390, 844, 1, false)]
    [InlineData(844, 390, 3, false)]
    [InlineData(800, 1200, 1, false)]
    public void The_picture_fits_the_window(double width, double height, double density, bool full)
    {
        var v = View.Fit(width, height, density);
        Assert.Equal(full, v.FullPage);
        Assert.InRange(v.Width, Painter.ShipWidth, World.Width);
        Assert.InRange(v.Height - v.Footer - Painter.PanelHeight, 100, World.Height);
        Assert.InRange(v.Width * v.PixelSize, width - 1, width + 2 * v.PixelSize);
        if (full) Assert.InRange(v.Height * v.PixelSize, height - 0.01, height + v.PixelSize);
        var painter = new Painter();
        painter.Resize(v);
        var g = new Session(7);
        painter.Draw(g);
        g.Order("leave harbour");
        Run(g, 3);
        painter.Draw(g);
        Assert.Equal(v.Height, painter.MapHeight);
        g.Ship.Y = World.Height - 8;
        painter.Draw(g);
        Assert.DoesNotContain(0, painter.Surface.Pixels);
        g.Order("ship");
        painter.Draw(g);
        Assert.Equal(v.Height - v.Footer - Painter.PanelHeight, painter.MapHeight);
        Assert.DoesNotContain(0, painter.Surface.Pixels);
    }

    [Fact]
    public void The_edge_of_the_chart_does_not_trap_the_ship()
    {
        var g = AtSea();
        (g.Ship.X, g.Ship.Y) = (World.Width - 8, World.Height - 8);
        g.Ship.Heading = 135;
        g.Order("course 135");
        g.Order("ahead full");
        Run(g, 5);
        Assert.Contains(g.Log, l => l.Text.StartsWith("That is the edge"));
        var (x, y) = (g.Ship.X, g.Ship.Y);
        g.Order("ahead full");
        Run(g, 20);
        Assert.True(Nav.Dist(x, y, g.Ship.X, g.Ship.Y) > 15);
    }

    [Fact]
    public void The_ship_view_opens_and_closes()
    {
        var g = new Session(7);
        Assert.True(g.ShipShown);
        g.Order("leave harbour");
        Assert.False(g.ShipShown);
        g.Order("ship");
        Assert.True(g.ShipShown);
        g.Order("ship");
        Assert.False(g.ShipShown);
        g.Order("ship");
        g.Order("chart");
        Assert.False(g.ShipShown);
    }

    [Fact]
    public void Resupply_fills_every_store()
    {
        var g = new Session(7);
        g.Ship.Money = 1000;
        g.Ship.Fuel = 20;
        g.Order("resupply");
        Assert.Equal((60, 60, 100.0, 60.0), (g.Ship.Shells, g.Ship.Powder, g.Ship.Fuel, g.Ship.Food));
        g.Order("resupply");
        Assert.Contains("full", Last(g));
    }

    [Fact]
    public void A_long_voyage_paints_without_errors()
    {
        var painter = new Painter();
        for (int seed = 1; seed < 5; seed++)
        {
            var g = new Session(seed);
            painter.Draw(g);
            g.Order("leave harbour");
            for (int i = 0; i < 1500; i++)
            {
                if (i % 60 == 0) { g.Order($"course {i * 37 % 360:000}"); g.Order("ahead full"); }
                g.Update(0.2);
                if (i % 10 == 0) painter.Draw(g);
            }
        }
    }
}
