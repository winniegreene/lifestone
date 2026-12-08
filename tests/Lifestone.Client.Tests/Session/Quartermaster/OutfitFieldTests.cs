using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Net.Messages;
using Xunit;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// The outfit's re-check in the field (<see cref="OutfitField"/>; docs/session.md section 65, "The re-check in the field"): which looted pieces mark the outfit due, and the quiet rule of the moment that runs the wear pick. Table
/// tests that draw nothing. Her numbers are <see cref="OutfitSearchTests.Skills"/>' (level 53, Arcane Lore 209, every other skill 300); the requirement ids are ACE's (PropertyInt 158 to 160, 109 ItemDifficulty), the item types
/// and slots ACE's <c>ItemType</c> and <c>EquipMask</c>.
/// </summary>
public sealed class OutfitFieldTests
{
    private const uint ArmourType = 0x2, ClothingType = 0x4, JewelleryType = 0x8, CasterType = 0x8000, GemType = 0x800;
    private const uint HeadWear = 0x1, Head = 0x4000, Neck = 0x8000, Chest = 0x200, HeldSlot = 0x1000000;
    private const uint MajorWar = 2534;

    [Theory]
    [InlineData("a lit helm", ArmourType, HeadWear, Head, true, 0, 0, true, "an appraised piece she can wield and light now")]
    [InlineData("a lit shirt", ClothingType, Chest, 0x8, true, 0, 0, true, "an appraised piece")]
    [InlineData("a lit amulet", JewelleryType, Neck, 0, true, 0, 0, true, "an appraised piece")]
    [InlineData("a helm not appraised", ArmourType, HeadWear, Head, false, 0, 0, false, "not appraised")]
    [InlineData("a helm of level 60", ArmourType, HeadWear, Head, true, 60, 0, false, "she cannot wield it: wield: level 53 < 60")]
    [InlineData("an amulet of lore 250", JewelleryType, Neck, 0, true, 0, 250, false, "its spells would stay off:")]
    [InlineData("an amulet of lore 209", JewelleryType, Neck, 0, true, 0, 209, true, "an appraised piece")]
    [InlineData("a wand", CasterType, HeldSlot, 0, true, 0, 0, false, "not armour, clothing or jewellery")]
    [InlineData("a gem", GemType, 0, 0, true, 0, 0, false, "not armour, clothing or jewellery")]
    public void A_looted_piece_marks_the_outfit_due_only_when_the_search_could_weigh_it(string what, uint type, uint locations, uint coverage, bool appraised, int level, int lore, bool due, string why)
    {
        var piece = new GearCandidate(0x80007001, what, type, locations, coverage, 100, appraised ? Appraised(0x80007001, level, lore) : null);

        Assert.True(due == OutfitField.Weighs(piece, new OutfitSearchTests.Skills(), out var reason), what + ": " + reason);
        Assert.StartsWith(why, reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("quiet", 0, null, false, false, false, 10.0, null)]
    [InlineData("an attacker", 1, null, false, false, false, 10.0, "1 attacker(s) on her")]
    [InlineData("a hostile in reach", 0, "Mite 0x80001234 is 20 m away", false, false, false, 10.0, "Mite 0x80001234 is 20 m away")]
    [InlineData("a hit taken lately", 0, "a hit was taken 3 s ago", false, false, false, 10.0, "a hit was taken 3 s ago")]
    [InlineData("the health under the line", 0, null, true, false, false, 10.0, "her health is under the heal line")]
    [InlineData("a loot in flight", 0, null, false, true, false, 10.0, "a loot, a kill notice or a claim is in flight")]
    [InlineData("leaving the ground", 0, null, false, false, true, 10.0, "she is leaving the ground")]
    [InlineData("a pick-up settling", 0, null, false, false, false, 0.5, "the last pick-up 0.5 s ago is still settling (2 s)")]
    [InlineData("an attacker and the health under the line", 2, null, true, false, false, 10.0, "2 attacker(s) on her")]
    public void The_wear_pick_waits_for_a_quiet_moment(string what, int attackers, string? hostile, bool health, bool busy, bool leaving, double sinceLoot, string? why) =>
        Assert.True(why == OutfitField.Unquiet(new OutfitFieldMoment(attackers, hostile, health, busy, leaving, sinceLoot, 2.0)), what);

    [Fact]
    public void A_mark_holds_each_piece_once_and_a_postponed_mark_is_spent_at_its_bound()
    {
        var mark = new GameState();
        var field = OutfitField.For(mark);
        Assert.True(field.Mark(0x80007001, "Helm"));
        Assert.False(field.Mark(0x80007001, "Helm"));
        Assert.True(field.Mark(0x80007002, "Amulet"));
        field.Retain(g => g != 0x80007001);
        Assert.Equal([(0x80007002u, "Amulet")], field.Due);

        for (var i = 1; i < OutfitField.MaxPostponed; i++)
        {
            Assert.False(field.Postpone());
        }

        Assert.True(field.Postpone());
        field.Clear();
        Assert.Empty(field.Due);
        Assert.Equal(0, field.Postponed);
    }

    private static Appraisal Appraised(uint guid, int level, int lore)
    {
        var ints = new Dictionary<uint, int> { [28] = 100, [107] = 1_000, [108] = 1_000 };
        if (level > 0)
        {
            (ints[AppraisalIds.WieldType], ints[AppraisalIds.WieldSkill], ints[AppraisalIds.WieldDifficulty]) = (7, 0, level);
        }

        if (lore > 0)
        {
            ints[AppraisalIds.ArcaneLore] = lore;
        }

        return new(
            new IdentifyResponseMsg(
                guid,
                IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.SpellBook,
                true,
                ints.ToImmutableDictionary(),
                ImmutableDictionary<uint, long>.Empty,
                ImmutableDictionary<uint, bool>.Empty,
                ImmutableDictionary<uint, double>.Empty,
                ImmutableDictionary<uint, string>.Empty,
                ImmutableDictionary<uint, uint>.Empty,
                [MajorWar],
                null, null, null, null, null, null, null, null),
            1,
            0);
    }
}
