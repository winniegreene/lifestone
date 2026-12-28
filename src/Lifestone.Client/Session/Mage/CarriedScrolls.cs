using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The owner's ruling of 2026-12-11 (docs/autopilot-rules.md, "Scrolls she carries"): a scroll of a spell a scrivener sells that her book lacks is carried unread, never sold and never banked, and is read as soon as ACE lets her.
/// ACE's rule is <c>Player.CanReadScroll</c> and <c>magicSkillCheckMargin</c> (Player_Skills.cs, 50): <see cref="ResupplyRun.CanRead(PlayerQualities, MagicSchool, uint, out string)"/>, with the power read from the spell table here.
/// </summary>
public static class CarriedScrolls
{
    /// <summary>The spell a Writable item teaches (the wire's description, else the shop's row of its weenie), or null.</summary>
    /// <param name="item">The item.</param>
    public static uint? SpellOf(WorldObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return (item.ItemType & ResupplyRun.WritableType) == 0 ? null : item.Weenie.SpellId ?? ScrivenerCatalog.Default.Stock.ByScroll(item.Weenie.WeenieClassId)?.SpellId;
    }

    /// <summary>
    /// The owner's ruling of 2026-12-12: the reason a scroll is no business of hers, or null. A scroll of a spell whose school is not trained (<see cref="FociPlan.Trained"/>) is not picked up, not bought and not kept.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="q">Her qualities.</param>
    /// <param name="spells">The SpellTable; null or without the spell, nothing is judged.</param>
    public static string? UntrainedReason(WorldObject item, PlayerQualities q, IReadOnlyDictionary<uint, SpellInfo>? spells)
    {
        ArgumentNullException.ThrowIfNull(q);
        return SpellOf(item) is { } id && spells is not null && spells.TryGetValue(id, out var info) ? UntrainedReason(info, q) : null;
    }

    /// <summary>The same for a spell: its school and why it is not trained, or null when it is.</summary>
    /// <param name="info">The spell's row.</param>
    /// <param name="q">Her qualities.</param>
    public static string? UntrainedReason(SpellInfo info, PlayerQualities q)
    {
        ArgumentNullException.ThrowIfNull(info);
        return FociPlan.Trained(info.School, q) ? null : string.Create(CultureInfo.InvariantCulture, $"{info.Name} ({info.Id}) is a {info.School} scroll and {info.School} is not trained: no scroll of an untrained school is picked up, bought or kept (the owner, 2026-12-12)");
    }

    /// <summary>
    /// The scroll's state as carried: null when it is no unread scroll of a spell a scrivener sells (not a scroll, the book unread or holding the spell, no SpellTable row, or a school not trained: the owner's ruling of 2026-12-12); else whether ACE lets her read it now and the numbers.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="book">Her spellbook.</param>
    /// <param name="q">Her qualities (the current skills).</param>
    /// <param name="spells">The SpellTable.</param>
    /// <param name="info">The spell's row.</param>
    /// <param name="why">The skill, the power and the threshold, or the reason the skill could not be read.</param>
    public static LearnReason? Judge(WorldObject item, Spellbook book, PlayerQualities q, IReadOnlyDictionary<uint, SpellInfo>? spells, out SpellInfo? info, out string why)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(q);
        (info, why) = (null, string.Empty);
        if (SpellOf(item) is not { } id || !book.IsKnown || book.Knows(id) || spells is null || !spells.TryGetValue(id, out info) || ScrivenerCatalog.Default.Stock.Spell(id) is null || !FociPlan.Trained(info.School, q))
        {
            return null;
        }

        return ResupplyRun.CanRead(q, info.School, info.Power, out why);
    }

    /// <summary>The sale's and the bank's keep reason for a scroll carried unread, or null; null for a spell outside her kit (<see cref="ScrollKeepRule.OutsideKit"/>), which no rule carries or picks up to be read.</summary>
    /// <param name="item">The item.</param>
    /// <param name="book">Her spellbook.</param>
    /// <param name="q">Her qualities.</param>
    /// <param name="spells">The SpellTable.</param>
    /// <param name="role">Whose kit (<see cref="ScrollKeepRule.OutsideKit"/>).</param>
    public static string? KeepReason(WorldObject item, Spellbook book, PlayerQualities q, IReadOnlyDictionary<uint, SpellInfo>? spells, CharacterRole? role = null)
    {
        if (Judge(item, book, q, spells, out var info, out var why) is not { } read || ScrollKeepRule.OutsideKit(info!, role) is not null)
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture, $"scroll of {info!.Name} ({info.Id}) carried unread, {(read == LearnReason.None ? "readable now" : "not readable yet")} ({why}): never sold or banked, read as soon as ACE lets her (the owner, 2026-12-11)");
    }
}
