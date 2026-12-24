using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>Not parallel: a real pass states what it burns in <see cref="ComponentNeeds.Shared"/>, and the supply counters of every autopilot in the process read it.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SharedComponentNeedsCollection
{
    public const string Name = "The components the passes burn (not parallel)";
}

/// <summary>
/// His buff pass where the autopilot drives it (docs/hazzard.md, "His own buffs"): no fight begins with the wand in his hand however the pass's station ended, and no fight is stopped for a line he cannot cast. The buff station is the
/// journey's own where a test says so.
/// </summary>
[Collection(SharedComponentNeedsCollection.Name)]
public sealed class AutopilotOwnPassTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IDisposable
{
    private readonly BurnPlan _before = ComponentNeeds.Shared.Plan;

    public void Dispose() => ComponentNeeds.Shared.StatePlan(_before);

    private const string Ground = "tusker-lodge";
    private const string Armed = "Training Dirk + Round Shield";

    /// <summary>The station of a pass is gone with the wand in his hand (an attacker, a watchdog, a retreat or an order ended it), or the server refused the shield on the way back: weapon and shield are back before the fight's station is made.</summary>
    [Theory]
    [InlineData("dropped")]
    [InlineData("shield refused")]
    public void However_a_pass_ends_the_fight_begins_with_his_weapon_and_shield_in_his_hands(string how)
    {
        var (w, hands, _) = World();
        CasterSwap? swap = null;
        w.Factory.Script = spec => spec.Kind != StationKinds.Buff ? null : new ScriptedRun(
            spec.Name,
            _ =>
            {
                if (swap is null)
                {
                    swap = CasterSwap.For(w.Trip.View.Actions, w.Trip.View.State, null, w.Trip.Vendor.H.Log)!;
                    swap.Begin(SwapDirection.In, w.Now);
                }

                if (swap.Step(w.Now) == SwapStatus.Running)
                {
                    return null;
                }

                if (how == "dropped" || swap.Direction == SwapDirection.Out)
                {
                    hands.Refuses.Clear();
                    return ScenarioStatus.Succeeded;
                }

                hands.Refuses.Add("Round Shield");
                swap.Begin(SwapDirection.Out, w.Now);
                return null;
            },
            () => "buffs=scripted");
        var autopilot = w.Autopilot(new AutopilotOptions());
        string? atFight = null;

        w.Run(autopilot, _ => atFight is not null, 6000, _ =>
        {
            hands.Pump();
            atFight ??= w.Lines.Any(l => l.Contains("autopilot fight: station ", StringComparison.Ordinal) && l.EndsWith(" starts", StringComparison.Ordinal)) ? hands.Hands : null;
        });
        w.Run(autopilot, null, 20, _ => hands.Pump());

        output.WriteLine($"{how}: at the fight {atFight}; later {hands.Hands}; {string.Join(", ", hands.Ops.Where(o => !o.StartsWith("read:", StringComparison.Ordinal)))}");
        Assert.Null(autopilot.StopName);
        Assert.Equal((Armed, Armed), (atFight, hands.Hands));
        Assert.False(HandsAside.Open(w.Trip.Vendor.State));
        Assert.Contains(w.Lines, l => l.StartsWith("hands: filled: ", StringComparison.Ordinal));
        Assert.DoesNotContain(autopilot.Plain.Doing, "Casting his buffs.", StringComparison.Ordinal);
    }

    /// <summary>A pass that waits is ended for an attacker, but not one that looks for the attacker itself and has a weapon to take back first.</summary>
    [Theory]
    [InlineData(false, AutopilotState.Fight)]
    [InlineData(true, AutopilotState.Buff)]
    public void A_pass_that_looks_for_attackers_itself_is_left_to_give_the_hands_back(bool itself, AutopilotState state)
    {
        var (w, hands, _) = World();
        w.Factory.Script = spec => spec.Kind == StationKinds.Buff ? new WaitingRun(spec.Name, itself) : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Buff && a.Stage is not null, 6000, _ => hands.Pump());
        w.Run(autopilot, null, 20, _ => hands.Pump());
        w.Trip.Vendor.H.R.Bus.Publish(new CombatEvent(CombatEventKind.DefenseHit, "Drudge", 4, 5, 0.1, false, 4, false, 0, "Drudge grazes your lower arm for 5 points of bludgeoning damage!"));
        w.Run(autopilot, null, 8, _ => hands.Pump());

