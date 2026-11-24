using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>One text of the allegiance tab: a string of table enum 0x10000001 (<see cref="Token"/>) with its variables, and the text element's state.</summary>
/// <param name="Token">The string's name (an <c>ID_Allegiance_*</c> token).</param>
/// <param name="Texts">The text variables (name, value).</param>
/// <param name="Numbers">The integer variables (name, value).</param>
/// <param name="State">The text element's state (<see cref="UiStateIds.Normal"/>, or <see cref="AllegianceRules.RankBuffedState"/>).</param>
public sealed record AllegianceText(string Token, ImmutableArray<(string Name, string Value)> Texts, ImmutableArray<(string Name, long Value)> Numbers, uint State = UiStateIds.Normal)
{
    /// <summary>A text with one text variable.</summary>
    public static AllegianceText Of(string token, string name, string value) => new(token, [(name, value)], []);

    /// <summary>A text with one integer variable.</summary>
    public static AllegianceText Of(string token, string name, long value) => new(token, [], [(name, value)]);
}

/// <summary>The monarch block (field 0x10000255): shown, its label token, the pass-up sub-field, the name and followers texts and the field's state.</summary>
/// <param name="Shown">True when the field shows.</param>
/// <param name="LabelToken">MonarchLabel or PatronSlashMonarchLabel (null when hidden).</param>
/// <param name="PassUp">The pass-up line in sub-field 0x10000490 when the player's patron is the monarch, else null (the sub-field hidden).</param>
/// <param name="Name">The name text (null: a single space).</param>
/// <param name="Followers">The followers text (null: a single space).</param>
/// <param name="State">The field's state: Normal when the monarch is logged in, else Ghosted.</param>
public sealed record AllegianceMonarchBlock(bool Shown, string? LabelToken, AllegianceText? PassUp, AllegianceText? Name, AllegianceText? Followers, uint State);

/// <summary>The patron block (field 0x1000025A): shown, the name text, the pass-up line and the field's state.</summary>
/// <param name="Shown">True when the field shows.</param>
/// <param name="Name">The name text (null: a single space).</param>
/// <param name="PassUp">The pass-up line (text 0x10000492 of the field), or null when hidden.</param>
/// <param name="State">The field's state.</param>
public sealed record AllegiancePatronBlock(bool Shown, AllegianceText? Name, AllegianceText? PassUp, uint State);

/// <summary>One vassal row (template 0 of the list 0x10000260).</summary>
/// <param name="Guid">The vassal's guid (the row's InstanceID attribute 0x10000001).</param>
/// <param name="Name">The vassal's full name (a literal in text 0x10000268).</param>
/// <param name="PassUp">The pass-up line (text 0x10000269).</param>
/// <param name="OfflineShown">True when the offline mark 0x100004AA shows (the vassal is not logged in).</param>
public sealed record AllegianceVassalRow(uint Guid, string Name, AllegianceText PassUp, bool OfflineShown);

/// <summary>
/// Retail-gap S07: the allegiance tab's rules (<c>gmAllegianceUI</c>, class 0x1000002C; 11.6096 0x00490B90 to 0x004933F0; docs/retail-ui.md section 23.18.1), pure: every text, state and enable the
/// controller (<see cref="GameAllegianceTab"/>) renders, from the session's profile. A null profile is retail's empty one (before the first 0x0020).
/// </summary>
public static class AllegianceRules
{
    /// <summary>The string table enum of the <c>ID_Allegiance_*</c> strings.</summary>
    public const uint TableEnum = 0x10000001;

    /// <summary>The rank text's state when the rank is buffed (the layout's 0x10000014 on 0x10000253: green).</summary>
    public const uint RankBuffedState = 0x10000014;

    /// <summary>PropertyInt AllegianceRank (ACE <c>PropertyInt.AllegianceRank</c> = 30; retail reads it with <c>CBaseQualities::InqInt(0x1E)</c>, 11.6096 0x00590C20).</summary>
    public const uint RankProperty = 30;

    /// <summary>The string tokens (their variables, read from the dats: NAME, FOLLOWERS, TITLE, RANK, RANKBUFF, VALUE, PLAYER).</summary>
    public const string CharacterName = "ID_Allegiance_CharacterName";

    /// <summary>The followers line {FOLLOWERS}.</summary>
    public const string Followers = "ID_Allegiance_Followers";

    /// <summary>The rank line {TITLE, RANK}.</summary>
    public const string Rank = "ID_Allegiance_Rank";

    /// <summary>The buffed rank line {TITLE, RANK, RANKBUFF}.</summary>
    public const string RankBuffed = "ID_Allegiance_RankBuffed";

