using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Quartermaster;
using Lifestone.Data.Magic;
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
