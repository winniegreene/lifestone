using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 sprint, docs/session.md section 141 (live run 11, 2026-11-21 14:55:12 to 15:29:30 UTC, <c>cache/m6/sprint/run11/step3-levelup.log</c>: a learned scroll owed a pass with nothing to cast; the fight ended for it, a Tusker Guard
/// attacked as the buff state began, and the keeper's fight-back that stood in for it opened no corpse in 137 kills). Two rules:
/// <list type="bullet">
/// <item><c>m6-fightback-loot</c>: a fight-back on her own ground, for a state that runs where she stands, loots as the fight does; one for a travel, or once she stands off the ground's cells, holds the loot as before.</item>
/// <item><c>m6-empty-pass</c>: a changed book's pass with nothing to cast stops no fight and starts no buff state; it settles as stood.</item>
/// </list>
/// Over the scripted ACE of <see cref="AutopilotRig"/>, as <c>AutopilotKeeperFightTests</c> and <c>LadderLineTests</c>.
/// </summary>
public sealed class FightBackLootTests(ITestOutputHelper output)
{
    private const uint Guard = 0x80000BD1;

    /// <summary>The scripted fight with the loot's hold of the real one (<see cref="IStoppableFight.HoldLoot"/>: the first reason is kept).</summary>
    private sealed class LootFight(ScriptedFight inner) : IStationRun, IStoppableFight
    {
        public string Name => inner.Name;

        public string Stage => inner.Stage;

        public string? Failure => inner.Failure;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => inner.Ok;

        public int Kills => inner.Kills;

        public FightStopReason? StopReason => inner.StopReason;

        public string? LootHeld { get; private set; }

        public void HoldLoot(string why) => LootHeld ??= why;

        public void RequestStop(FightStopReason reason) => inner.RequestStop(reason);

        public ScenarioStatus Step(IGameSessionView session, double now) => inner.Step(session, now);

        public string VerdictFields() => inner.VerdictFields();
    }

    private static List<LootFight> Wrap(ApWorld w)
    {
        var fights = new List<LootFight>();
        w.Factory.WrapFight = f =>
        {
            var fight = new LootFight(f);
            fights.Add(fight);
            return fight;
        };
        return fights;
    }

    private static void Hostile(ApWorld w, float metres = 6)
    {
        var at = w.Trip.View.State.Self.Position!.Value;
        var r = w.Trip.Vendor.H.R;
        var basis = ReducerHarness.Create(Guard, ReducerHarness.Stamps(), ReducerHarness.Position(at.CellId, at.Frame.Origin.X + metres, at.Frame.Origin.Y, at.Frame.Origin.Z), name: "Tusker Guard");
        r.Reducer.OnCreateObject(r.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x10, WeenieClassId = w.Ground.TargetWcids()[0] } }, isUpdate: false);
    }

    /// <summary>The guard hits her: the lull breaks, so the keeper gives way (a creature that only stands near holds no state).</summary>
    private static void Hit(ApWorld w) =>
        w.Trip.Vendor.H.R.Bus.Publish(new CombatEvent(CombatEventKind.DefenseHit, "Tusker Guard", 4, 5, 0.1, false, 4, false, 0, "Tusker Guard grazes your lower arm for 5 points of bludgeoning damage!"));

    private static int LinesWith(ApWorld w, string text) => w.Lines.Count(l => l.Contains(text, StringComparison.Ordinal));

    /// <summary>The fight-back of the buff state's ground pass (as <c>AutopilotKeeperFightTests.Buff_a_hostile_before_the_ground_pass_fights_back_first_then_the_pass_runs</c>), with the loot's hold read; <paramref name="during"/> acts in its fight.</summary>
    private (ApWorld World, LootFight FightBack) BuffFightBack(bool rule, Action<ApWorld>? during = null)
    {
        var w = new ApWorld(Den, output, atHome: false);
        var fights = Wrap(w);
        var autopilot = w.Autopilot(new AutopilotOptions());
        autopilot.FightBackLootsOnGround = rule;
        w.Run(autopilot, a => a.State == AutopilotState.Buff);
        Hostile(w);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        var until = w.Now + 5;
        w.Run(autopilot, _ => w.Now >= until); // the fight-back's frames: inside the hit's quiet
        Assert.Equal(AutopilotState.Fight, autopilot.State);
        during?.Invoke(w);
        w.Run(autopilot, _ => w.Now >= until + 2);
        w.Run(autopilot, a => a.State == AutopilotState.Buff);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot keeper: the fight-back is over after ", StringComparison.Ordinal));
        return (w, fights[0]); // the first fight is the fight-back's (the buff state came first)
    }

    [Fact]
    public void A_fight_back_for_the_buff_state_on_her_own_ground_loots_as_the_fight_does()
    {
        var (w, fightBack) = BuffFightBack(rule: true);

        Assert.Null(fightBack.LootHeld);
        Assert.Equal(1, LinesWith(w, "autopilot keeper: loot: check before: the fight-back stands in for the buff state, which runs where she stands, and she stands on "));
        Assert.Equal(0, LinesWith(w, "the loot is held"));

        // Switched off, the fault comes back as live (14:55:12.138): the fight that stands in for the buff state on her ground holds the loot.
        var (off, heldBack) = BuffFightBack(rule: false);
        Assert.Equal("the fight stands in for the buff state (a keeper's fight-back, M6 7 BD)", heldBack.LootHeld);
        Assert.Equal(1, LinesWith(off, "autopilot keeper: loot: check before: the fight stands in for the buff state (a keeper's fight-back, M6 7 BD): the loot is held"));
    }

    [Fact]
    public void A_fight_back_that_steps_off_the_grounds_cells_holds_the_loot_from_then_on()
    {
        var (w, fightBack) = BuffFightBack(rule: true, during: world => world.Trip.Vendor.StandAt(world.Ground.Home.LifestoneCell, world.Ground.Home.LifestonePoint)); // out of the ground's landblocks, the fight-back still running

        Assert.NotNull(fightBack.LootHeld);
        Assert.StartsWith("the fight stands in for the buff state and she stands off ", fightBack.LootHeld, StringComparison.Ordinal);
        Assert.Equal(1, LinesWith(w, "autopilot keeper: loot: check before: the fight-back stands in for the buff state, which runs where she stands")); // it looted until then
        Assert.Equal(1, LinesWith(w, "autopilot keeper: loot: check before: the fight stands in for the buff state and she stands off "));
        Assert.Equal(1, LinesWith(w, "autopilot keeper: loot: check after: the fight's loot is held: "));
    }

    [Fact]
    public void A_fight_back_for_the_recovery_home_on_the_ground_still_holds_the_loot()
    {
        // As AutopilotKeeperFightTests.Travel_a_recovery_home_on_the_ground_fights_back_first_then_goes_home (the shape of 2026-11-14 17:27:42): the travel state takes her off the ground, so its fight opens no corpse.
        var w = new ApWorld(Den, output, atHome: false);
        var fights = Wrap(w);
        var failed = false;
        w.Factory.FailWith = spec =>
        {
            if (spec.Kind != StationKinds.DenFight || failed)
            {
                return null;
            }

            failed = true;
            return "scripted";
        };
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Travel);
        Hostile(w);
        Hit(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        var until = w.Now + 3;
        w.Run(autopilot, _ => w.Now >= until);
        w.Run(autopilot, a => a.State == AutopilotState.Travel);

        var fightBack = fights.Last();
        Assert.Equal("the fight stands in for the travel state (a keeper's fight-back, M6 7 BD)", fightBack.LootHeld);
        Assert.Equal(1, LinesWith(w, "autopilot keeper: loot: check before: the fight stands in for the travel state (a keeper's fight-back, M6 7 BD): the loot is held"));
        Assert.Equal(0, LinesWith(w, "the fight loots as it always does"));
        Assert.True(AutopilotScenario.StaysWhereSheStands(AutopilotState.Buff));
        Assert.True(AutopilotScenario.StaysWhereSheStands(AutopilotState.Upkeep));
        Assert.False(AutopilotScenario.StaysWhereSheStands(AutopilotState.Travel));
        Assert.False(AutopilotScenario.StaysWhereSheStands(AutopilotState.Trip));
        Assert.False(AutopilotScenario.StaysWhereSheStands(AutopilotState.Death));
    }

    // ------------------------------------------------------------------------------------------------ m6-empty-pass

    /// <summary>A spell no line of any profile holds, learned in the fight as a looted scroll is (Adja's Gift at 14:50:53 added no line).</summary>
    private const uint NoLineSpell = 60001;

    /// <summary>
    /// Every wanted line of the autopilot's cycle stands on her for an hour (her own spell of the line's highest level the book holds, as the live pass at 14:50:54 left 25 of 25 up), and the armour memory is seeded (the live pass
    /// seeds it: <c>armor_buffs=7:7:6:6</c>). The scripted buff station casts nothing, so the test sets what a pass would leave.
    /// </summary>
    private static void AllLinesStand(ApWorld w)
    {
        var state = w.Trip.Vendor.State;
        var read = new BuffCycle(w.Trip.View, w.Context().Spells, new BuffOptions(), NullLogSink.Instance);
        var lines = new List<BuffCycle.LineState>();
        read.ReadLines(w.Now, lines);
        Assert.NotEmpty(lines);
        var category = (ushort)0x7000;
        var entries = lines.Select(l => l.Line.Spells.Last(s => !l.Line.ByPlay || state.Self.Spellbook.Knows(s.Id)))
            .Select(s => new ActiveEnchantment(new EnchantmentDesc((ushort)s.Id, 1, category++, 0, s.Power, 0.0, 3600, WorldActionRig.Player, 0f, 0f, 0.0, 0x9001, 1, 0f, 0, EnchantmentBucket.Additive), w.Now));
        state.Self.Qualities.SetActiveEnchantments([.. entries]);
        ArmourBuffLedger.For(state).MarkSeeded();
        read.ReadLines(w.Now, lines);
        Assert.All(lines, l => Assert.True(l.Active, l.Line.Name));
    }

    /// <summary>A climber on the outskirts in its fight after the run's first pass (as <c>LadderLineTests.LevelUpInTheFight</c>), with <paramref name="rule"/> for the settle.</summary>
    private (ApWorld World, AutopilotScenario Autopilot) ClimberInTheFight(bool rule, bool stand = true)
    {
        var w = new ApWorld("holtburg-outskirts", output, atHome: false);
        w.Level(6);
        var book = w.Trip.Vendor.State.Self.Spellbook;
        book.IsKnown = true;
        foreach (var spell in ScrivenerCatalog.Default.Spells)
        {
            book.Learn(spell.SpellId); // every scrivener's line known, so the counters ask no learn trip and the fight stands open-ended
        }

        var autopilot = w.Autopilot(new AutopilotOptions { Job = AutopilotJob.LevelUp, Minutes = 30, LadderQuests = false });
        autopilot.EmptyPassSettles = rule;
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 2 }, 6000, _ => AnswerWieldsAndModes(w));
        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Contains(w.Lines, l => l.Contains("ladder: pass: check after: a whole pass ended on a book of", StringComparison.Ordinal)); // the run's first pass stood
        if (stand)
        {
            AllLinesStand(w);
        }

        return (w, autopilot);
    }

    [Fact]
    public void A_learned_scroll_with_nothing_to_cast_stops_no_fight_and_starts_no_buff_state()
    {
        var (w, autopilot) = ClimberInTheFight(rule: true);
        var book = w.Trip.Vendor.State.Self.Spellbook;
        var before = book.Count;
        var buffs = Kinds(w).Count(k => k == "buff");
        var fights = w.Factory.Fights.Count;
        var kills = ((IStoppableFight)autopilot.CurrentRun!).Kills;
        book.Learn(NoLineSpell);
        w.Run(autopilot, a => a.CurrentRun is IStoppableFight f && f.Kills >= kills + 10, 6000, _ => AnswerWieldsAndModes(w));

        var changed = $"the book changed from {before} to {before + 1} spells since the last pass";
        Assert.Equal(1, LinesWith(w, $"ladder: pass: settled: {changed}: no line a pass begun now would cast"));
        Assert.Equal(1, LinesWith(w, $"the pass stands on the book of {before + 1} spells, with no fight stop and no buff state; check after: the rule owes no pass on this book (m6-empty-pass)"));
        Assert.Equal(0, LinesWith(w, "ladder: pass: owed: "));
        Assert.Equal(0, LinesWith(w, "stop asked (pass-owed)"));
        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Equal(fights, w.Factory.Fights.Count); // the same fight, never stopped
        Assert.Equal(buffs, Kinds(w).Count(k => k == "buff"));

        // Switched off, the fault comes back as live (14:55:04.171): the fight ends for the owed pass and the buff state runs a pass with nothing to cast.
        var (off, offPilot) = ClimberInTheFight(rule: false);
        var offBook = off.Trip.Vendor.State.Self.Spellbook;
        var offBuffs = Kinds(off).Count(k => k == "buff");
        offBook.Learn(NoLineSpell);
        off.Run(offPilot, _ => Kinds(off).Count(k => k == "buff") > offBuffs, 6000, _ => AnswerWieldsAndModes(off));
        Assert.Equal(1, LinesWith(off, "stop asked (pass-owed)"));
        Assert.Contains(off.Lines, l => l.Contains("autopilot state known-state -> buff", StringComparison.Ordinal) && l.Contains("the book changed from", StringComparison.Ordinal));
        Assert.Equal(0, LinesWith(off, "ladder: pass: settled: "));
    }

    [Fact]
    public void A_learned_scroll_whose_lines_cannot_be_read_is_still_owed_its_pass()
    {
        // The armour memory not seeded (only a pass seeds it): the count is in doubt, so nothing settles; the fight ends for the pass in a lull, as before, and the known state names the doubt again before it.
        var (w, autopilot) = ClimberInTheFight(rule: true, stand: false);
        var book = w.Trip.Vendor.State.Self.Spellbook;
        var buffs = Kinds(w).Count(k => k == "buff");
        book.Learn(NoLineSpell);
        w.Run(autopilot, _ => Kinds(w).Count(k => k == "buff") > buffs, 6000, _ => AnswerWieldsAndModes(w));

        Assert.Equal(2, LinesWith(w, "spells since the last pass: the lines cannot be read now (a school's skill unread, or the armour memory not seeded): the pass is owed (m6-empty-pass)"));
        Assert.Equal(1, LinesWith(w, "stop asked (pass-owed)"));
        Assert.Equal(0, LinesWith(w, "ladder: pass: settled: "));
    }
}