    /// <summary>The monarch label when the patron is the monarch.</summary>
    public const string PatronSlashMonarchLabel = "ID_Allegiance_PatronSlashMonarchLabel";

    /// <summary>The monarch label.</summary>
    public const string MonarchLabel = "ID_Allegiance_MonarchLabel";

    /// <summary>A pass-up value {VALUE}.</summary>
    public const string VassalExperiencePassedUp = "ID_Allegiance_VassalExperiencePassedUp";

    /// <summary>The swear dialog {PLAYER}.</summary>
    public const string SwearConfirmation = "ID_Allegiance_SwearConfirmation";

    /// <summary>The break dialog {PLAYER}.</summary>
    public const string BreakConfirmation = "ID_Allegiance_BreakConfirmation";

    /// <summary>The kick dialog {PLAYER}.</summary>
    public const string KickConfirmation = "ID_Allegiance_KickConfirmation";

    /// <summary>The accept-swear dialog {PLAYER}.</summary>
    public const string AcceptSwearConfirmation = "ID_Allegiance_AcceptSwearConfirmation";

    /// <summary><c>AllegianceData::GetFullName</c> (11.6096 0x005B7A40): the title (<c>AllegianceSystem::GetTitle</c> 0x005B9F10), a space and the name; the name alone without a title.</summary>
    public static string FullName(AllegianceMember member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return ExamineCreatureLines.AllegianceTitle(member.Rank, member.Heritage, member.Gender) is { } title ? title + " " + member.Name : member.Name;
    }

    /// <summary>
    /// The player's pass-up value: the player's own record's <c>_cp_tithed</c> (ACE <c>AllegianceXPGenerated</c>). Retail's <c>UpdateMonarchData</c> and <c>UpdatePatronData</c> read the player's record just
    /// before and the decompile lost the argument; the vassal rows pass <c>_cp_tithed</c> explicitly, so this is an inference from the code's shape.
    /// </summary>
    public static uint PassUp(AllegianceProfile? profile, uint player) => profile?.Get(player)?.CpTithed ?? 0;

    /// <summary>
    /// <c>UpdatePlayerData</c> (11.6096 0x00491610): the allegiance name {NAME}, the player's followers {FOLLOWERS} (the profile's total vassals) and the rank. Rank = the player's record's rank (0 without one);
    /// buffed = the AllegianceRank property. Equal (or -1), the rank line in state Normal; else the buffed line {TITLE, RANK = buffed, RANKBUFF = buffed - rank} in <see cref="RankBuffedState"/>.
    /// Retail starts the buffed value at 0, so an absent property reads as a buff of -rank (glitch G1, <paramref name="retail"/>); Lifestone treats it as not buffed.
    /// </summary>
    public static (AllegianceText Name, AllegianceText Followers, AllegianceText Rank) PlayerLines(AllegianceProfile? profile, uint player, int? rankProperty, bool retail)
    {
        var name = AllegianceText.Of(CharacterName, "NAME", profile?.Name ?? string.Empty);
        var followers = AllegianceText.Of(Followers, "FOLLOWERS", profile?.TotalVassals ?? 0);
        var record = profile?.Get(player);
        var rank = record?.Rank ?? 0;
        var title = record is null ? string.Empty : ExamineCreatureLines.AllegianceTitle(record.Rank, record.Heritage, record.Gender) ?? string.Empty;
        var buffed = rankProperty ?? (retail ? 0 : -1);
        var line = buffed == -1 || buffed == rank
            ? new AllegianceText(Rank, [("TITLE", title)], [("RANK", rank)])
            : new AllegianceText(RankBuffed, [("TITLE", title)], [("RANK", buffed), ("RANKBUFF", buffed - rank)], RankBuffedState);
        return (name, followers, line);
    }

