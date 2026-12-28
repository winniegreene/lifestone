using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Tests.Shared;
using Lifestone.Tests.Shared.Net;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The level up job's first cycle for him, from where his first journey leaves him in Holtburg: level 6 with 23,500 experience, none of it spent (the Academy's exit awards 11,000, <c>quests/academy-skip.json</c>, and the turn-in of the
/// Pathwarden token 12,500, the emotes of weenie 33596), both oils used, the chest's plate on, everything else of his starter pack and its 10,000 pyreals in the pack, bound to nothing. The bind, the bot's round and the way out are scripted; the audit, the credits, the counters and the sale are the real ones.
/// </summary>
public sealed partial class AutopilotSwordsmanTests
{
    private const string Redoubt = "holtburg-redoubt";

    /// <summary>The Item Enchantment lines a trained creation teaches him (<c>starterGear.json</c>).</summary>
    private static readonly uint[] StarterSpells = [35, 49, 51, 1511];

    private static AutopilotOptions Climb => new() { CharacterPolicy = Policies.Swordsman(), Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, LadderQuests = false };

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public void A_run_to_the_level_he_has_fills_his_hands_and_ends_well_before_its_first_errand(int target)
    {
        var (w, hands) = AfterHisFirstJourney();
        var held = hands.Held;
        var autopilot = w.Autopilot(Climb with { Level = target });

        var status = w.Run(autopilot, frames: 6000, perFrame: _ => hands.Pump());

        Assert.Equal((ScenarioStatus.Succeeded, "level", true), (status, autopilot.StopName, autopilot.Ok));
        Assert.Contains("autopilot stop=level: a stop rule is due before the bind station", w.Lines);
        Assert.Empty(w.Factory.Made);
        NothingOfAMages(w, hands, held);
    }

    [Fact]
    public void With_no_stop_level_he_binds_takes_the_bots_round_and_goes_out_with_nothing_bought_or_cast()
    {
        var (w, hands) = AfterHisFirstJourney();
        var held = hands.Held;
        var autopilot = w.Autopilot(Climb);

        w.Run(autopilot, _ => w.Factory.Fights.Count > 0, 6000, _ => hands.Pump());

        Assert.Null(autopilot.StopName);
        Assert.Equal(["bind", "buff-bot", "buff", "rung-change", "den-fight"], Started(w)); // the buff is the pass he passes over
        Assert.Contains(" kit=ok ", autopilot.LastAudit, StringComparison.Ordinal);
        Assert.Contains("autopilot audit armour: 5 of the 5 pieces of its first armour worn", AuditLine(w, "armour"), StringComparison.Ordinal);
        Assert.Contains(w.Lines, l => l.StartsWith("town sale: home after the start: nothing to sell: ", StringComparison.Ordinal));
        NothingOfAMages(w, hands, held);
    }

    [Fact]
    public void With_nothing_to_heal_with_he_shops_before_he_goes_out()
    {
        var (w, hands) = AfterHisFirstJourney(stocked: false);
        hands.Give(SwordsmanSheet.StaminaTincture);
        var autopilot = w.Autopilot(Climb);

        w.Run(autopilot, _ => w.Factory.Fights.Count > 0, 6000, _ => hands.Pump());

        Assert.Null(autopilot.StopName);
        Assert.Equal(["bind", "logistics", "buff-bot", "buff", "rung-change", "den-fight"], Started(w));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot state known-state -> trip (cycle 1): audit: ", StringComparison.Ordinal) && l.Contains("Healing Kit 1<", StringComparison.Ordinal)); // the kit he came with
    }

    /// <summary>The job's own fight station on the ground he walked out to, by the ladder's choice or by an order: it takes the melee stance and swings at what stands beside him. The rest of such a fight is <c>FightSwingTests</c>'.</summary>
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void He_walks_out_and_the_jobs_fight_swings_at_the_creature_beside_him(bool ordered)
    {
        using var dats = DatSet.Open();
        var (w, hands) = AfterHisFirstJourney();
        var held = hands.Held;
        FightsForReal(w, dats, w.Context, () => StandsAtTheArrival(w));
        var options = Climb;
        if (ordered)
        {
            options.Leases.Arm(new HuntLease("h1", Redoubt, new HuntUntil(HuntUntilKind.Kills, 10), DateTimeOffset.UnixEpoch));
        }

        var autopilot = w.Autopilot(options);
        var sent = w.Trip.Vendor.R.H.Net.Sends;

        w.Run(autopilot, _ => sent.Any(s => s.Kind == FakeSendKind.MeleeAttack), 9000, _ => hands.Pump());

        Assert.Null(autopilot.StopName);
        Assert.Equal(["bind", "buff-bot", "buff", "rung-change", "den-fight"], Started(w));
        Assert.Equal(Creature, Assert.Single(sent, s => s.Kind == FakeSendKind.MeleeAttack).Guid);
        Assert.Contains(w.Lines, l => l.Contains("stage mode-melee", StringComparison.Ordinal));
        NothingOfAMages(w, hands, held);
    }

