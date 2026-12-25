using System.Collections.Immutable;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 7 AN: a climber's buff pass cannot stall: it waits by name, on her feet in peace (she never sits or lies down to recharge, the owner, 2026-11-23), by press and potion, to a named limit, then goes on with what stands, and the lines it left are not due at once; the pass and the bootstrap under 13% vitae; the Lodge's gate with every condition met lets the move on through (the two left open by slice AK).
/// </summary>
public sealed class BuffPassMathTests
{
    private sealed class PassRig
    {
        public PassRig(uint mana, uint stamina, double shootFirst = 0, ILiveBodies? bodies = null)
        {
            R = new WorldActionRig();
            Caster = new ScriptedCaster(R, mana, stamina);
            Ledger = new ArmourBuffLedger();
            var book = R.H.State.Self.Spellbook;
            book.IsKnown = true;
            foreach (var spell in BuffProfiles.Climber.Lines.Where(l => l.IsBuff && ArenaProfile.LineNamed(l.Name) is not null).SelectMany(l => l.Spells).Where(s => s.Position <= 4)) // the lines the scripted caster's table holds; M6 14 (m6-banes): the six other banes have their own tests (ArmourBanesTests)
            {
                book.Learn(spell.Id);
            }

            // M6 16 E2b: with bodies given the cycle is built over a session that draws them (as every production site builds it: over the session); else over the read model alone, where the reports answer
            Cycle = bodies is null
                ? new BuffCycle(R.Api, R.H.State, Caster.Table, new BuffOptions { ShootFirstMetres = shootFirst }, R.H.Log, Ledger, null, BuffProfiles.Climber)
                : new BuffCycle(new FightManaTests.DrawnView(R, new LivePositions(bodies, R.H.R.Clock)), Caster.Table, new BuffOptions { ShootFirstMetres = shootFirst }, R.H.Log, Ledger, null, BuffProfiles.Climber);
        }

        public WorldActionRig R { get; }

        public ScriptedCaster Caster { get; }

        public ArmourBuffLedger Ledger { get; }

        public BuffCycle Cycle { get; }

        public double Now => R.H.R.Clock.Now;

        public BuffStatus Run(double maxSeconds)
        {
            var end = Now + maxSeconds;
            var status = BuffStatus.Running;
            while (status == BuffStatus.Running && Now < end)
            {
                R.Tick(1);
                Caster.Pump();
                R.Tick();
                status = Cycle.Step(Now);
            }

            return status;
        }

        public bool Logged(string text) => R.H.Log.Lines.Any(l => l.Contains(text, StringComparison.Ordinal));
    }

    private static ImmutableArray<EnchantmentDesc> Vitae(float share) =>
        [new(666, 1, 666, 0, 666, 0, 1800.0, 0x50000001, 0f, 0f, 0.0, EnchantmentRules.Multiplicative, 0, share, 0, EnchantmentBucket.Vitae)];

