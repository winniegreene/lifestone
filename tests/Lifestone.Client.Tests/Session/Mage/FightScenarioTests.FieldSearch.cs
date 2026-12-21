using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Client.Tests.Session.Quartermaster;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Mage;

public sealed partial class FightScenarioTests
{
    [RequiresDatsFact]
    public void A_slow_outfit_search_leaves_the_next_kill_to_the_mage()
    {
        using var data = new DatSetFixture();
        var r = new Rig();
        var state = r.View.State;
        var desk = OutfitScoreDesk.For(state);
        desk.Arm(GearJudgeMode.On, NullLogSink.Instance, () => r.Now, search: GearJudgeMode.On, field: GearJudgeMode.On);
        desk.SearchTermsFrom = g => new OutfitTerms(GearJudgeMode.On, g.Key, OutfitSearchTests.SheetOf, OutfitSearchTests.Melee);
        var searching = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        desk.Rating = new RatingDesk(data.Dats, null, string.Empty, NullLogSink.Instance, (_, _) =>
        {
            calls++;
            return searching.Task;
        }, TimeProvider.System);
        const uint piece = 0x80009112;
        new VendorRig(r.R, 100).Own(piece, "Gold Necklace", 0x8, 100);
        state.Appraisals.Add(KeepAsideRuleTests.Answer(piece, null, OutfitSearchTests.MajorWar), 0);
        OutfitField.For(state).Mark(piece, "Gold Necklace");
        var journey = new JourneyContext { Account = "test", Character = "Qwinnie", Log = r.R.H.Log, Spells = r.Table, Travel = new J3aTravel() };
        var fight = new FightScenario(r.Kit, r.Table, r.Buff, r.Fight, new FakeWalk(), r.R.H.Log, endSession: false, stages: FightStages.Mode)
        {
            FieldWear = quiet => OutfitFieldCheck.Start(journey, quiet),
        };
        var target = r.Add(SlaveA, TuskerSlave, Den, 23, hitsToKill: 3);
        try
        {
            for (var i = 0; i < 300 && !target.Dead; i++)
            {
                r.Frame(fight);
            }

            Assert.Equal(1, calls);
            Assert.True(target.Dead);
            Assert.Contains(SlaveA, r.CastTargets);
            Assert.Single(OutfitField.For(state).Due);
            Assert.Equal(0, LinesWith(r, "outfit field: check before:"));
        }
        finally
        {
            searching.TrySetCanceled();
        }
    }
}
