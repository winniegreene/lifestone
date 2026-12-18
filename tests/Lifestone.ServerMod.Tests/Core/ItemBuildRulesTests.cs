using Lifestone.ServerTools;

namespace Lifestone.ServerMod.Tests.Core;

/// <summary>
/// The decisions of <c>@lifestone item build</c> that need nothing from ACE (server/mod/Lifestone.ServerMod/Core/ItemBuildRules.cs, compiled here by link): only the live test accounts are given a build, a row the
/// pack sets or one ACE's enum does not define is refused by name, and the container must be the caller's own.
/// </summary>
public sealed class ItemBuildRulesTests
{
    [Theory]
    [InlineData("dora")]
    [InlineData("DORA")]
    [InlineData("test-tools")]
    public void The_live_test_accounts_may_be_given_a_build(string account) => Assert.Null(ItemBuildRules.EarlyRefusal(account));

    [Theory]
    [InlineData("qwinnie")]
    [InlineData("test")]
    [InlineData("test-melee")]
    [InlineData("test-archer")]
    [InlineData("buffbot")]
    [InlineData("someone")]
    [InlineData("")]
    [InlineData(null)]
    public void A_climbers_the_buff_bots_the_baselines_and_any_other_account_is_refused_by_name(string? account)
    {
        var refusal = ItemBuildRules.EarlyRefusal(account);

        Assert.Equal(ToolErrors.NotBuildTarget, refusal!.Code);
        Assert.Equal("an item build or removal is made only for the live test accounts (dora, test-tools): this account may not be given one", refusal.Message);
    }

    /// <summary>The four accounts of CLAUDE.md's "Accounts" that are never granted anything are all refused, and the two that are may be: the list is the owner's rule, not the code's habit.</summary>
    [Fact]
    public void The_accounts_are_the_two_the_owner_lets_agents_grant()
    {
        Assert.Equal(["dora", "test-tools"], ItemBuildRules.Accounts);
    }

