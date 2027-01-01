namespace NavalWeb.Game;

/// <summary>A software pixel surface. Colours are packed the way canvas ImageData expects them.</summary>
public sealed class Surface(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public int[] Pixels { get; } = new int[width * height];

    /// <summary>Added to every coordinate, so a scene can be drawn in its own space.</summary>
    public int OriginX { get; set; }
    public int OriginY { get; set; }

    public static int Rgb(int hex) =>
        unchecked((int)0xFF000000) | ((hex & 0xFF) << 16) | (hex & 0xFF00) | ((hex >> 16) & 0xFF);

    public static int Mix(int a, int b, double t)
    {
        int k = (int)(Math.Clamp(t, 0, 1) * 256);
        int Channel(int shift) => ((((a >> shift) & 0xFF) * (256 - k) + ((b >> shift) & 0xFF) * k) >> 8) << shift;
        return unchecked((int)0xFF000000) | Channel(0) | Channel(8) | Channel(16);
    }

    public void Set(int x, int y, int color)
    {
        x += OriginX;
        y += OriginY;
        if ((uint)x < (uint)Width && (uint)y < (uint)Height) Pixels[y * Width + x] = color;
    }

    public void Set(double x, double y, int color) => Set((int)Math.Floor(x), (int)Math.Floor(y), color);

    public void Rect(int x, int y, int w, int h, int color)
    {
        x += OriginX;
        y += OriginY;
        int x0 = Math.Max(0, x), x1 = Math.Min(Width, x + w);
        if (x1 <= x0) return;
        for (int r = Math.Max(0, y); r < Math.Min(Height, y + h); r++)
            Pixels.AsSpan(r * Width + x0, x1 - x0).Fill(color);
    }

    public void Blend(int x, int y, int w, int h, int color, double t)
    {
        x += OriginX;
        y += OriginY;
        for (int r = Math.Max(0, y); r < Math.Min(Height, y + h); r++)
            for (int c = Math.Max(0, x); c < Math.Min(Width, x + w); c++)
                Pixels[r * Width + c] = Mix(Pixels[r * Width + c], color, t);
    }

    public void Frame(int x, int y, int w, int h, int color)
    {
        Rect(x, y, w, 1, color);
        Rect(x, y + h - 1, w, 1, color);
        Rect(x, y, 1, h, color);
        Rect(x + w - 1, y, 1, h, color);
    }

    /// <summary>Dots along a line: draws every step-th pixel. maxY keeps map lines off the ship panel.</summary>
    public void Line(double x0, double y0, double x1, double y1, int color, int step = 1, int maxY = int.MaxValue)
    {
        int n = (int)Math.Ceiling(Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)));
        for (int i = 0; i <= n; i += step)
        {
            double t = n == 0 ? 0 : (double)i / n, y = y0 + (y1 - y0) * t;
            if (y < maxY) Set(x0 + (x1 - x0) * t, y, color);
        }
    }

    public void Ring(double cx, double cy, double radius, int color, int dots, int maxY = int.MaxValue)
    {
        for (int i = 0; i < dots; i++)
        {
            double a = Math.PI * 2 * i / dots, y = cy + Math.Sin(a) * radius;
            if (y < maxY) Set(cx + Math.Cos(a) * radius, y, color);
        }
    }

    public void Disc(double cx, double cy, double radius, int color, int maxY = int.MaxValue)
    {
        for (int y = (int)Math.Floor(cy - radius); y <= cy + radius; y++)
            for (int x = (int)Math.Floor(cx - radius); x <= cx + radius; x++)
                if (y < maxY && (x - cx) * (x - cx) + (y - cy) * (y - cy) <= radius * radius) Set(x, y, color);
    }

    // ---- 3x5 lettering. Each glyph is five rows of three bits. ----

    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.:-%/+";
    private static readonly string[] Glyphs =
    [
        "25755", "65656", "34443", "65556", "74647", "74644", "34553", "55755", "72227", "11152", "55655", "44447", "57755",
        "65555", "25552", "65644", "25563", "65655", "34216", "72222", "55557", "55552", "55775", "55255", "55222", "71247",
        "75557", "26227", "61247", "61216", "55711", "74616", "34652", "71222", "25252", "25316",
        "00002", "02020", "00700", "51245", "11244", "02720",
    ];

    public static int TextWidth(string text) => text.Length * 4 - 1;

    public void Text(int x, int y, string text, int color)
    {
        foreach (char raw in text)
        {
            int g = Letters.IndexOf(char.ToUpperInvariant(raw));
            if (g >= 0)
                for (int r = 0; r < 5; r++)
                {
                    int bits = Glyphs[g][r] - '0';
                    for (int b = 0; b < 3; b++)
                        if ((bits & (4 >> b)) != 0) Set(x + b, y + r, color);
                }
            x += 4;
        }
    }

    public void Label(int centre, int y, string text, int color, int shadow)
    {
        int x = centre - TextWidth(text) / 2;
        Text(x + 1, y + 1, text, shadow);
        Text(x, y, text, color);
    }
}
