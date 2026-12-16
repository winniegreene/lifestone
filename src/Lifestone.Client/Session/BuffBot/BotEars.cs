using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>What the real bot heard in one line of its chat.</summary>
public enum BotHeardKind
{
    /// <summary>A tell from another character: <see cref="BotHeard.Guid"/>, <see cref="BotHeard.Name"/>, <see cref="BotHeard.Text"/>.</summary>
    Told,

    /// <summary>ACE's line to the receiver of a give: <see cref="BotHeard.Name"/> gave <see cref="BotHeard.Count"/> of <see cref="BotHeard.Text"/> (the item's name as ACE wrote it).</summary>
    Gave,

    /// <summary>ACE's line to the caster of an enchantment that landed: <see cref="BotHeard.Text"/> (the spell) on <see cref="BotHeard.Name"/> (the target).</summary>
    Cast,
}

/// <summary>One thing the bot heard, with the session time of its line.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Time">The line's session time.</param>
/// <param name="Name">The teller, the giver or the cast's target.</param>
/// <param name="Text">The tell's text, the item's name or the spell's name.</param>
/// <param name="Guid">The teller's object id (a <see cref="BotHeardKind.Told"/>), else 0: ACE's give and cast lines name no id.</param>
/// <param name="Count">The stack given (1 when the line names no count).</param>
public readonly record struct BotHeard(BotHeardKind Kind, double Time, string Name, string Text, uint Guid = 0, int Count = 1);

/// <summary>
/// M6 item 17 (m6-plan.md section 3.3): the real bot's ears, the chat lines since its mark read as what it acts on. Nothing here sends; <c>BotEarsTests</c> runs it.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>A tell</b> is a <see cref="ChatKind.Tell"/> line from another character, with its id (GameEvent 0x02BD; ACE writes the sender's name with its suffix, <c>GetNameWithSuffix</c>, GameActionTell.cs 52 @95ef426d, so a '+'
/// or '&amp;' at its ends is taken off). The bot's own tells to itself are not heard.</item>
/// <item><b>A give</b> is ACE's line to the receiver, <c>"{giver} gives you {count }{item}."</c> as a Broadcast system line (chat type 0; <c>GiveObjectToPlayer</c>, Player_Inventory.cs 3361-3372): the count is written only for a
/// stack of more than one, with thousands separators, and the item's name is the plural for a stack. It names no id: the giver is found by name beside the bot.</item>
/// <item><b>A cast that landed</b> is ACE's line to the caster, <c>"You cast {spell} on {target}{suffix}"</c> as a Magic system line (chat type 7; <c>CreateEnchantment</c>, WorldObject_Magic.cs 409-443), the suffix one of
/// ", surpassing X", ", refreshing X" or ", but it is surpassed by X". A buff on another character has no other proof on the wire (the client's targeted cast completes only as Sent).</item>
/// </list>
/// </remarks>
public static partial class BotEars
{
    /// <summary>ACE's Broadcast chat type (the give line's).</summary>
    public const uint BroadcastChatType = 0;

    /// <summary>ACE's Magic chat type (the cast line's).</summary>
    public const uint MagicChatType = ChatTypeIds.Magic;

    /// <summary>The lines added since <paramref name="mark"/> (a <see cref="ChatLog.Total"/>), read; <paramref name="mark"/> moves to the log's total.</summary>
    /// <param name="chat">The chat log.</param>
    /// <param name="mark">The mark: the log's total when the bot last read it.</param>
    /// <param name="self">The bot's own object id.</param>
    public static List<BotHeard> Read(ChatLog chat, ref long mark, uint self)
    {
        ArgumentNullException.ThrowIfNull(chat);
        var heard = new List<BotHeard>();
        var fresh = (int)Math.Min(chat.Count, Math.Max(0, chat.Total - mark));
        for (var i = chat.Count - fresh; i < chat.Count; i++)
        {
            if (TryRead(chat[i], self, out var h))
            {
                heard.Add(h);
            }
        }

        mark = chat.Total;
        return heard;
    }

