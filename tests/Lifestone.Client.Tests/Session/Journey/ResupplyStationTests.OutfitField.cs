using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Quartermaster;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The outfit's re-check in the field (<see cref="OutfitFieldCheck"/>; docs/session.md section 65, "The re-check in the field") over the scripted floor home: a necklace she looted marks the outfit due, the wear pick alone runs the
/// outfit search, its plan names the necklace, and she wears it, with check, act, check. The search's terms are the stand-in sheet and melee ground of <see cref="OutfitSearchTests"/> (no number of them a game fact), since the rig
/// has no dats for the rating desk; the spell id is the cantrip extract's (<see cref="OutfitSearchTests.MajorWar"/>).
/// </summary>
public sealed partial class ResupplyStationTests
{
    [Fact]
    public void Qwinnies_sprint_enables_field_search_without_overriding_an_explicit_off()
    {
        Assert.Equal(GearJudgeMode.On, AutopilotSettingsFile.Sprint().OutfitField);
        Assert.Contains("outfit_field = on", AutopilotSettingsFile.SprintText(), StringComparison.Ordinal);
        Assert.Equal(GearJudgeMode.Off, AutopilotSettingsFile.Parse("[Settings]\noutfit_field = off\n").Settings.OutfitField);
    }

    [RequiresDatsFact]
    public async Task Field_salvage_can_use_the_finished_search_in_combat_only_with_complete_future_profiles()
    {
        using var data = new DatSetFixture();
        using var worker = new ThinkingThread(NullLogSink.Instance, "test-field-keep");
        var (f, spells, _) = GearBuffHome();
        var session = new LogisticsStationTests.TripView(f.Home.Vendor.R);
        var state = session.State;
        var desk = OutfitScoreDesk.For(state);
        desk.Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, keep: GearJudgeMode.On, field: GearJudgeMode.On);
        desk.Rating = new RatingDesk(data.Dats, null, string.Empty, NullLogSink.Instance, worker.Run, TimeProvider.System);
        var next = Client.Session.Grounds.GroundCatalog.Get("tusker-barracks");
        desk.NextGrounds = _ => [next];
        var missing = true;
        desk.SearchTermsFrom = g => g == next && missing ? null : new OutfitTerms(GearJudgeMode.On, g.Key, OutfitSearchTests.SheetOf, OutfitSearchTests.Melee);
        var memory = GearKeepMemory.For(state);
        memory.Jobs = static () => [];
        foreach (var worn in state.Self.Inventory.Equipped)
        {
            Appraise(f.Home, worn.Guid, new() { [28] = 50, [107] = 1000, [108] = 1000 });
        }

        f.Home.Own("Ust", SalvageMaterials.UstWcid, SalvageRules.TinkeringToolType, 1);
        var necklace = f.Home.OwnPiece("Plain Necklace", 2367, 0x8000, 0, material: 34);
        var better = f.Home.OwnPiece("War Necklace", 2367, 0x8000, 0, material: 34);
        Appraise(f.Home, necklace);
        var appraisal = Mage.KeepAsideRuleTests.Answer(better, null, OutfitSearchTests.MajorWar);
        state.Appraisals.Add(appraisal with { IntProperties = appraisal.IntProperties.Add(107, 1000).Add(108, 1000) }, 0);
        SalvageGoals.For(state).State(SalvageMode.On, new Dictionary<uint, SalvageWant> { [34] = new(1, 5) });
        OutfitField.For(state).Mark(necklace, "Plain Necklace");
        var sent = f.Home.Vendor.H.Net.Sends.Count;
        async Task<OutfitFieldCheck> Review(IGameSessionView view)
        {
            var check = new OutfitFieldCheck(f.Home.Start(new ResupplyOptions(Wear: true), spells, character: MageTemplate.ClimberName),
                f.Home.Ground.Name, f.Home.Vendor.H.Log, (_, _) => "under attack");
            Assert.True(check.Prepare(view));
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (!check.Ready)
            {
                await Task.Delay(5, limit.Token);
            }

            return check;
        }

