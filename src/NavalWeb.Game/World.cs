namespace NavalWeb.Game;

/// <summary>World distances are in map pixels. One pixel is 50 metres.</summary>
public static class Nav
{
    public const double MetresPerPixel = 50;

    public static double Norm(double deg)
    {
        deg %= 360;
        return deg < 0 ? deg + 360 : deg;
    }

    /// <summary>Signed turn from one bearing to another, -180..180.</summary>
    public static double Turn(double from, double to)
    {
        double d = Norm(to - from);
        return d > 180 ? d - 360 : d;
    }

    public static double Dx(double bearing) => Math.Sin(bearing * Math.PI / 180);
    public static double Dy(double bearing) => -Math.Cos(bearing * Math.PI / 180);
    public static double Bearing(double x1, double y1, double x2, double y2) =>
        Norm(Math.Atan2(x2 - x1, y1 - y2) * 180 / Math.PI);

    public static double Dist(double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1, dy = y2 - y1;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static string Deg(double bearing) => ((int)Math.Round(Norm(bearing)) % 360).ToString("000");
    public static int Metres(double pixels) => (int)Math.Round(pixels * MetresPerPixel / 50) * 50;
}

public sealed class Port
{
    public required string Name { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public bool Known { get; set; }
    public int[] Prices { get; } = new int[Goods.All.Length];
}

public sealed class Fort() : Target(90)
{
    public required string Name { get; init; }
    public override string Title => Name;
    public override string Call => Name.Split(' ')[^1];
    public override string[] Names => Name.ToLowerInvariant().Split(' ');
    public override double Size => 1;
    public double Reload { get; set; } = 4;
    public bool Known { get; set; }
}

public sealed record Good(string Name, int BasePrice);

public static class Goods
{
    public static readonly Good[] All =
    [
        new("grain", 10), new("timber", 18), new("wool", 26), new("tools", 38), new("spice", 62),
    ];
}

public sealed class World
{
    public const int Width = 960, Height = 640, Cell = 2;
    public const int Cols = Width / Cell, Rows = Height / Cell;
    public const int FogCell = 8, FogCols = Width / FogCell, FogRows = Height / FogCell;
    private const double Sea = 0.56;

    private static readonly string[] PortNames = ["Ravnsholm", "Skarvik", "Tornby", "Ekeroy", "Lundhavn", "Grimsted"];
    private static readonly string[] FortNames = ["Fort Hauk", "Fort Jern", "Fort Ulv", "Fort Storm", "Fort Brand"];

    private readonly double[] _height = new double[Cols * Rows];
    private readonly bool[] _ocean = new bool[Cols * Rows];

    public int Seed { get; }
    public bool[] Explored { get; } = new bool[FogCols * FogRows];
    public List<Port> Ports { get; } = [];
    public List<Fort> Forts { get; } = [];

    public World(int seed)
    {
        Seed = seed;
        var rng = new Random(seed);
        for (int r = 0; r < Rows; r++)
        {
            for (int c = 0; c < Cols; c++)
            {
                double edge = Math.Min(Math.Min(c, Cols - 1 - c), Math.Min(r, Rows - 1 - r)) / 36.0;
                double h = Noise(c / 46.0, r / 46.0) * 0.6 + Noise(c / 19.0 + 50, r / 19.0) * 0.27
                         + Noise(c / 7.0, r / 7.0 + 90) * 0.13;
                _height[r * Cols + c] = h - Math.Max(0, 1 - edge) * 0.5;
            }
        }
        FloodOcean();
        PlacePorts(rng);
        PlaceForts(rng);
    }

    public double HeightAt(int col, int row) => _height[row * Cols + col] - Sea;

    public bool IsLand(double x, double y)
    {
        int c = (int)Math.Floor(x / Cell), r = (int)Math.Floor(y / Cell);
        return c >= 0 && r >= 0 && c < Cols && r < Rows && _height[r * Cols + c] > Sea;
    }

    public bool InBounds(double x, double y) => x >= 6 && y >= 6 && x < Width - 6 && y < Height - 6;
    public bool IsOpenSea(double x, double y)
    {
        int c = (int)Math.Floor(x / Cell), r = (int)Math.Floor(y / Cell);
        return InBounds(x, y) && _ocean[r * Cols + c];
    }

    /// <summary>Distance that can be sailed along a bearing before land, up to max.</summary>
    public double ClearWater(double x, double y, double bearing, double max)
    {
        for (double d = 0.5; d < max; d += 0.5)
        {
            double px = x + Nav.Dx(bearing) * d, py = y + Nav.Dy(bearing) * d;
            if (!InBounds(px, py) || IsLand(px, py)) return d;
        }
        return max;
    }

