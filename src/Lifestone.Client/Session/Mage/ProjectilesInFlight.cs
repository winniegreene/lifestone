using Lifestone.Client.World;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The mage's own projectiles in flight and the damage they are expected to deal: the one owner of that model, read by the fight's pick (<c>FightScenario.InFlight.cs</c>, doomed targets) and by the vitals guard's race (the kills
/// about to land, <c>LosingRace.Decide</c>). A confirmed war cast is entered with its mean hit (<see cref="WarSpellPicker.MeanHit"/>), its origin and the time its flight ends; each damage or resist line of it takes one expected hit
/// off a creature. docs/session.md section 140.
/// </summary>
public sealed class ProjectilesInFlight
{
    /// <summary>The seconds a projectile is still counted in flight after its modelled arrival (Lifestone's own: the bolt's measured hit waits are a few tenths over the flight).</summary>
    public const double MarginSeconds = 0.5;

    private const int CastCap = 4;
    private const int HitCap = 8;

    private readonly (uint Guid, string? Name, string? Text, double At)[] _unclaimed = new (uint, string?, string?, double)[4];
    private int _unclaimedNext;

    /// <summary>The model used where a host has no picker of its own: the default settings, the fight's own fallback.</summary>
    public static WarSpellPicker DefaultModel { get; } = new(new WarPickSettings());

    /// <summary>The casts' slots (inactive ones included).</summary>
    internal Cast[] Casts { get; } = [new(), new(), new(), new()];

    /// <summary>A confirmed war cast whose projectiles may still be flying.</summary>
    internal sealed class Cast
    {
        public bool Active;
        public uint Target;
        public WarOption Option = null!;
        public double MeanHit;
        public double Arrival;
        public double Until;
        public bool Watching; // A fight still owes this bolt an impact check. Do not recycle it for a new cast.
        public GlobalPosition From;
        public string LineEnd = string.Empty;
        public readonly uint[] HitGuids = new uint[HitCap];
        public readonly int[] HitCounts = new int[HitCap];
        public int HitN;

        public int Seen(uint guid)
        {
            for (var i = 0; i < HitN; i++)
            {
                if (HitGuids[i] == guid)
                {
                    return HitCounts[i];
                }
            }

            return 0;
        }

        public void NoteHit(uint guid)
        {
            for (var i = 0; i < HitN; i++)
            {
                if (HitGuids[i] == guid)
                {
                    HitCounts[i]++;
                    return;
                }
            }

            if (HitN < HitCap)
            {
                (HitGuids[HitN], HitCounts[HitN]) = (guid, 1);
                HitN++;
            }
        }
    }

    /// <summary>
    /// Enters a confirmed cast of <paramref name="option"/> at <paramref name="target"/> from <paramref name="from"/>, its projectiles reaching <paramref name="reach"/> metres away at the spell's speed: counted until that flight and
    /// <see cref="MarginSeconds"/> have passed. The oldest slot is reused past <c>CastCap</c>. A damage line no cast claimed since <paramref name="sentAt"/> with this spell on this target (by guid, or by <paramref name="targetName"/>
    /// for a host that hears lines by name) is this cast's own: its projectile and its hit came before the cast was entered.
    /// </summary>
    /// <returns>The slot entered.</returns>
    internal Cast Enter(uint target, string? targetName, WarOption option, double meanHit, GlobalPosition from, double reach, double clock, double sentAt)
    {
        Cast? free = null;
        foreach (var cast in Casts)
        {
            if (!cast.Watching && (free is null || !cast.Active || cast.Until < free.Until))
            {
                free = cast;
                if (!cast.Active)
                {
                    break;
                }
            }
        }

        var slot = free ?? throw new InvalidOperationException("No free projectile slot");
        slot.Active = true;
        slot.Target = target;
        slot.Option = option;
        slot.MeanHit = meanHit;
        slot.Arrival = clock + (option.Row.SpeedMetresPerSecond > 0 ? reach / option.Row.SpeedMetresPerSecond : 0);
        slot.Until = slot.Arrival + MarginSeconds;
        slot.From = from;
        slot.LineEnd = " with " + option.Name + ".";
        slot.HitN = 0;
        for (var i = 0; i < _unclaimed.Length; i++)
        {
            if (_unclaimed[i] is { Text: { } text } hit && hit.At >= sentAt && text.EndsWith(slot.LineEnd, StringComparison.Ordinal)
                && (hit.Guid == target || (hit.Guid == 0 && targetName is not null && string.Equals(hit.Name, targetName, StringComparison.Ordinal))))
            {
                slot.NoteHit(target);
                _unclaimed[i] = default;
            }
        }

        return slot;
    }

