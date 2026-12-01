using System.Globalization;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What a run does when it finds her on neither its own ground nor at home.</summary>
public enum StartInPlaceKind
{
    /// <summary>The recall home, then the way back: the rule before this one.</summary>
    RecallHome,

    /// <summary>The waiting hunt order names the ground she stands on: it is taken where she stands.</summary>
    TakeOrder,

    /// <summary>She stands on a ground an order could name and none is waiting yet: the recall home waits, bounded.</summary>
    WaitForOrder,
}

/// <summary>A verdict of <see cref="StartInPlaceRule.Decide"/>.</summary>
/// <param name="Kind">What she does.</param>
/// <param name="Ground">The ground she stands on that the verdict is about, or null.</param>
/// <param name="Why">The reason, for the log.</param>
public readonly record struct StartInPlace(StartInPlaceKind Kind, HuntingGround? Ground, string Why);

/// <summary>
/// A run that starts on its hunt order's ground takes the order where she stands, with no recall home first (docs/session.md section 54, "A start on the order's ground"). The known state asks it when she stands
/// neither on the run's ground nor at home.
/// </summary>
public static class StartInPlaceRule
{
    /// <summary>
    /// How long the recall home waits for an order on a session's first run, in seconds. An order's owner gives it once her first live picture is written: live 2026-12-01, she entered the world at 13:13:07.49 UTC and the
    /// desk's hunt order was received at 13:13:14.58, 7.1 s later. The bound is near three times that.
    /// </summary>
    public const double OrderWaitSeconds = 20;

    /// <summary>
    /// Why the session's top-up makes no trip home (docs/session.md section 191.3), or null when it makes one as before. It holds on the run a hunt order taken in place started: the lease steers, was taken where she
    /// stood, names the run's ground, and she still stands in that ground's landblocks. The top-up is asked only with every line over its trip line, so the counters call the next trip.
    /// </summary>
    /// <param name="lease">The hunt lease, or null.</param>
    /// <param name="runGround">The ground the run was built on.</param>
    /// <param name="cell">The cell she stands in.</param>
    public static string? HoldsTopUp(HuntLease? lease, HuntingGround runGround, uint cell)
    {
        ArgumentNullException.ThrowIfNull(runGround);
        return lease is { Steers: true, TakenInPlace: true } && string.Equals(lease.Ground, runGround.Key, StringComparison.Ordinal) && runGround.InLandblocks(cell)
            ? string.Create(CultureInfo.InvariantCulture, $"the hunt order {lease.Id} was taken on {runGround.Key} where she stood, and she stands in its landblock 0x{cell >> 16:X4}")
            : null;
    }

    /// <summary>The verdict for a body on neither the run's ground nor at home.</summary>
    /// <param name="cell">The cell she stands in.</param>
    /// <param name="runGround">The key of the ground the run was built on.</param>
    /// <param name="orderGround">The ground of the hunt order that waits, or null with none waiting.</param>
    /// <param name="firstRun">True on a session's first run before its first cycle ends: a run a rung move started waits for no order.</param>
    /// <param name="hostile">A hostile is in reach: nothing waits.</param>
    /// <param name="waitedSeconds">The seconds since this run first asked.</param>
    /// <param name="grounds">Every ground an order may name (<see cref="GroundCatalog.All"/>).</param>
    public static StartInPlace Decide(uint cell, string runGround, string? orderGround, bool firstRun, bool hostile, double waitedSeconds, IReadOnlyList<HuntingGround> grounds)
    {
        ArgumentNullException.ThrowIfNull(runGround);
        ArgumentNullException.ThrowIfNull(grounds);
        var c = CultureInfo.InvariantCulture;
        var landblock = cell >> 16;
        if (orderGround is not null)
        {
            var asked = grounds.FirstOrDefault(g => string.Equals(g.Key, orderGround, StringComparison.Ordinal));
            return asked is not null && asked.InLandblocks(cell)
                ? new(StartInPlaceKind.TakeOrder, asked, string.Create(c, $"the hunt order that waits names {asked.Key}, and she stands in its landblock 0x{landblock:X4}: it is taken where she stands, with no recall home"))
                : new(StartInPlaceKind.RecallHome, null, string.Create(c, $"the hunt order that waits names {orderGround}, which has no landblock 0x{landblock:X4}: the recall home, as on any other place"));
        }

        var here = grounds.FirstOrDefault(g => !string.Equals(g.Key, runGround, StringComparison.Ordinal) && g.InLandblocks(cell));
        if (here is null)
        {
            return new(StartInPlaceKind.RecallHome, null, string.Create(c, $"no ground an order may name has the landblock 0x{landblock:X4}"));
        }

        if (!firstRun)
        {
            return new(StartInPlaceKind.RecallHome, here, $"she stands on {here.Key} and no hunt order waits; this is no session's first run, so nothing is waited for");
        }

        if (hostile)
        {
            return new(StartInPlaceKind.RecallHome, here, $"she stands on {here.Key} and no hunt order waits; a hostile is in reach, so nothing is waited for");
        }

        return waitedSeconds < OrderWaitSeconds
            ? new(StartInPlaceKind.WaitForOrder, here, string.Create(c, $"she stands on {here.Key} at the session's start and no hunt order waits yet: the recall home waits up to {OrderWaitSeconds:0} s for one that names it"))
            : new(StartInPlaceKind.RecallHome, here, string.Create(c, $"she stands on {here.Key} and no hunt order that names it came within {OrderWaitSeconds:0} s"));
    }
}
