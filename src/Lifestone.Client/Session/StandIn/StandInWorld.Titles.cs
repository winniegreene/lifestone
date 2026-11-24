// Re-expresses ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Player_Character.cs (AddTitle, HandleActionSetTitle) and Player_Networking.cs (SendSelf: the 0x0029 after
// the PlayerDescription) (AGPL-3.0) [with changes: the stand-in's titles are a visit's placeholder table, not a character's title book].
using System.Collections.Immutable;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.StandIn;

/// <summary>
/// The character titles the stand-in's player holds at world entry (retail-gap S15; <see cref="StandInVisit.Titles"/>): a placeholder table, so the offline shell's titles tab has rows.
/// </summary>
/// <param name="Display">The display title.</param>
/// <param name="Ids">The titles held, in the order the 0x0029 lists them.</param>
public sealed record StandInTitles(uint Display, ImmutableArray<uint> Ids)
{
    /// <summary>
    /// The offline shell's placeholder table (<c>TODO(s15-standin-titles)</c>): Adventurer (1, ACE's <c>CharacterTitle.Adventurer</c>, the display title) and Wayfarer (14, the last of
    /// ACE's starting titles), two ids of ACE's <c>ACE.Entity/Enum/CharacterTitle.cs</c>; which titles a character holds is the server's, these are the stand-in's.
    /// </summary>
    public static StandInTitles Placeholders { get; } = new(1, [1, 14]);
}

// Retail-gap S15: the title table at world entry and the set-display action.
internal sealed partial class StandInWorld
{
    private readonly List<uint> _titles = [];
    private uint _displayTitle;

    /// <summary>The set-display actions (0x002C) the stand-in took, in order (tests read it).</summary>
    internal List<uint> TitleSets { get; } = [];

    /// <summary>The placeholder note of the visit's titles.</summary>
    internal const string TitlesPlaceholder = "the stand-in's player holds the visit's placeholder titles (StandInTitles.Placeholders: real title ids, the table is the stand-in's own); ACE sends a character's title book";

    /// <summary>The 0x0029 at world entry (ACE's <c>GameEventCharacterTitle</c>: version 1, the display title, the ids).</summary>
    internal static CharacterTitleEvent TitleTable(StandInTitles titles) => new(1, titles.Display, titles.Ids);

    /// <summary>The stand-in's player holds <paramref name="titles"/> (the world entry's table): kept for the set-display action, the placeholder noted once.</summary>
    internal void HoldTitles(StandInTitles titles)
    {
        NotePlaceholder("s15-standin-titles", TitlesPlaceholder);
        _titles.Clear();
        _titles.AddRange(titles.Ids);
        _displayTitle = titles.Display;
        AnswerLog.Add("0029");
    }

    /// <summary>
    /// A SetDisplayCharacterTitle (0x002C): ACE's <c>HandleActionSetTitle</c> calls <c>AddTitle(title, true)</c> (Player_Character.cs 326-370): a title not held is added (the registry, then
    /// the transient "You have been granted a new title."), and a title that is not the display title becomes it; either sends GameEvent 0x002B (title, 1). The display title already: no answer.
    /// (ACE first drops a title its <c>CharacterTitle</c> enum does not define; the stand-in holds no copy of that enum, and the client never sends a title it lacks.)
    /// </summary>
    internal OutboundTicket SetDisplayTitle(uint title)
    {
        TitleSets.Add(title);
        var isNew = !_titles.Contains(title);
        if (isNew)
        {
            _titles.Add(title);
        }

        if (isNew || _displayTitle != title)
        {
            _displayTitle = title;
            Later(sink =>
            {
                AnswerLog.Add("002B");
                sink.OnAddOrSetCharacterTitle(Context(sink), Header(GameEventTypes.AddOrSetCharacterTitle), new AddOrSetCharacterTitleEvent(title, 1));
                if (isNew)
                {
                    sink.OnTransientString(Context(sink), Header(0x02EB), new TransientStringEvent("You have been granted a new title."));
                }
            });
        }

        return Ticket();
    }
}