    /// <summary>
    /// A damage line <paramref name="text"/> of a spell in flight landed on <paramref name="guid"/>: one expected hit fewer on it, taken from the oldest cast of that spell that still expects a hit there (the first sent lands first).
    /// A line no cast claims is kept a moment (<see cref="Enter"/> claims it). A host that hears lines by name passes <paramref name="name"/>, and guid 0 when no cast in flight has a target of that name. False when none claimed it.
    /// </summary>
    internal bool NoteHit(uint guid, string? name, string text, double clock, WarSpellPicker picker) =>
        ClaimHit(guid, name, text, clock, picker) is not null;

    internal Cast? ClaimHit(uint guid, string? name, string text, double clock, WarSpellPicker picker)
    {
        Cast? oldest = null;
        foreach (var cast in Casts)
        {
            if ((guid != 0 || name is null) && cast.Active && clock <= cast.Until && text.EndsWith(cast.LineEnd, StringComparison.Ordinal) && (oldest is null || cast.Until < oldest.Until)
                && cast.Seen(guid) < picker.RawHits(cast.Option, 0, castTarget: guid == cast.Target))
            {
                oldest = cast;
            }
        }

        if (oldest is not null)
        {
            oldest.NoteHit(guid);
            return oldest;
        }

        _unclaimed[_unclaimedNext] = (guid, name, text, clock);
        _unclaimedNext = (_unclaimedNext + 1) % _unclaimed.Length;
        return null;
    }

    /// <summary>The oldest active cast whose target matches <paramref name="target"/> and still expects a projectile there, or null: the one a resist line answers.</summary>
    internal Cast? OldestUnanswered(Func<uint, bool> target, WarSpellPicker picker, double clock = double.NegativeInfinity)
    {
        Cast? oldest = null;
        foreach (var cast in Casts)
        {
            if (cast.Active && clock <= cast.Until && (oldest is null || cast.Until < oldest.Until) && cast.Seen(cast.Target) < ProjectilesAt(cast, picker) && target(cast.Target))
            {
                oldest = cast;
            }
        }

        return oldest;
    }

    /// <summary>The projectiles of <paramref name="cast"/> aimed at its target, at least one.</summary>
    internal static double ProjectilesAt(Cast cast, WarSpellPicker picker) => Math.Max(1.0, picker.RawHits(cast.Option, 0, castTarget: true));

    /// <summary>True when any cast is still counted at <paramref name="clock"/>.</summary>
    public bool Any(double clock)
    {
        foreach (var cast in Casts)
        {
            if (cast.Active && clock <= cast.Until)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The seconds left of the last flight aimed at <paramref name="guid"/> (0 with none).</summary>
    public double FlightLeft(uint guid, double clock)
    {
        var seconds = 0.0;
        foreach (var cast in Casts)
        {
            if (cast.Active && cast.Target == guid && (cast.Option.Row.Kind != WarKind.Bolt || cast.Seen(guid) == 0))
            {
                seconds = Math.Max(seconds, cast.Arrival - clock);
            }
        }

        return seconds;
    }

    /// <summary>The damage the projectiles in flight are expected to deal <paramref name="guid"/> standing at <paramref name="at"/>: the model's hits at its distance from each cast's origin, less the hits seen, times the mean hit.</summary>
    public double DamageOn(uint guid, GlobalPosition at, double clock, WarSpellPicker picker)
    {
        ArgumentNullException.ThrowIfNull(picker);
        var sum = 0.0;
        foreach (var cast in Casts)
        {
            if (!cast.Active)
            {
                continue;
            }

            if (clock > cast.Until)
            {
                cast.Active = false;
                continue;
            }

            var hits = picker.Hits(cast.Option, at.DistanceTo(cast.From), castTarget: guid == cast.Target) - cast.Seen(guid);
            if (hits > 0)
            {
                sum += hits * cast.MeanHit;
            }
        }

        return sum;
    }
}
