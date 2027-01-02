namespace NavalWeb.Game;

/// <summary>Draws a session: harbour or chart above, the cutaway ship below.</summary>
public sealed class Painter
{
    public const int ShipWidth = 480, PanelHeight = 124;
    public int Width { get; private set; } = ShipWidth;
    public int Height { get; private set; } = 320;
    /// <summary>Extra sea under the keel, where the order line sits.</summary>
    public int Footer { get; private set; }
    public int MapHeight => _shipShown ? Height - PanelHeight - Footer : Height;
    private static int C(int hex) => Surface.Rgb(hex);

    private static readonly int Deep = C(0x1B4A5A), Mid = C(0x23596A), Shallow = C(0x39788A), Foam = C(0xA9D3CF);
    private static readonly int Sand = C(0xD9C08A), Grass = C(0x6F8B4E), Wood = C(0x4A6B41), Rock = C(0x8A877C), Snow = C(0xDDE1DA);
    private static readonly int GreySea = C(0x17282F), GreyShoal = C(0x1D3138), GreyLand = C(0x46555A), GreyCoast = C(0x66757A);
    private static readonly int Ink = C(0x0D1A20), Paper = C(0xF1E6C8), Red = C(0xD8452E), Yellow = C(0xEDBE4B), Blue = C(0x2F6DB0), White = C(0xF7F4EA);
    private static readonly int Steel = C(0x8C9AA0), SteelLight = C(0xB3BFC2), SteelDark = C(0x566469), HullRed = C(0x8E3B2F), Brass = C(0xC79A45);

    public Surface Surface { get; private set; } = new(ShipWidth, 320);
    private readonly int[] _terrain = new int[World.Width * World.Height];
    private readonly int[] _grey = new int[World.Width * World.Height];
    /// <summary>The whole chart at the present zoom: colour where we have been, grey elsewhere.</summary>
    private int[] _chart = [];
    private int _chartWidth, _chartHeight;
    private readonly bool[] _charted = new bool[World.FogCols * World.FogRows];
    private World? _world;
    private double _zoom = 1;
    /// <summary>Top left corner of the picture, in picture pixels from the corner of the world.</summary>
    private int _cameraX, _cameraY;
    private bool _shipShown = true;

    public void Resize(View view)
    {
        Footer = view.Footer;
        // The gauges and the crew list cover the corners, so a long ship must be able to come out from under them.
        _clear = view.FullPage ? (int)(view.Side / view.PixelSize) + 14 : 4;
        if (view.Width == Width && view.Height == Height) return;
        (Width, Height) = (view.Width, view.Height);
        Surface = new(Width, Height);
    }

    public void Draw(Session s)
    {
        _shipShown = s.ShipShown;
        if (_world != s.World) PaintTerrain(s.World);
        if (s.DockedAt != null) Harbour(s); else Chart(s);
        if (_shipShown) ShipPanel(s);
    }

    // ---- Chart ----

    private void PaintTerrain(World w)
    {
        _world = w;
        _chartWidth = 0;
        for (int y = 0; y < World.Height; y++)
            for (int x = 0; x < World.Width; x++)
            {
                double h = w.HeightAt(x / World.Cell, y / World.Cell);
                // A checker dither softens the steps between depth bands.
                h += ((x / World.Cell + y / World.Cell) & 1) == 0 ? 0.004 : -0.004;
                bool land = w.HeightAt(x / World.Cell, y / World.Cell) > 0;
                _terrain[y * World.Width + x] = land
                    ? h < 0.018 ? Sand : h < 0.08 ? Grass : h < 0.15 ? Wood : h < 0.2 ? Rock : Snow
                    : h > -0.02 ? Shallow : h > -0.08 ? Mid : Deep;
                _grey[y * World.Width + x] = land ? h < 0.018 ? GreyCoast : GreyLand : h > -0.02 ? GreyShoal : GreySea;
            }
    }

    private void UpdateChart(World w)
    {
        int width = (int)(World.Width / _zoom), height = (int)(World.Height / _zoom);
        bool all = width != _chartWidth || height != _chartHeight;
        if (all)
        {
            (_chartWidth, _chartHeight) = (width, height);
            _chart = new int[width * height];
        }
        else if (_charted.AsSpan().SequenceEqual(w.Explored)) return;
        for (int r = 0; r < World.FogRows; r++)
            for (int c = 0; c < World.FogCols; c++)
            {
                bool seen = w.Explored[r * World.FogCols + c];
                if (!all && seen == _charted[r * World.FogCols + c]) continue;
                _charted[r * World.FogCols + c] = seen;
                PaintCell(c, r, seen ? _terrain : _grey);
            }
    }

    private void PaintCell(int c, int r, int[] source)
    {
        // A picture pixel belongs to the cell that holds its middle.
        int x0 = First(c), x1 = Math.Min(First(c + 1), _chartWidth), y0 = First(r), y1 = Math.Min(First(r + 1), _chartHeight);
        for (int y = y0; y < y1; y++)
        {
            int row = (int)((y + 0.5) * _zoom) * World.Width;
            for (int x = x0; x < x1; x++) _chart[y * _chartWidth + x] = source[row + (int)((x + 0.5) * _zoom)];
        }

        int First(int cell) => (int)Math.Ceiling(cell * World.FogCell / _zoom - 0.5);
    }

    public (double X, double Y) ToWorld(double x, double y) => ((x + _cameraX) * _zoom, (y + _cameraY) * _zoom);
    public (double X, double Y) ToPicture(double x, double y) => (x / _zoom - _cameraX, y / _zoom - _cameraY);

    private int Sx(double x) => (int)Math.Floor(x / _zoom) - _cameraX;
    private int Sy(double y) => (int)Math.Floor(y / _zoom) - _cameraY;