    [Theory]
    [InlineData(ItemRowKind.Iid, 1, "Owner")]
    [InlineData(ItemRowKind.Iid, 2, "Container")]
    [InlineData(ItemRowKind.Iid, 3, "Wielder")]
    [InlineData(ItemRowKind.Int, 10, "CurrentWieldedLocation")]
    [InlineData(ItemRowKind.Int, 53, "PlacementPosition")]
    public void A_row_the_pack_sets_is_refused_by_name_and_never_dropped(ItemRowKind kind, ushort id, string name)
    {
        var refusal = ItemBuildRules.RowsRefusal([new ItemRow(ItemRowKind.Int, 5, 150), new ItemRow(kind, id, 7)], (_, _) => true);

        Assert.Equal(ToolErrors.RowRefused, refusal!.Code);
        Assert.Contains(name, refusal.Message, StringComparison.Ordinal);
        Assert.Contains("is set by where the item goes", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_whose_id_ACEs_enum_does_not_define_is_refused_by_name_each_with_its_enum()
    {
        var known = new HashSet<(ItemRowKind, ushort)> { (ItemRowKind.Int, 5), (ItemRowKind.String, 1), (ItemRowKind.Spell, 658) };
        bool Defined(ItemRowKind k, ushort id) => known.Contains((k, id));

        Assert.Null(ItemBuildRules.RowsRefusal([new ItemRow(ItemRowKind.Int, 5, 150), new ItemRow(ItemRowKind.String, 1, Text: "Wand"), new ItemRow(ItemRowKind.Spell, 658, Real: 2)], Defined));
        var refusal = ItemBuildRules.RowsRefusal([new ItemRow(ItemRowKind.Int, 5, 150), new ItemRow(ItemRowKind.Int, 9999, 1), new ItemRow(ItemRowKind.Float, 5, Real: 1), new ItemRow(ItemRowKind.Spell, 1, Real: 1)], Defined);

        Assert.Equal(ToolErrors.UnknownProperty, refusal!.Code);
        Assert.Equal("3 row(s) name no ACE property: i9999 (PropertyInt has no 9999), f5 (PropertyFloat has no 5), p1 (SpellTable has no 1)", refusal.Message);
    }

    [Fact]
    public void More_than_five_unknown_rows_are_named_five_and_counted()
    {
        var rows = Enumerable.Range(1000, 8).Select(i => new ItemRow(ItemRowKind.Bool, (ushort)i, 1)).ToArray();

        var refusal = ItemBuildRules.RowsRefusal(rows, (_, _) => false);

        Assert.StartsWith("8 row(s) name no ACE property: b1000 (PropertyBool has no 1000), b1001", refusal!.Message, StringComparison.Ordinal);
        Assert.EndsWith("b1004 (PropertyBool has no 1004), ...", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_container_is_the_main_pack_or_a_side_pack_the_caller_holds()
    {
        Assert.Null(ItemBuildRules.ContainerRefusal(0, heldBySender: false, isContainer: false));
        Assert.Null(ItemBuildRules.ContainerRefusal(0x80002000, heldBySender: true, isContainer: true));
        foreach (var (held, container) in new[] { (false, false), (false, true), (true, false) })
        {
            var refusal = ItemBuildRules.ContainerRefusal(0x80002000, held, container);
            Assert.Equal(ToolErrors.NotYourPack, refusal!.Code);
            Assert.Equal("0x80002000 is not a side pack in your main pack: the item has nowhere to go", refusal.Message);
        }
    }

    [Theory]
    [InlineData(0, 5, 0)]
    [InlineData(3, 5, 3)]
    [InlineData(5, 5, 5)]
    [InlineData(1000, 5, 5)]
    [InlineData(1000, 0, 0)]
    [InlineData(-4, 5, 0)]
    public void A_position_past_the_end_puts_the_item_last(int requested, int alreadyThere, int expected) => Assert.Equal(expected, ItemBuildRules.Position(requested, alreadyThere));

    [Fact]
    public void The_reply_names_what_was_built_and_where()
    {
        var data = new ItemBuildData(0x80001234, 46128, "Minor Smoldering Atlan Wand", 1, 0x5000018E, 2, 26, 0, 7, 8, 2, 7, 3, 6);
        Assert.Equal(
            "built Minor Smoldering Atlan Wand (wcid 46128) as 0x80001234 in 0x5000018E at 2: 26 int, 0 int64, 7 float, 8 bool, 2 string, 7 did, 3 iid, 6 spell",
            data.Describe());

        var reply = ToolReply.Success(new ItemBuildRequest(46128, 0, 2, [new ItemRow(ItemRowKind.Int, 5, 1)], "c1"), data);
        Assert.Equal(data, reply.DataAs<ItemBuildData>());
    }

    [Theory]
    [InlineData(true, false, null)]
    [InlineData(false, false, ToolErrors.NotYourPack)]
    [InlineData(false, true, ToolErrors.NotYourPack)]
    [InlineData(true, true, ToolErrors.NotRemovable)]
    public void A_removal_takes_an_item_held_in_a_pack_that_holds_nothing_else(bool held, bool holdsItems, string? code)
    {
        var refusal = ItemBuildRules.RemoveRefusal(0x800005C0, held, holdsItems);

        Assert.Equal(code, refusal?.Code);
        Assert.All(refusal is null ? [] : new[] { refusal.Message }, m => Assert.Contains("0x800005C0", m, StringComparison.Ordinal));
    }

    [Fact]
    public void The_removal_reply_names_what_left_the_pack()
    {
        var data = new ItemRemoveData(0x800005C0, 12711, "Oil of Rendering", 1);
        Assert.Equal("removed Oil of Rendering (wcid 12711) x1 0x800005C0 from your pack", data.Describe());

        var reply = ToolReply.Success(new ItemRemoveRequest(0x800005C0, "r1"), data);
        Assert.Equal(data, reply.DataAs<ItemRemoveData>());
    }

    [Fact]
    public void Every_enum_kind_is_named_for_a_sentence()
    {
        Assert.Equal(
            ["PropertyInt", "PropertyInt64", "PropertyFloat", "PropertyBool", "PropertyString", "PropertyDataId", "PropertyInstanceId", "SpellTable"],
            Enum.GetValues<ItemRowKind>().Select(ItemBuildRules.EnumName));
    }
}
