using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M6 item 17: the real bot's ears (<see cref="BotEars"/>) on ACE's own lines. A tell from another character is heard with its id and its name bare of ACE's suffix marks, and its own tells are not; ACE's give line to the receiver
/// (<c>GiveObjectToPlayer</c>, Player_Inventory.cs 3361-3372 @95ef426d) gives the giver, the count (written only for a stack, with thousands separators) and the item's name; ACE's caster line for an enchantment that landed
/// (<c>CreateEnchantment</c>, WorldObject_Magic.cs 409-443) gives the spell and the target with any of its three suffixes; the mark moves past what was read.
/// </summary>
public sealed class BotEarsTests
{
    private const uint Koji = 0x5000010C;
    private const uint Qwinnie = 0x50000001;

    private static ChatLog Log(params ChatLine[] lines)
    {
        var chat = new ChatLog();
        foreach (var line in lines)
        {
            chat.Add(line);
        }

        return chat;
    }

    [Fact]
    public void A_tell_from_another_character_is_heard_with_its_id_and_bare_name_and_its_own_is_not()
    {
        var chat = Log(
            new ChatLine(1, ChatKind.Tell, 3, "+Qwinnie", Qwinnie, "held"),
            new ChatLine(2, ChatKind.Tell, 3, "Koji the Enchanter", Koji, "held"));
        long mark = 0;
        var heard = Assert.Single(BotEars.Read(chat, ref mark, Koji));
        Assert.Equal((BotHeardKind.Told, Qwinnie, "Qwinnie", "held"), (heard.Kind, heard.Guid, heard.Name, heard.Text));
        Assert.Equal(chat.Total, mark);
        Assert.Empty(BotEars.Read(chat, ref mark, Koji)); // nothing new since the mark
    }

    [Theory]
    [InlineData("Qwinnie gives you Gold Necklace.", "Qwinnie", 1, "Gold Necklace")]
    [InlineData("Qwinnie gives you 10 Platinum Scarabs.", "Qwinnie", 10, "Platinum Scarabs")]
    [InlineData("Lifestone Throwaway gives you 25,000 Pyreals.", "Lifestone Throwaway", 25000, "Pyreals")]
    public void ACEs_give_line_is_the_giver_the_count_and_the_item(string text, string giver, int count, string item)
    {
        long mark = 0;
        var heard = Assert.Single(BotEars.Read(Log(new ChatLine(5, ChatKind.System, BotEars.BroadcastChatType, null, 0, text)), ref mark, Koji));
        Assert.Equal((BotHeardKind.Gave, giver, count, item, 5.0), (heard.Kind, heard.Name, heard.Count, heard.Text, heard.Time));
    }

    [Theory]
    [InlineData("You cast Strength Other VII on Qwinnie", "Strength Other VII")]
    [InlineData("You cast Strength Other VII on Qwinnie, refreshing Strength Other VII", "Strength Other VII")]
    [InlineData("You cast Strength Other VII on Qwinnie, surpassing Strength Other VI", "Strength Other VII")]
    [InlineData("You cast Strength Other VII on Qwinnie, but it is surpassed by Strength Other VII", "Strength Other VII")]
    public void ACEs_caster_line_is_the_spell_on_the_target(string text, string spell)
    {
        long mark = 0;
        var heard = Assert.Single(BotEars.Read(Log(new ChatLine(5, ChatKind.System, BotEars.MagicChatType, null, 0, text)), ref mark, Koji));
        Assert.Equal((BotHeardKind.Cast, "Qwinnie", spell), (heard.Kind, heard.Name, heard.Text));
    }

    [Fact]
    public void Other_lines_are_not_heard()
    {
        long mark = 0;
        var chat = Log(
            new ChatLine(1, ChatKind.System, 0x04, null, 0, "You tell Qwinnie, \"Done\""),
            new ChatLine(2, ChatKind.Speech, 2, "Qwinnie", Qwinnie, "held"),
            new ChatLine(3, ChatKind.System, BotEars.MagicChatType, null, 0, "Qwinnie cast Strength Other VII on you"),
            new ChatLine(4, ChatKind.System, BotEars.BroadcastChatType, null, 0, "Qwinnie tries to give you Gold Necklace."));
        Assert.Empty(BotEars.Read(chat, ref mark, Koji));
    }

    [Theory]
    [InlineData("Gold Necklace", "Gold Necklace", null, true)]
    [InlineData("Platinum Scarabs", "Platinum Scarab", null, true)]
    [InlineData("Pyreals", "Pyreal", "Pyreals", true)]
    [InlineData("Shards", "Shard of Light", "Shards", true)]
    [InlineData("Gold Necklace", "Silver Necklace", null, false)]
    [InlineData("Linen Amuli Coat", "Amuli Coat", null, true)] // live 2026-11-22: ACE puts the material first
    [InlineData("Leather  Girth", "Leather Girth", null, true)] // the material taken out of the name and put first: a double space
    [InlineData("Leather Studded  Bracers", "Studded Leather Bracers", null, true)]
    [InlineData("White Sapphire Necklace", "Necklace", null, true)] // a two-word material
    [InlineData("Reed Shark Hide Shoes", "Shoes", null, true)] // live 2026-11-22 10:01: a three-word material
    [InlineData("Iron Steel Silver Gold Necklace", "Necklace", null, false)] // four more words is no material
    [InlineData("Wool Baggy Pants", "Baggy Shirt", null, false)]
    public void A_give_line_names_the_item_that_arrived_by_its_name_or_plural(string line, string name, string? plural, bool same) =>
        Assert.Equal(same, BotEars.SameItem(line, name, plural));
}