    private void Chart(Session s)
    {
        var ship = s.Ship;
        _zoom = s.Zoom;
        UpdateChart(s.World);
        _cameraX = Camera(ship.X, Width, _chartWidth, 0.33, 0.67);
        _cameraY = Camera(ship.Y, MapHeight, _chartHeight, 0.15, _shipShown ? 0.9 : 0.62);
        for (int y = 0; y < MapHeight; y++)
        {
            var row = Surface.Pixels.AsSpan(y * Width, Width);
            int from = Math.Max(0, _cameraX), to = Math.Min(_chartWidth, _cameraX + Width), cy = _cameraY + y;
            if (cy < 0 || cy >= _chartHeight) { row.Fill(Ink); continue; }
            if (to - from < Width) row.Fill(Ink);
            _chart.AsSpan(cy * _chartWidth + from, to - from).CopyTo(row[(from - _cameraX)..]);
        }
        if (_zoom < 2) Waves(s);

        foreach (var f in s.World.Forts.Where(f => f.Known)) DrawFort(f);
        foreach (var p in s.World.Ports.Where(p => p.Known)) DrawPort(p);

        int sx = Sx(ship.X), sy = Sy(ship.Y);
        double reach = ship.GunRange / _zoom;
        Surface.Ring(sx, sy, reach, Surface.Mix(Mid, Paper, 0.55), 90, MapHeight);
        for (int b = 0; b < 360; b += _zoom < 3 ? 30 : 90)
        {
            int tx = sx + (int)Math.Round(Nav.Dx(b) * (reach + 9)), ty = sy + (int)Math.Round(Nav.Dy(b) * (reach + 9));
            if (ty > 2 && ty < MapHeight - 8) Surface.Label(tx, ty - 2, Nav.Deg(b), Paper, Ink);
        }

        var (fromX, fromY) = ToPicture(ship.X, ship.Y);
        foreach (var leg in ship.Plot)
        {
            var (x, y) = ToPicture(leg.X, leg.Y);
            Surface.Line(fromX, fromY, x, y, Yellow, 4, MapHeight);
            Surface.Ring(x, y, 2, Yellow, 12, MapHeight);
            (fromX, fromY) = (x, y);
        }
        if (ship.Plot.Count == 0 && ship.Speed > 0.5)
            Surface.Line(sx, sy, sx + Nav.Dx(ship.OrderedCourse) * 26, sy + Nav.Dy(ship.OrderedCourse) * 26, Yellow, 4, MapHeight);

        foreach (var e in s.Enemies.Where(s.CanSee))
        {
            Vessel(e.X, e.Y, e.Heading, e.Speed, e.Type.Length, C(0x40474D), Red);
            int ex = Sx(e.X), ey = Sy(e.Y);
            if (ey > 12 && ey < MapHeight) Surface.Label(ex, ey - 13, e.Tag.ToString(), Yellow, Ink);
            if (e.Hp < e.Type.Hp && ey > 0 && ey < MapHeight - 12)
            {
                Surface.Rect(ex - 5, ey + 8, 11, 2, Ink);
                Surface.Rect(ex - 5, ey + 8, (int)Math.Ceiling(11 * e.Hp / e.Type.Hp), 2, Red);
            }
        }
        // A dotted ring marks where a lost contact was last seen.
        foreach (var e in s.Sightings.Where(e => !s.CanSee(e)))
        {
            int ex = Sx(e.SeenX), ey = Sy(e.SeenY);
            if (ey < 12 || ey > MapHeight - 6) continue;
            Surface.Ring(ex, ey, 5, Yellow, 14, MapHeight);
            Surface.Label(ex, ey - 2, e.Tag.ToString(), Yellow, Ink);
        }
        Vessel(ship.X, ship.Y, ship.Heading, ship.Speed, 10 + ship.Extra / 40, SteelLight, White);
        if (ship.Anchored) Surface.Label(sx, Math.Min(sy + 9, MapHeight - 7), "ANCHOR", Paper, Ink);

        foreach (var shot in s.Shots)
        {
            double arc = Math.Sin(Math.PI * Math.Min(1, shot.Age / shot.Flight)) * Nav.Dist(shot.FromX, shot.FromY, shot.ToX, shot.ToY) * 0.12;
            MapSet(shot.X, shot.Y, Ink);
            int by = Sy(shot.Y - arc);
            if (by < MapHeight - 1) Surface.Rect(Sx(shot.X), by, 2, 2, shot.Ours ? White : Yellow);
        }
        foreach (var fx in s.Effects)
        {
            double t = fx.Age / fx.Life;
            var (ex, ey) = ToPicture(fx.X, fx.Y);
            if (fx.Fire)
            {
                Surface.Disc(ex, ey, 1 + 4 * t, t < 0.5 ? Yellow : Red, MapHeight);
                if (t < 0.6) Surface.Disc(ex, ey, 2 * (1 - t), White, MapHeight);
            }
            else
            {
                Surface.Ring(ex, ey, 1 + 5 * t, Foam, 20, MapHeight);
                if (t < 0.5) Surface.Disc(ex, ey - 2 * t, 2, White, MapHeight);
            }
        }
        if (s.ReadDraft() is { } draft)
        {
            _draftFrom = (ship.X, ship.Y);
            DrawDraft(draft);
        }
        DrawTargets(s);
        Compass(s);
        if (s.Aiming) DrawAim(s);
    }

    /// <summary>Marks around what the guns are on: yellow while they fire, grey while they cannot.</summary>
    private void DrawTargets(Session s)
    {
        foreach (var group in s.Ship.Guns.Where(g => g.Target is { } t && (t is not Enemy e || s.CanSee(e))).GroupBy(g => g.Target!))
        {
            var (x, y) = ToPicture(group.Key.X, group.Key.Y);
            bool firing = group.Any(g => g.State == GunState.Engaging);
            Brackets(x, y, 8, firing ? Yellow : Steel);
            string guns = string.Concat(group.Select(g => g.IsFore ? "F" : "A").Distinct());
            if (y > 0 && y < MapHeight - 8) Surface.Label((int)x + 14, (int)y - 2, guns, firing ? Yellow : Steel, Ink);
        }
    }

    private void DrawAim(Session s)
    {
        foreach (var t in s.Pickable)
        {
            var (tx, ty) = ToPicture(t.X, t.Y);
            Brackets(tx, ty, 6, Yellow);
        }
        var (px, py) = ToPicture(s.Ship.X, s.Ship.Y);
        Surface.Ring(px, py, 9, White, 40, MapHeight);
        var picked = s.Picked;
        var end = picked != null ? (picked.X, picked.Y) : s.Pointer;
        double bearing = Nav.Bearing(s.Ship.X, s.Ship.Y, end.Item1, end.Item2), range = Nav.Dist(s.Ship.X, s.Ship.Y, end.Item1, end.Item2);
        if (range < 12 * _zoom) return;
        var (x, y) = ToPicture(end.Item1, end.Item2);
        Surface.Line(px + Nav.Dx(bearing) * 10, py + Nav.Dy(bearing) * 10, x, y, White, 3, MapHeight);
        if (picked == null) return;
        Brackets(x, y, 9, White);

        string guns = string.Join("+", s.Ship.Guns.Where(g => s.Bears(g, bearing)).Select(g => g.Side).Distinct());
        bool reach = range <= s.Ship.GunRange;
        int ly = Math.Clamp((int)y + (Nav.Dy(bearing) < 0 ? -26 : 13), 2, MapHeight - 16);
        int lx = Math.Clamp((int)x, 32, Width - 32);
        Surface.Label(lx, ly, picked.Title, White, Ink);
        Surface.Label(lx, ly + 7, reach ? guns : "OUT OF REACH", reach ? Yellow : Red, Ink);
    }