    /// <summary>He logs in on the ground beside a creature that strikes him, and the rating has picked no hunt yet. One fight answers it, and swings.</summary>
    [RequiresDatsFact]
    public void Struck_on_the_ground_before_his_first_hunt_is_picked_he_swings_back()
    {
        using var dats = DatSet.Open();
        var (w, hands) = AfterHisFirstJourney();
        JourneyContext? context = null;
        FightsForReal(w, dats, () => context!, () => { });
        var arrival = w.Ground.ArrivalDestination().Location.Position;
        w.Trip.Vendor.StandAt(arrival.CellId, arrival.Local);
        StandsAtTheArrival(w);
        var options = Climb;
        options.FirstPick.Arm(w.Trip.Context().Log, () => { });
        context = w.Context();
        var autopilot = new AutopilotScenario(options, w.Factory, context) { MinStintSeconds = 0, MinSaleSeconds = 0 };
        var sent = w.Trip.Vendor.R.H.Net.Sends;
        void Struck() => w.Trip.Vendor.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Drudge Slinker", 4, 0.1, 5, 4, false, 0));
        ThreatBoard.For(w.Trip.View);
        Struck(); // the blow that sends him to his fight

        var again = false;
        w.Run(autopilot, _ => sent.Any(s => s.Kind == FakeSendKind.MeleeAttack), 3000, _ =>
        {
            hands.Pump();
            if (!again && (autopilot.CurrentRun as IStationInner)?.Scenario is FightScenario)
            {
                again = true;
                Struck(); // the next one lands while he takes his stance, before the fight listens itself
            }
        });

        Assert.True(options.FirstPick.Holding);
        Assert.Equal(Creature, Assert.Single(sent, s => s.Kind == FakeSendKind.MeleeAttack).Guid);
        Assert.Single(Started(w), "den-fight");
    }

    private const uint Creature = 0x80001001;

    /// <summary>The job's fight station is the real one, over an open floor.</summary>
    private static void FightsForReal(ApWorld w, DatSet dats, Func<JourneyContext> context, Action before)
    {
        var catalog = JourneyStations.Create(JourneyPlans.Mage, [], null, null, w.Ground, w.Trip.Vendor.State.Policy);
        var script = w.Factory.Script!;
        w.Spells = SpellTableData.Load(dats).Spells; // the station works out a mage's supplies from them, whoever fights
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.DenFight)
            {
                return script(spec);
            }

