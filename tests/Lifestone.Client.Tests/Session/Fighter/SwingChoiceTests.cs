using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>Which swing he takes and what he says of it. That it is the simulator's is <see cref="SwingSimulatorTests"/>'.</summary>
public sealed class SwingChoiceTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Skulker = 7, Bandit = 185, MagmaGolem = 199, TuskerGuard = 1629, Dirk = 12750, SwarmWorker = 24306, Redeemer = 22520, Crimsonback = 1627;

    private SwingMotions Motions => SwingMotions.For(fixture.Dats)!;

    private SkillTableData Skills => SkillTableData.Load(fixture.Dats);

    private SwingAnswer Of(int level, string buffs, uint wcid, double margin = SwingChoice.Margin) => SwingChoice.Of(SwingSimulatorTests.Him(level, buffs), SwingTarget.Of(wcid, Skills, new List<string>()), Motions, margin);

    private static string Swing(SwingOption? o) => o is null ? "none" : FormattableString.Invariant($"{o.Height} {o.Power:0.00}");

    [RequiresDatsTheory]
    [InlineData(35, "bot", TuskerGuard, "Low 0.32", "Medium 0.32", "A light thrust aimed low takes the most from the Tusker Guard: 45.5 health a second, against 31.6 for a light thrust aimed at the middle.")]
    [InlineData(60, "bot", SwarmWorker, "Low 0.65", "Low 1.00", "A medium slash aimed low spares stamina on the Olthoi Swarm Worker: a full slash aimed low takes only 6% more a second, for 2 stamina instead of 1.")]
    [InlineData(60, "bot", Redeemer, "High 0.65", "High 1.00", "A medium slash aimed high spares stamina on the Tusker Redeemer: a full slash aimed high takes only 6% more a second, for 2 stamina instead of 1.")]
    [InlineData(60, "bot", MagmaGolem, "High 0.32", "High 0.65", "No swing hurts the Magma Golem.")]
    public void The_answer_is_the_swing_the_runner_up_and_one_plain_sentence(int level, string buffs, uint wcid, string choice, string next, string why)
    {
        var answer = Of(level, buffs, wcid);
        Assert.Equal((choice, next, why), (Swing(answer.Choice), Swing(answer.RunnerUp), answer.Why));
        Assert.Equal(why, Of(level, buffs, wcid).Why);
        Assert.Null(AutopilotPlain.Jargon(why));
    }

    [RequiresDatsFact]
    public void A_cheaper_swing_is_taken_only_while_the_best_takes_less_than_the_margin_more()
    {
        // the Atlan sword on a Swarm Worker, as fight-sim prints it: Low 1.00 takes 76.49 a second for 2 stamina, Low 0.65 72.46 for 1
        var (best, cheaper) = (Of(60, "bot", SwarmWorker, 1), Of(60, "bot", SwarmWorker));
        Assert.Equal(("Low 1.00", 2), (Swing(best.Choice), best.Choice!.Stamina));
        Assert.StartsWith("A full slash aimed low takes the most from the Olthoi Swarm Worker: ", best.Why, StringComparison.Ordinal);
        Assert.Equal(("Low 0.65", 1), (Swing(cheaper.Choice), cheaper.Choice!.Stamina));
        var gain = best.Choice.DamagePerSecond / cheaper.Choice.DamagePerSecond;
        Assert.InRange(gain, 1.05, 1.06);
        Assert.Equal(("Low 1.00", "Low 0.65"), (Swing(Of(60, "bot", SwarmWorker, gain).Choice), Swing(Of(60, "bot", SwarmWorker, gain + 1e-9).Choice)));

        // a swing at a lower power that costs as much is no cheaper one: 35 with the round pays 1 for either thrust or slash
        Assert.Equal(("Low 0.32", 1), (Swing(Of(35, "bot", TuskerGuard, 9).Choice), Of(35, "bot", TuskerGuard, 9).Choice!.Stamina));
        Assert.Equal(Of(35, "bot", TuskerGuard).Kill!.Swings, Of(35, "bot", TuskerGuard).KillStamina!.Value, 9);
        Assert.Equal(2 * best.Kill!.Swings, best.KillStamina!.Value, 9);
    }

    [RequiresDatsFact]
    public void Two_heights_that_do_the_same_are_settled_by_their_order_and_the_sentence_says_so()
    {
        // the Atlan sword's fire on a Redeemer: its high and its middle parts wear the same armour, so High stands before Medium
        var answer = Of(60, "bot", Redeemer, 1);
        Assert.Equal(("High 1.00", "Medium 1.00"), (Swing(answer.Choice), Swing(answer.RunnerUp)));
        Assert.EndsWith(", and nothing takes more: a full slash aimed at the middle does as much.", answer.Why, StringComparison.Ordinal);
        Assert.Null(AutopilotPlain.Jargon(answer.Why));
    }

    /// <summary>Him in the live state at level 35 with the round and the Sword of Lost Light alone, appraised in his hand.</summary>
    private SwingRig Live(uint attackType = 0x6)
    {
        var rig = new SwingRig(fixture.Dats);
        rig.Is(185, 183, 90, 95, 256, SwingRig.Round);
        rig.Has(SwingRig.Sword, "Sword of Lost Light", 450);
        rig.Wields(SwingRig.Sword, EquipMask.MeleeWeapon);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(44, 0, 1.22), string.Empty, (47, attackType), (147, 0.25));
        return rig;
    }

    [RequiresDatsTheory] // the Academy Dirk is no creature; the Bandit's build may hold armour (creature-armour.json, "gear")
    [InlineData(Dirk, "TODO(swing-creature-unknown)", "Nothing is known of the creature's hide: a ", " does the most to bare skin.")]
    [InlineData(Bandit, "TODO(swing-target-gear)", "A ", ", as long as it wears and carries nothing that stops a blow.")]
    [InlineData(TuskerGuard, null, "A light thrust aimed low takes the most from the Tusker Guard: ", " for a light thrust aimed at the middle.")]
    public void A_creature_not_known_whole_is_swung_at_and_named_once_and_its_kill_is_not_known(uint wcid, string? todo, string why, string end)
    {
        var log = new RecordingLogSink();
        var rig = Live();
        var swings = new SwingChoice(fixture.Dats, log);
        var (first, again) = (swings.At(rig.State, Skills, wcid), swings.At(rig.State, Skills, wcid));
        Assert.NotNull(first.Choice);
        Assert.StartsWith(why, first.Why, StringComparison.Ordinal);
        Assert.EndsWith(end, first.Why, StringComparison.Ordinal);
        Assert.Null(AutopilotPlain.Jargon(first.Why));
        Assert.Equal((SwingChoice.Line(first), first.Why, string.Join('|', first.Unknown)), (SwingChoice.Line(again), again.Why, string.Join('|', again.Unknown)));
        Assert.Equal(todo is null, first.Kill is not null);
        Assert.Equal((todo is not null, todo is null ? first.Choice.DamagePerSecond : null), (first.IsCeiling, first.DamagePerSecond));
        Assert.Equal(todo is not null, SwingChoice.Line(first).StartsWith("at most ", StringComparison.Ordinal));
        Assert.Equal(todo is null ? [] : new[] { todo }, first.Unknown.Select(u => u.Split(':')[0]));
        Assert.Equal(first.Unknown, log.Entries.Where(e => e.Severity == LogSeverity.Warning).Select(e => e.Message));
        Assert.Equal($"class {wcid}: {SwingChoice.Line(first)}: {first.Why}", Assert.Single(log.Entries, e => e.Severity == LogSeverity.Info).Message);
    }

    [RequiresDatsFact]
    public void Without_his_weapon_the_dats_or_an_animation_there_is_no_swing_and_what_lacks_is_named()
    {
        void Lacks(SwingRig rig, bool dats, string todo)
        {
            var log = new RecordingLogSink();
            var answer = new SwingChoice(dats ? fixture.Dats : null, log).At(rig.State, Skills, Skulker);
            Assert.Equal((null, null, null), (answer.Choice, answer.RunnerUp, answer.Kill));
            Assert.Null(AutopilotPlain.Jargon(answer.Why));
            Assert.StartsWith($"TODO({todo}): ", Assert.Single(answer.Unknown), StringComparison.Ordinal);
            Assert.Equal(answer.Unknown, log.Entries.Select(e => e.Message));
        }

        var unread = new SwingRig(fixture.Dats);
        unread.Is(185, 183, 90, 95, 256, []);
        unread.Has(SwingRig.Sword, "Sword of Lost Light", 450);
        unread.Wields(SwingRig.Sword, EquipMask.MeleeWeapon);
        Lacks(unread, true, "swing-weapon-unread");
        Lacks(Live(), false, "swing-no-dats");
        Lacks(Live(attackType: 0), true, "swing-no-animation"); // a weapon that states no attack type
    }

    [RequiresDatsFact]
    public void A_choice_is_logged_again_when_it_changes()
    {
        var log = new RecordingLogSink();
        var rig = Live();
        var swings = new SwingChoice(fixture.Dats, log);
        var light = swings.At(rig.State, Skills, Crimsonback);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(900, 0, 1.22, 0x1), string.Empty, (47, 0x4)); // a sword that only slashes and kills at a touch
        var slash = swings.At(rig.State, Skills, Crimsonback);
        Assert.NotEqual(Swing(light.Choice), Swing(slash.Choice));
        Assert.Equal([light.Why, slash.Why], log.Entries.Select(e => e.Message[(e.Message.IndexOf(": A ", StringComparison.Ordinal) + 2)..]));
    }

    [RequiresDatsFact]
    public void Out_of_stamina_he_swings_as_the_server_reads_an_empty_bar()
    {
        // fight-sim matchup 7 at level 6 without the round: at 0 stamina its best is ThrustLow for Pierce, 83.9 % land, 1.450 s a swing with no refill, 5.79 damage a second. Rested it is 11.03 with the full bar, for 2 of his 31
        // stamina, of which 1.5 come back every 5 s
        var (him, it) = (SwingSimulatorTests.Him(6, "self"), SwingTarget.Of(Skulker, Skills, new List<string>()));
        SwingAnswer With(int stamina) => SwingChoice.Of(him, it, Motions, his: new SwingStamina(stamina, 31, 1.5));
        var (rested, tired) = (With(31), With(0));
        Assert.Equal(("Low 1.00", "Low 0.00"), (Swing(rested.Choice), Swing(tired.Choice)));
        Assert.Equal((0.839, 1.45), (Math.Round(tired.Choice!.Blow.Lands, 3), Math.Round(tired.Choice.Clock.Seconds, 3)));
        Assert.InRange(tired.DamagePerSecond!.Value, 5.79 * 0.99, 5.79 * 1.01);
        Assert.StartsWith("A weak thrust aimed low takes the most from the Drudge Skulker: ", tired.Why, StringComparison.Ordinal);
        Assert.EndsWith(" He has no stamina for a harder one.", tired.Why, StringComparison.Ordinal);
        Assert.Null(AutopilotPlain.Jargon(tired.Why));
        Assert.Equal((2 / rested.Choice!.Clock.Seconds) - 0.3, rested.Drain!.Value, 9);
        Assert.True(tired.Kill!.Seconds > rested.Kill!.Seconds);
        Assert.Equal((1.0, 0.0), (tired.Kill.Tires, rested.Kill.Tires));

        // a kill longer than his stamina says so
        var slow = SwingChoice.Of(SwingSimulatorTests.Him(12, "self"), SwingTarget.Of(Redeemer, Skills, new List<string>()), Motions, his: new SwingStamina(46, 46, 1.5));
        Assert.InRange(slow.Kill!.Tires, 0.99, 1);
        Assert.EndsWith(" He runs out of stamina before it falls.", slow.Why, StringComparison.Ordinal);
        Assert.Null(AutopilotPlain.Jargon(slow.Why));
    }

    [RequiresDatsTheory] // at level 6 with the round he takes little more from a Tusker Slave, a Silver Tusker and a Swarm Worker than the 0.6 or 0.8 they regain every 5 s
    [InlineData(1628)]
    [InlineData(7184)]
    [InlineData(SwarmWorker)]
    public void A_creature_that_regains_nearly_what_he_does_to_it_has_a_kill_that_ends(uint wcid)
    {
        var (him, it) = (SwingSimulatorTests.Him(6, "bot"), SwingTarget.Of(wcid, Skills, new List<string>()));
        var spent = SwingChoice.Options(him, it, Motions, spent: true);
        var kills = SwingChoice.Options(him, it, Motions).Select(o => SwingMath.Kill(him, it, o, spent.Single(s => s.Height == o.Height), new SwingStamina(56, 56, 3.23))).ToList();
        Assert.All(kills, k => Assert.True(k is null || k.Swings is >= 1 and < 1e6, $"{k}"));
        Assert.Contains(kills, k => k is { Swings: > 1000 });
    }

    [RequiresDatsFact]
    public void The_answer_says_whether_to_appraise_the_weapon()
    {
        var rig = new SwingRig(fixture.Dats);
        rig.Is(185, 183, 90, 95, 256, SwingRig.RoundAuras);
        rig.Has(SwingRig.Sword, "Sword of Lost Light", 450);
        rig.Wields(SwingRig.Sword, EquipMask.MeleeWeapon);
        WeaponReading Reading() => new SwingChoice(fixture.Dats, new RecordingLogSink()).At(rig.State, Skills, TuskerGuard).Reading;
        Assert.Equal(WeaponReading.Needed, Reading());
        rig.Shows(SwingRig.Sword, SwingRig.Profile(44, 0, 1.22), string.Empty, (47, 0x6));
        Assert.Equal(WeaponReading.Enough, Reading());
        rig.Is(185, 183, 90, 95, 256, []);
        Assert.Equal(WeaponReading.Better, Reading());
    }
}