    /// <summary>Four corners around a point in the picture.</summary>
    private void Brackets(double x, double y, int size, int color)
    {
        for (int i = size - 2; i <= size; i++)
            foreach (int sx in new[] { -1, 1 })
                foreach (int sy in new[] { -1, 1 })
                {
                    Plot(x + i * sx, y + size * sy, color);
                    Plot(x + size * sx, y + i * sy, color);
                }
    }

    /// <summary>One pixel of the picture, unless the ship panel covers it.</summary>
    private void Plot(double x, double y, int color)
    {
        if (y < MapHeight) Surface.Set(x, y, color);
    }

    private void MapSet(double x, double y, int color)
    {
        int py = Sy(y);
        if (py < MapHeight) Surface.Set(Sx(x), py, color);
    }

    /// <summary>
    /// Keeps the ship in the middle and the picture full of chart. Near an edge it would rather show some empty
    /// table than let the ship sail under the panels, so she stays between the two given shares of the picture.
    /// </summary>
    private int Camera(double ship, int picture, int chart, double first, double last)
    {
        double at = ship / _zoom;
        double camera = chart <= picture ? (chart - picture) / 2.0 : Math.Clamp(at - picture / 2.0, 0, chart - picture);
        return (int)Math.Floor(Math.Clamp(camera, at - picture * last, at - picture * first));
    }

    private void Waves(Session s)
    {
        int beat = (int)(s.Clock * 1.5);
        var (left, top) = ToWorld(0, 0);
        var (right, bottom) = ToWorld(Width, MapHeight);
        for (int gy = Math.Max(0, (int)top / 14); gy <= bottom / 14; gy++)
            for (int gx = Math.Max(0, (int)left / 22); gx <= right / 22; gx++)
            {
                int h = (gx * 7349 + gy * 9151) & 0xFF;
                if (((h + beat) & 3) != 0) continue;
                int wx = gx * 22 + h % 17, wy = gy * 14 + h % 11;
                if (wx >= World.Width - 3 || wy >= World.Height || !s.World.IsExplored(wx, wy)
                    || s.World.HeightAt(wx / World.Cell, wy / World.Cell) > -0.02) continue;
                int py = Sy(wy);
                if (py >= 0 && py < MapHeight) Surface.Rect(Sx(wx), py, 3, 1, Shallow);
            }
    }

    /// <summary>The course being typed: its legs, then a dotted line on along the last bearing.</summary>
    private void DrawDraft(CourseDraft d)
    {
        double x = d.RayX + Nav.Dx(d.Bearing) * d.Clear, y = d.RayY + Nav.Dy(d.Bearing) * d.Clear;
        var (x0, y0) = ToPicture(d.RayX, d.RayY);
        var (x1, y1) = ToPicture(x, y);
        Surface.Line(x0, y0, x1, y1, White, 5, MapHeight);
        if (d.Land) Brackets(x1, y1, 3, Red);

        // With no distance yet, say how far this bearing is good for.
        if (d.Legs.Count == 0 || (d.Legs[^1].X, d.Legs[^1].Y) == (d.RayX, d.RayY))
            Tag(x1, y1, d.Bearing, Nav.Deg(d.Bearing), $"{(d.Land ? "LAND" : "EDGE")} {Nav.Metres(d.Clear)}", d.Land ? Red : White);

        var (fx, fy) = _draftFrom;
        foreach (var (lx, ly, blocked) in d.Legs)
        {
            var (ax, ay) = ToPicture(fx, fy);
            var (bx, by) = ToPicture(lx, ly);
            int color = blocked ? Red : Yellow;
            Surface.Line(ax, ay, bx, by, color, 1, MapHeight);
            Surface.Ring(bx, by, 2, color, 12, MapHeight);
            double bearing = Nav.Bearing(fx, fy, lx, ly);
            Tag(bx, by, bearing, $"{Nav.Deg(bearing)} {Nav.Metres(Nav.Dist(fx, fy, lx, ly))}", blocked ? "LAND IN THE WAY" : "", color);
            (fx, fy) = (lx, ly);
        }
    }

    private (double X, double Y) _draftFrom;

    /// <summary>Two lines of lettering beyond the end of a line, kept inside the picture.</summary>
    private void Tag(double x, double y, double bearing, string first, string second, int color)
    {
        int lx = (int)Math.Clamp(x + Nav.Dx(bearing) * 22, 32, Width - 32);
        int ly = (int)Math.Clamp(y + Nav.Dy(bearing) * 12 - 6, 2, MapHeight - 16);
        Surface.Label(lx, ly, first, White, Ink);
        Surface.Label(lx, ly + 7, second, color, Ink);
    }

    private void DrawPort(Port p)
    {
        int x = Sx(p.X), y = Sy(p.Y);
        if (x < -30 || x > Width + 30 || y < 8 || y > MapHeight - 6) return;
        Surface.Rect(x - 3, y - 3, 7, 6, Ink);
        Surface.Rect(x - 2, y - 2, 5, 4, White);
        Surface.Rect(x - 2, y - 2, 5, 2, Red);
        Surface.Label(x, y - 10, p.Name, White, Ink);
    }

    private void DrawFort(Fort f)
    {
        int x = Sx(f.X), y = Sy(f.Y);
        if (x < -30 || x > Width + 30 || y < 10 || y > MapHeight - 6) return;
        Surface.Rect(x - 4, y - 3, 9, 7, Ink);
        Surface.Rect(x - 3, y - 2, 7, 5, f.Alive ? Steel : SteelDark);
        if (f.Alive) for (int i = -3; i <= 3; i += 3) Surface.Rect(x + i, y - 4, 1, 3, Steel);
        Surface.Label(x, y - 11, f.Name, f.Alive ? Yellow : Steel, Ink);
    }

    private void Vessel(double x, double y, double heading, double speed, int length, int hull, int mark)
    {
        // Ships keep their size when the chart is zoomed out, or they would vanish.
        (x, y) = ToPicture(x, y);
        double dx = Nav.Dx(heading), dy = Nav.Dy(heading);
        if (speed > 1)
            for (int i = 2; i < 2 + speed * 0.9; i += 2)
            {
                double side = i * 0.35, bx = x - dx * (length / 2.0 + i), by = y - dy * (length / 2.0 + i);
                Plot(bx - dy * side, by + dx * side, Foam);
                Plot(bx + dy * side, by - dx * side, Foam);
            }
        for (double a = -length / 2.0 - 1; a <= length / 2.0 + 1; a += 0.5)
        {
            double half = Beam(a, length) + 1;
            for (double b = -half; b <= half; b += 0.5) Plot(x + dx * a - dy * b, y + dy * a + dx * b, Ink);
        }
        for (double a = -length / 2.0; a <= length / 2.0; a += 0.5)
        {
            double half = Beam(a, length);
            for (double b = -half; b <= half; b += 0.5) Plot(x + dx * a - dy * b, y + dy * a + dx * b, hull);
        }
        Plot(x, y, mark);
        Plot(x + dx, y + dy, mark);

        static double Beam(double a, int length) => a > length * 0.15 ? Math.Max(0, (length / 2.0 - a) * 0.45) : 1.4;
    }

