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
    public void Firing_empties_the_gun_and_the_crew_reload_it()
    {
        var g = AtSea();
        g.Order("drop anchor");
        g.Order("action stations");
        g.Order($"fire fore bearing {Nav.Deg(g.Ship.Heading)} range 4000m");
        Assert.False(g.Ship.Fore.Loaded);
        Assert.Single(g.Shots);
        Run(g, 20);
        Assert.True(g.Ship.Fore.Loaded);
        g.Ship.Shells = 0;
        for (int i = 0; i < 8; i++) { g.Order($"fire fore {Nav.Deg(g.Ship.Heading)} 4000"); Run(g, 20); }
        Assert.False(g.Ship.Fore.Loaded);
    }

    [Fact]
    public void Guns_respect_range_and_arc()
    {
        var g = AtSea();
        g.Order($"fire fore {Nav.Deg(g.Ship.Heading + 180)} 3000");
        Assert.Contains("cannot bear", Last(g));
        g.Order("fire all 000 9000");
        Assert.Contains("Out of reach", Last(g));
        Assert.Empty(g.Shots);
    }

    [Fact]
    public void Firing_solutions_sink_ships()
    {
        var g = new Session(3);
        g.Order("leave harbour");
        g.Order("drop anchor");
        g.Order("action stations");
        var e = g.Enemies[0];
        g.Enemies.RemoveRange(1, g.Enemies.Count - 1);
        int shots = 0;
        while (e.Hp > 0 && shots < 80)
        {
            (g.Ship.Hull, g.Ship.Shells, g.Ship.Powder) = (100, 30, 30);
            foreach (var h in g.Crew.Hands) h.Health = 1;
            foreach (var s in g.Ship.Sections) s.Hp = 1;
            double b = Enumerable.Range(0, 24).Select(i => i * 15.0).MaxBy(b => g.World.ClearWater(g.Ship.X, g.Ship.Y, b, 70));
            (e.X, e.Y) = (g.Ship.X + Nav.Dx(b) * 40, g.Ship.Y + Nav.Dy(b) * 40);
            var (bearing, range) = g.Solution(e);
            g.Order($"fire all {bearing.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Split('.')[0]} {Nav.Metres(range)}");
            shots++;
            Run(g, 10);
        }
        Assert.Equal(1, g.ShipsSunk);
        Assert.True(g.Ship.Money > 250);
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
    public void Fire_is_completed_with_a_solution()
    {
        var (g, e) = WithContact();
        var (bearing, range) = g.Solution(e);
        string aim = $"{Nav.Deg(bearing)} {Nav.Metres(range)}";
        Assert.Equal("fire all " + aim, g.Suggest("f")[0].Text);
        Assert.Equal("fire aft " + aim, g.Suggest("fire af")[0].Text);
        Assert.Equal("fire fore " + aim, g.Suggest($"fire fore {e.Tag}")[0].Text);
        Assert.Equal("fire all " + aim, g.Suggest($"fire {e.Name}")[0].Text);
        Assert.Contains("firing solution", g.Suggest("fire")[0].Note);
    }

    [Fact]
    public void Dragging_from_the_ship_to_a_mark_fires_the_solution()
    {
        var (g, e) = WithContact();
        Assert.False(g.StartAim(g.Ship.X + 40, g.Ship.Y));
        Assert.True(g.StartAim(g.Ship.X + 3, g.Ship.Y - 3));
        Assert.True(g.Slowed);
        var (bearing, range) = g.Solution(e);
        double tx = g.Ship.X + Nav.Dx(bearing) * range, ty = g.Ship.Y + Nav.Dy(bearing) * range;
        g.MoveAim(tx + 5, ty - 5);
        new Painter().Draw(g);
        Assert.Equal((Math.Round(tx, 3), Math.Round(ty, 3)), (Math.Round(g.Aim.X, 3), Math.Round(g.Aim.Y, 3)));
        g.ReleaseAim();
        Assert.False(g.Aiming);
        Assert.Contains(g.Log, l => l.Text == $"> fire all {Nav.Deg(bearing)} {Nav.Metres(range)}");
        Assert.NotEmpty(g.Shots);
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
        Assert.Empty(g.Shots);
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
    public void A_solution_is_written_out_as_an_order()
    {
        var (g, e) = WithContact();
        foreach (string ask in new[] { $"solve {e.Tag}", $"firing solution {e.Tag}", "solve", "firing solution" })
        {
            g.Order(ask);
            var (bearing, range) = g.Solution(e);
            Assert.Equal($"fire all {Nav.Deg(bearing)} {Nav.Metres(range)}", g.Draft);
        }
        g.Order(g.Draft!);
        Assert.NotEmpty(g.Shots);
        Assert.Null(g.Draft);
        e.X = g.Ship.X + 130;
        g.Order("solve");
        Assert.Null(g.Draft);
        Assert.Contains("Out of reach", Last(g));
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
