namespace NavalWeb.Game;

/// <summary>Where a shell should go to meet a target.</summary>
public readonly record struct AimMark(double X, double Y, bool InReach);

/// <summary>Aiming by hand: hold the ship, drag to a point, let go to fire.</summary>
public sealed partial class Session
{
    private const double Grip = 14, Snap = 9;
    private double _aimX, _aimY;

    public bool Aiming { get; private set; }

    public bool OverShip(double x, double y) => DockedAt == null && !Sunk && Nav.Dist(x, y, Ship.X, Ship.Y) <= Grip * Zoom;

    /// <summary>One mark for each ship in sight, ahead of it if it is moving, and one for each fort in reach.</summary>
    public IEnumerable<AimMark> AimMarks()
    {
        foreach (var e in Contacts)
        {
            var (bearing, range) = Solution(e);
            yield return new(Ship.X + Nav.Dx(bearing) * range, Ship.Y + Nav.Dy(bearing) * range, range <= Ship.GunRange);
        }
        foreach (var f in World.Forts.Where(f => f.Alive && f.Known && Nav.Dist(f.X, f.Y, Ship.X, Ship.Y) <= Ship.GunRange))
            yield return new(f.X, f.Y, true);
    }

    /// <summary>The point being aimed at. It sticks to a mark that is close, and follows it.</summary>
    public AimMark Aim
    {
        get
        {
            var near = AimMarks().Where(m => Nav.Dist(m.X, m.Y, _aimX, _aimY) <= Snap * Zoom)
                .OrderBy(m => Nav.Dist(m.X, m.Y, _aimX, _aimY)).Take(1).ToList();
            return near.Count > 0 ? near[0] : new(_aimX, _aimY, Nav.Dist(_aimX, _aimY, Ship.X, Ship.Y) <= Ship.GunRange);
        }
    }

    public bool StartAim(double x, double y)
    {
        if (!OverShip(x, y)) return false;
        Aiming = true;
        MoveAim(x, y);
        return true;
    }

    public void MoveAim(double x, double y) => (_aimX, _aimY) = (x, y);

    public void CancelAim() => Aiming = false;

    /// <summary>Fires at the aim. Letting go on our own ship is a change of mind.</summary>
    public void ReleaseAim()
    {
        if (!Aiming) return;
        Aiming = false;
        var aim = Aim;
        bool onMark = aim.X != _aimX || aim.Y != _aimY;
        if (DockedAt != null || Sunk || (!onMark && OverShip(aim.X, aim.Y))) return;
        Order($"fire all {Nav.Deg(Nav.Bearing(Ship.X, Ship.Y, aim.X, aim.Y))} {Nav.Metres(Nav.Dist(Ship.X, Ship.Y, aim.X, aim.Y))}");
    }

    /// <summary>Whether the bridge leaves a gun free to fire on a bearing.</summary>
    public bool Bears(Gun gun, double bearing)
    {
        double relative = Math.Abs(Nav.Turn(Ship.Heading, bearing));
        return (gun == Ship.Aft ? 180 - relative : relative) <= 145;
    }

    public bool Ready(Gun gun, double bearing) => gun.Loaded && Ship[gun.Section].Hp >= 0.25 && Bears(gun, bearing);
}