    private void Compass(Session s)
    {
        int x = 28, y = _shipShown ? MapHeight - 36 : 26;
        Surface.Disc(x, y, 17, Ink);
        Surface.Ring(x, y, 16, Brass, 110);
        for (int b = 0; b < 360; b += 45) Surface.Set(x + Nav.Dx(b) * 13 + 0.5, y + Nav.Dy(b) * 13 + 0.5, Paper);
        Surface.Text(x - 1, y - 12, "N", Paper);
        double h = s.Ship.Heading, o = s.Ship.OrderedCourse;
        Surface.Line(x, y, x + Nav.Dx(o) * 11, y + Nav.Dy(o) * 11, Yellow, 2);
        Surface.Line(x, y, x + Nav.Dx(h) * 10, y + Nav.Dy(h) * 10, Red);
        Surface.Label(x, y + 20, Nav.Deg(h), White, Ink);
    }

    // ---- Harbour ----

    private void Harbour(Session s)
    {
        int[] sky = [C(0x2C4A6B), C(0x4B6685), C(0x86869A), C(0xC79A8B), C(0xE9B887), C(0xF3D29B)];
        for (int y = 0; y < MapHeight; y++)
        {
            double band = y / (MapHeight - 66.0) * (sky.Length - 1);
            for (int x = 0; x < Width; x++)
            {
                double dither = ((x & 1) * 2 + (y & 1) * 3) % 4 / 4.0;
                Surface.Pixels[y * Width + x] = sky[Math.Min(sky.Length - 1, (int)(band + dither))];
            }
        }
        var rng = new Random(s.DockedAt!.Name.Length * 131 + s.DockedAt.Name[0]);
        int phase = rng.Next(100);
        // The town is drawn 196 pixels tall and stands at the foot of however much sky there is.
        Surface.OriginY = MapHeight - 196;
        for (int x = 0; x < Width; x++)
        {
            int far = 96 - (int)(14 * Math.Sin((x + phase) / 53.0) + 8 * Math.Sin((x + phase) / 21.0));
            Surface.Rect(x, far, 1, 140 - far, C(0x62708A));
            int near = 124 - (int)(10 * Math.Sin((x + phase * 2) / 71.0) + 4 * Math.Sin(x / 13.0));
            Surface.Rect(x, near, 1, 170 - near, C(0x45596A));
        }
        // Town houses, two rows deep.
        int[] walls = [C(0xB5493A), C(0xD9A441), C(0xE8DCC0), C(0x7A3B34), C(0x5F7F86), C(0xC9773F)];
        for (int row = 0; row < 2; row++)
            for (int x = row * 9 - 6; x < Width;)
            {
                int w = rng.Next(16, 27), h = rng.Next(20, 34), ground = row == 0 ? 154 : 168;
                House(x, ground - h, w, h, walls[rng.Next(walls.Length)], row == 0 ? 0.35 : 0, rng);
                x += w + rng.Next(0, 5);
            }
        Lighthouse(Width / 2 + 102, s.Clock);
        // Quay with bollards, crates and a crane.
        Surface.Rect(0, 168, Width, 28, C(0x6E675C));
        Surface.Rect(0, 168, Width, 2, C(0xA59C88));
        for (int x = 0; x < Width; x += 20) Surface.Rect(x + 7, 174, 1, 22, C(0x585247));
        for (int y = 178; y < 196; y += 8) Surface.Rect(0, y, Width, 1, C(0x585247));
        for (int x = 30; x < Width; x += 90) { Surface.Rect(x, 163, 6, 5, Ink); Surface.Rect(x - 1, 162, 8, 2, SteelDark); }
        for (int i = 0; i < 7; i++)
        {
            int x = Width / 2 + 24 + i % 4 * 13, y = 158 - i / 4 * 10;
            Surface.Rect(x, y, 12, 10, C(0x8A5E36));
            Surface.Frame(x, y, 12, 10, C(0x5B3B22));
            Surface.Line(x, y, x + 11, y + 9, C(0x5B3B22));
        }
        Crane(Width / 2 - 100 + (int)Math.Round(Math.Sin(s.Clock * 0.25) * 18), s.Clock);
        for (int i = 0; i < 4; i++)
        {
            double t = s.Clock * (7 + i) + i * 140;
            int gx = (int)(t % (Width + 40)) - 20, gy = 34 + i * 13 + (int)(Math.Sin(t / 9) * 4), flap = (int)(t / 4) % 2;
            Surface.Line(gx - 3, gy - flap * 2, gx, gy, White);
            Surface.Line(gx, gy, gx + 3, gy - flap * 2, White);
        }
        Surface.OriginY = 0;
        string name = s.DockedAt.Name;
        int sign = Surface.TextWidth(name) * 2 + 16, left = (Width - sign) / 2;
        Surface.Rect(left, 28, sign, 22, Ink);
        Surface.Frame(left + 1, 29, sign - 2, 20, Brass);
        BigText(left + 8, 34, name, Paper);
        const string title = "BEARING 045";
        int tx = Width / 2 - Surface.TextWidth(title);
        BigText(tx + 1, 11, title, Ink);
        BigText(tx, 10, title, Yellow);
    }

    private void BigText(int x, int y, string text, int color)
    {
        var small = new Surface(Surface.TextWidth(text) + 1, 6);
        small.Text(0, 0, text, 1);
        for (int r = 0; r < small.Height; r++)
            for (int c = 0; c < small.Width; c++)
                if (small.Pixels[r * small.Width + c] != 0) Surface.Rect(x + c * 2, y + r * 2, 2, 2, color);
    }