        Assert.Equal(state, autopilot.State);
    }

    /// <summary>The journey's buff station in the autopilot, for five minutes in a ground: with what a pass needs missing, or his own buffs off, his fight is never stopped for one.</summary>
    [RequiresDatsTheory]
    [InlineData("mana")]
    [InlineData("scarab")]
    [InlineData("taper")]
    [InlineData("wand")]
    [InlineData("off")]
    public void His_fight_is_never_stopped_for_lines_no_pass_could_cast(string lack)
    {
        var (w, hands, context) = World(lack);
        w.Spells = SpellTableData.Load(fixture.Dats).Spells;
        var state = w.Trip.Vendor.State;
        w.Factory.Script = spec => spec.Kind != StationKinds.Buff ? null : JourneyStations.Create(JourneyPlans.Mage, [], null, null, w.Ground, state.Policy).Create(spec).Start(context());
        var autopilot = w.Autopilot(new AutopilotOptions());
        var stopped = 0;
        autopilot.StateChanged = a => stopped += a.To == AutopilotState.Upkeep ? 1 : 0;

        w.Run(autopilot, _ => w.Now > 300, 40000, _ => hands.Pump());

        output.WriteLine($"{lack}: {stopped} stops in {w.Now:0} s; state {autopilot.State}; {autopilot.Plain}; hands {hands.Hands}");
        Assert.Null(autopilot.StopName);
        Assert.Equal((0, AutopilotState.Fight, Armed), (stopped, autopilot.State, hands.Hands));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot recovery", StringComparison.Ordinal));
        if (lack == "wand")
        {
            Assert.Contains(w.Lines, l => l.Contains("buff: pass: none for now: swap:caster-missing", StringComparison.Ordinal));
            Assert.Equal(AutopilotPlain.NoPassWhy(noCaster: true), autopilot.Plain.Why);
        }
    }

    private (ApWorld World, HandsServer Hands, Func<JourneyContext> Context) World(string lack = "nothing")
    {
        JourneyContext? context = null;
        var w = new ApWorld(Ground, output, atHome: false)
        {
            Prime = c =>
            {
                context = c;
                c.Facts.LifestoneTied = true;
                c.Facts.SetPortalTie(Ground, PortalTie.Tied);
            },
        };
        w.Spells = new SwordsmanPassRig().Caster.Table;
        var state = w.Trip.Vendor.State;
        state.Policy = Policies.Swordsman(lack != "off");
        var sheet = SwordsmanSheet.Description(level: 5);
        var self = lack == "mana" ? 10u : 60u;
        w.Trip.Vendor.H.Describe(sheet with
        {
            Attributes = [.. sheet.Attributes.Select(a => a.Id == 6 ? a with { Start = self } : a)],
            Vitals = [.. sheet.Vitals.Select(v => v.Id == 5 ? v with { Current = self } : v)],
        });
        var hands = new HandsServer(w.Trip.Vendor.R);
        hands.Wear(HandItem.TrainingDirk);
        hands.Wear(HandItem.RoundShield);
        hands.Give(SwordsmanSheet.FociOfArtifice);
        foreach (var (what, item) in new[] { ("wand", HandItem.TrainingWand), ("taper", SwordsmanSheet.PrismaticTapers), ("scarab", SwordsmanSheet.LeadScarabs) })
        {
            if (what != lack)
            {
                hands.Give(item);
            }
        }

        foreach (var line in CharacterRole.Fighter.Buffs.Lines)
        {
            state.Self.Spellbook.Learn(line.Spells[0].Id);
        }

        ArmourBuffLedger.For(state).MarkSeeded();
        return (w, hands, () => context!);
    }

    /// <summary>A buff station that waits until its test ends.</summary>
    private sealed class WaitingRun(string name, bool itself) : IStationRun, IStationWait
    {
        public string Name => name;

        public string Stage => "wait";

        public string? Failure => null;

        public bool Ok => true;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public string? Waiting => "the test's wait";

        public bool EndsForAttacker => itself;

        public ScenarioStatus Step(IGameSessionView session, double now) => ScenarioStatus.Running;

        public string VerdictFields() => "buffs=scripted";
    }
}
