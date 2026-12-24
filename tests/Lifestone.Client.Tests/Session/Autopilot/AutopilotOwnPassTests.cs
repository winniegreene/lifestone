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
        var (w, hands, _, _) = World();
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
        Assert.DoesNotContain(HisWords.Of(autopilot.Plain).Doing, "Casting his buffs.", StringComparison.Ordinal);
    }

    /// <summary>A pass that waits is ended for an attacker, but not one that looks for the attacker itself and has a weapon to take back first.</summary>
    [Theory]
    [InlineData(false, AutopilotState.Fight)]
    [InlineData(true, AutopilotState.Buff)]
    public void A_pass_that_looks_for_attackers_itself_is_left_to_give_the_hands_back(bool itself, AutopilotState state)
    {
        var (w, hands, _, _) = World();
        w.Factory.Script = spec => spec.Kind == StationKinds.Buff ? new WaitingRun(spec.Name, itself) : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Buff && a.Stage is not null, 6000, _ => hands.Pump());
        w.Run(autopilot, null, 20, _ => hands.Pump());
        Hit(w);
        w.Run(autopilot, null, 8, _ => hands.Pump());

        Assert.Equal(state, autopilot.State);
    }

    /// <summary>The pass that stopped his fight stands still with a creature in reach. The watchdog ends one that casts nothing, but not one that looks for the attacker itself and has a weapon to take back first.</summary>
    [Theory]
    [InlineData(false, AutopilotState.Fight)]
    [InlineData(true, AutopilotState.Upkeep)]
    public void The_watchdog_on_casts_leaves_a_pass_that_gives_the_hands_back_itself(bool itself, AutopilotState state)
    {
        var (w, hands, _, _) = World();
        var passes = 0;
        w.Factory.Script = spec => spec.Kind == StationKinds.Buff && ++passes == 2 ? new WaitingRun(spec.Name, itself) : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Upkeep && a.CurrentRun is WaitingRun, 6000, _ => hands.Pump());
        Assert.Equal((AutopilotState.Upkeep, 2), (autopilot.State, passes));
        AutopilotF23Tests.Hostile(w, 0x80000F23, 5);
        var until = w.Now + AutopilotScenario.UpkeepNoCastSeconds + 2;
        w.Run(autopilot, _ => w.Now >= until, 6000, _ => hands.Pump());

        Assert.Equal(state, autopilot.State);
        Assert.Equal(!itself, w.Lines.Any(l => l.StartsWith("autopilot upkeep: watchdog: ", StringComparison.Ordinal)));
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
        var (w, hands, context, caster) = World(lack);
        RealSpells(w, caster);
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

    /// <summary>
    /// The journey's buff station in the autopilot with nothing missing. His pass ends, whether the server carries his casts out or answers none of them: the fight goes on with his weapon and shield in his hands, and no pass sends him
    /// home.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void His_pass_ends_and_his_fight_goes_on(bool answered)
    {
        var (w, hands, context, caster) = World();
        RealSpells(w, caster);
        var state = w.Trip.Vendor.State;
        w.Factory.Script = spec => spec.Kind != StationKinds.Buff ? null : JourneyStations.Create(JourneyPlans.Mage, [], null, null, w.Ground, state.Policy).Create(spec).Start(context());
        var autopilot = w.Autopilot(new AutopilotOptions());
        var states = new List<(double At, AutopilotState State)>();
        autopilot.StateChanged = a => states.Add((w.Now, a.To));

        w.Run(autopilot, _ => w.Now > 300, 40000, _ =>
        {
            hands.Pump();
            if (answered)
            {
                caster.Pump();
            }
        });

        output.WriteLine($"answered {answered}: {string.Join(", ", states.Select(s => $"{s.At:0}:{s.State}"))}; {autopilot.Plain}; hands {hands.Hands}; mana {caster.Mana}; cast {string.Join(", ", caster.Charged.Select(c => SwordsmanPassRig.LineOf(c.Spell)?.Name))}; sent {w.Trip.Vendor.H.Net.Of(FakeSendKind.CastTargetedSpell).Count}");
        Assert.Null(autopilot.StopName);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot recovery", StringComparison.Ordinal));
        Assert.Equal((AutopilotState.Fight, Armed), (autopilot.State, hands.Hands));
        Assert.Equal(1, states.Count(s => s.State == AutopilotState.Buff));
        Assert.Equal(answered, caster.Charged.Count > 0);
    }

    /// <summary>
    /// Something hits him while his first cast is under way. The cast lands and the pass ends there: his weapon and shield are back before the fight begins, and the panel says why the rest waits. A later pass casts what was left, and no line
    /// twice.
    /// </summary>
    [RequiresDatsFact]
    public void Hit_during_a_cast_he_fights_with_his_weapon_in_hand_and_casts_the_rest_later()
    {
        var (w, hands, context, caster) = World();
        RealSpells(w, caster);
        caster.CastSeconds = 2;
        var state = w.Trip.Vendor.State;
        w.Factory.Script = spec => spec.Kind != StationKinds.Buff ? null : JourneyStations.Create(JourneyPlans.Mage, [], null, null, w.Ground, state.Policy).Create(spec).Start(context());
        var autopilot = w.Autopilot(new AutopilotOptions());
        var hitAt = double.NaN;
        (double At, string Hands, int Casts)? fight = null;
        var said = new List<PlainNow>();

        w.Run(autopilot, _ => w.Now > 300, 40000, a =>
        {
            hands.Pump();
            caster.Pump();
            if (double.IsNaN(hitAt) && w.Trip.Vendor.H.Net.Of(FakeSendKind.CastTargetedSpell).Any())
            {
                Assert.Empty(caster.Charged);
                hitAt = w.Now;
                Hit(w);
            }

            fight ??= a.State == AutopilotState.Fight ? (w.Now, hands.Hands, caster.Charged.Count) : null;
            if (said.Count == 0 || said[^1] != a.Plain)
            {
                said.Add(a.Plain);
            }
        });

        output.WriteLine($"hit at {hitAt:0.0}; the fight begins at {fight?.At:0.0}, {fight?.Casts} cast(s), hands {fight?.Hands}; at the end {string.Join(", ", caster.Charged.Select(c => SwordsmanPassRig.LineOf(c.Spell)?.Name))}, hands {hands.Hands}");
        output.WriteLine(string.Join(" | ", said.Select(p => p.Doing + " " + p.Why)));
        Assert.Null(autopilot.StopName);
        Assert.Equal((Armed, 1), (fight!.Value.Hands, fight.Value.Casts));
        Assert.InRange(fight.Value.At - hitAt, 0, 10);
        Assert.Contains(said, p => HisWords.Of(p).Why == "Something can attack him here, so the rest of his buffs wait.");
        Assert.Equal((AutopilotState.Fight, Armed), (autopilot.State, hands.Hands));
        Assert.True(caster.Charged.Count > 1);
        Assert.Equal(caster.OnItems.Count, caster.OnItems.Distinct().Count());
    }

    /// <summary>The lines due cost 60 mana and his full pool is 40. The story says once that he goes on with what his mana paid for, and no word on the panel speaks of a wait for mana while the pool fills again.</summary>
    [RequiresDatsFact]
    public void The_story_tells_once_that_he_goes_on_with_what_his_mana_paid_for()
    {
        var (w, hands, context, caster) = World(mana: 40);
        RealSpells(w, caster);
        var state = w.Trip.Vendor.State;
        w.Factory.Script = spec => spec.Kind != StationKinds.Buff ? null : JourneyStations.Create(JourneyPlans.Mage, [], null, null, w.Ground, state.Policy).Create(spec).Start(context());
        var autopilot = w.Autopilot(new AutopilotOptions());
        var said = new HashSet<PlainNow>();

        w.Run(autopilot, _ => w.Now > 100, 40000, a =>
        {
            hands.Pump();
            caster.Pump();
            said.Add(a.Plain);
        });

        string[] story = [.. Enumerable.Range(0, autopilot.Story.Count).Select(i => HisWords.Of(autopilot.Story.Back(i).Text))];
        output.WriteLine($"mana {caster.Mana}, charged {caster.Charged.Sum(c => c.Cost)}: {string.Join(" | ", story)}");
        Assert.Equal((AutopilotState.Fight, Armed, 40L), (autopilot.State, hands.Hands, caster.Charged.Sum(c => c.Cost)));
        Assert.Single(story, "Took back the Training Dirk and the Round Shield: his mana paid for some of his buffs, and he goes on with those.");
        Assert.Contains(said, p => HisWords.Of(p).Why == "His mana is spent, so he goes on with the buffs it paid for.");
        Assert.DoesNotContain(said, p => $"{p.Doing} {p.Why} {p.Story}" is var words && words.Contains("mana", StringComparison.Ordinal) && (words.Contains("wait", StringComparison.OrdinalIgnoreCase) || words.Contains("rest", StringComparison.OrdinalIgnoreCase)));
    }

    private static void Hit(ApWorld w) =>
        w.Trip.Vendor.H.R.Bus.Publish(new CombatEvent(CombatEventKind.DefenseHit, "Drudge", 4, 5, 0.1, false, 4, false, 0, "Drudge grazes your lower arm for 5 points of bludgeoning damage!"));

    /// <summary>The spell table's own rows for the client and for the server: what a line costs on five pieces is the spell's.</summary>
    private void RealSpells(ApWorld w, ScriptedCaster caster)
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        foreach (var id in caster.Table.Keys.ToArray())
        {
            caster.Table[id] = spells[id];
        }

        w.Trip.Vendor.R.Spells([.. caster.Table.Values]);
        w.Spells = spells;
    }

    private (ApWorld World, HandsServer Hands, Func<JourneyContext> Context, ScriptedCaster Caster) World(string lack = "nothing", uint mana = 60)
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
        var state = w.Trip.Vendor.State;
        state.Policy = Policies.Swordsman(lack != "off");
        var sheet = SwordsmanSheet.Description(level: 5);
        var self = lack == "mana" ? 9u : mana; // under the price of the cheapest line, level I at the shield
        var lines = CharacterRole.Fighter.Buffs.Lines;
        var caster = new ScriptedCaster(w.Trip.Vendor.R, self, 1, lines: [.. lines], known: [.. lines.Select(l => l.Spells[0].Id)])
        {
            AnswerModes = false,
            ManaRegenPerSecond = SwordsmanPassRig.ManaBack,
            StaminaRegenPerSecond = 0,
        };
        caster.TakenOff.AddRange(ScriptedCaster.PieceNames);
        caster.MorePieces.AddRange(SwordsmanSheet.Plate.Select(p => p.Name));
        w.Spells = caster.Table;
        w.Trip.Vendor.H.Describe(SwordsmanSheet.WithMana(sheet, self));
        var hands = new HandsServer(w.Trip.Vendor.R);
        hands.Wear(HandItem.TrainingDirk);
        caster.ItemTargets[hands.Wear(HandItem.RoundShield)] = HandItem.RoundShield.Name;
        foreach (var piece in SwordsmanSheet.Plate)
        {
            hands.Wear(piece);
        }

        hands.Give(SwordsmanSheet.FociOfArtifice);
        foreach (var (what, item) in new[] { ("wand", HandItem.TrainingWand), ("taper", SwordsmanSheet.PrismaticTapers), ("scarab", SwordsmanSheet.LeadScarabs) })
        {
            if (what != lack)
            {
                hands.Give(item);
            }
        }

        foreach (var line in lines)
        {
            state.Self.Spellbook.Learn(line.Spells[0].Id);
        }

        ArmourBuffLedger.For(state).MarkSeeded();
        return (w, hands, () => context!, caster);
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