    private void House(int x, int y, int w, int h, int wall, double haze, Random rng)
    {
        int air = C(0x62708A), roof = Surface.Mix(C(0x3C3136), air, haze), glass = Surface.Mix(rng.Next(3) == 0 ? Ink : C(0xFFE08A), air, haze);
        Surface.Rect(x, y, w, h, Surface.Mix(wall, air, haze));
        Surface.Rect(x + w - 2, y, 2, h, Surface.Mix(Surface.Mix(wall, Ink, 0.3), air, haze));
        for (int i = 0; i < w / 2 + 1; i++) Surface.Rect(x - 1 + i, y - 1 - i * 2 / 3, w + 2 - i * 2, 1, roof);
        for (int i = 0; i <= w / 3; i++) Surface.Rect(x - 1 + i * 3 / 2, y - 1 - i, w + 2 - i * 3, 1, roof);
        for (int wy = y + 4; wy < y + h - 7; wy += 8)
            for (int wx = x + 3; wx < x + w - 5; wx += 6) Surface.Rect(wx, wy, 3, 4, glass);
    }

    private void Lighthouse(int x, double clock)
    {
        for (int i = 0; i < 56; i++)
        {
            int half = 5 + i / 14;
            Surface.Rect(x - half, 112 + i, half * 2, 1, i / 11 % 2 == 0 ? White : Red);
        }
        Surface.Rect(x - 7, 110, 14, 2, Ink);
        bool lit = clock % 3 < 1.2;
        Surface.Rect(x - 4, 102, 8, 8, lit ? C(0xFFF0A8) : C(0x8C8460));
        Surface.Rect(x - 5, 99, 10, 3, Red);
        if (lit)
            for (int i = 0; i < 60; i++) Surface.Blend(x - 5 - i, 105 - i / 9, 1, 2 + i / 5, C(0xFFF0A8), 0.35 - i * 0.005);
    }

    private void Crane(int x, double clock)
    {
        int c = C(0xD08A2E), d = C(0x8F5C1E);
        Surface.Line(x, 168, x + 6, 104, c); Surface.Line(x + 1, 168, x + 7, 104, d);
        Surface.Line(x + 16, 168, x + 10, 104, c); Surface.Line(x + 17, 168, x + 11, 104, d);
        for (int y = 114; y < 168; y += 10) Surface.Line(x + 3, y, x + 14, y + 9, d);
        Surface.Rect(x - 12, 101, 64, 3, c);
        Surface.Rect(x - 12, 104, 10, 7, d);
        Surface.Rect(x + 4, 94, 9, 8, c);
        Surface.Rect(x + 8, 96, 4, 3, C(0xFFE08A));
        int drop = 122 + (int)Math.Round(Math.Sin(clock * 0.6) * 12);
        Surface.Rect(x + 46, 104, 1, drop - 104, Ink);
        Surface.Rect(x + 41, drop, 11, 8, C(0x8A5E36));
        Surface.Frame(x + 41, drop, 11, 8, C(0x5B3B22));
    }

    // ---- The ship in section ----

    private int _bob, _clear, _pan, _shipOrigin;

    /// <summary>How far the ship can be slid either way, in picture pixels. Zero while all of her fits.</summary>
    private int PanLimit(Ship ship) => Math.Max(0, (ShipWidth - 40 + ship.Extra) / 2 - (Width / 2 - _clear));

    public bool CanPan(Session s) => _shipShown && PanLimit(s.Ship) > 0;
    public bool OverPanel(double y) => _shipShown && y >= MapHeight;
    public void Pan(int pixels) => _pan += pixels;

    /// <summary>How far the ship sits below the top of the panel, leaving room for the mast.</summary>
    private const int Draught = 13;
    private int Py(double y) => MapHeight + Draught + (int)Math.Floor(y) + _bob;

    private void ShipPanel(Session s)
    {
        var ship = _ship = s.Ship;
        bool sea = s.DockedAt == null;
        _bob = s.Sunk ? 30 : sea && !s.Paused ? (int)Math.Round(Math.Sin(s.Clock * 1.3) * (0.6 + ship.Speed / 18)) : 0;
        Surface.Rect(0, MapHeight, Width, Height - MapHeight, sea ? C(0x8FB2B8) : C(0x6E675C));
        if (sea)
            for (int y = 0; y < 72; y += 2) Surface.Rect(0, MapHeight + y, Width, 1, C(0x9DBDBF));
        else
            for (int y = 2; y < 84; y += 8)
            {
                Surface.Rect(0, MapHeight + y, Width, 1, C(0x585247));
                for (int x = y / 8 % 2 * 12; x < Width; x += 24) Surface.Rect(x, MapHeight + y, 1, 8, C(0x585247));
            }
        int waterline = MapHeight + Draught + 76;
        Surface.Rect(0, waterline, Width, Height - waterline, Mid);
        int limit = PanLimit(ship);
        _pan = Math.Clamp(_pan, -limit, limit);
        _extra = ship.Extra;
        int margin = (Width - ShipWidth - _extra) / 2 + _pan;
        _shipOrigin = Surface.OriginX = margin;

        Hull();
        Ensign(s);
        Superstructure(s);
        foreach (var section in ship.Sections) Interior(section, s);
        Shaft(s);
        foreach (var (lx, top, bottom) in ship.Ladders)
        {
            int y0 = Py(_ship.YOf(top)) - 15, y1 = Py(_ship.YOf(bottom));
            Surface.Rect((int)lx - 2, y0, 1, y1 - y0, Brass);
            Surface.Rect((int)lx + 2, y0, 1, y1 - y0, Brass);
            for (int y = y0 + 1; y < y1; y += 3) Surface.Rect((int)lx - 1, y, 3, 1, Brass);
        }
        foreach (var gun in ship.Guns) Stack(gun, ship);
        foreach (var h in s.Crew.Hands) DrawSailor(h, s);
        foreach (var section in ship.Sections) Damage(section, s);

        // Sea in front of the hull: a thin moving surface and a tint outside the cutaway.
        double drift = s.Clock * (sea ? 4 + ship.Speed * 2 : 4);
        for (int x = -margin; x < Width - margin; x++)
        {
            int wave = (int)Math.Round(Math.Sin((x + drift) / 9) + Math.Sin((x + drift * 0.6) / 23));
            bool outside = x < HullLeft(76) || x > HullRight(76);
            if (outside) Surface.Rect(x, waterline + wave, 1, 2, Foam);
            else if (((x + (int)drift) & 7) < 3) Surface.Set(x, waterline + wave, Foam);
        }
        Surface.OriginX = 0;
        if (s.Sunk) Surface.Blend(0, waterline - 6, Width, Height - waterline + 6, Deep, 0.7);
    }

    private static int HullLeft(double y) => 34 + (int)Math.Round(Math.Max(0, y - 74) * 0.42);
    private Ship _ship = new();
    private int _extra;
    private int HullRight(double y) => 452 + _extra - (int)Math.Round((y - 40) * 0.5 + Math.Max(0, y - 88) * 0.9);

