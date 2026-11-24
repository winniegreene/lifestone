namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The player's character titles (<see cref="GameState.Titles"/>; retail-gap S15, docs/retail-ui.md section 23.2.1): the display title and the titles held, as retail's
/// <c>CharacterTitleTable</c> keeps them (<c>CharacterTitleTable::UnPack</c>, 11.6096 0x005C7E70). GameEvent 0x0029 CharacterTitle replaces it (ACE sends one at login, right after the
/// PlayerDescription: <c>Player_Networking.SendSelf</c>, @95ef426d); GameEvent 0x002B AddOrSetCharacterTitle adds a title at the list's head and may make it the display title, as
/// <c>gmCharacterTitleUI::RecvNotice_AddCharacterTitle</c> (0x0049AC00) and <c>RecvNotice_SetDisplayCharacterTitle</c> (0x0049AFC0) keep their copy; the world exit empties it.
/// </summary>
public sealed class CharacterTitleTable
{
    private readonly List<uint> _titles = [];

    /// <summary>True once a 0x0029 or a 0x002B arrived since the world was entered.</summary>
    public bool IsKnown { get; private set; }

    /// <summary>The display title (0 for none).</summary>
    public uint DisplayTitle { get; private set; }

    /// <summary>The titles held, in retail's list order (the 0x0029's order, each later title at the head).</summary>
    public IReadOnlyList<uint> Titles => _titles;

    /// <summary>Rises by one with every message that changed the table (the set-display action's answer is a rise after its send).</summary>
    public long Revision { get; private set; }

    /// <summary>True when <paramref name="title"/> is in the list.</summary>
    public bool Holds(uint title) => _titles.Contains(title);

    /// <summary>The 0x0029's table: the display title and the list replace what was held.</summary>
    internal void Replace(uint display, IEnumerable<uint> titles)
    {
        IsKnown = true;
        DisplayTitle = display;
        _titles.Clear();
        _titles.AddRange(titles);
        Revision++;
    }

    /// <summary>The add notice: a title not in the list goes to its head. Returns true when it was added.</summary>
    internal bool Add(uint title)
    {
        IsKnown = true;
        if (_titles.Contains(title))
        {
            return false;
        }

        _titles.Insert(0, title);
        return true;
    }

    /// <summary>The set-display notice: <paramref name="title"/> is the display title (a title not in the list goes to its head).</summary>
    internal void SetDisplay(uint title)
    {
        IsKnown = true;
        DisplayTitle = title;
        if (!_titles.Contains(title))
        {
            _titles.Insert(0, title);
        }
    }

    /// <summary>One message's change is counted once.</summary>
    internal void Touch() => Revision++;

    /// <summary>The world exit: unknown and empty. Returns true when it held anything.</summary>
    internal bool Clear()
    {
        var held = IsKnown;
        IsKnown = false;
        DisplayTitle = 0;
        _titles.Clear();
        if (held)
        {
            Revision++;
        }

        return held;
    }
}

/// <summary>What changed in <see cref="GameState.Titles"/>.</summary>
public enum CharacterTitleChange
{
    /// <summary>A 0x0029 replaced the table.</summary>
    Table,

    /// <summary>A 0x002B added a title to the list (<see cref="CharacterTitlesChanged.Title"/>).</summary>
    Added,

    /// <summary>A 0x002B made <see cref="CharacterTitlesChanged.Title"/> the display title.</summary>
    Display,

    /// <summary>The world exit emptied the table.</summary>
    Cleared,
}

/// <summary><see cref="GameState.Titles"/> changed (retail-gap S15): the titles tab and the stat header redraw.</summary>
/// <param name="Change">What changed.</param>
/// <param name="Title">The title added or displayed (the display title for <see cref="CharacterTitleChange.Table"/>; 0 for <see cref="CharacterTitleChange.Cleared"/>).</param>
public readonly record struct CharacterTitlesChanged(CharacterTitleChange Change, uint Title) : IGameEvent;