    /// <summary>One line, read.</summary>
    /// <param name="line">The line.</param>
    /// <param name="self">The bot's own object id.</param>
    /// <param name="heard">What it says.</param>
    public static bool TryRead(in ChatLine line, uint self, out BotHeard heard)
    {
        heard = default;
        switch (line.Kind)
        {
            case ChatKind.Tell when line.SenderGuid != 0 && line.SenderGuid != self && !string.IsNullOrWhiteSpace(line.Sender):
                heard = new BotHeard(BotHeardKind.Told, line.Time, Bare(line.Sender), line.Text ?? string.Empty, line.SenderGuid);
                return true;
            case ChatKind.System when line.ChatType == BroadcastChatType && GiveLine().Match(line.Text ?? string.Empty) is { Success: true } give:
                var count = give.Groups["count"].Success && int.TryParse(give.Groups["count"].Value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var n) ? n : 1;
                heard = new BotHeard(BotHeardKind.Gave, line.Time, give.Groups["giver"].Value, give.Groups["item"].Value, Count: count);
                return true;
            case ChatKind.System when line.ChatType == MagicChatType && CastLine().Match(line.Text ?? string.Empty) is { Success: true } cast:
                heard = new BotHeard(BotHeardKind.Cast, line.Time, cast.Groups["target"].Value, cast.Groups["spell"].Value);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// True when a give line's item name is the item that arrived. ACE writes it with its material (<c>GetNameWithMaterial</c>, WorldObject_Properties.cs 1130-1143 @95ef426d): the name, or the plural for a stack, with the
    /// material's name taken out of it when it holds it and put first, <c>"{material} {name}"</c>. So "Studded Leather Bracers" of leather is written "Leather Studded  Bracers" and an Amuli Coat of linen "Linen Amuli Coat". The
    /// line matches when it holds the name's words (or the plural's, or the name with an "s") in any order, and at most <see cref="MaterialWords"/> words more (a material's name, as "White Sapphire"). Live, 2026-11-22: every give
    /// of the first bank stop went unmatched before this (the line's material).
    /// </summary>
    /// <param name="lineItem">The item's name in the give line.</param>
    /// <param name="name">The arrived object's name.</param>
    /// <param name="pluralName">Its plural name, when the weenie has one.</param>
    public static bool SameItem(string lineItem, string name, string? pluralName)
    {
        var line = Words(lineItem);
        foreach (var candidate in new[] { name, pluralName, name + "s" })
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var want = Words(candidate);
            var left = new List<string>(line);
            if (want.All(w => left.Remove(w)) && left.Count <= MaterialWords)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The most words a material's name has. ACE reads the names from the portal dat's DualDidMapper 0x27000000 with its underscores made spaces (<c>RecipeManager.GetMaterialName</c>, RecipeManager.cs 1515-1527 @95ef426d):
    /// "Black Opal", "White Sapphire", and "Reed Shark Hide" (live, 2026-11-22 10:01, her client's line "You give Koji the Enchanter Reed Shark Hide Shoes.": with two words allowed the Shoes 0x80007000 went unmatched and
    /// were banked for no one).
    /// </summary>
    public const int MaterialWords = 3;

    private static List<string> Words(string? text) => [.. (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => w.ToUpperInvariant())];

    /// <summary>A name without the suffix marks ACE writes at its ends.</summary>
    /// <param name="name">The name as written.</param>
    public static string Bare(string? name) => (name ?? string.Empty).Trim().Trim('+', '&').Trim();

    [GeneratedRegex(@"^(?<giver>.+?) gives you (?:(?<count>\d{1,3}(?:,\d{3})*|\d+) )?(?<item>.+)\.$", RegexOptions.CultureInvariant)]
    private static partial Regex GiveLine();

    [GeneratedRegex(@"^You cast (?<spell>.+?) on (?<target>.+?)(?:, (?:surpassing|refreshing|but it is surpassed by) .+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex CastLine();
}