    private void Hull()
    {
        for (int y = 41; y < 106; y++)
        {
            int l = HullLeft(y), r = HullRight(y);
            int plate = y < 44 ? SteelLight : y < 76 ? Steel : y < 78 ? White : HullRed;
            Surface.Rect(l - 1, Py(y), r - l + 2, 1, Ink);
            Surface.Rect(l, Py(y), r - l, 1, plate);
        }
        Surface.Rect(HullLeft(106), Py(106), HullRight(106) - HullLeft(106), 1, Ink);
        // Raised bow with its railing, and the stern rail.
        for (int i = 0; i < 9; i++) Surface.Rect(392 + _extra + i * 2, Py(40 - i), HullRight(40 - i) - 392 - _extra - i * 2, 1, i == 8 ? SteelLight : Steel);
        for (int x = 46; x < 96; x += 6) Surface.Rect(x, Py(36), 1, 5, SteelDark);
        Surface.Rect(46, Py(36), 49, 1, SteelDark);
        // Rudder, and the ensign on its staff.
        Surface.Rect(24, Py(88), 4, 19, SteelDark);
        Surface.Rect(43, Py(10), 1, 31, Ink);
        // Anchor on the bow.
        Surface.OriginX = _shipOrigin + _extra;
        Surface.Rect(424, Py(46), 1, 8, Ink);
        Surface.Rect(421, Py(53), 7, 1, Ink);
        Surface.Set(421, Py(52), Ink);
        Surface.Set(427, Py(52), Ink);
        Surface.OriginX = _shipOrigin;
    }

    /// <summary>The drive: from the gear case under the engines, along the keel and out to the screw.</summary>
    private void Shaft(Session s)
    {
        double turn = s.Clock * s.Ship.Speed * 0.9;
        int gear = _ship[SectionId.Engines].Left + 6, y = Py(101);
        Surface.Rect(40, y - 1, gear - 36, 4, Ink);
        Surface.Rect(40, y, gear - 36, 2, Brass);
        // Light running along the shaft shows it turning.
        for (int x = 42 + (int)(turn * 4) % 12; x < gear; x += 12) Surface.Rect(x, y, 4, 1, Paper);
        for (int x = 60; x < gear - 8; x += 40) Surface.Rect(x, y - 2, 4, 6, SteelDark);
        // Gear case, from the crankshaft down through the engine room floor.
        Surface.Rect(gear - 5, Py(84), 11, 21, Ink);
        Surface.Rect(gear - 4, Py(85), 9, 19, SteelDark);
        Surface.Disc(gear, Py(89), 3, Brass);
        Surface.Disc(gear, Py(99), 4, Brass);
        Surface.Line(gear, Py(89), gear + Math.Cos(turn) * 3, Py(89) + Math.Sin(turn) * 3, Ink);
        Surface.Line(gear, Py(99), gear - Math.Cos(turn) * 4, Py(99) + Math.Sin(turn) * 4, Ink);
        // The screw, seen from the side: its blades shorten and lengthen as it spins.
        int blade = 2 + (int)Math.Round(Math.Abs(Math.Cos(turn)) * 5);
        Surface.Rect(37, y - 1, 4, 4, Brass);
        Surface.Rect(36, y - blade, 3, blade * 2 + 2, Brass);
        Surface.Rect(36, y - blade, 1, blade * 2 + 2, Paper);
    }

    private void Ensign(Session s)
    {
        for (int i = 0; i < 12; i++)
        {
            int wave = (int)Math.Round(Math.Sin(i * 0.8 - s.Clock * 5));
            Surface.Rect(42 - i, Py(11) + wave, 1, 7, i is 4 or 5 ? White : Red);
            Surface.Set(42 - i, Py(14) + wave, White);
        }
    }

    private void Superstructure(Session s)
    {
        // Funnel over the engine room.
        Surface.OriginX = _shipOrigin + _ship[SectionId.Engines].Left - 168;
        Surface.Rect(195, Py(8), 18, 33, Ink);
        Surface.Rect(196, Py(9), 16, 32, SteelDark);
        Surface.Rect(196, Py(9), 5, 32, Steel);
        Surface.Rect(196, Py(13), 16, 5, Red);
        Surface.Rect(194, Py(7), 20, 2, Ink);
        bool steaming = s.DockedAt == null && s.Ship.Speed > 0.5;
        for (int i = 0; i < (steaming ? 7 : 2); i++)
        {
            double t = (s.Clock * 0.7 + i * 0.37) % 2.6;
            if (t * 9 < 6) Surface.Disc(203 - t * (steaming ? 15 : 4), Py(4) - t * 2, 1.5 + t * 1.6, t < 1 ? C(0x707A7E) : C(0xA9B4B4));
        }
        // Bridge tower. The wheelhouse is open to view.
        bool castle = _ship.HasCastle;
        int rise = _ship.Rise, more = castle ? 18 : 0;
        Surface.OriginX = _shipOrigin + _ship[SectionId.Bridge].Left - 238;
        Surface.Rect(240, Py(26 - rise), 43 + more, 16 + rise, Ink);
        Surface.Rect(241, Py(26 - rise), 41 + more, 15 + rise, SteelLight);
        for (int row = 0; row < (castle ? 2 : 1); row++)
            for (int x = 245; x < 280 + more; x += 8)
            {
                Surface.Rect(x, Py(32 - row * 14), 4, 4, Ink);
                Surface.Rect(x + 1, Py(33 - row * 14), 2, 2, Shallow);
            }
        if (castle) Surface.Rect(239, Py(27), 45 + more, 2, Steel);
        Surface.Rect(236, Py(5 - rise), 51 + more, 22, Ink);
        Surface.Rect(237, Py(8 - rise), 49 + more, 18, C(0xC9B88E));
        Surface.Rect(237, Py(6 - rise), 49 + more, 2, White);
        Surface.Rect(237, Py(10 - rise), 1, 8, Foam);
        Surface.Rect(285 + more, Py(10 - rise), 1, 8, Foam);
        Surface.Rect(279 + more, Py(17 - rise), 4, 9, C(0x6B4528));
        Surface.Ring(278 + more, Py(17 - rise), 3, Brass, 16);
        Surface.Rect(242, Py(19 - rise), 9, 7, C(0x6B4528));
        Surface.Rect(243, Py(18 - rise), 7, 1, Paper);
        if (castle)
        {
            // Rangefinder on the roof.
            Surface.Rect(266, Py(-12), 8, 4, Ink);
            Surface.Rect(256, Py(-12), 28, 2, SteelDark);
            Surface.Rect(255, Py(-12), 2, 3, Ink);
            Surface.Rect(283, Py(-12), 2, 3, Ink);
        }
        else
        {
            Surface.Rect(249, Py(-10), 1, 15, Ink);
            Surface.Rect(245, Py(-2), 9, 1, Ink);
        }
        Surface.OriginX = _shipOrigin;
    }

