using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 16 Q8 (docs/automation-engine.md section 2, "one combat entry"; the one fight-back, part 2): the harm-heal station's pre-check is a host of the skirmish (<see cref="Skirmish"/>). The skirmish fights the attackers present during the pre-check;
/// whatever ends the fight short of its death (the skirmish leaving it, a way out it sets due, a named failure of its own) is the station's refusal, named, and the pre-check's step away follows, as before. The station keeps no
/// way-out reserve and no retreat line (its way out is the step away); its bolt pick judges the pack on the station's account (<see cref="ISkirmishHost.AccountName"/>), as the station's own pick did. Short of the mana for a bolt it
/// takes the attacker back for no wait (<see cref="ISkirmishHost.WaitsForMana"/>'s default): the skirmish leaves it (<c>given-up</c>) and the step away follows, the station's one answer to an attacker it does not fight.
/// </summary>
public sealed partial class HarmHealRun : ISkirmishHost
{
    private Skirmish? _skirmish;
    private LegKindRead? _kinds;
    private AttackWatch? _fightBackWatch;
    private uint _fightBackGuid;
    private string _fightBackName = string.Empty;
    private string? _fightBackFailed;
    private int _fightBackCasts;

    /// <summary>The station's skirmish, made at its first use; the bolts it refused for a component are the station's for its run.</summary>
    private Skirmish Skirmish => _skirmish ??= new Skirmish(this);

    IGameSessionView ISkirmishHost.Session => S;

    JourneyContext ISkirmishHost.Context => Context;

    AttackWatch? ISkirmishHost.Watch => _fightBackWatch;

    LegKindRead ISkirmishHost.Kinds => _kinds ??= new LegKindRead("fight-back", text => Context.Log.Warn("station", "[live harm-heal] " + text));

    string? ISkirmishHost.AccountName => _accountName;

    bool ISkirmishHost.OnTheRun => false;

    bool ISkirmishHost.RetreatIsDue => _fightBackRefusal is not null;

    void ISkirmishHost.Log(string text) => Log(text);

    double ISkirmishHost.HeldSeconds => HeldSeconds;

    IEnumerable<ActionHandle?> ISkirmishHost.Until(Func<bool> done, double max) => Until(done, max);

    uint ISkirmishHost.RefusalSince(int mark) => ChatRefusalSince(mark);

    IEnumerable<ActionHandle?> ISkirmishHost.MagicNow() => Stance(CombatMode.Magic);

    IEnumerable<ActionHandle?> ISkirmishHost.FightStance() => Stance(RoleHands.FightMode(S.State.Policy.Role));

    IEnumerable<ActionHandle?> ISkirmishHost.PeaceNow() => []; // the fight-back goes to peace after the skirmish, however it ended (FightBack)

    void ISkirmishHost.Fail(string name, string detail)
    {
        // the skirmish's named failure (no-war-spell, no-magic-mode) is the station's refusal: the step away follows
        _fightBackFailed = name[(name.LastIndexOf(':') + 1)..] + ": " + detail;
        throw new InvalidOperationException(name + ": " + detail);
    }

    CellFrame? ISkirmishHost.WhereSheStands() => S.State.Self.Position;

    bool ISkirmishHost.NextAttacker(out uint guid, out string name, out double metres)
    {
        guid = _fightBackGuid != 0 && Alive(_fightBackGuid) ? _fightBackGuid : 0;
        name = guid == 0 ? string.Empty : _fightBackName;
        metres = guid != 0 && S.State.Objects.TryGet(guid, out var o) && S.Live.At(o) is { } there && S.State.Self.Position is { } here ? there.ToGlobal().DistanceTo(here.ToGlobal()) : double.NaN; // where its body is drawn (the one world picture)
        return guid != 0;
    }

    void ISkirmishHost.GatherAttackers(List<Threat.ThreatStander> into)
    {
        if (_fightBackGuid == 0)
        {
            into.Clear(); // a refusal ends this pre-check
            return;
        }

        var query = Threat.ThreatQuery.OnHer(HostileReach.DefaultMetres, HostileReach.HeardSeconds);
        Threat.ThreatBoard.For(S).Gather(S, in query, S.Clock.Now, into);
    }

    void ISkirmishHost.Leave(uint guid, string name, bool forRange, string why, double reach)
    {
        _fightBackRefusal ??= string.Create(CultureInfo.InvariantCulture, $"{(forRange ? "out-of-range" : "given-up")}: '{name}' 0x{guid:X8}: {why}");
        _fightBackGuid = 0;
    }

    string ISkirmishHost.NewTarget(uint guid, string name) => "M5 D88: always fight back an attacker";

    string ISkirmishHost.LastAttackWord() =>
        _fightBackWatch is { } watch && watch.LastAttack(out var who, out var at) ? string.Create(CultureInfo.InvariantCulture, $"the last attack heard on her: '{who}' {S.Clock.Now - at:0.0} s ago") : "no attack heard on her in the pre-check";

    string ISkirmishHost.EndWhy(bool onTheRun) => _fightBackRefusal is { } refused ? "the attacker is not fought on: " + refused : "the attacker is dead";

    string? ISkirmishHost.RunPastAgain() => null;

    void ISkirmishHost.RetreatDue(string why, string detail) => _fightBackRefusal ??= why + ": " + detail;

    string? ISkirmishHost.WayHomeShort() => null; // its way out is a step away on foot, no way home

    void ISkirmishHost.Counted(SkirmishTally what, double netted)
    {
        if (what == SkirmishTally.Cast)
        {
            _fightBackCasts++;
        }
        else if (what == SkirmishTally.Kill)
        {
            FightBackKills++;
        }
    }

    string? ISkirmishHost.GivesUp() => null;

    /// <summary>The skirmish starting with <paramref name="guid"/>: a named failure of its own is caught as the station's refusal (the step away follows), never the station's end.</summary>
    private IEnumerable<ActionHandle?> SkirmishFightBack(uint guid, string name)
    {
        (_fightBackGuid, _fightBackName, _fightBackFailed) = (guid, name, null);
        using var run = Skirmish.Run("harm-heal", retreating: false, "none: the station's way out is the step away").GetEnumerator();
        while (true)
        {
            bool more;
            try
            {
                more = run.MoveNext();
            }
            catch (InvalidOperationException) when (_fightBackFailed is not null)
            {
                _fightBackRefusal ??= _fightBackFailed;
                break;
            }

            if (!more)
            {
                break;
            }

            yield return run.Current;
        }

        _fightBackGuid = 0;
    }

    /// <summary>The stance for the skirmish (the station's own: asked once, five seconds for it); not reached is the skirmish's check before each cast or swing to name.</summary>
    private IEnumerable<ActionHandle?> Stance(CombatMode wanted)
    {
        if (S.State.Self.Qualities.CombatMode == (int)wanted)
        {
            yield break;
        }

        var mode = S.Actions.SetCombatMode(wanted, ActionSource.Automation);
        foreach (var h in Until(() => mode.IsCompleted && S.State.Self.Qualities.CombatMode == (int)wanted, 5)) { yield return h; }
    }
}
