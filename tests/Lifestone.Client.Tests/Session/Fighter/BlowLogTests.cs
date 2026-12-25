using System.Collections.Immutable;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>Whose a weapon's blow is, and that every reader of a creature's health takes it off that one (<see cref="BlowLog"/>).</summary>
public sealed class BlowLogTests
{
    private const int Health = 100;
    private const double Damage = 12; // AttackRig.Hit
    private readonly SwingScriptRig _rig = new();
    private readonly SwingRun _run;
    private readonly HealthPicture _picture;
    private readonly KnownTargetHealth _known;
    private readonly KillRate _rate = new(ImmutableDictionary<uint, SpellInfo>.Empty);

    public BlowLogTests()
    {
        _run = new SwingRun(_rig, _rig.Log);
        _picture = HealthPicture.For(_rig);
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 3);
        foreach (var guid in new[] { SwingScriptRig.Target, SwingScriptRig.Other })
        {
            _rig.A.W.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, guid, new AceAppraisal { Success = true, Creature = new AceCreatureProfile(Health: Health, HealthMax: Health) }));
        }

        _known = new KnownTargetHealth(SwingScriptRig.Target, 1, SwingScriptRig.TargetName, Health, 0, "the test's", _rig.State.Chat.Total, Log.Total);
        ReadRate();
    }

    private BlowLog Log => BlowLog.Of(_rig.State)!;

    private void ReadRate() => _rate.Read(_rig.ActionLog, _rig.State.Chat, null, BlowLog.Of(_rig.State));

    private void Swings(params Blow[] blows)
    {
        foreach (var blow in blows)
        {
            _rig.Blows.Enqueue(blow);
        }

        Assert.True(_run.Start(new SwingRequest(SwingScriptRig.Target, AttackHeight.Medium, 0.5f), _rig.Now));
        _rig.Run(_run, 20, () => Log.Total == blows.Length);
    }

    [Fact]
    public void A_blow_comes_off_the_target_the_server_holds_in_every_reader()
    {
        Swings(Blow.Hit, Blow.Evaded, Blow.Hit);

        Assert.Equal(
            [(SwingScriptRig.Target, 12u, true), (SwingScriptRig.Target, 0u, false), (SwingScriptRig.Target, 12u, true)],
            Enumerable.Range(0, 3).Select(i => Log[i]!.Value).Select(b => (b.Creature, b.Damage, b.Landed)));
        Assert.Null(Log[3]);
        var read = _picture.Read(SwingScriptRig.Target, _rig.Now);
        Assert.Equal((2 * Damage, Health - (2 * Damage) + read.Regen), (read.Dealt, read.Health));
        Assert.Equal(Health, _picture.Read(SwingScriptRig.Other, _rig.Now).Health);
        Assert.Equal((2L, 0L), (_picture.BlowLines, _picture.Unplaced));
        Assert.Equal(Health - (2 * Damage), _known.Health(_rig.State));
    }

    [Fact]
    public void His_damage_a_second_is_the_blows_that_landed_over_the_time_between_two()
    {
        Swings(Blow.Hit, Blow.Evaded, Blow.Hit, Blow.Hit);
        ReadRate();

        Assert.True(_rate.TryBolt(_rig.Now, out var mean, out var seconds, out var hits, out var tries));
        Assert.Equal((Damage, 3, 3), (mean, hits, tries)); // four blows are three times between two
        IsOneSwing(seconds);
        Assert.Equal((3, 1), _rate.Of(SwingScriptRig.TargetName));
        Assert.True(_rate.TryAgainst(_rig.Now, SwingScriptRig.TargetName, 1, out var perSecond));
        Assert.Equal(Damage * _rate.LandShare(SwingScriptRig.TargetName, 1) / seconds, perSecond, 6);
    }

    // The swing and the refill of half a power bar
    private static void IsOneSwing(double seconds) =>
        Assert.InRange(seconds, SwingScriptRig.SwingSeconds + 0.5 - SwingScriptRig.StepSeconds, SwingScriptRig.SwingSeconds + 0.5 + SwingScriptRig.StepSeconds);

    [Fact]
    public void The_way_from_one_creature_to_the_next_of_its_kind_is_no_swings_time()
    {
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.TargetName, 3);
        foreach (var blow in new[] { Blow.Hit, Blow.Hit, Blow.Kill, Blow.Hit, Blow.Hit })
        {
            _rig.Blows.Enqueue(blow);
        }

        Assert.True(_run.Start(new SwingRequest(SwingScriptRig.Target, AttackHeight.Medium, 0.5f), _rig.Now));
        _rig.Run(_run, 20, () => _run.State == SwingState.Ended);
        _rig.Run(null, 3);
        Assert.True(_run.Start(new SwingRequest(SwingScriptRig.Other, AttackHeight.Medium, 0.5f), _rig.Now));
        _rig.Run(_run, 20, () => Log.Total == 4);
        ReadRate();

        Assert.True(_rate.TryBolt(_rig.Now, out _, out var seconds, out var hits, out var tries));
        Assert.Equal((4, 2), (hits, tries));
        IsOneSwing(seconds);
    }

    [Fact]
    public void A_blow_whose_name_is_not_the_held_targets_is_nobodys()
    {
        _rig.A.Hit(SwingScriptRig.TargetName); // the server holds no target yet
        Swings(Blow.Hit);
        _rig.A.Hit(SwingScriptRig.OtherName);

        Assert.Equal([0u, 0u], new[] { Log[0]!.Value.Creature, Log[Log.Total - 1]!.Value.Creature });
        Assert.Equal(Health, _picture.Read(SwingScriptRig.Other, _rig.Now).Health);
        Assert.Equal(2, _picture.Unplaced);
    }

    [Fact]
    public void Each_landed_blow_has_its_line_with_the_creature_and_the_weapon()
    {
        Swings(Blow.Hit);
        var line = AutopilotScenario.HitLine(_rig, new CombatEvent(CombatEventKind.AttackLanded, SwingScriptRig.TargetName, 1, 12, 0.1f, true, 0, false, 0, string.Empty));
        Assert.Equal($"autopilot hit: blow damage=12 critical=yes target='{SwingScriptRig.TargetName}' target_guid=0x{SwingScriptRig.Target:X8} weapon=none wcid=0 guid=0x00000000", line);
    }

    /// <summary>The vitals guard weighs the creatures on him against his own blows, a second of his swings and not of a cast.</summary>
    [Fact]
    public void The_guards_race_counts_his_blows()
    {
        _rig.State.Policy = CharacterPolicy.Of(new AutopilotSettings { PlaysAs = AutopilotPlaysAs.Fighter });
        var ground = GroundCatalog.Get("holtburg-redoubt");
        var guard = new AutopilotVitalsGuard(new Dictionary<uint, SpellInfo>(), ground, new AutopilotOptions(), 0.9, new HostileWatch(_rig, ground, 20), _rig.Log);
        guard.Sample(_rig, _rig.Now);
        Swings(Blow.Hit, Blow.Evaded, Blow.Hit, Blow.Hit);
        ReadRate();
        _rig.A.W.Server((p, s) => AceM3Writers.DefenderNotification(p, s, SwingScriptRig.TargetName, 4, 0.1, 2, 4, false, 0));
        guard.Sample(_rig, _rig.Now);

        Assert.True(guard.Race(_rig, _rig.Now, out var input, out _));
        Assert.True(_rate.TryAgainst(_rig.Now, SwingScriptRig.TargetName, 1, out var perSecond));
        Assert.Equal((1, null), (input.Attackers, input.KillUnknown));
        Assert.Equal(perSecond, input.KillPerSecond!.Value, 6);
        Assert.Contains("his swings land", input.KillDetail, StringComparison.Ordinal);
    }
}