    private void Interior(Section section, Session s)
    {
        int room = section.Id switch
        {
            SectionId.Engines => C(0x3B4448), SectionId.Bunks or SectionId.BunkRoom => C(0x5B6E7D), SectionId.Canteen => C(0xB9A274),
            SectionId.Bow or SectionId.Stern => C(0x54483A), SectionId.Bridge or SectionId.Castle => C(0x65757A), _ => C(0x4D565A),
        };
        int l = section.Left, w = section.Right - section.Left;
        for (int y = 45; y < 99; y++)
        {
            int right = Math.Min(l + w, HullRight(y) - 3);
            Surface.Rect(l, Py(y), right - l, 1, room);
        }
        for (int f = Deck.LoaderFloor; f <= Deck.PowderFloor; f++)
        {
            int y = (int)_ship.YOf(f);
            Surface.Rect(l, Py(y), Math.Min(l + w, HullRight(y) - 3) - l, 1, Ink);
        }
        // Bulkhead with a doorway on every deck.
        if (section.Id != SectionId.Stern)
            for (int f = Deck.LoaderFloor; f <= Deck.PowderFloor; f++) Surface.Rect(l - 1, Py(_ship.YOf(f) - 17), 2, 4, Ink);

        int F(int floor) => Py(_ship.YOf(floor));
        // Each room is drawn at its first place in the ship, then moved to where it is now.
        Surface.OriginX = _shipOrigin + section.Left - section.Id switch
        {
            SectionId.Engines => 168, SectionId.Bridge or SectionId.Castle => 238, SectionId.Canteen => 334, SectionId.Bow => 384, _ => section.Left,
        };
        switch (section.Id)
        {
            case SectionId.Engines: Engines(s, F(1), F(3)); break;
            case SectionId.Bunks or SectionId.BunkRoom:
                for (int i = 0; i < 12; i++)
                    for (int level = 0; level < (section.Id == SectionId.BunkRoom ? 2 : 1); level++)
                    {
                        int x = l + 5 + i / 3 * 10, y = F(Deck.LoaderFloor + i % 3) - level * 7;
                        Surface.Rect(x, y - 4, 9, 1, C(0x6B4528));
                        Surface.Rect(x, y - 6, 9, 2, C(0xC9D2CE));
                        Surface.Rect(x, y - 7, 2, 2, White);
                        if (level == 1) { Surface.Rect(x, y - 4, 1, 11, C(0x6B4528)); Surface.Rect(x + 8, y - 4, 1, 11, C(0x6B4528)); }
                    }
                break;
            case SectionId.Canteen:
                for (int i = 0; i < 2; i++)
                {
                    int x = 342 + i * 18;
                    Surface.Rect(x, F(1) - 6, 12, 1, C(0x6B4528));
                    Surface.Rect(x + 5, F(1) - 5, 2, 5, C(0x6B4528));
                    Surface.Rect(x + 2, F(1) - 7, 3, 1, White);
                    Surface.Rect(x + 8, F(1) - 8, 2, 2, Red);
                }
                Surface.Rect(342, F(2) - 9, 12, 9, SteelDark);
                Surface.Rect(344, F(2) - 5, 8, 3, (int)(s.Clock * 4) % 2 == 0 ? Red : Yellow);
                Surface.Rect(345, F(2) - 12, 6, 3, Ink);
                for (int i = 0; i < (int)Math.Ceiling(s.Ship.Food / 6); i++)
                {
                    int x = 338 + i % 5 * 8, y = F(3) - 7 - i / 5 * 7;
                    Surface.Rect(x, y, 7, 7, i % 3 == 0 ? C(0xC9A265) : C(0x8A5E36));
                    Surface.Rect(x + 1, y + 2, 5, 1, C(0x5B3B22));
                }
                break;
            case SectionId.Bridge or SectionId.Castle:
                Surface.Rect(242, F(1) - 11, 12, 8, C(0x2D3B40));
                Surface.Rect(244, F(1) - 9, 3, 3, Yellow);
                Surface.Rect(249, F(1) - 9, 3, 3, Red);
                Surface.Rect(268, F(2) - 10, 12, 10, C(0x6B4528));
                for (int i = 0; i < 3; i++) Surface.Rect(269, F(2) - 8 + i * 3, 10, 1, Paper);
                Surface.Rect(242, F(3) - 8, 10, 8, SteelDark);
                break;
            case SectionId.Bow:
                int load = s.Ship.CargoCount, size = Math.Max(1, (int)Math.Ceiling(s.Ship.HoldSize / 18.0));
                for (int i = 0; i < Math.Min(18, (load + size - 1) / size); i++)
                {
                    int floor = 3 - i / 6, x = 390 + i % 6 * 8 - (floor == 3 ? 2 : 0), y = F(floor) - 8;
                    if (x + 8 + _extra > HullRight(_ship.YOf(floor)) - 4) continue;
                    Surface.Rect(x, y, 7, 8, C(0x9A7142));
                    Surface.Frame(x, y, 7, 8, C(0x5B3B22));
                }
                for (int y = F(1) - 14; y < F(1); y += 2) Surface.Rect(424 + (y & 2) / 2, y, 1, 2, SteelLight);
                break;
        }
        Surface.OriginX = _shipOrigin;
    }

    private void Engines(Session s, int deck, int floor)
    {
        // Boiler on the upper decks, reciprocating engine below.
        Surface.Rect(174, deck - 13, 46, 13, C(0x6A4A3A));
        Surface.Rect(174, deck - 13, 46, 3, C(0x8B6650));
        for (int i = 0; i < 3; i++)
        {
            Surface.Rect(178 + i * 14, deck - 7, 9, 6, Ink);
            if (s.DockedAt == null) Surface.Rect(179 + i * 14, deck - 5, 7, 3, ((int)(s.Clock * 6) + i) % 3 == 0 ? Yellow : Red);
        }
        double turn = s.Clock * s.Ship.Speed * 0.9;
        for (int i = 0; i < 3; i++)
        {
            int x = 175 + i * 16, stroke = (int)Math.Round(Math.Sin(turn + i * 2.1) * 3);
            int mid = Py(_ship.YOf(Deck.ShellFloor));
            Surface.Rect(x, mid - 13, 10, 8, SteelDark);
            Surface.Rect(x, mid - 13, 10, 2, Steel);
            Surface.Rect(x + 4, mid - 5 + stroke, 2, 4, SteelLight);
        }
        Surface.Rect(168, floor - 13, 54, 2, Brass);
        for (int i = 0; i < 3; i++) Surface.Disc(178 + i * 14, floor - 12 + Math.Sin(turn + i * 2.1) * 2, 2, SteelLight);
        int fuel = (int)Math.Ceiling(s.Ship.Fuel / 100 * 14);
        Surface.Rect(221, floor - 16, 8, 16, Ink);
        Surface.Rect(222, floor - 15, 6, 14, C(0x2B3438));
        Surface.Rect(222, floor - 1 - fuel, 6, fuel, s.Ship.Fuel < 20 ? Red : C(0xB97B2C));
    }