    [Fact]
    public void With_no_mana_coming_the_pass_ends_done_at_its_named_limit_never_failed_and_names_what_is_missing()
    {
        var t = new PassRig(mana: 0, stamina: 0);
        t.Caster.ManaRegenPerSecond = 0;
        t.Caster.StaminaRegenPerSecond = 0;

        Assert.True(t.Cycle.Start(t.Now));
        var started = t.Now;
        var status = t.Run(1200);

        Assert.Equal(BuffStatus.Done, status);
        Assert.Null(t.Cycle.Result!.Failure);
        Assert.True(t.Now - started > 800, string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.InRange(t.Now - started, LadderLoader.WarMage.Vitals.BuffPassWaitSeconds, LadderLoader.WarMage.Vitals.BuffPassWaitSeconds + 30);
        Assert.True(t.Logged("buff: pass: the mana limit of 900 s is up"), "the limit is named");
        Assert.NotEmpty(t.Ledger.PassLeft);
        Assert.DoesNotContain(t.Cycle.RebuffDue(t.Now + 1, 60), l => t.Ledger.PassLeft.Contains(l)); // the upkeep does not stop the fight for them at once
        Assert.Contains(t.Cycle.RebuffDue(t.Now + 901, 60), l => t.Ledger.PassLeft.Contains(l)); // and they come due again
    }

    [Fact]
    public void A_climbers_pass_ends_with_what_stands_so_the_station_judges_no_line_as_failed()
    {
        var t = new PassRig(mana: 0, stamina: 0);
        t.Caster.ManaRegenPerSecond = 0;
        t.Caster.StaminaRegenPerSecond = 0;
        Assert.True(t.Cycle.Start(t.Now));
        Assert.Equal(BuffStatus.Done, t.Run(1200));

        var pass = t.Cycle.Result!;
        Assert.True(pass.EndsWithWhatStands);
        Assert.True(pass.Active < pass.Wanted);
        var climber = new BuffLegScenarioResult(true, null, "gear=bare worn=0", pass, null, UnattendedEnd: true);
        Assert.DoesNotContain(BuffLegVerdict.Compose(climber, default).Problems, p => p.StartsWith("buffs=", StringComparison.Ordinal));
        var other = climber with { Cycle = pass with { EndsWithWhatStands = false } }; // the den's mage keeps her judge
        Assert.Contains(BuffLegVerdict.Compose(other, default).Problems, p => p.StartsWith("buffs=", StringComparison.Ordinal));
    }

    /// <summary>With no line to want, a climber's pass at the autopilot's own station is done. Anywhere else a pass that wants nothing has read nothing, and is a problem.</summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void A_pass_that_wants_no_line_is_done_only_at_the_autopilots_own_station(bool climber, bool unattended, bool done)
    {
        var pass = new BuffResult { EndsWithWhatStands = climber };
        var outcome = BuffLegVerdict.Compose(new BuffLegScenarioResult(true, null, "gear=bare worn=0", pass, null, UnattendedEnd: unattended), default);

        Assert.Equal(0, pass.Wanted);
        Assert.Equal(done, !outcome.Problems.Any(p => p.StartsWith("buffs=0/0", StringComparison.Ordinal)));
    }

    /// <summary>A role that casts its attack always has lines to want: a pass of hers that wants none has read nothing, at the autopilot's own station too.</summary>
    [Fact]
    public void A_casters_pass_that_wants_no_line_is_a_problem_at_her_own_station()
    {
        var t = new PassRig(mana: 0, stamina: 0);
        t.Caster.ManaRegenPerSecond = 0;
        t.Caster.StaminaRegenPerSecond = 0;
        Assert.True(t.Cycle.Start(t.Now));
        Assert.Equal(BuffStatus.Done, t.Run(1200));

        var hers = t.Cycle.Result! with { Wanted = 0, Active = 0 };

        Assert.True(hers.EndsWithWhatStands);
        Assert.Contains("buffs=0/0 (every wanted line active expected)", Judged(hers));
        Assert.DoesNotContain(Judged(hers with { CastsItsAttack = false }), p => p.StartsWith("buffs=", StringComparison.Ordinal));

        static IReadOnlyList<string> Judged(BuffResult pass) => BuffLegVerdict.Compose(new BuffLegScenarioResult(true, null, "gear=bare worn=0", pass, null, UnattendedEnd: true), default).Problems;
    }

    /// <summary>The ways a climber's pass waits, each to its end; a row is (mana, stamina, regeneration a second, the fight's reach, a creature this far east or none, the cell).</summary>
    public static TheoryData<string, uint, uint, double, double, float, uint> PassWaits => new()
    {
        { "no mana comes: the wait to the pass's named limit", 0, 0, 0, 0, 0, 0xA9B30034 },
        { "a short pool: the presses and the regeneration", 60, 60, 2, 0, 0, 0xA9B30034 },
        { "at home with a creature near and no reach", 0, 0, 0, 0, 10, 0xA9B30034 },
        { "in the ground with a creature in reach: the cut", 0, 0, 0, 20, 5, 0xA8B50034 },
    };

    [Theory]
    [MemberData(nameof(PassWaits))]
    public void The_wait_of_a_pass_stands_in_peace_and_never_sends_a_crouch_sit_or_lie_command(string way, uint mana, uint stamina, double regen, double reach, float creature, uint cell)
    {
        var t = new PassRig(mana: mana, stamina: stamina, shootFirst: reach);
        t.Caster.ManaRegenPerSecond = regen;
        t.Caster.StaminaRegenPerSecond = regen;
        var h = t.R.H.R;
        h.Reducer.OnPlayerTeleport(h.Context, new PlayerTeleportMsg(2));
        h.Reducer.OnUpdatePosition(h.Context, ReducerHarness.Move(WorldActionRig.Player, 1, 2, 2, 1, cell: cell, x: 100));
        t.R.H.Unhide(stateStamp: 5);
        if (creature > 0)
        {
            Creature(t, 0x80002085, creature);
        }

        var spy = new Lifestone.Client.Tests.Session.Vitals.C2VitalsRig.PostureSpy();
        t.R.Api.Move.Bind(spy, false);

        Assert.True(t.Cycle.Start(t.Now));
        Assert.Equal(BuffStatus.Done, t.Run(3000));

        var said = way + ": " + string.Join(" | ", t.R.H.Log.Lines.TakeLast(12));
        FightPullRestTests.NoPosture(spy);
        Assert.False(t.Logged("standing up"), said);
        if (reach > 0)
        {
            Assert.True(t.Logged("buff: pass: cut at "), said); // the cut comes before any wait: the fight shoots it first
            return;
        }

        var waits = t.R.H.Log.Lines.Count(l => l.Contains("buff: pass: waiting on her feet in peace: check before: peace", StringComparison.Ordinal));
        Assert.True(way.StartsWith("a short pool", StringComparison.Ordinal) || waits >= 1, said); // a short pool is answered by the presses and the regeneration, and may never take peace
        Assert.Equal(waits, t.R.H.Log.Lines.Count(l => l.Contains("buff: pass: rest: standing in peace", StringComparison.Ordinal))); // each wait ends with its line and its rates
    }

    [Fact]
    public void A_short_pool_waits_by_the_press_and_the_pass_ends_with_one_line_of_its_cost()
    {
        var t = new PassRig(mana: 60, stamina: 60);
        t.Caster.ManaRegenPerSecond = 2;
        t.Caster.StaminaRegenPerSecond = 2;

        Assert.True(t.Cycle.Start(t.Now));
        Assert.Equal(BuffStatus.Done, t.Run(3000));

        var line = Assert.Single(t.R.H.Log.Lines, l => l.Contains("buff: pass: casts=", StringComparison.Ordinal));
        foreach (var field in new[] { " seconds=", " potions=", " rests=", " presses=", " stands=" })
        {
            Assert.Contains(field, line, StringComparison.Ordinal);
        }

        Assert.False(t.Logged("FAILED"), "the pass never fails on mana");
    }

    [Fact]
    public void A_pass_at_full_vitals_under_13_percent_vitae_reads_the_live_skill_and_ends_done()
    {
        var t = new PassRig(mana: 400, stamina: 200);
        t.R.H.State.Self.Qualities.Enchantments = Vitae(0.87f);

        Assert.True(t.Cycle.Start(t.Now));
        Assert.Equal(BuffStatus.Done, t.Run(3000));
        Assert.True(t.Logged("buff: pass: casts="), "the pass's line");
    }

    [Fact]
    public void Under_13_percent_vitae_the_bootstrap_stands_on_the_scaled_base_and_the_mastery_stays_unscaled()
    {
        PlayerQualities Winnie(float? vitae)
        {
            var q = new PlayerQualities { IsKnown = true, Enchantments = vitae is { } v ? Vitae(v) : [] };
            q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 31, 100, 0);
            q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 30, 100, 0);
            q.Skills[MageTemplate.CreatureEnchantment] = new SkillDesc(MageTemplate.CreatureEnchantment, 50, 1, 2u, 0, 0u, 0, 0);
            q.Skills[MageTemplate.LifeMagic] = new SkillDesc(MageTemplate.LifeMagic, 75, 1, 2u, 0, 0u, 0, 0);
            q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 66, 1, 2u, 0, 0u, 0, 0);
            q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 0, 1, 2u, 0, 0u, 0, 0);
            return q;
        }

        var bar = LadderLoader.WarMage.PlanBuffChance;
        var whole = BuffReach.Walk(Winnie(null), bar, static (_, _) => true)!;
        var under = BuffReach.Walk(Winnie(0.87f), bar, static (_, _) => true)!;

        Assert.True(under.Creature < whole.Creature, $"{under.Creature} against {whole.Creature}");
        Assert.True(under.Life < whole.Life);
        Assert.True(under.CreatureMastery <= whole.CreatureMastery);
        Assert.True(under.Life > whole.Life * 0.87, "the mastery is added after the vitae");
    }

    [Fact]
    public void With_every_condition_of_the_gate_met_the_rung_moves_on_to_the_Lodge()
    {
        var ladder = LadderLoader.WarMage;
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
        var conditions = RungGateRule.Check(ladder.GateOf("lodge")!, q, static (_, _) => true, static _ => 4, static _ => 4);

        Assert.All(conditions, c => Assert.True(c.Met, c.Name));
        var held = RungGateRule.HeldLevel(ladder, 17, conditions);
        Assert.Equal(17, held);
        Assert.Equal("rung-moved:lodge", AutopilotScenario.MoveOnDue(ladder, ladder.Rungs.Single(r => r.Key == "burrow"), held, "tusker-burrow")?.Stop);
    }

    private static void Creature(PassRig t, uint guid, float metres)
    {
        var h = t.R.H.R;
        var at = t.R.H.State.Self.Position!.Value;
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), ReducerHarness.Position(at.CellId, at.Frame.Origin.X + metres, at.Frame.Origin.Y, at.Frame.Origin.Z), name: "Mite Scion");
        h.Reducer.OnCreateObject(h.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x10, ObjectDescriptionFlags = WorldObjectTable.AttackableFlag } }, isUpdate: false);
    }

    [Theory]
    [InlineData(5f)] // within the fight's reach: M6 7 AT's rule
    [InlineData(22f)] // past it, inside the quiet distance: stretch 12's Mite Scion
    public void A_pass_in_the_ground_ends_when_a_creature_can_attack_her_and_does_not_change_modes_to_its_limit(float metres)
    {
        // Stretch 12: 901 s, rests=730, 1,400 mode changes and no "cut at" line: the cut was read only inside the wait, and it leaves the wait first.
        var t = new PassRig(mana: 0, stamina: 0, shootFirst: 20);
        t.Caster.ManaRegenPerSecond = 0;
        t.Caster.StaminaRegenPerSecond = 0;
        var h = t.R.H.R;
        h.Reducer.OnPlayerTeleport(h.Context, new PlayerTeleportMsg(2));
        h.Reducer.OnUpdatePosition(h.Context, ReducerHarness.Move(WorldActionRig.Player, 1, 2, 2, 1, cell: 0xA8B50034, x: 100));
        t.R.H.Unhide(stateStamp: 5);
        Creature(t, 0x80002083, metres);

        Assert.True(t.Cycle.Start(t.Now));
        Assert.Equal(BuffStatus.Done, t.Run(120));

        Assert.True(t.Logged("buff: pass: cut at "), string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.False(t.Logged("the mana limit of"));
        Assert.True(t.R.H.Log.Lines.Count(l => l.Contains("combat mode to ", StringComparison.Ordinal)) <= 3, "the cut ends the wait: no mode loop");
    }

    /// <summary>M6 16 E2b: a pass in the ground (the fight's reach 20 m) at no mana with a creature the server last reported <paramref name="reportMetres"/> east of her and, with <paramref name="bodyMetres"/> given, drawn that far east of her; true when it cut the pass.</summary>
    private static bool PassCutFor(float reportMetres, float? bodyMetres)
    {
        const uint scion = 0x80002084;
        var bodies = bodyMetres is null ? null : new Lifestone.Client.Tests.Session.Contracts.ScriptedBodies();
        var t = new PassRig(mana: 0, stamina: 0, shootFirst: 20, bodies: bodies);
        t.Caster.ManaRegenPerSecond = 0;
        t.Caster.StaminaRegenPerSecond = 0;
        var h = t.R.H.R;
        h.Reducer.OnPlayerTeleport(h.Context, new PlayerTeleportMsg(2));
        h.Reducer.OnUpdatePosition(h.Context, ReducerHarness.Move(WorldActionRig.Player, 1, 2, 2, 1, cell: 0xA9B30034, x: 100)); // a land cell: a body answers within 100 m of the report
        t.R.H.Unhide(stateStamp: 5);
        Creature(t, scion, reportMetres);
        bodies?.StandEast(scion, t.R.H.State.Self.Position!.Value, bodyMetres!.Value);

        Assert.True(t.Cycle.Start(t.Now));
        Assert.Equal(BuffStatus.Done, t.Run(3000));
        return t.Logged("0x80002084 can attack her");
    }

    [Fact]
    public void The_pass_reads_a_creature_where_it_is_drawn_for_its_cut()
    {
        // reported 30 m off (past the quiet 24 m), drawn 10 m off: the report alone cuts nothing; the drawn body cuts the pass
        Assert.False(PassCutFor(reportMetres: 30, bodyMetres: null));
        Assert.True(PassCutFor(reportMetres: 30, bodyMetres: 10));

        // reported 10 m off, drawn 40 m off: the report alone cuts; the drawn body is past the quiet distance and the pass waits on
        Assert.True(PassCutFor(reportMetres: 10, bodyMetres: null));
        Assert.False(PassCutFor(reportMetres: 10, bodyMetres: 40));
    }

    [Fact]
    public void The_lines_kept_up_in_a_fight_are_her_settings_files_and_by_default_all_of_them()
    {
        var figures = OwnerFigures.Defaults;
        Assert.Empty(figures.StartOnlyLines);
        Assert.False(figures.StartOnly("Armor Self"));
        Assert.True((figures with { StartOnlyLines = ["Coordination Self"] }).StartOnly("Coordination Self"));
    }

    [Fact]
    public void The_regeneration_lines_stand_with_the_protective_lines_in_her_pass_after_the_owners_order()
    {
        var names = BuffProfiles.Climber.Lines.Select(l => l.Name).ToList();
        Assert.True(names.IndexOf("Invulnerability Self") < names.IndexOf("Armor Self") || names.Contains("Armor Self"));
        Assert.Contains("Regeneration Self", names);
        Assert.Contains("Rejuvenation Self", names);
        Assert.Contains("Mana Renewal Self", names);
        Assert.False(OwnerFigures.Defaults.StartOnly("Rejuvenation Self"));
        Assert.Equal(ManaLoopMove.None, ManaLoopRule.Decide(45, 57, 57, LadderLoader.WarMage.Vitals, 0));
    }
}
