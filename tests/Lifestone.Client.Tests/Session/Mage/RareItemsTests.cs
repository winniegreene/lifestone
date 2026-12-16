using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>Rare finds (<see cref="RareItems"/>): every loot rule takes one, and it holds the first slots of the last side pack.</summary>
public sealed class RareItemsTests
{
    private const uint Player = WorldActionRig.Player;
    private const uint PackA = 0x80000021, PackB = 0x80000022, PackC = 0x80000023;
    private const uint Old = 0x80000201, New = 0x80000202, Plain = 0x80000203, Other = 0x80000204;
    private const uint Gem = 0x800;

    [Theory]
    [InlineData(ChatKind.System, "Amy has discovered the Zefir's Crystal!", "Zefir's Crystal")]
    [InlineData(ChatKind.System, "Bob has discovered the Zefir's Crystal!", null)]
    [InlineData(ChatKind.Speech, "Amy has discovered the Zefir's Crystal!", null)]
    [InlineData(ChatKind.System, "Amy has discovered the !", null)]
    public void A_find_is_hers_only_in_the_servers_own_words(ChatKind kind, string text, string? rare) =>
        Assert.Equal(rare, RareItems.Discovery(new ChatLine(0, kind, 5, null, 0, text), "Amy"));

    [Fact]
    public void Every_loot_rule_takes_a_rare_of_no_value_over_the_load_line_and_the_mage_routes_it_to_the_last_pack()
    {
        var corpse = LootRulesTests.Item(Gem, 0, 5000, Old, "Zefir's Crystal");
        corpse.Created = corpse.Created with { Weenie = corpse.Created.Weenie with { IconUnderlayId = RareItems.Underlay } };

        // the plain rule of every other looter, with a value floor the rare is under
        Assert.Equal(LootDecision.Take, new LootRules(LootOptions.AllTypes, 100, long.MaxValue, 0).Decide(corpse, default));

        var item = MageLootRules.ItemOf(corpse, null, held: false);
        var rules = new PackRules(null, new PackMemory());
        var layout = PackLayout.Assign(Player, 102, 0, [new(PackA, "Pack", 24, 0), new(PackB, "Pack", 24, 0), new(PackC, "Pack", 24, 0)], [], rules, _ => false, _ => false);
        var plan = new MageLootRules().Plan("Corpse of Armored Tusker", "Amy", [item], burden: 1000, capacity: 1000, freeSlots: 0, layout, rules);

        Assert.Equal(MageLootVerdict.Rare, plan.VerdictOf(Old));
        Assert.Equal([Old], plan.Kept);
        Assert.Equal(PackJob.Review, plan.JobOf(Old));
        Assert.Equal(PackC, plan.DestinationOf(corpse, new WorldActionRig().H.State));
        Assert.Empty(plan.Refit(burden: 1000, capacity: 1000, freeSlots: 0, apply: false));
    }

    [Fact]
    public void The_sort_brings_a_rare_to_the_first_slot_and_a_later_piece_goes_in_behind_the_rares()
    {
        var r = new WorldActionRig();
        r.Describe([new ContentDesc(PackA, 1), new ContentDesc(PackB, 1), new ContentDesc(PackC, 1)]);
        foreach (var guid in (uint[])[PackA, PackB, PackC])
        {
            r.Item(guid, Player);
        }

        // the last pack holds a plain piece in its first slot and a rare behind it
        r.Item(Plain, PackC);
        r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, Plain, PackC, 0, 0));
        r.Item(Old, PackC);
        r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, Old, PackC, 1, 0));
        r.Item(Other, Player);
        r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, Other, Player, 0, 0));
        Mark(r, Old);

        var rules = new PackRules(null, new PackMemory());
        var layout = PackLayout.Of(r.H.State, rules, _ => false, _ => false);
        var pin = Assert.Single(layout.Sort(PackLayout.Items(r.H.State), rules, _ => false, _ => false), m => m.Guid == Old);
        Assert.Equal((PackC, PackJob.Review), (pin.Container, pin.To));

        r.Api.MoveToPack(Old, PackC, 0, ActionSource.Automation);
        r.Tick();
        Assert.Equal(0, r.H.Net.Of(FakeSendKind.PutItemInContainer).Last().Index);
        r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, Old, PackC, 0, 0));
        r.Tick();

        // an automated move of anything else into that pack lands behind the rare; the player's own drag lands where it was put
        r.Api.MoveToPack(Other, PackC, 0, ActionSource.Automation);
        r.Tick();
        Assert.Equal(1, r.H.Net.Of(FakeSendKind.PutItemInContainer).Last().Index);
        Assert.Equal(0, RareItems.SlotFor(r.H.State, Old, PackC, 0));
        Assert.Equal(0, RareItems.SlotFor(r.H.State, Other, Player, 0));
    }

    private static void Mark(WorldActionRig r, uint guid)
    {
        Assert.True(r.H.State.Objects.TryGet(guid, out var o));
        o!.Created = o.Created with { Weenie = o.Created.Weenie with { IconUnderlayId = RareItems.Underlay } };
    }
}
