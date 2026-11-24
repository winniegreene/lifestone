using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// The player's character titles (retail-gap S15, docs/retail-ui.md section 23.2.1): <see cref="GameState.Titles"/> from GameEvent 0x0029 CharacterTitle and GameEvent 0x002B
/// AddOrSetCharacterTitle, kept as retail's notices keep the titles tab's copy.
/// </summary>
/// <remarks>
/// <para><b>The table</b> (<c>CM_Social::DispatchUI_CharacterTitleTable</c>, 11.6096 0x006A6CB0; <c>CharacterTitleTable::UnPack</c> 0x005C7E70 skips the version word): the display title
/// and the list replace what was held, in the message's order; <c>gmCharacterTitleUI::RecvNotice_UpdateCharacterTitleTable</c> (0x0049AFA0) copies the whole table.</para>
/// <para><b>One title</b> (<c>ClientUISystem::Handle_Social__AddOrSetCharacterTitle</c>, 0x00565000): the add notice first (<c>RecvNotice_AddCharacterTitle</c>, 0x0049AC00: a title not in the
/// list goes to its head; one already held changes nothing), then, when the set-as-display word is non-zero, the set-display notice (<c>RecvNotice_SetDisplayCharacterTitle</c>,
/// 0x0049AFC0: the display title, and a title not in the list at its head). A 0x002B before any 0x0029 works on the empty table, as retail's notices work on the default one.</para>
/// <para>Title 0 is kept as retail keeps it (no row is drawn for it). The world exit empties the table.</para>
/// </remarks>
internal sealed partial class GameStateReducer
{
    /// <summary>GameEvent 0x0029: the table is replaced (still counted as a login notice).</summary>
    public void OnCharacterTitle(in InboundContext context, in GameEventHeader header, CharacterTitleEvent message)
    {
        var titles = message.Titles.IsDefault ? [] : message.Titles;
        if (++_characterTitles == 1)
        {
            _log.Info(SessionLog.Category, "GameEvent 0x0029 CharacterTitle: applied (the titles tab and the stat header read it); later ones are counted too", new LogField("count", _characterTitles), new LogField("entries", titles.Length));
        }

        _state.Titles.Replace(message.CharacterTitleId, titles);
        Changed();
        _log.Info(SessionLog.Category, "the character title table arrived", new LogField("display", message.CharacterTitleId), new LogField("titles", string.Join(",", titles)));
        Publish(new CharacterTitlesChanged(CharacterTitleChange.Table, message.CharacterTitleId));
    }

    /// <summary>GameEvent 0x002B: the add, then the set-display when its word is non-zero.</summary>
    public void OnAddOrSetCharacterTitle(in InboundContext context, in GameEventHeader header, AddOrSetCharacterTitleEvent message)
    {
        var table = _state.Titles;
        var wasKnown = table.IsKnown;
        var added = table.Add(message.Title);
        var display = message.SetAsDisplay != 0;
        if (display)
        {
            table.SetDisplay(message.Title);
        }

        if (!added && !display && wasKnown)
        {
            _log.Info(SessionLog.Category, "a character title the table already holds was added again: nothing changes (gmCharacterTitleUI::RecvNotice_AddCharacterTitle finds it in its list)", new LogField("title", message.Title));
            return;
        }

        table.Touch();
        Changed();
        _log.Info(SessionLog.Category, "a character title " + (added ? "was added" : "was already held") + (display ? " and is the display title" : string.Empty), new LogField("title", message.Title), new LogField("set_as_display", message.SetAsDisplay));
        if (added)
        {
            Publish(new CharacterTitlesChanged(CharacterTitleChange.Added, message.Title));
        }

        if (display)
        {
            Publish(new CharacterTitlesChanged(CharacterTitleChange.Display, message.Title));
        }
    }

    /// <summary>The world exit empties the table (called from <c>LeaveWorld</c>).</summary>
    private void ClearTitlesOnWorldExit()
    {
        if (_state.Titles.Clear())
        {
            Changed();
            Publish(new CharacterTitlesChanged(CharacterTitleChange.Cleared, 0));
        }
    }
}