    public bool IsExplored(double x, double y)
    {
        int c = (int)Math.Floor(x / FogCell), r = (int)Math.Floor(y / FogCell);
        return c >= 0 && r >= 0 && c < FogCols && r < FogRows && Explored[r * FogCols + c];
    }

    public void Reveal(double x, double y, double radius)
    {
        int c0 = Math.Max(0, (int)Math.Floor((x - radius) / FogCell));
        int c1 = Math.Min(FogCols - 1, (int)Math.Floor((x + radius) / FogCell));
        int r0 = Math.Max(0, (int)Math.Floor((y - radius) / FogCell));
        int r1 = Math.Min(FogRows - 1, (int)Math.Floor((y + radius) / FogCell));
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
                if (Nav.Dist(x, y, (c + 0.5) * FogCell, (r + 0.5) * FogCell) <= radius)
                    Explored[r * FogCols + c] = true;
    }

    public (double X, double Y) RandomSea(Random rng, double clearance = 10)
    {
        for (int i = 0; i < 4000; i++)
        {
            double x = 20 + rng.NextDouble() * (Width - 40), y = 20 + rng.NextDouble() * (Height - 40);
            if (!IsOpenSea(x, y)) continue;
            bool clear = true;
            for (int b = 0; b < 360 && clear; b += 45) clear = ClearWater(x, y, b, clearance) >= clearance;
            if (clear) return (x, y);
        }
        return (12, 12);
    }

    private void FloodOcean()
    {
        // The rim is always water, so everything reachable from the corner is the open sea.
        var queue = new Queue<int>();
        queue.Enqueue(0);
        _ocean[0] = true;
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            int c = i % Cols, r = i / Cols;
            Visit(c - 1, r); Visit(c + 1, r); Visit(c, r - 1); Visit(c, r + 1);
        }

        void Visit(int c, int r)
        {
            if (c < 0 || r < 0 || c >= Cols || r >= Rows) return;
            int i = r * Cols + c;
            if (_ocean[i] || _height[i] > Sea) return;
            _ocean[i] = true;
            queue.Enqueue(i);
        }
    }

    private void PlacePorts(Random rng)
    {
        double spacing = 210;
        for (int tries = 0; Ports.Count < PortNames.Length && tries < 60000; tries++)
        {
            if (tries % 4000 == 3999) spacing *= 0.85;
            int c = rng.Next(8, Cols - 8), r = rng.Next(8, Rows - 8);
            double x = (c + 0.5) * Cell, y = (r + 0.5) * Cell;
            if (!IsOpenSea(x, y) || !TouchesLand(c, r)) continue;
            if (Ports.Any(p => Nav.Dist(p.X, p.Y, x, y) < spacing)) continue;
            int open = 0;
            for (int b = 0; b < 360; b += 30)
                if (ClearWater(x, y, b, 50) >= 50) open++;
            if (open < 4) continue;
            var port = new Port { Name = PortNames[Ports.Count], X = x, Y = y };
            for (int g = 0; g < Goods.All.Length; g++)
                port.Prices[g] = Math.Max(2, (int)Math.Round(Goods.All[g].BasePrice * (0.6 + rng.NextDouble() * 0.9)));
            Ports.Add(port);
        }
    }

    private void PlaceForts(Random rng)
    {
        for (int tries = 0; Forts.Count < FortNames.Length && tries < 40000; tries++)
        {
            int c = rng.Next(8, Cols - 8), r = rng.Next(8, Rows - 8);
            double x = (c + 0.5) * Cell, y = (r + 0.5) * Cell;
            if (!IsLand(x, y)) continue;
            bool coast = false;
            for (int b = 0; b < 360; b += 45) coast |= IsOpenSea(x + Nav.Dx(b) * 8, y + Nav.Dy(b) * 8);
            if (!coast) continue;
            if (Ports.Any(p => Nav.Dist(p.X, p.Y, x, y) < 125)) continue;
            if (Forts.Any(f => Nav.Dist(f.X, f.Y, x, y) < 130)) continue;
            Forts.Add(new Fort { Name = FortNames[Forts.Count], X = x, Y = y });
        }
    }

    private bool TouchesLand(int c, int r) =>
        _height[r * Cols + c - 1] > Sea || _height[r * Cols + c + 1] > Sea ||
        _height[(r - 1) * Cols + c] > Sea || _height[(r + 1) * Cols + c] > Sea;

    private double Noise(double x, double y)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        double top = Hash(xi, yi) + (Hash(xi + 1, yi) - Hash(xi, yi)) * fx;
        double bottom = Hash(xi, yi + 1) + (Hash(xi + 1, yi + 1) - Hash(xi, yi + 1)) * fx;
        return top + (bottom - top) * fy;
    }

    private double Hash(int x, int y)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + Seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (double)0xFFFFFF;
        }
    }
}
