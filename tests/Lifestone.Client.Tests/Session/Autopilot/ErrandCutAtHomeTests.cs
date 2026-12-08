using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A trophy errand from home that a keeper's fight-back cut on its way out, over the scripted climber of <see cref="TrophyQuestTests"/>. Qwinnie's log
/// (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>, 2026-12-07 18:59:25 to 19:00:17 UTC, and again at 19:57, 20:55 and 22:11): the fight's trip called tusk-guard from=home, the keeper's check before the trip found a Tusker
/// Guard on her, the fight-back owed the trip and left by the urgent recall, and at home the errand was cut ("it is not run again this trip"), so the trip ran without it and the next way home repeated the chain.
/// Now the errand runs from home, where it starts; a death in the fight-back still cuts it.
/// </summary>
public sealed class ErrandCutAtHomeTests(ITestOutputHelper output)
{
    private const uint Guard = 0x80000BD1;
    private const string TuskKey = "tusk-female";

    public enum FightBackEnd
    {
        /// <summary>No lull comes: the fight-back owes the trip and leaves by the urgent recall, which ends at home.</summary>
        UrgentRecall,

        /// <summary>She dies in the fight-back.</summary>
        Death,
    }

    private static void Hostile(ApWorld w)
    {
        var at = w.Trip.View.State.Self.Position!.Value;
        var r = w.Trip.Vendor.H.R;
        var basis = ReducerHarness.Create(Guard, ReducerHarness.Stamps(), ReducerHarness.Position(at.CellId, at.Frame.Origin.X + 6, at.Frame.Origin.Y, at.Frame.Origin.Z), name: "Tusker Guard");
        r.Reducer.OnCreateObject(r.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x10, WeenieClassId = w.Ground.TargetWcids()[0] } }, isUpdate: false);
    }

    private static void Hit(ApWorld w) =>
        w.Trip.Vendor.H.R.Bus.Publish(new CombatEvent(CombatEventKind.DefenseHit, "Tusker Guard", 4, 5, 0.1, false, 4, false, 0, "Tusker Guard grazes your lower arm for 5 points of bludgeoning damage!"));

    private static int Quests(ApWorld w) => w.Factory.Made.Count(s => s.Kind == StationKinds.Quest);

    [Theory]
    [InlineData(FightBackEnd.UrgentRecall, true)]
    [InlineData(FightBackEnd.Death, false)]
    public void A_trophy_errand_from_home_cut_by_a_fight_back_runs_at_home_when_the_fight_back_ends_there_and_a_death_still_cuts_it(FightBackEnd end, bool runs)
    {
        ApWorld? world = null;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: true, spec => TrophyQuestTests.TurnIn(spec, world!), prepare: w =>
            w.Spells = new Dictionary<uint, SpellInfo> { [RecallHome.LifestoneRecallSpell] = WorldActionRig.Spell(RecallHome.LifestoneRecallSpell, SpellType.Boost, SpellFlags.SelfTargeted) with { Name = "Lifestone Recall", BaseMana = 0 } });
        world = w;
        w.Trip.Vendor.State.Self.Spellbook.Learn(RecallHome.LifestoneRecallSpell); // in the book: the turn-in is a trip of its own from home (TrophyQuestTests: at sixteen it is a trip from home)
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;

        w.Run(autopilot, _ => arrows.Any(a => a.To == AutopilotState.Trip && a.Why.Contains($"the trophy {TuskKey} is held and due: the quest station from=home first", StringComparison.Ordinal)), 20000);
        Hostile(w);
        Hit(w); // the keeper's check before the trip finds the guard on her
        w.Run(autopilot, a => a.State == AutopilotState.Fight, 2000);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot keeper: check before:", StringComparison.Ordinal) && l.Contains("a hostile is on her", StringComparison.Ordinal));
        Assert.Equal(1, Quests(w)); // made for the trip state; the peace before it gave way to the fight-back, so it never ran
        var cutAt = w.Factory.Made.Count;

        var next = 0.0;
        if (end == FightBackEnd.Death)
        {
            w.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain by a Tusker Guard!", 0, DeathNoticeSource.VictimNotification));
        }

        w.Run(autopilot, _ => w.Factory.Made.Skip(cutAt).Any(s => s.Kind == StationKinds.Logistics), 20000, _ =>
        {
            if (end == FightBackEnd.UrgentRecall && autopilot.State == AutopilotState.Fight && w.Now >= next)
            {
                next = w.Now + 3; // no lull: a hit every 3 s, as the guards kept on
                Hit(w);
            }
        });

        var after = Kinds(w, cutAt);
        Assert.Contains(end == FightBackEnd.UrgentRecall ? RecallHomeStation.StationName : "death", after);
        if (runs)
        {
            Assert.Contains(w.Lines, l => l.StartsWith("autopilot fight: urgent-trip: ", StringComparison.Ordinal));
            var quest = w.Factory.Made.Skip(cutAt).Single(s => s.Kind == StationKinds.Quest);
            Assert.Equal((TuskKey, JourneyPlans.FromHome), (quest.Arguments[JourneyPlans.QuestArgument], quest.Arguments[JourneyPlans.FromArgument]));
            Assert.True(Array.IndexOf(after, RecallHomeStation.StationName) < Array.IndexOf(after, quest.Name) && Array.IndexOf(after, quest.Name) < Array.IndexOf(after, "logistics"), string.Join(",", after)); // the recall, the errand from home, then the trip the fight stopped for
            Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: the errand {TuskKey} was cut with no recovery spent, and she stands at home, where it starts (from=home): it runs from here", StringComparison.Ordinal));
            Assert.DoesNotContain(w.Lines, l => l.StartsWith($"autopilot quest: the errand {TuskKey} was cut: it is not run again this trip", StringComparison.Ordinal));
            Assert.Equal(1, autopilot.TurnIns);
        }
        else
        {
            Assert.DoesNotContain(w.Factory.Made.Skip(cutAt), s => s.Kind == StationKinds.Quest); // the trip the fight stopped for runs without it
            Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: the errand {TuskKey} was cut: it is not run again this trip (a death dropped its station", StringComparison.Ordinal));
            Assert.DoesNotContain(w.Lines, l => l.Contains("it runs from here", StringComparison.Ordinal));
            Assert.Equal(0, autopilot.TurnIns);
        }
    }
}
