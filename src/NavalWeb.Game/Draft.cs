namespace NavalWeb.Game;

/// <summary>
/// A course that is still being written. Legs have a distance; the ray runs on from the start of the last one
/// along its bearing, as far as there is water.
/// </summary>
public sealed record CourseDraft(List<(double X, double Y, bool Blocked)> Legs, double RayX, double RayY, double Bearing, double Clear, bool Land);

public sealed partial class Session
{
    private static readonly double[] ZoomSteps = [1, 1.5, 2, 3];
    private int _zoomStep;

    /// <summary>World pixels per picture pixel.</summary>
    public double Zoom => ZoomSteps[_zoomStep];
    public bool CanZoomIn => _zoomStep > 0;
    public bool CanZoomOut => _zoomStep < ZoomSteps.Length - 1;
    public void ZoomBy(int steps) => _zoomStep = Math.Clamp(_zoomStep + steps, 0, ZoomSteps.Length - 1);

    private void OrderZoom(string[] args)
    {
        switch (args.FirstOrDefault())
        {
            case "out" when CanZoomOut: ZoomBy(1); Say("Chart zoomed out."); break;
            case "in" when CanZoomIn: ZoomBy(-1); Say("Chart zoomed in."); break;
            case "out": Say("That is the smallest scale we have."); break;
            case "in": Say("That is the largest scale we have."); break;
            default: Say("Type \"zoom out\" or \"zoom in\".", Tone.Bad); break;
        }
    }

    /// <summary>Reads a half-typed "plot" or "course" order, so the chart can show where it leads.</summary>
    public CourseDraft? ReadDraft()
    {
        if (Writing.Length == 0 || DockedAt != null || Sunk) return null;
        var words = Split(Writing);
        if (words.Length < 2 || words[0] is not ("plot" or "course" or "steer" or "heading" or "come" or "helm")) return null;
        var args = words.Skip(1).Where(w => !Filler.Contains(w)).ToArray();
        if (words[0] != "plot") args = args.Take(1).ToArray();

        var legs = new List<(double, double, bool)>();
        double x = Ship.X, y = Ship.Y;
        CourseDraft? draft = null;
        for (int i = 0; i < args.Length; i += 2)
        {
            if (!Number(args[i], out double bearing) || bearing > 360) break;
            double clear = World.ClearWater(x, y, bearing, 1200);
            bool land = World.IsLand(x + Nav.Dx(bearing) * clear, y + Nav.Dy(bearing) * clear);
            draft = new(legs, x, y, bearing, clear, land);
            if (i + 1 >= args.Length || !Number(args[i + 1], out double metres) || metres <= 0) break;
            double d = Math.Min(metres / Nav.MetresPerPixel, 1200);
            (x, y) = (x + Nav.Dx(bearing) * d, y + Nav.Dy(bearing) * d);
            legs.Add((x, y, clear < d));
            if (clear < d) break;
        }
        return draft;
    }
}