    /// <summary>
    /// <c>UpdateMonarchData</c> (11.6096 0x00491E20): with a monarch that is not the player, the field shows; its label is PatronSlashMonarchLabel with the pass-up sub-field shown when the player's patron is the
    /// monarch, else MonarchLabel with the sub-field hidden; the name {NAME = the full name}; the followers {FOLLOWERS = total members - 1} (the profile word at offset 272, <c>_total_members</c>); Normal when the
    /// monarch is logged in, else Ghosted. Otherwise the field hides and the two texts are a single space.
    /// </summary>
    public static AllegianceMonarchBlock MonarchBlock(AllegianceProfile? profile, uint player)
    {
        var monarch = profile?.Monarch;
        if (monarch is null || monarch.Guid == player)
        {
            return new AllegianceMonarchBlock(false, null, null, null, null, UiStateIds.Normal);
        }

        var patronIsMonarch = profile!.PatronOf(player)?.Guid == monarch.Guid;
        var passUp = patronIsMonarch ? AllegianceText.Of(VassalExperiencePassedUp, "VALUE", PassUp(profile, player)) : null;
        var members = (long)profile.TotalMembers - 1;
        return new AllegianceMonarchBlock(
            true,
            patronIsMonarch ? PatronSlashMonarchLabel : MonarchLabel,
            passUp,
            AllegianceText.Of(CharacterName, "NAME", FullName(monarch)),
            AllegianceText.Of(Followers, "FOLLOWERS", members),
            monarch.LoggedIn ? UiStateIds.Normal : UiStateIds.Ghosted);
    }

    /// <summary>
    /// <c>UpdatePatronData</c> (11.6096 0x00491AA0): with a patron that is not the monarch, the field shows with the name {NAME = the full name}, the pass-up {VALUE = the player's}, Normal when the patron is
    /// logged in, else Ghosted. Otherwise the field hides and the name is a single space.
    /// </summary>
    public static AllegiancePatronBlock PatronBlock(AllegianceProfile? profile, uint player)
    {
        var patron = profile?.PatronOf(player);
        if (patron is null || patron.Guid == profile!.MonarchId)
        {
            return new AllegiancePatronBlock(false, null, null, UiStateIds.Normal);
        }

        return new AllegiancePatronBlock(
            true,
            AllegianceText.Of(CharacterName, "NAME", FullName(patron)),
            AllegianceText.Of(VassalExperiencePassedUp, "VALUE", PassUp(profile, player)),
            patron.LoggedIn ? UiStateIds.Normal : UiStateIds.Ghosted);
    }

    /// <summary><c>UpdateVassalsData</c> (11.6096 0x00492620): one row per vassal of the player in retail's order (the reverse of the wire's), the full name, the vassal's pass-up {VALUE = its <c>_cp_tithed</c>} and the offline mark.</summary>
    public static IReadOnlyList<AllegianceVassalRow> VassalRows(AllegianceProfile? profile, uint player)
    {
        if (profile is null)
        {
            return [];
        }

        var vassals = profile.VassalsOf(player);
        var rows = new AllegianceVassalRow[vassals.Count];
        for (var i = 0; i < vassals.Count; i++)
        {
            var v = vassals[i];
            rows[i] = new AllegianceVassalRow(v.Guid, FullName(v), AllegianceText.Of(VassalExperiencePassedUp, "VALUE", v.CpTithed), !v.LoggedIn);
        }

        return rows;
    }

    /// <summary>
    /// <c>UpdateSwearButton</c> (11.6096 0x00490BC0): Normal when the player has no patron and the selection is someone else, a player (the object's virtual slot 4, read as <c>ACCWeenieObject::IsPlayer</c>:
    /// an inference, the vtable is not in the decompile) and not in the profile; else Ghosted.
    /// </summary>
    public static bool SwearEnabled(AllegianceProfile? profile, uint player, uint selected, bool selectedIsPlayer) =>
        profile?.PatronOf(player) is null && selected != 0 && selected != player && selectedIsPlayer && !(profile?.Contains(selected) ?? false);

    /// <summary><c>UpdateBreakButton</c> (11.6096 0x00490CB0): Normal when the player has a patron.</summary>
    public static bool BreakEnabled(AllegianceProfile? profile, uint player) => profile?.PatronOf(player) is not null;

    /// <summary>The Kick button: Normal when a vassal row is selected (<c>Update</c> 0x00492950 and the list's selection message).</summary>
    public static bool KickEnabled(uint selectedVassal) => selectedVassal != 0;

    /// <summary>
    /// The three talk-focus enables the window sets (<c>gmCCommunicationSystem::SetTalkFocusEnabled</c>, 11.6096 0x00589EB0): Patron (4) when the patron is logged in, Monarch (5) when the monarch is not the
    /// player and is logged in, Vassals (6) when any vassal is logged in.
    /// </summary>
    public static (bool Patron, bool Monarch, bool Vassals) TalkFocus(AllegianceProfile? profile, uint player)
    {
        if (profile is null)
        {
            return (false, false, false);
        }

        var patron = profile.PatronOf(player);
        var monarch = profile.Monarch;
        return (patron is { LoggedIn: true }, monarch is not null && monarch.Guid != player && monarch.LoggedIn, profile.VassalsOf(player).Any(static v => v.LoggedIn));
    }
}
