namespace NavalWeb.Game;

/// <summary>Giving a target by hand: hold the ship, drag to an enemy, let go.</summary>
public sealed partial class Session
{
    private const double Grip = 14, Snap = 14;
    private double _aimX, _aimY;

    public bool Aiming { get; private set; }
    /// <summary>Where the pointer is, in the world.</summary>
    public (double X, double Y) Pointer => (_aimX, _aimY);

    public bool OverShip(double x, double y) => DockedAt == null && !Sunk && Nav.Dist(x, y, Ship.X, Ship.Y) <= Grip * Zoom;

    /// <summary>What can be picked by hand: ships in sight and forts on the chart.</summary>
    public IEnumerable<Target> Pickable => Targets.Where(t => t is not Enemy e || CanSee(e));

    /// <summary>The target under the pointer, if any.</summary>
    public Target? Picked => Pickable.Where(t => Nav.Dist(t.X, t.Y, _aimX, _aimY) <= Snap * Zoom)
        .MinBy(t => Nav.Dist(t.X, t.Y, _aimX, _aimY));

    public bool StartAim(double x, double y)
    {
        if (!OverShip(x, y)) return false;
        Aiming = true;
        MoveAim(x, y);
        return true;
    }

    public void MoveAim(double x, double y) => (_aimX, _aimY) = (x, y);

    public void CancelAim() => Aiming = false;

    /// <summary>Gives the picked target to both guns. Letting go on our own ship is a change of mind.</summary>
    public void ReleaseAim()
    {
        if (!Aiming) return;
        Aiming = false;
        if (DockedAt != null || Sunk) return;
        if (Picked is { } target) Order($"fire all {target.Call.ToLowerInvariant()}");
        else if (!OverShip(_aimX, _aimY)) Say("No target there. Drag from our ship to an enemy.");
    }
}
