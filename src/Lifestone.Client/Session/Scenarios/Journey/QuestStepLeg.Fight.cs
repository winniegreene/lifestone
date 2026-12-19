using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 14 the quest kill (live ladder64, 2026-11-17 18:50:10 to 18:53:48 UTC, the Atlan wand's step 22 in landblock 0xA66C): a Gout (weenie 21164, ResistFire 0 in the world database's table) attacked her walk; the station's kill cast Ilservian's Flame
/// for 0 points 50 times at "health ?", her mana ran down to 25 to 34 of 412 and waited with stamina 138 of 309 and no dance, until <c>kill: timeout</c> ended the errand for the run. The station's kill now takes the decisions the travel
/// fight-back takes, from the same shared pieces, each with one line:
/// <list type="bullet">
/// <item><b>The element</b>: the bolt is chosen again for each target (<see cref="WarBoltPick.ChooseCastableFor"/>, the line that hits its weenie hardest, the travel fight-back's pick).</item>
/// <item>Combat recovery is handled by the same mana order as a hunt, inside the skirmish.</item>
/// <item><b>Life Magic when the bolts do not hurt</b>: the skirmish's (<see cref="Skirmish"/>), counted on the leg's shot ledger.</item>
/// <item><b>The run past</b> (D137): a target neither her bolts nor a Harm Other hurts (her settings file's tries before she moves on (<see cref="Contracts.OwnerFigures.TriesBeforeMovingOn"/>) life casts that come to nothing, or none to cast) is passed: no longer an attacker
/// to stop for, a target, or a walk's reason to stop; one line names it.</item>
/// <item><b>The known health</b>: a target's health is its maximum from the creature facts (<see cref="CreatureFacts.MaxHealthOf"/>) times the share the server reported, full while none came.</item>
/// </list>
/// </summary>
public abstract partial class QuestStepLeg
{
    private readonly HashSet<uint> _passed = [];
    private LegKindRead? _kinds;

    /// <summary>M6 16 E1e: the leg's read of a creature kind's maximum health and Magic Defense, naming once a kind what the bestiary does not hold (<see cref="LegKindRead"/>).</summary>
    private LegKindRead Kinds => _kinds ??= new LegKindRead("kill", text => Context.Log.Warn("station", string.Create(CultureInfo.InvariantCulture, $"[live {Name} t={S.Clock.Now:0.0}] {text}")));

    /// <summary>The creatures this leg ran past (the tests read it).</summary>
    internal IReadOnlyCollection<uint> Passed => _passed;

    /// <summary>The dance casts this leg sent (report-only).</summary>
    protected int DanceCasts { get; private set; }

    /// <summary>The target's health as data: its maximum from the creature facts times the server's reported share (full while none came), or the share alone when its maximum is not known.</summary>
    protected string KnownHealthOf(uint guid)
    {
        if (!S.State.Objects.TryGet(guid, out var o))
        {
            return "?";
        }

        var share = o.Health;
        if (CreatureFacts.All.MaxHealthOf(o.Weenie.WeenieClassId, out var source) is not { } max)
        {
            return share is { } f ? f.ToString("0.00", CultureInfo.InvariantCulture) + " (its maximum not known: " + source + ")" : "? (its maximum not known: " + source + ")";
        }

        var points = (int)Math.Ceiling((share ?? 1f) * max);
        return string.Create(CultureInfo.InvariantCulture, $"{points}/{max}{(share is null ? " (no report yet: full)" : string.Empty)}");
    }

    /// <summary>True for a creature this leg ran past, or (M6 16 Q8) one its skirmish left and has not taken back.</summary>
    private bool PassedBy(uint guid) => _passed.Contains(guid) || _left.ContainsKey(guid);

    /// <summary>She runs past <paramref name="guid"/> (see the class): one line, and it is neither a target nor an attacker to stop for again on this leg.</summary>
    private void RunPast(uint guid, string name, string why)
    {
        if (_passed.Add(guid))
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"kill: {name} (0x{guid:X8}): {why}: she cannot hurt it, so she runs past it; it is no longer fought or stopped for on this leg (M6 14 run past, D137)"));
        }

        ForgetAttacker(name);
    }

    /// <summary>
    /// M6 14 the quest kill: a walk's fight-back whose kill fails is a failed walk (<c>go:walk-fight:...</c>, the errand's walk rule: her settings file's tries before she moves on), not the errand's end for the run.
    /// </summary>
    private static IEnumerable<ActionHandle?> AsWalkFailure(IEnumerable<ActionHandle?> inner)
    {
        using var e = inner.GetEnumerator();
        while (true)
        {
            bool more;
            try
            {
                more = e.MoveNext();
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException("go: walk-fight: " + ex.Message, ex);
            }

            if (!more)
            {
                yield break;
            }

            yield return e.Current;
        }
    }
}
