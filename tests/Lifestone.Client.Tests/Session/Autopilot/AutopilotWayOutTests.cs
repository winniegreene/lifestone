using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 7 BE: the way out over the scripted ACE of <see cref="AutopilotRig"/>, the way <see cref="AutopilotRetreatTests"/> proves the retreat: at the line with an attacker on her the ladder's fight stops by the retreat's reason, goes home by the
/// retreat's way (the recall, no keeper's pass first), the keeper at home, the known state, the fight again; it is counted in <c>retreats=</c> and named apart; a second and a third from one ground in one cycle end nothing; and the cases that change
/// nothing: not in the book, no attacker, not the ladder's job. The check before the recall and a recall that fails are named.
/// </summary>
public sealed class AutopilotWayOutTests(ITestOutputHelper output)
{
    private const string Attacker = "Tusker Guard";
    private const string Outskirts = "holtburg-outskirts";
    private const uint HealthCurrent = 2;
    private const uint ManaCurrent = 6;

    private sealed class Hurt(ApWorld w)
    {
        private byte _sequence;

        public void Mana(uint points) => w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(++_sequence, ManaCurrent, points));

        public void Health(uint points) => w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(++_sequence, HealthCurrent, points));

        public void Hit() => w.Trip.Vendor.R.Server((p, seq) => AceM3Writers.DefenderNotification(p, seq, Attacker, 4, 0.1, 1, 4, false, 0));
    }

    /// <summary>The climber on the outskirts at level 5: vitals read (each maximum 100), the recall at 50 mana and Drain Health Other I at 10 in the table.</summary>
    private ApWorld Climber(out Hurt hurt, bool knowsRecall = true, string ground = Outskirts, bool atHome = false)
    {
        var w = new ApWorld(ground, output, atHome: atHome)
        {
            Spells = new Dictionary<uint, SpellInfo>
            {
                [RecallHome.LifestoneRecallSpell] = WorldActionRig.Spell(RecallHome.LifestoneRecallSpell, SpellType.Boost, SpellFlags.SelfTargeted) with { Name = "Lifestone Recall", BaseMana = 50 },
                [FightScenario.EmergencySpellId] = WorldActionRig.Spell(FightScenario.EmergencySpellId, SpellType.Boost, SpellFlags.SelfTargeted) with { Name = "Drain Health Other I", BaseMana = 10 },
            },
        };
        var r = w.Trip.Vendor.H.R;
        r.Reducer.OnPlayerDescription(
            r.Context,
            new GameEventHeader(WorldActionRig.Player, 90, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Inventory = [.. w.Trip.View.State.Self.Inventory.Pack.Select(e => new ContentDesc(e.Guid, e.ContainerType))], Vitals = [new VitalDesc(1, 100, 0, 0, 100), new VitalDesc(3, 100, 0, 0, 100), new VitalDesc(5, 100, 0, 0, 100)] });
        w.Level(5); // after the description, which replaces the qualities
        var book = w.Trip.Vendor.State.Self.Spellbook;
        book.IsKnown = true;
        foreach (var spell in ScrivenerCatalog.Default.Spells.Where(l => l.SpellId != RecallHome.LifestoneRecallSpell))
        {
            book.Learn(spell.SpellId);
        }

        if (knowsRecall)
        {
            book.Learn(RecallHome.LifestoneRecallSpell);
        }

        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "sold=3 bought=2") : null;
        hurt = new Hurt(w);
        return w;
    }

    /// <summary>The scripted fight, with something that happens as the stop is asked (a cast that was already on its way).</summary>
    private sealed class LastCast(ScriptedFight inner, Action atStop) : IStationRun, IStoppableFight
    {
        public string Name => inner.Name;

        public string Stage => inner.Stage;

        public string? Failure => inner.Failure;

        public double? WhereMaxMetres => inner.WhereMaxMetres;

        public long Unmatched => inner.Unmatched;

        public bool Ok => inner.Ok;

        public int Kills => inner.Kills;

        public FightStopReason? StopReason => inner.StopReason;

        public void RequestStop(FightStopReason reason)
        {
            atStop();
            inner.RequestStop(reason);
        }

        public ScenarioStatus Step(IGameSessionView session, double now) => inner.Step(session, now);

        public string VerdictFields() => inner.VerdictFields();
    }

    private static AutopilotOptions Ladder => new() { Job = AutopilotJob.LevelUp, Minutes = 60, LadderQuests = false }; // M6 sprint (m6-errand-first-check): no quest station in this rig, and the run's first check now asks the catalog's ladder errands

    private static bool ForMana(AutopilotTransition a) => a.To == AutopilotState.Travel && a.Why.StartsWith("retreat: mana-line at mana ", StringComparison.Ordinal);

    /// <summary>The attacks and the mana while she fights: a hit every 3 s, the mana at <paramref name="mana"/>; at home the bars come back.</summary>
    private static Action<AutopilotScenario> Beat(ApWorld w, Hurt hurt, uint mana, Func<bool>? on = null)
    {
        var next = 0.0;
        return a =>
        {
            if (a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1, StopReason: null } && on?.Invoke() != false && w.Now >= next)
            {
                next = w.Now + 3;
                hurt.Mana(mana);
                hurt.Hit();
            }
            else if (a.State is AutopilotState.Upkeep or AutopilotState.KnownState)
            {
                hurt.Mana(100);
            }
        };
    }

    /// <summary>
    /// The owner's ruling of 2026-11-24 (docs/autopilot-rules.md, "The way out"): no mana reserve. With an attacker on her and her mana held at 60 (the old line of Lifestone Recall 50 and Drain Health Other I 10) she fights on: no
    /// retreat is for mana, the fight is armed with no line, and the way out's words say so once.
    /// </summary>
    [Fact]
    public void At_the_old_line_with_an_attacker_on_her_she_fights_on_and_no_retreat_is_for_mana()
    {
        var w = Climber(out var hurt);
        var autopilot = w.Autopilot(Ladder);
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        var beat = Beat(w, hurt, 60);

        w.Run(autopilot, a => a.CurrentRun is IStoppableFight { Kills: >= 5 }, 8000, beat);

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Equal(0, autopilot.Retreats);
        Assert.DoesNotContain(arrows, ForMana);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("retreat: mana:", StringComparison.Ordinal));
        Assert.Single(w.Lines, l => l.StartsWith("way out: no mana reserve (", StringComparison.Ordinal) && l.Contains("she spends her mana freely; Lifestone Recall needs 50; the potion rule", StringComparison.Ordinal));
    }

    /// <summary>
    /// The way out's start buy (the owner's ruling of 2026-11-24, docs/autopilot-rules.md, "The way out has no mana reserve"): on the level up job, at home before her first hunt, under the potion rule (level 5) with no Mana Potion
    /// held, the file's count is bought in Holtburg by an errand. <paramref name="bought"/>: its station brings the potion (the check after says so), else it fails (a warning by name, and the climb goes on).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void At_home_before_her_first_hunt_with_no_mana_potion_she_buys_one_and_a_failed_buy_is_named_and_the_climb_goes_on(bool bought)
    {
        var w = Climber(out _, atHome: true);
        var potion = Lifestone.Client.Session.Fighter.FighterKit.ManaPotionWcid;
        var made = 0;
        w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.Logistics => new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "sold=0 bought=0"),
            StationKinds.Quest when spec.Arguments[JourneyPlans.QuestArgument].StartsWith("order." + AutopilotScenario.WayOutPotionOrderId, StringComparison.Ordinal) => new ScriptedRun(spec.Name, _ =>
            {
                made++;
                if (bought)
                {
                    w.Trip.Own("Mana Potion", potion, VendorRig.MiscType, 170, (ushort)AutopilotSettings.DefaultPotionsToCarry); // Value 170 (SELECT value FROM weenie_properties_int WHERE object_Id = 379 AND type = 19)
                }

                return bought ? ScenarioStatus.Succeeded : ScenarioStatus.Failed;
            }, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from=home steps={(bought ? "2/2" : "1/2")} done={(bought ? "yes" : "no")} xp=+0 reward_line=0 timer=none ok={(bought ? "yes" : "no")} fail={(bought ? "none" : "buy:purse-short")}") { Failure = bought ? null : "buy:purse-short" },
            _ => null,
        };
        w.Trip.Vendor.State.Self.Qualities.Ints[Lifestone.Client.Session.Contracts.PlayerQualities.CoinValueProperty] = 10_000; // a fresh character's purse: the buy's own check before reads it
        var autopilot = w.Autopilot(Ladder);
        var held = true;
        w.Run(autopilot, a => a.State == AutopilotState.Fight || a.StopName is not null, 20000, _ =>
        {
            var state = w.Trip.Vendor.State;
            held = state.Self.Inventory.Pack.Any(e => state.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == potion);
            if (made == 0 && held)
            {
                w.SetHeld(potion, 0); // none held before the buy (the rig's stock lines are its own)
            }
        });

        var trace = string.Join(" | ", w.Lines.Where(l => l.Contains("start buy", StringComparison.Ordinal) || l.Contains("autopilot order", StringComparison.Ordinal) || l.StartsWith("autopilot state", StringComparison.Ordinal)).Take(16));
        Assert.True(w.Lines.Any(l => l.StartsWith("way out: the start buy: check before: the level up job, the potion rule", StringComparison.Ordinal) && l.Contains($"buy 379 {AutopilotSettings.DefaultPotionsToCarry}", StringComparison.Ordinal)), trace);
        Assert.True(made == 1, trace);
        Assert.Null(autopilot.StopName); // a failed buy never stops the climb
        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.True(bought
            ? w.Lines.Any(l => l.StartsWith($"way out: the start buy: check after: {AutopilotSettings.DefaultPotionsToCarry} Mana Potion(s) held", StringComparison.Ordinal))
            : w.Lines.Any(l => l.StartsWith("way out: the start buy: check after: it did not bring the Mana Potion", StringComparison.Ordinal) && l.Contains("(way-out-no-potion)", StringComparison.Ordinal)), trace);
    }

    [Fact]
    public void A_ground_change_with_potions_left_does_not_send_her_back_for_a_second_start_buy()
    {
        var w = Climber(out _, atHome: true);
        var state = w.Trip.Vendor.State;
        state.Self.Qualities.Ints[PlayerQualities.CoinValueProperty] = 48_982;
        var carry = new AutopilotHandOver(state.Self.Guid, "holtburg-redoubt", "rung-moved:lodge", w.Now) { StartPotionsChecked = true };
        var run = new AutopilotScenario(Ladder, w.Factory, w.Context(), handOver: carry);
        w.SetHeld(FighterKit.ManaPotionWcid, 17);
        w.Run(run, a => a.State == AutopilotState.Fight || a.StopName is not null, 20000);
        Assert.Contains(w.Lines, l => l.Contains("first hunt's potion check already ran", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("buy 379 20", StringComparison.Ordinal));
        Assert.True(run.HandOver.StartPotionsChecked);
    }

    /// <summary>The start buy with a purse that pays none of the Mana Potions: nothing is ordered, and the line names the purse, the price and the way-out-no-potion supply call.</summary>
    [Fact]
    public void A_purse_that_pays_no_mana_potion_orders_nothing_and_says_so_by_name()
    {
        var w = Climber(out _, atHome: true);
        var made = 0;
        w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.Logistics => new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "sold=0 bought=0"),
            StationKinds.Quest when spec.Arguments[JourneyPlans.QuestArgument].StartsWith("order." + AutopilotScenario.WayOutPotionOrderId, StringComparison.Ordinal) => new ScriptedRun(spec.Name, _ =>
            {
                made++;
                return ScenarioStatus.Failed;
            }, () => "ok=no"),
            _ => null,
        };
        w.Trip.Vendor.State.Self.Qualities.Ints[Lifestone.Client.Session.Contracts.PlayerQualities.CoinValueProperty] = 9;
        var autopilot = w.Autopilot(Ladder);
        var potion = Lifestone.Client.Session.Fighter.FighterKit.ManaPotionWcid;
        w.Run(autopilot, a => a.State == AutopilotState.Fight || a.StopName is not null, 20000, _ =>
        {
            var state = w.Trip.Vendor.State;
            if (state.Self.Inventory.Pack.Any(e => state.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == potion))
            {
                w.SetHeld(potion, 0); // none held: the rig's stock lines are its own
            }
        });
        var trace = string.Join(" | ", w.Lines.Where(l => l.Contains("start buy", StringComparison.Ordinal)).Take(8));
        Assert.Equal(0, made);
        Assert.True(w.Lines.Any(l => l.StartsWith("way out: the start buy: check before: 9 pyreals pay no Mana Potion at ", StringComparison.Ordinal) && l.Contains("(way-out-no-potion)", StringComparison.Ordinal)), trace);
    }

    [Fact]
    public void Without_lifestone_recall_in_the_book_she_stands_as_before_and_it_is_said_once()
    {
        var w = Climber(out var hurt, knowsRecall: false);
        var autopilot = w.Autopilot(Ladder);
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        var beat = Beat(w, hurt, 55);

        w.Run(autopilot, a => a.CurrentRun is IStoppableFight { Kills: >= 5 }, 8000, beat);

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Equal(0, autopilot.Retreats);
        Assert.DoesNotContain(arrows, ForMana);
        Assert.Single(w.Lines, l => l.StartsWith("way out: off: Lifestone Recall: not in the book", StringComparison.Ordinal));
    }

    [Fact]
    public void With_no_attacker_the_mana_at_the_line_changes_nothing()
    {
        var w = Climber(out var hurt);
        var autopilot = w.Autopilot(Ladder);
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;

        w.Run(
            autopilot,
            a => a.CurrentRun is IStoppableFight { Kills: >= 5 },
            8000,
            a =>
            {
                if (a.State == AutopilotState.Fight)
                {
                    hurt.Mana(55);
                }
            });

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Equal(0, autopilot.Retreats);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("retreat: mana:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_run_that_is_not_the_ladders_keeps_its_order()
    {
        var w = Climber(out var hurt, ground: Temple);
        var autopilot = w.Autopilot(new AutopilotOptions());
        var beat = Beat(w, hurt, 55);

        w.Run(autopilot, a => a.CurrentRun is IStoppableFight { Kills: >= 5 }, 8000, beat);

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Equal(0, autopilot.Retreats);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("way out: ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The m6r7 run's first death (cache/m6/sprint/run-fresh-m6r7/one-window.log, 15:01:29 UTC): the retreat at the 20% line ended the fight with mana 8 and no potion; the recall station's need mana did not hold, the recovery
    /// settled 5 s and she died standing. Under the line and losing, with her mana under the recall's 50 and nothing to pay it with, the fight goes on and the line says why.
    /// </summary>
    [Fact]
    public void A_retreat_whose_recall_her_mana_cannot_pay_fights_on_and_says_so_instead_of_ending_the_fight_to_stand()
    {
        var w = Climber(out var hurt, ground: AutopilotRig.Temple); // the Temple's way home is the recall (no walking route)
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        static bool Retreat(AutopilotTransition a) => a.To == AutopilotState.Travel && a.Why.StartsWith("retreat: ", StringComparison.Ordinal);
        var since = double.NaN;
        var waiting = false;
        var framesHeld = 0;
        w.Run(
            autopilot,
            a => arrows.Any(Retreat) || (!double.IsNaN(since) && w.Now - since > 20),
            8000,
            a =>
            {
                if (a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 2 })
                {
                    if (waiting)
                    {
                        Assert.False(a.SeatReady);
                        Assert.False(a.SafePointNow);
                        framesHeld++;
                    }
                    else if (w.Lines.Any(l => l.Contains("retreat: the way out cannot be made now", StringComparison.Ordinal)))
                    {
                        a.AskSeat();
                        waiting = true;
                    }

                    since = double.IsNaN(since) ? w.Now : since;
                    hurt.Mana(5); // under the recall's 50; no Mana Potion in the pack
                    hurt.Health(40); // under the Temple's derived 50% line (AutopilotRetreatTests)
                    w.Trip.Vendor.R.Server((p, seq) => AceM3Writers.DefenderNotification(p, seq, Attacker, 4, 0.1, 6, 4, false, 0)); // losing: the incoming beats any heal
                }
            });

        Assert.False(double.IsNaN(since), "the fight reached its second kill");
        Assert.True(framesHeld > 0, "the queued task change waited behind the retreat");
        Assert.False(arrows.Any(Retreat), "no retreat ended the fight: " + string.Join(" | ", arrows.Select(a => a.Why)));
        Assert.Contains(w.Lines, l => l.Contains("retreat: the way out cannot be made now: Lifestone Recall is not paid for (mana 5 under 50: the station's share)", StringComparison.Ordinal) && l.Contains("she fights on, doing what she can", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("precondition:mana", StringComparison.Ordinal));
        Assert.Equal(AutopilotState.Fight, autopilot.State);
    }

    /// <summary>
    /// Dora's death in Tusker Lodge (lifestone.log 2026-12-09 16:31:21.597 to 16:31:35.046 UTC): the fight's race was lost four times with her mana 0 to 3, no Mana Potion and Lifestone Recall in her book, and each time the
    /// fight's order stood because the recall was not paid; no press was sent and she died standing. The owner's ruling of 2026-12-09 (docs/autopilot-rules.md, "The way out"): she leaves and presses Lifestone Recall again.
    /// Here, on a ground whose line is not 0, her health stays over the line, so only the lost race can end the fight; the scripted server refuses each press for mana (0x0401, <c>Player_Magic.cs</c>).
    /// </summary>
    [Fact]
    public void A_lost_race_with_no_mana_and_no_potion_leaves_the_fight_and_presses_Lifestone_Recall_within_a_second()
    {
        const double Bound = 30; // sim seconds after her second kill; every wait here is this one bound
        var w = Climber(out var hurt, ground: "holtburg-redoubt"); // the outskirts rung's dungeon: its way home is the recall
        w.Factory.RecallNeeds = new RecallHomeStation().Needs;
        var r = w.Trip.Vendor.H.R;
        r.Reducer.OnPrivateUpdate(r.Context, new PrivateUpdateMsg(PrivateUpdateKind.Skill, 200, MageTemplate.LifeMagic, 0, default, default, new SkillDesc(MageTemplate.LifeMagic, 21, 1, 2u, 0, 0u, 0, 0))); // the guard reads her heals by it
        var autopilot = w.Autopilot(Ladder);
        var raw = w.Trip.Vendor.R;
        var (since, lostAt, firstPressAt, next, health, answered, seen, stance) = (double.NaN, double.NaN, double.NaN, 0.0, 100u, 0, 0, (byte)0);
        w.Run(
            autopilot,
            a => !double.IsNaN(firstPressAt) || (!double.IsNaN(since) && w.Now - since > Bound),
            8000,
            a =>
            {
                var lines = w.Lines.ToList();
                if (double.IsNaN(lostAt) && lines.Skip(seen).Any(l => l.Contains("lost: her health ", StringComparison.Ordinal))) // the race read lost (LosingRace.Words), in the old line and the new
                {
                    lostAt = w.Now;
                }

                seen = lines.Count;
                if (a.RecallPressesSent != answered)
                {
                    answered = a.RecallPressesSent;
                    firstPressAt = double.IsNaN(firstPressAt) ? w.Now : firstPressAt;
                    raw.Server((p, seq) => AceWireWriters.UseDone(p, seq, 0x0401)); // ACE's YouDontHaveEnoughManaToCast: nothing is taken
                }

                if (a.State == AutopilotState.Travel && w.Trip.Vendor.State.Self.Qualities.CombatMode != CombatModes.Magic)
                {
                    raw.Raw(AceWireWriters.PrivateUpdatePropertyInt(++stance, CombatModes.Property, CombatModes.Magic)); // the scripted world holds no wand to switch with: she stands in the magic stance the fight left her in
                }

                if (a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 2 } && w.Now >= next)
                {
                    if (double.IsNaN(since) && w.Trip.Vendor.State.Self.Inventory.Pack.Any(e => w.Trip.Vendor.State.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == FighterKit.ManaPotionWcid))
                    {
                        w.SetHeld(FighterKit.ManaPotionWcid, 0); // none held: the start's own buy is not this test's subject
                    }

                    since = double.IsNaN(since) ? w.Now : since;
                    next = w.Now + 0.25;
                    health = Math.Max(health - 1, 70); // falling 4 a second, over the ground's line
                    hurt.Mana(0);
                    hurt.Health(health);
                    raw.Server((p, seq) => AceM3Writers.DefenderNotification(p, seq, Attacker, 4, 0.1, 30, 4, false, 0)); // 120 a second coming in: no heal of hers keeps up
                }
            });

        Assert.False(double.IsNaN(since), "the fight reached its second kill");
        Assert.False(ManaDrinks.FindForRecall(w.Trip.Vendor.State, [], out _, out _, out _), "no mana drink is held");
        Assert.False(double.IsNaN(lostAt), "the race was read lost");
        Assert.False(double.IsNaN(firstPressAt), "Lifestone Recall was pressed: " + string.Join(" | ", w.Lines.Where(l => l.StartsWith("retreat", StringComparison.Ordinal) || l.StartsWith("way out", StringComparison.Ordinal)).TakeLast(6)));
        Assert.InRange(firstPressAt - lostAt, 0, 1);
        Assert.Contains(w.Lines, l => l.Contains("she leaves the fight now and presses Lifestone Recall again until a cast starts, or she dies", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("the fight's own order stands", StringComparison.Ordinal));
    }
}
