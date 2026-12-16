using Lifestone.ServerTools;

namespace Lifestone.ServerMod.Tests.Core;

/// <summary>
/// The decisions of <c>@lifestone item clone</c> that need nothing from ACE (server/mod/Lifestone.ServerMod/Core/ItemCloneRules.cs, compiled here by link): only Dora is given a clone, only an
/// item the source holds or wears is cloned, and the clone keeps every row of the source item but where it is, whose it is and its enchantments.
/// </summary>
public sealed class ItemCloneRulesTests
{
    [Theory]
    [InlineData("Qwinnie", "Winnie", "only Dora may be given a clone; you are Qwinnie")]
    [InlineData("Koji the Enchanter", "Qwinnie", "only Dora may be given a clone; you are Koji the Enchanter")]
    [InlineData("Lifestone Throwaway", "Qwinnie", "only Dora may be given a clone; you are Lifestone Throwaway")]
    [InlineData("Dora", "dora", "the source is you: name another character")]
    public void Anyone_but_Dora_and_Dora_as_her_own_source_are_refused_by_name(string caller, string source, string why)
    {
        var refusal = ItemCloneRules.EarlyRefusal(caller, source);
        Assert.Equal(ToolErrors.NotCloneTarget, refusal!.Code);
        Assert.Equal(why, refusal.Message);
    }

    [Fact]
    public void Dora_may_clone_another_characters_item()
    {
        Assert.Null(ItemCloneRules.EarlyRefusal("Dora", "Qwinnie"));
        Assert.Null(ItemCloneRules.EarlyRefusal("DORA", "Winnie"));
        Assert.Null(ItemCloneRules.SourceRefusal("Qwinnie", found: true));
        var unknown = ItemCloneRules.SourceRefusal("Nobody", found: false);
        Assert.Equal(ToolErrors.UnknownCharacter, unknown!.Code);
        Assert.Equal("no character is named Nobody", unknown.Message);
    }

    [Fact]
    public void An_item_that_is_not_the_sources_or_is_a_pack_is_refused_by_name()
    {
        var notHers = ItemCloneRules.ItemRefusal("Qwinnie", 0x8000B3EF, possessed: false, container: false);
        Assert.Equal(ToolErrors.NotTheirs, notHers!.Code);
        Assert.Equal("0x8000B3EF is not an item Qwinnie holds or wears, as last saved", notHers.Message);

        var pack = ItemCloneRules.ItemRefusal("Qwinnie", 0x8000ABCD, possessed: true, container: true);
        Assert.Equal(ToolErrors.NotCreatable, pack!.Code);
        Assert.Equal("0x8000ABCD is a container: a pack and its contents are not cloned", pack.Message);

        Assert.Null(ItemCloneRules.ItemRefusal("Qwinnie", 0x8000B3EF, possessed: true, container: false));
        Assert.All(new[] { ToolErrors.NotCloneTarget, ToolErrors.NotTheirs }, c => Assert.Contains(c, ToolErrors.All));
    }

    /// <summary>
    /// A worn wand as the shard holds it (its rows, 2026-12-10: iid 3 Wielder names the character, no Owner or Container, one position row) plus a bond that names her (AllowedWielder, 38) and one that names
    /// someone else (Creator, 17): the location rows go, her bond names Dora, the other is kept as it is.
    /// </summary>
    [Fact]
    public void The_clone_drops_where_it_is_and_whose_it_is_and_points_her_bonds_at_Dora()
    {
        const uint qwinnie = 0x5000008C, dora = 0x5000009E, someone = 0x50000001;
        var iids = new Dictionary<ushort, uint> { [3] = qwinnie, [38] = qwinnie, [17] = someone };
        var plan = ItemCloneRules.Plan(iids, [1, 5, 9, 10, 107, 160], qwinnie, dora, positions: 1, enchantments: 2);

        Assert.Equal(new Dictionary<ushort, uint> { [17] = someone, [38] = dora }, plan.Iids);
        Assert.Equal([(ushort)10], plan.DropInts);
        Assert.Equal(["iid 3 Wielder", "int 10 CurrentWieldedLocation", "position 1", "enchantments 2"], plan.Dropped);
        Assert.Equal(["iid 38"], plan.Remapped);
    }

    [Fact]
    public void An_item_in_her_pack_keeps_every_row_but_its_container()
    {
        const uint qwinnie = 0x5000008C, pack = 0x8000ABCD;
        var plan = ItemCloneRules.Plan(new Dictionary<ushort, uint> { [2] = pack }, [1, 5, 12], qwinnie, 0x5000009E, positions: 0, enchantments: 0);

        Assert.Empty(plan.Iids);
        Assert.Empty(plan.DropInts);
        Assert.Equal(["iid 2 Container"], plan.Dropped);
        Assert.Empty(plan.Remapped);
    }

    [Fact]
    public void The_reply_names_what_was_copied_and_what_was_left_out()
    {
        var data = new ItemCloneData(0x80001234, 0x8000B3EF, "Qwinnie", 46128, "Minor Smoldering Atlan Wand", 1, 26, 0, 7, 8, 2, 7, 0, 6, ["iid 3 Wielder", "int 10 CurrentWieldedLocation", "position 1"], []);
        Assert.Equal(
            "cloned Qwinnie's Minor Smoldering Atlan Wand (wcid 46128, 0x8000B3EF) into your pack as 0x80001234: 26 int, 0 int64, 7 float, 8 bool, 2 string, 7 did, 0 iid, 6 spell; left out iid 3 Wielder, int 10 CurrentWieldedLocation, position 1",
            data.Describe());

        var reply = ToolReply.Success(new ItemCloneRequest("Qwinnie", 0x8000B3EF, "c1"), data);
        Assert.Equal(data, reply.DataAs<ItemCloneData>());
    }
}