    private void Stack(Gun gun, Ship ship)
    {
        var section = gun.Room;
        bool fore = gun.IsFore;
        int up = gun.IsUpper ? 10 : 0;
        int mid = (int)section.Middle, dir = fore ? 1 : -1;
        int kick = (int)Math.Round(gun.Recoil * 5);
        // Turret, barbette and barrel.
        int muzzle = mid + dir * (14 - kick);
        int from = Math.Min(muzzle, muzzle + dir * 30), y = Py(31 - up);
        Surface.Rect(from - 1, y, 32, 5, Ink);
        Surface.Rect(from, y + 1, 30, 3, SteelLight);
        Surface.Rect(from, y + 3, 30, 1, SteelDark);
        if (up > 0)
        {
            Surface.Rect(mid - 11, Py(41 - up), 22, up, Ink);
            Surface.Rect(mid - 10, Py(41 - up), 20, up, SteelDark);
        }
        Surface.Rect(mid - 15, Py(27 - up), 30, 14, Ink);
        Surface.Rect(mid - 14, Py(28 - up), 28, 13, Steel);
        Surface.Rect(mid - 14, Py(28 - up), 28, 3, SteelLight);
        Surface.Rect(mid - 4, Py(33 - up), 8, 2, Ink);
        if (gun.Recoil > 0.5) { Surface.Disc(muzzle + dir * 34, y + 2, 6, Yellow); Surface.Disc(muzzle + dir * 33, y + 2, 3, White); }

        // Loader: hoist, breech and the two ready racks.
        int loader = Py(_ship.YOf(Deck.LoaderFloor));
        Surface.Rect(mid - 3, Py(44), 6, 10, SteelDark);
        Surface.Rect(mid - 2, Py(45), 4, 8, gun.Loaded ? Yellow : gun.Ramming > 0 && (int)(gun.Ramming * 6) % 2 == 0 ? Brass : Ink);
        for (int i = 0; i < Gun.RackSize; i++)
        {
            if (i < gun.ShellsUp) ShellAt(mid - 20 + i * 4, loader - 7); else Surface.Rect(mid - 20 + i * 4, loader - 1, 3, 1, Brass);
            if (i < gun.PowderUp) BagAt(mid + 12 + i * 5, loader - 4); else Surface.Rect(mid + 12 + i * 5, loader - 1, 4, 1, Brass);
        }
        // The magazines share the ship's stock.
        int shells = (int)Math.Ceiling(ship.Shells / (double)ship.Guns.Length), bags = (int)Math.Ceiling(ship.Powder / (double)ship.Guns.Length);
        int shellDeck = Py(_ship.YOf(Deck.ShellFloor)), powderDeck = Py(_ship.YOf(Deck.PowderFloor));
        int left = fore ? section.Left + 21 : section.Left + 9;
        for (int i = 0; i < Math.Min(14, (shells + 1) / 2); i++) ShellAt(left + i % 7 * 3, shellDeck - 7 - i / 7 * 8);
        for (int i = 0; i < Math.Min(15, (bags + 1) / 2); i++) BagAt(left + i % 5 * 5, powderDeck - 4 - i / 5 * 4);
    }

    private void ShellAt(int x, int y)
    {
        Surface.Rect(x, y + 2, 2, 5, Brass);
        Surface.Rect(x, y + 1, 2, 1, Red);
        Surface.Set(x, y, Red);
    }

    private void BagAt(int x, int y)
    {
        Surface.Rect(x, y + 1, 4, 3, C(0xD8CBA6));
        Surface.Rect(x + 1, y, 2, 1, C(0x8D8164));
    }

    private void DrawSailor(Sailor h, Session s)
    {
        int x = (int)Math.Round(h.X), y = Py(_ship.YOf(h.Floor));
        int skin = C(0xE3B58F), coat = h.Role switch
        {
            Role.Captain => C(0x1F2F4A), Role.Engineer => C(0xC9772B), Role.Cook => White, _ => Blue,
        };
        if (!h.Fit) coat = Surface.Mix(coat, Red, 0.5);
        if (h.Duty is Duty.Sleeping or Duty.Sickbay && !h.Moving)
        {
            if (_ship.Berth(h.Bunk).Upper) y -= 7;
            Surface.Rect(x - 2, y - 7, 7, 2, coat);
            Surface.Rect(x - 4, y - 8, 2, 2, skin);
            if ((int)(s.Clock * 1.5 + h.Bunk) % 3 == 0) Surface.Text(x - 1, y - 14, h.Fit ? "Z" : "+", h.Fit ? White : Red);
            return;
        }
        int step = h.Moving ? (int)(s.Clock * 8 + h.Bunk) % 2 : 0;
        Surface.Rect(x - 1 - step, y - 3, 1, 3, Ink);
        Surface.Rect(x + step, y - 3, 1, 3, Ink);
        Surface.Rect(x - 2, y - 8, 4, 5, coat);
        Surface.Rect(x - 1, y - 11, 3, 3, skin);
        Surface.Rect(x - 1, y - 12, 3, 1, h.Role == Role.Captain ? Brass : White);
        int hand = h.FacingRight ? x + 2 : x - 4;
        if (h.Carrying == Load.Shell) ShellAt(hand, y - 10);
        else if (h.Carrying == Load.Powder) BagAt(hand, y - 8);
        else if (h.Duty == Duty.Repairing && !h.Moving) Surface.Rect(hand, y - 7 - (int)(s.Clock * 5) % 2 * 2, 2, 2, Yellow);
    }

    private void Damage(Section section, Session s)
    {
        if (section.Flash > 0.9) Surface.Blend(section.Left, Py(44), section.Right - section.Left, 56, White, 0.6);
        if (section.Hp >= 0.6) return;
        int fires = section.Hp < 0.25 ? 4 : section.Hp < 0.45 ? 2 : 1;
        for (int i = 0; i < fires; i++)
        {
            int x = section.Left + 8 + i * (section.Right - section.Left - 14) / 4, y = Py(_ship.YOf(1 + i % 3));
            int h = 4 + (int)(s.Clock * 7 + i * 3) % 3;
            Surface.Rect(x, y - h, 4, h, Red);
            Surface.Rect(x + 1, y - h + 2, 2, h - 2, Yellow);
        }
    }
}
