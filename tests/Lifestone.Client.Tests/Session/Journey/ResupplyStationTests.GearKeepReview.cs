using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The wear pick's review asks the gear keep while it acts (docs/rating.md section 14, "The sale"): at one town visit, of three caps the wear pick keeps for review (a Minor Focus her Arcane Lore 275 cannot light under the
/// cap's ItemDifficulty 300, which she would wear at that lore), the one the keep does not hold stays in the main pack and is sold, the one it holds is kept, and the one it never judged is kept for the next visit's review as
/// before.
/// </summary>
public sealed partial class ResupplyStationTests
{
    [Fact]
    public void While_the_gear_keep_acts_the_wear_pick_keeps_for_review_only_a_piece_the_keep_never_judged() => WithPackMemory(() =>
    {
        var f = new FloorHome(level: 9, description: new PlayerDescriptionMsg
        {
            Attributes =
            [
                new AttributeDesc(MageTemplate.Strength, 0, 100, 0), new AttributeDesc(MageTemplate.Endurance, 0, 100, 0), new AttributeDesc(MageTemplate.Quickness, 0, 225, 0),
                new AttributeDesc(MageTemplate.Coordination, 0, 225, 0), new AttributeDesc(MageTemplate.Focus, 0, 100, 0), new AttributeDesc(MageTemplate.Self, 0, 100, 0),
            ],
            Skills = [new SkillDesc(MageTemplate.WarMagic, 100, 1, 3u, 0, 0u, 0, 0), new SkillDesc(MageTemplate.ArcaneLore, 242, 1, 2u, 0, 0u, 0, 0)],
        });
        var state = f.Home.Vendor.State;
        state.Self.Name = MageTemplate.ClimberName;
        f.OwnSpareWand();
        uint Cap(uint wcid)
        {
            var guid = f.Home.OwnPiece("Leather Cap", wcid, HeadWear, Head, value: 300);
            f.Ints[guid] = new() { [5] = 50, [AppraisalIds.ManaCurrent] = 600, [AppraisalIds.ManaMax] = 600, [AppraisalIds.ArcaneLore] = 300 };
            f.Spells[guid] = [WorksMinorFocus];
            return guid;
        }

        var notHeld = Cap(9_401);
        var held = Cap(9_402);
        var unjudged = Cap(9_403);
        GearKeepPiece Piece(uint guid, bool keeps) => keeps
            ? new GearKeepPiece(new OwnedArmour(new GearCandidate(guid, "Leather Cap", ClothingType, HeadWear, Head, 50, null), ArmourPlace.Pack), true, GearKeepReason.Growth, 0.25, "Holtburg Outskirts", GearLetGo.Worth, 0.25, "Holtburg Outskirts")
            : new GearKeepPiece(new OwnedArmour(new GearCandidate(guid, "Leather Cap", ClothingType, HeadWear, Head, 50, null), ArmourPlace.Pack), false, null, 0, string.Empty, GearLetGo.WorthZero, 0, "no outfit she plans uses it");
        OutfitScoreDesk.For(state).Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On, keep: GearJudgeMode.On);
        GearKeepMemory.For(state).Plan = new GearKeepPlan([Piece(notHeld, keeps: false), Piece(held, keeps: true)], "Holtburg Outskirts", [], report: false); // the last visit's keep, acting
        List<uint> Sold() => [.. f.Home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item)];

        var run = f.Home.Start(new ResupplyOptions(true, () => [], Gear: true), WorksSpells, character: MageTemplate.ClimberName);
        Assert.True(f.Run(run) == ScenarioStatus.Succeeded, run.Failure + Environment.NewLine + string.Join(Environment.NewLine, f.Home.Lines));

        var lines = string.Join(Environment.NewLine, f.Home.Lines);
        string Hex(uint guid) => guid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var cap in new[] { notHeld, held, unjudged })
        {
            Assert.True(f.Home.Lines.Any(l => l.Contains($"gear: review 'Leather Cap' 0x{Hex(cap)}: wear pick: ", StringComparison.Ordinal) && l.Contains("kept for the review at the next visit while the experience spend raises Arcane Lore", StringComparison.Ordinal)), lines); // the pick reviews all three
        }

        Assert.True(f.Home.Logged($"gear: wear pick: 'Leather Cap' 0x{Hex(notHeld)} is not kept for a review: the gear keep decides it (not held, the sale takes it): not held 'Leather Cap'"), lines);
        Assert.Contains(notHeld, Sold()); // before, the review kept it and moved it to the review pack, out of the sale's reach, at every visit
        Assert.True(f.Home.Logged($"gear: wear pick: 'Leather Cap' 0x{Hex(held)} is not kept for a review: the gear keep decides it (held, kept): "), lines);
        Assert.DoesNotContain(held, Sold()); // the keep holds it: never offered
        Assert.True(f.Inventory.Contains(held), lines);
        Assert.True(f.Home.Logged($"gear: wear pick: 'Leather Cap' 0x{Hex(unjudged)} kept for the review at the next visit (the wear pick's review): pack rule gear-review"), lines);
        Assert.DoesNotContain(unjudged, Sold()); // the keep never judged it: the rows of before keep it
        Assert.True(f.Inventory.Contains(unjudged), lines);
        Assert.DoesNotContain(notHeld, PackMemory.Shared.WearReview);
        Assert.DoesNotContain(held, PackMemory.Shared.WearReview);
    }); // the wear pick's review set is the process's (PackMemory.Shared): kept out of the other tests
}