            before();
            w.Trip.Vendor.R.Api.UseShots(new OpenFloor());
            return catalog.Create(spec).Start(context());
        };
    }

    /// <summary>A creature of the ground stands 2 m from its arrival.</summary>
    private static void StandsAtTheArrival(ApWorld w)
    {
        var arrival = w.Ground.ArrivalDestination().Location.Position;
        var harness = w.Trip.Vendor.R.H.R;
        var basis = ReducerHarness.Create(Creature, ReducerHarness.Stamps(), ReducerHarness.Position(arrival.CellId, arrival.Local.X, arrival.Local.Y + 2, arrival.Local.Z), name: "Drudge Slinker");
        harness.Reducer.OnCreateObject(harness.Context, basis with { Weenie = basis.Weenie with { WeenieClassId = w.Ground.Targets[0].Wcid, ItemType = 0x10, ObjectDescriptionFlags = 0x10 } }, isUpdate: false);
    }

    /// <summary>Bodies on an open floor: nothing stands between two places.</summary>
    private sealed class OpenFloor : IShotCheck
    {
        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => new(ShotAnswer.NotChecked, "not asked");

        public ShotBody? Body(WorldObject o) => new ShotBody(1.8f, 0.4f, 0.4f);

        public BoltSweepResult? SweepPlayer(IGameSessionView session, in CellFrame from, in CellFrame to) => new BoltSweepResult(Lifestone.Data.Physics.World.BoltLine.Clear, to);

        public CellFrame? FloorUnder(IGameSessionView session, in CellFrame at) => at;
    }

    /// <summary>Hands the audit's first look could not fill and a later one did are said once in the chat, as they are at its end.</summary>
    [Fact]
    public void The_start_line_says_what_his_hands_hold_at_its_end()
    {
        var (w, hands) = AfterHisFirstJourney();
        hands.Refuses.UnionWith([HandItem.AcademyDirk.Name, HandItem.RoundShield.Name]);
        bool Empty() => w.Lines.Any(l => l.StartsWith("autopilot audit hands: ", StringComparison.Ordinal) && l.Contains("fix=failed: ", StringComparison.Ordinal));
        string? Said() => w.Lines.FirstOrDefault(l => l.StartsWith("autopilot chat: Autopilot started: ", StringComparison.Ordinal));

        w.Run(w.Autopilot(Climb), _ => Said() is not null, 6000, _ =>
        {
            if (Empty())
            {
                hands.Refuses.Clear();
            }

            hands.Pump();
        });

        Assert.True(Empty());
        Assert.Equal("Academy Dirk + Round Shield", hands.Hands);
        Assert.Contains("'Academy Dirk' and 'Round Shield' in the hands", Said(), StringComparison.Ordinal);
        Assert.DoesNotContain("no weapon in the hands", Said(), StringComparison.Ordinal);
    }

    /// <summary>With an assessment that leaves him no ground he waits at home for the next one, and without any assessment the run ends by name.</summary>
    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "failed:no-eligible-hunt")]
    public void With_no_ground_rated_he_stays_at_home_after_the_bots_round(bool assessed, string? stop)
    {
        var (w, hands) = AfterHisFirstJourney();
        var held = hands.Held;
        var options = Climb;
        var (asked, again) = (false, 0);
        options.FirstPick.Arm(w.Trip.Context().Log, () => asked = true, () => again++);
        var autopilot = w.Autopilot(options);

        w.Run(autopilot, _ => again > 0, 6000, _ =>
        {
            hands.Pump();
            if (asked && assessed && again == 0)
            {
                options.FirstPick.Picked(GroundPickRule.Decide(RatingPlayMode.On, Redoubt, [], true, false) with { Level = 6, Pass = 1, HuntKinds = new Dictionary<string, IReadOnlySet<uint>>() });
            }
        });

        Assert.True(asked);
        Assert.Equal((stop, assessed ? 1 : 0), (autopilot.StopName, again));
        Assert.Equal(["bind", "buff-bot", "buff"], Started(w));
        NothingOfAMages(w, hands, held);
    }

    /// <summary>A hunt ordered while he waits at home for a ground the rating can price: he sets off at once, not at the next assessment.</summary>
    [Fact]
    public void A_hunt_ordered_while_he_waits_at_home_sends_him_off_at_once()
    {
        var (w, hands) = AfterHisFirstJourney();
        var options = Climb;
        var asks = 0;
        options.FirstPick.Arm(w.Trip.Context().Log, () => asks++, () => asks++);
        var autopilot = w.Autopilot(options);
        bool Waits() => w.Lines.Any(l => l.Contains("no safe reachable hunt. Waiting at home", StringComparison.Ordinal));

        w.Run(autopilot, _ => Waits(), 6000, _ =>
        {
            hands.Pump();
            if (asks > 0)
            {
                options.FirstPick.Picked(GroundPickRule.Decide(RatingPlayMode.On, Redoubt, [], true, false) with { Level = 6, Pass = 1, HuntKinds = new Dictionary<string, IReadOnlySet<uint>>() });
            }
        });
        Assert.True(Waits());
        Assert.DoesNotContain("rung-change", Started(w));

        options.Leases.Arm(new HuntLease("h1", Redoubt, new HuntUntil(HuntUntilKind.Kills, 10), DateTimeOffset.UnixEpoch));
        var since = w.Now;
        w.Run(autopilot, _ => Started(w).Contains("rung-change"), 6000, _ => hands.Pump());

        Assert.Equal("rung-change", Started(w)[^1]);
        Assert.InRange(w.Now - since, 0, 1);
        Assert.Null(autopilot.StopName);
    }

    /// <summary>A visit that waits its turn at the bot (<see cref="BuffBotTurn"/>) is no stuck state, however long. A visit that stands there without saying so goes over the state's bound.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_wait_for_his_turn_at_the_bot_is_not_taken_for_a_stuck_state(bool says)
    {
        var (w, hands) = AfterHisFirstJourney();
        var context = w.Context();
        var turn = context.Facts.BuffBotTurn = new BuffBotTurn("cache/x/turn", () => null, () => DateTime.UnixEpoch);
        var script = w.Factory.Script!;
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.BuffBot)
            {
                return script(spec);
            }

            var (began, last) = (double.NaN, double.NaN);
            return new ScriptedRun(spec.Name, _ =>
            {
                var now = w.Trip.View.Clock.Now;
                (began, last) = double.IsNaN(began) ? (now, now) : (began, last);
                if (says)
                {
                    turn.Waited(now, last);
                }

                last = now;
                if (now - began < BuffBotTurn.MostSeconds - 60)
                {
                    return ScenarioStatus.Running;
                }

                LandHisRound(w);
                return ScenarioStatus.Succeeded;
            }, () => "word=sword");
        };
        var autopilot = new AutopilotScenario(Climb, w.Factory, context) { MinStintSeconds = 0, MinSaleSeconds = 0 };
        var told = new List<string>();
        autopilot.Story.Changed += () => told.Add(autopilot.Story.Back(0).Text);

        w.Run(autopilot, _ => w.Factory.Fights.Count > 0 || w.Lines.Any(l => l.StartsWith("watchdog", StringComparison.Ordinal)), 40_000, _ => hands.Pump());

        Assert.Equal(!says, w.Lines.Any(l => l.StartsWith("watchdog", StringComparison.Ordinal)));
        Assert.Equal(says ? 1 : 0, told.Count(t => t == AutopilotPlain.KojiTurnWaits));
        Assert.Equal(says, w.Factory.Fights.Count > 0);
    }

    /// <summary>No step of the walk asked for a caster, the magic mode or a mage's supplies: his hands hold the weapon and the shield, and his pack is what it was.</summary>
    private static void NothingOfAMages(ApWorld w, HandsServer hands, string held)
    {
        Assert.Equal(("Academy Dirk + Round Shield", held), (hands.Hands, hands.Held));
        var sent = w.Trip.Vendor.R.H.Net.Sends;
        Assert.DoesNotContain(sent, s => s.Kind == FakeSendKind.ChangeCombatMode && s.Amount == CombatModes.Magic);
        Assert.DoesNotContain(sent, s => s.Kind is FakeSendKind.CastTargetedSpell or FakeSendKind.CastUntargetedSpell or FakeSendKind.Buy or FakeSendKind.Sell or FakeSendKind.DropItem);
        Assert.Contains("the hands hold 'Academy Dirk' and 'Round Shield': ", w.Lines.Last(l => l.StartsWith("autopilot audit hands: ", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot audit caster: ", StringComparison.Ordinal));
    }

    /// <summary>The stations the job began, in order.</summary>
    private static string[] Started(ApWorld w) =>
        [.. w.Lines.Where(l => l.StartsWith("autopilot ", StringComparison.Ordinal) && l.Contains(": station ", StringComparison.Ordinal) && l.EndsWith(" starts", StringComparison.Ordinal)).Select(l => l.Split(' ')[^2])];

    /// <summary>His starter book is read: no Lifestone Recall in it.</summary>
    private static void ReadHisBook(ApWorld w)
    {
        var book = w.Trip.Vendor.State.Self.Spellbook;
        foreach (var spell in StarterSpells)
        {
            book.Learn(spell);
        }

        book.IsKnown = true;
    }

    private (ApWorld World, HandsServer Hands) AfterHisFirstJourney(bool stocked = true, uint? mana = null)
    {
        var w = new ApWorld(Redoubt, output, held: _ => 0);
        var state = w.Trip.Vendor.State;
        state.Policy = Policies.Swordsman();
        var sheet = SwordsmanSheet.Description(level: 6, experience: 23_500, coins: 10_000);
        w.Trip.Vendor.H.Describe(mana is { } full ? SwordsmanSheet.WithMana(sheet, full) : sheet);
        ReadHisBook(w);
        var hands = new HandsServer(w.Trip.Vendor.R);
        foreach (var item in new[] { HandItem.AcademyDirk, HandItem.RoundShield, SwordsmanSheet.HealingKit, HandItem.AcademyWand, SwordsmanSheet.FociOfArtifice, SwordsmanSheet.LeadScarabs, SwordsmanSheet.PrismaticTapers })
        {
            hands.Give(item);
        }

        if (stocked)
        {
            SwordsmanSheet.Supplies(hands);
        }

        foreach (var piece in SwordsmanSheet.Plate)
        {
            hands.Wear(piece);
        }

        w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.BuffBot => new ScriptedRun(spec.Name, _ => { LandHisRound(w); return ScenarioStatus.Succeeded; }, () => "word=sword"),
            StationKinds.RungChange => new ScriptedRun(spec.Name, _ =>
            {
                var arrival = w.Ground.ArrivalDestination().Location.Position;
                w.Trip.Vendor.StandAt(arrival.CellId, arrival.Local);
                return ScenarioStatus.Succeeded;
            }, () => $"ground={Redoubt} ok=yes fail=none"),
            _ => null,
        };
        return (w, hands);
    }
}
