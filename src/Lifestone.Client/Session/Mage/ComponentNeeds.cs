namespace Lifestone.Client.Session.Mage;

/// <summary>
/// M6 7 AT (live, 2026-11-06: "level III needs Blue Taper 1643, which the pack does not hold", four of nine lines lapsed for 70 minutes, <c>pass: casts=0</c> every minute, and nothing sent her home): the components the buff passes found
/// the pack short of, by weenie class. A pass that skips a level for want of a component notes it here (<see cref="Note"/>: the line, the count one cast burns); the logistics counters raise that stock line's trip and keep lines to
/// <see cref="PassesKept"/> passes of the lines that burn it (<see cref="WantOf"/>), so the next check names the trip (<c>stock:&lt;component&gt;</c>) once and the trip buys it. One per session (<see cref="Shared"/>), game thread only; the tests give
/// each their own. A need is never forgotten: a ground's profile keep stays the floor and this is the higher line the book needs.
/// <para>It also holds the buff plan's burns of the full formula (<see cref="Plan"/>, docs/session.md section 194.1): the keep each such component needs until the next planned trip, and which of them only skippable buffs burn.</para>
/// </summary>
public sealed class ComponentNeeds
{
    /// <summary>How many passes of the lines in the book a trip's keep pays for (the brief's "at least two").</summary>
    public const int PassesKept = 2;

    private readonly Dictionary<uint, Need> _needs = [];

    /// <summary>The session's needs.</summary>
    public static ComponentNeeds Shared { get; } = new();

    /// <summary>A number that rises each time a note changes a line's want (for the counters' cache).</summary>
    public int Version { get; private set; }

    /// <summary>The components noted.</summary>
    public int Count => _needs.Count;

    /// <summary>Notes that <paramref name="line"/> was skipped for want of <paramref name="name"/> (<paramref name="wcid"/>), one cast burning <paramref name="perCast"/>; true when the want rose (the caller logs it, once).</summary>
    /// <param name="wcid">The component's weenie class id.</param>
    /// <param name="name">The component's name.</param>
    /// <param name="line">The buff line's name.</param>
    /// <param name="perCast">The count one cast of the skipped level burns.</param>
    /// <remarks>
    /// An account-only component (<see cref="FociComponents.IsAccountOnly"/>: a coloured taper, herb, powder, potion or talisman) is never noted: she buys none, so the line it
    /// would pay for waits on its school's focus (docs/autopilot-rules.md, "Components: Prismatic Tapers and scarabs only").
    /// </remarks>
    public bool Note(uint wcid, string name, string line, int perCast)
    {
        ArgumentException.ThrowIfNullOrEmpty(line);
        if (perCast <= 0 || FociComponents.IsAccountOnly(wcid))
        {
            return false;
        }

        if (!_needs.TryGetValue(wcid, out var need))
        {
            _needs[wcid] = need = new Need(name, []);
        }

        if (need.Lines.TryGetValue(line, out var known) && known >= perCast)
        {
            return false;
        }

        need.Lines[line] = perCast;
        Version++;
        return true;
    }

    /// <summary>The count of <paramref name="wcid"/> that <see cref="PassesKept"/> passes of the noted lines burn, or 0 when it was never noted.</summary>
    /// <param name="wcid">The component's weenie class id.</param>
    public int WantOf(uint wcid)
    {
        if (!_needs.TryGetValue(wcid, out var need))
        {
            return 0;
        }

        var perPass = 0;
        foreach (var n in need.Lines.Values)
        {
            perPass += n;
        }

        return PassesKept * perPass;
    }

    /// <summary>The count of <paramref name="wcid"/> one pass of the noted lines burns (<see cref="WantOf"/> over <see cref="PassesKept"/>), or 0 when it was never noted.</summary>
    /// <param name="wcid">The component's weenie class id.</param>
    public int PassOf(uint wcid) => WantOf(wcid) / PassesKept;

    /// <summary>The weenie class ids noted.</summary>
    public IEnumerable<uint> Wcids => _needs.Keys;

    /// <summary>The name of a noted component, or empty.</summary>
    /// <param name="wcid">The component's weenie class id.</param>
    public string NameOf(uint wcid) => _needs.TryGetValue(wcid, out var need) ? need.Name : _plan.Components.TryGetValue(wcid, out var c) ? c.Name : string.Empty;

    private BurnPlan _plan = BurnPlan.Empty;
    private readonly Dictionary<uint, int> _measured = [];

    /// <summary>The buff plan's burns of the full formula (<see cref="BurnPlan"/>), as last stated.</summary>
    public BurnPlan Plan => _plan;

    /// <summary>States the buff plan (the visit's, the autopilot's on a change of what it reads); true when it changed a floor or a skip-only reading.</summary>
    /// <param name="plan">The plan.</param>
    public bool StatePlan(BurnPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Key == _plan.Key && plan.Components.Count == _plan.Components.Count)
        {
            _plan = plan;
            return false;
        }

        _plan = plan;
        Version++;
        return true;
    }

    /// <summary>States the keep her measured use sizes for <paramref name="wcid"/> (<see cref="BurnPlan.MeasuredKeep"/>), raised only in a session; true when it rose.</summary>
    /// <param name="wcid">The component's weenie class id.</param>
    /// <param name="keep">The measured keep.</param>
    public bool StateMeasured(uint wcid, int keep)
    {
        if (keep <= _measured.GetValueOrDefault(wcid))
        {
            return false;
        }

        _measured[wcid] = keep;
        Version++;
        return true;
    }

    /// <summary>
    /// The keep the plan gives <paramref name="wcid"/>: the larger of its floor (every planned cast before the next planned trip) and her measured use over the same stretch; 0 while the plan burns none of it, so a component a
    /// focus took off the full formula leaves the plan's keep. Allocation-free.
    /// </summary>
    /// <param name="wcid">The component's weenie class id.</param>
    public int KeepOf(uint wcid)
    {
        var floor = _plan.FloorOf(wcid);
        return floor > 0 ? Math.Max(floor, _measured.GetValueOrDefault(wcid)) : 0;
    }

    /// <summary>The measured keep of <paramref name="wcid"/> stated so far, or 0.</summary>
    /// <param name="wcid">The component's weenie class id.</param>
    public int MeasuredOf(uint wcid) => _measured.GetValueOrDefault(wcid);

    /// <summary>True when only buffs she may skip burn <paramref name="wcid"/> (<see cref="BurnComponent.SkipOnly"/>): it calls no trip of its own. Allocation-free.</summary>
    /// <param name="wcid">The component's weenie class id.</param>
    public bool SkipOnly(uint wcid) => _plan.SkipOnly(wcid);

    private sealed record Need(string Name, Dictionary<string, int> Lines);
}
