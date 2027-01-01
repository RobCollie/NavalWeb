namespace NavalWeb.Game;

/// <summary>How the picture fits the window. Width, Height and Footer are in game pixels.</summary>
public readonly record struct View(int Width, int Height, int Footer, double PixelSize, bool FullPage)
{
    private const double SideRoom = 150, OrderLine = 56;

    /// <summary>Free space beside the ship, in CSS pixels.</summary>
    public double Side => (Width - Painter.ShipWidth) / 2 * PixelSize;

    /// <summary>
    /// Picks the largest whole-number pixel that leaves room for the gauges and crew beside the ship.
    /// Small windows get a picture across the top with everything else below it.
    /// </summary>
    public static View Fit(double width, double height, double density)
    {
        density = Math.Clamp(density, 0.5, 5);
        width = Math.Max(width, 200);
        height = Math.Max(height, 200);
        for (int scale = 16; scale >= 1; scale--)
        {
            double pixel = scale / density;
            int w = (int)Math.Ceiling(width / pixel), h = (int)Math.Ceiling(height / pixel);
            int footer = (int)Math.Ceiling(OrderLine / pixel);
            var view = new View(w, h, footer, pixel, true);
            if (pixel < 1.5 || w > World.Width || h - footer - Painter.PanelHeight > World.Height) break;
            if (h >= 300 && view.Side >= SideRoom) return view;
        }
        double size = Math.Max(Math.Floor(width * density / Painter.ShipWidth) / density, width / World.Width);
        if (width / size < Painter.ShipWidth || size * density < 1) size = width / Painter.ShipWidth;
        int tall = (int)(Math.Min(width * 0.75, height * 0.6) / size);
        return new View((int)Math.Ceiling(width / size), Math.Clamp(tall, 250, 600), 0, size, false);
    }
}
