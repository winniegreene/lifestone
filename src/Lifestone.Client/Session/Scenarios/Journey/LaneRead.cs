using System.Globalization;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Tools;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>The creature a refused walk names, read in one place for every walk (docs/session.md section 80, "A hostile in the lane").</summary>
public static class LaneRead
{
    /// <summary>The walker's words before the guid of a body its plan cannot go round (<c>no path: npc-in-lane:0x&lt;guid&gt;</c>).</summary>
    private const string BodyMarker = "npc-in-lane:0x";

    /// <summary>The walker's words before the guid of the creature that keeps her from a drop or a jump (<see cref="NavRunner.LegFightFailure"/>).</summary>
    private const string NearMarker = ": creature 0x";

    /// <summary>The guid of the body the walker's <paramref name="failure"/> names in the lane, or 0 for any other failure.</summary>
    /// <param name="failure">The travel's failure text, or null.</param>
    public static uint LaneBlockerIn(string? failure) => failure is null ? 0 : GuidAfter(failure, BodyMarker, 0);

    /// <summary>
    /// The creature a refused walk fights before it goes on, or 0: alive, hostile and not fought on this walk, with fights left under her cap (<see cref="Skirmish.FightBackCap"/>). It is the body in the lane, or the creature whose
    /// awareness covers the start of a drop or a jump. That one need not have swung yet, and is fought only from within the reach of a defence. A peaceful NPC is none: the walker waits for it.
    /// </summary>
    /// <param name="session">Her session.</param>
    /// <param name="failure">The travel's failure text, or null.</param>
    /// <param name="fought">The creatures fought in the lane on this walk.</param>
    internal static uint HostileInLane(IGameSessionView session, string? failure, HashSet<uint> fought)
    {
        if (failure is null || fought.Count >= Skirmish.FightBackCap(session.State.OwnerFigures, station: false))
        {
            return 0;
        }

        var guid = GuidAfter(failure, BodyMarker, 0);
        var near = guid == 0 ? failure.IndexOf(NavRunner.LegFightFailure + ": the ", StringComparison.Ordinal) : -1;
        if (near >= 0)
        {
            guid = GuidAfter(failure, NearMarker, near);
        }

        return guid != 0 && !fought.Contains(guid) && session.State.Objects.TryGet(guid, out var o) && HostileCreatureFeed.IsHostile(o, session.State.Self.Guid)
            && (near < 0 || (session.State.Self.Position is { } here && session.Live.At(o) is { } at && PositionAgreement.DistanceMetres(in here, in at) <= HuntScenario.DefendReachMetres))
            ? guid : 0;
    }

    private static uint GuidAfter(string failure, string marker, int from)
    {
        var at = failure.IndexOf(marker, from, StringComparison.Ordinal);
        return at >= 0 && failure.Length >= at + marker.Length + 8 && uint.TryParse(failure.AsSpan(at + marker.Length, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var guid) ? guid : 0;
    }
}