        Assert.True((await Review(session)).TryReviewSalvage(out var incomplete));
        Assert.Null(incomplete);
        missing = false;
        Assert.True((await Review(f.Home.Stations.View)).TryReviewSalvage(out var noTable));
        Assert.Null(noTable);
        var complete = await Review(session);
        Assert.True(complete.TryReviewSalvage(out var released));
        Assert.Empty(SalvageRun.Candidates(state, f.Home.Ground));
        Assert.Equal([necklace], SalvageRun.Candidates(state, f.Home.Ground, null, released));
        Assert.Null(memory.Plan);
        Assert.Empty(memory.Weighed);
        Assert.Equal(sent, f.Home.Vendor.H.Net.Sends.Count);
        f.Home.Vendor.R.PrivateInt(PlayerQualities.LevelProperty, 11);
        Assert.False(complete.TryReviewSalvage(out var stale));
        Assert.Null(stale);
    }

    [RequiresDatsFact]
    public async Task Field_search_runs_on_the_gear_worker_before_the_quiet_moment_and_rejects_a_stale_result()
    {
        using var data = new DatSetFixture();
        using var worker = new ThinkingThread(NullLogSink.Instance, "test-field-gear");
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var f = new FloorHome(gauntlets: false);
        var state = f.Home.Vendor.State;
        var session = f.Home.Stations.View;
        var desk = OutfitScoreDesk.For(state);
        desk.Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, field: GearJudgeMode.On);
        desk.SearchTermsFrom = g => new OutfitTerms(GearJudgeMode.On, g.Key, OutfitSearchTests.SheetOf, OutfitSearchTests.Melee);
        var searches = 0;
        Exception? fault = null;
        desk.Rating = new RatingDesk(data.Dats, null, string.Empty, NullLogSink.Instance, async (name, work) =>
        {
            searches++;
            await release.Task;
            try
            {
                await worker.Run(name, work);
            }
            catch (Exception e)
            {
                fault = e;
                throw;
            }
        }, TimeProvider.System);
        f.Home.Vendor.R.Raw(AceM3Writers.PublicUpdatePropertyInt(200, f.Robe, 4, 0x17F00));
        Appraise(f.Home, f.Robe, new() { [28] = 50, [107] = 1000, [108] = 1000 });
        Appraise(f.Home, f.Training); // The synthetic sheet reads every worn piece, including the wand.
        var necklace = f.Home.OwnPiece("Gold Necklace", 2367, 0x8000, 0);
        var appraisal = Mage.KeepAsideRuleTests.Answer(necklace, null, OutfitSearchTests.MajorWar);
        state.Appraisals.Add(appraisal with { IntProperties = appraisal.IntProperties.Add(107, 1000).Add(108, 1000) }, 0);
        OutfitField.For(state).Mark(necklace, "Gold Necklace");
        var spells = new Dictionary<uint, SpellInfo> { [OutfitSearchTests.MajorWar] = WorldActionRig.Spell(OutfitSearchTests.MajorWar, SpellType.Enchantment) with { Name = "Major War Magic Aptitude" } };
        var fighting = true;
        OutfitFieldCheck Check() => new(f.Home.Start(new ResupplyOptions(Wear: true), spells, character: MageTemplate.ClimberName),
            f.Home.Ground.Name, f.Home.Vendor.H.Log, (_, _) => fighting ? "under attack" : null);
        var first = Check();
        var sent = f.Home.Vendor.H.Net.Sends.Count;
        Assert.True(first.Prepare(session));
        Assert.False(first.Ready);
        Assert.False(worker.HoldsDecisions);
        Assert.Equal(sent, f.Home.Vendor.H.Net.Sends.Count);
        f.Home.Vendor.R.PrivateInt(PlayerQualities.LevelProperty, 11);
        release.SetResult();
        await Ready(first);
        Assert.Null(fault);
        Assert.False(first.Current);
        var fresh = Check();
        Assert.True(fresh.Prepare(session));
        await Ready(fresh);
        Assert.Null(fault);
        Assert.True(fresh.Current);
        Assert.Equal(sent, f.Home.Vendor.H.Net.Sends.Count);
        Assert.NotEqual(InventoryPlaceKind.Equipped, f.Inventory.Find(necklace).Kind);
        fighting = false;
        var status = f.Home.Stations.Run(fresh, 600, pump: f.Pump);
        Assert.True(status == ScenarioStatus.Succeeded, string.Join("\n", f.Home.Lines));
        Assert.Equal(2, searches); // the equip phase never launches a third search
        Assert.True(f.Inventory.Find(necklace).Kind == InventoryPlaceKind.Equipped, string.Join("\n", f.Home.Lines));
        Assert.Empty(OutfitField.For(state).Due);

        static async Task Ready(OutfitFieldCheck check)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (!check.Ready)
            {
                await Task.Delay(5, limit.Token);
            }
        }
    }

    [Fact]
    public void In_the_field_the_wear_pick_alone_wears_a_looted_necklace_the_outfit_search_names()
    {
        var f = new FloorHome();
        var state = f.Home.Vendor.State;
        var desk = OutfitScoreDesk.For(state);
        desk.Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, field: GearJudgeMode.On);
        desk.SearchTermsFrom = g => new OutfitTerms(GearJudgeMode.On, g.Key, OutfitSearchTests.SheetOf, OutfitSearchTests.Melee);
        f.Ints[f.Robe] = new() { [28] = 50, [107] = 1_000, [108] = 1_000 };
        f.Home.Vendor.R.Raw(AceM3Writers.PublicUpdatePropertyInt(200, f.Robe, 4, 0x17F00)); // the robe's ClothingPriority, as ACE sends it (the sprint's log: 0x17F00)
        var necklace = f.Home.OwnPiece("Gold Necklace", 2367, 0x8000, 0);
        f.Spells[necklace] = [OutfitSearchTests.MajorWar];
        f.Ints[necklace] = new() { [107] = 1_000, [108] = 1_000 };
        OutfitField.For(state).Mark(necklace, "Gold Necklace"); // the loot step's mark (FightScenario.NoteFieldFinds)
        var spells = new Dictionary<uint, SpellInfo> { [OutfitSearchTests.MajorWar] = WorldActionRig.Spell(OutfitSearchTests.MajorWar, SpellType.Enchantment) with { Name = "Major War Magic Aptitude" } };
        var check = new OutfitFieldCheck(f.Home.Start(new ResupplyOptions(Wear: true), spells, character: MageTemplate.ClimberName), f.Home.Ground.Name, f.Home.Vendor.H.Log, (_, _) => null);

        var status = f.Home.Stations.Run(check, 600, pump: f.Pump);

        var all = string.Join("\n", f.Home.Lines.Where(l => l.Contains("outfit", StringComparison.Ordinal) || l.Contains("equip pass", StringComparison.Ordinal)));
        Assert.True(status == ScenarioStatus.Succeeded, all);
        Assert.Equal(OutfitFieldOutcome.Ran, check.Outcome);
        Assert.Equal(InventoryPlaceKind.Equipped, f.Inventory.Find(necklace).Kind);
        Assert.True(f.Home.Logged($"outfit field: check before: 'Gold Necklace' 0x{necklace:X8} looted; she wears "), all);
        Assert.True(f.Home.Logged("1 of the 1 looted piece(s) named"), all); // the plan named it, and the single-piece pass wore it by that name
        Assert.True(f.Home.Logged($"1 of them now worn ('Gold Necklace' 0x{necklace:X8})"), all);
        Assert.True(f.Home.Logged("resupply: wear only: done: equip pass: "), all); // the wear pick alone: no vendor, no buy, no sale
        Assert.Empty(OutfitField.For(state).Due); // at most one re-check a mark
        Assert.Contains(AutopilotPlain.FoundPieceWorn("Gold Necklace", f.Home.Ground.Name), ArmourSetMemory.For(state).TakeSaid());
    }
}
