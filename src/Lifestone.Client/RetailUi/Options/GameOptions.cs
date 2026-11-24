using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// The character's options, retail's <c>CPlayerModule</c> (docs/retail-ui.md section 21.8; M5 6 u1, D32): reads the two option words of <see cref="PlayerQualities"/> and changes one as
/// <c>CPlayerModule::OnChanged</c> (11.6096 0x0059B8F0) does: an auto-save option (<see cref="PlayerOptionDef.AutoSave"/>) goes at once as GameAction 0x0005
/// (<see cref="IActionApi.SetCharacterOption"/>); any other is set in the player's words at once (<see cref="IActionApi.SetSessionOption"/>) and marks the options unsaved, and the 0x01A1 block
/// with both words (<see cref="IActionApi.SetCharacterOptions"/>) carries it later: at the next option page's Apply (<see cref="Apply"/>, <c>PlayerOptionPage::SaveCurrentValues</c> 0x004F3370),
/// at the log off (<c>CPlayerSystem::LogOffCharacter</c> 0x005642C0) or <see cref="SaveDelaySeconds"/> after the first unsaved change (<see cref="UseTime"/>, <c>CPlayerModule::UseTime</c>
/// 0x0059B720). ACE stores the words and returns them in the next PlayerDescription, so an option set in one login is set in the next.
/// </summary>
/// <remarks>
/// IgnoreFellowshipRequests and FellowshipAutoAcceptRequests exclude each other: turning one on turns the other off, and that implied change is sent first, as retail's inner set runs before
/// the outer one's send. A 0x0005 is queued and the read model applies its bit when the tick sends it, so the class keeps the words it asked for (<c>_pending</c>) and answers <see cref="Get"/>
/// from them until the model holds them, or a description arrived, or a send was refused. An option whose owner has not built its effect (<see cref="PlayerOptionDef.Honoured"/> false) is
/// still set and sent; changing it logs <c>TODO(g6-option-effects)</c> once per option.
/// </remarks>
public sealed class GameOptions : IDisposable
{
    /// <summary>The seconds an unsaved change waits for the 0x01A1 block (the literal in <c>CPlayerModule::UseTime</c> 0x0059B720, measured from the first change since the last block).</summary>
    public const double SaveDelaySeconds = 480.0;

    private readonly IGameSessionView _session;
    private readonly ILogSink _log;
    private readonly IDisposable _subscription;
    private readonly HashSet<string> _effectTodoLogged = [];
    private readonly IDisposable _logOffSave;
    private (uint One, uint Two)? _pending;
    private (uint One, uint Two) _known;
    private bool _settingLocally;
    private double _firstUnsaved;

    /// <summary>The options over <paramref name="session"/>; every log off saves them first (<see cref="IActionApi.BeforeLogOff"/>).</summary>
    public GameOptions(IGameSessionView session, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        _session = session;
        _log = log;
        _known = (session.State.Self.Qualities.CharacterOptions1, session.State.Self.Qualities.CharacterOptions2);
        _subscription = session.Events.Subscribe<QualitiesChanged>(OnQualitiesChanged);
        _logOffSave = session.Actions.BeforeLogOff(() => Save(force: false, "the log off (CPlayerSystem::LogOffCharacter 0x005642C0)"));
    }

    /// <summary>Told after an option changed (retail's <c>RecvNotice_PlayerOptionChanged</c>); carries the option.</summary>
    public event Action<PlayerOptionDef>? Changed;

    /// <summary>How many options the player changed.</summary>
    public int ChangeCount { get; private set; }

    /// <summary>How many 0x01A1 blocks (both words) were sent.</summary>
    public int SendCount { get; private set; }

    /// <summary>How many single options (GameAction 0x0005) were sent.</summary>
    public int SingleSendCount { get; private set; }

    /// <summary>True while a change set in the player's words waits for the 0x01A1 block (retail's <c>m_bDirty</c>).</summary>
    public bool Unsaved { get; private set; }

    /// <summary>When the waiting change goes by itself (<see cref="SaveDelaySeconds"/> after the first one, on the session's clock); null with nothing waiting.</summary>
    public double? SaveDueAt => Unsaved ? _firstUnsaved + SaveDelaySeconds : null;

    /// <summary>True when the player's options ask for the side-by-side vitals.</summary>
    public bool SideBySideVitals => Get(PlayerOptionTable.SideBySideVitals);

    /// <summary>True when the vivid targeting indicator is on (the bit the indicator reads).</summary>
    public bool VividTargetingIndicator => Get(PlayerOptionTable.VividTargetingIndicator);

    /// <summary>The option's value now (<c>PlayerModule::GetOption</c>): the words the player asked for while a 0x0005 is on its way, else the model's.</summary>
    public bool Get(PlayerOptionDef option)
    {
        ArgumentNullException.ThrowIfNull(option);
        return (Word(option.Word) & option.Mask) != 0;
    }

    /// <summary>Sets one option (<c>PlayerModule::SetOption</c>: a toggle key, the combat window's boxes, the window locks); a non-auto-save one waits for the next save.</summary>
    public bool TrySet(PlayerOptionDef option, bool value)
    {
        ArgumentNullException.ThrowIfNull(option);
        return Set([(option, value)]);
    }

    /// <summary>Flips one option (a toggle key, <c>CPlayerSystem::OnAction</c> 0x00562600: the setter with the negation of the getter).</summary>
    public bool Toggle(PlayerOptionDef option)
    {
        ArgumentNullException.ThrowIfNull(option);
        return TrySet(option, !Get(option));
    }

    /// <summary>
    /// An option page's Apply (<c>PlayerOptionPage::SaveCurrentValues</c> 0x004F3370): the changes waiting from before go first in one 0x01A1 (<see cref="SaveToServer"/>), then every change
    /// is set, so this Apply's own non-auto-save changes wait for the next save. False, with nothing changed, only when the change cannot be made at once (a non-auto-save change out of the world
    /// or before the description, or the first 0x0005 refused).
    /// </summary>
    public bool Apply(IReadOnlyList<(PlayerOptionDef Option, bool Value)> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        Save(force: false, "an option page's Apply (PlayerOptionPage::SaveCurrentValues 0x004F3370)");
        return Set(changes);
    }

    /// <summary>
    /// <c>CPlayerModule::SaveToServer</c> (0x0059B670): sends the 0x01A1 block with both words when a change waits, or always with <paramref name="force"/>; nothing waits afterwards. False when
    /// the Action API refused the block at once (the change keeps waiting).
    /// </summary>
    public bool SaveToServer(bool force) => Save(force, "a save");

    /// <summary><c>CPlayerModule::UseTime</c> (0x0059B720): the waiting change goes once <see cref="SaveDelaySeconds"/> have passed since the first one. The shell calls it each frame.</summary>
    public void UseTime()
    {
        if (Unsaved && _session.Clock.Now >= _firstUnsaved + SaveDelaySeconds)
        {
            Save(force: false, $"{SaveDelaySeconds:0} s after the first unsaved change (CPlayerModule::UseTime 0x0059B720)");
        }
    }

    // PlayerModule::SetOption for each change, with the fellowship exclusion, then CPlayerModule::OnChanged's sends. An option already at its value is not a change.
    private bool Set(IReadOnlyList<(PlayerOptionDef Option, bool Value)> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var words = (One: Word(1), Two: Word(2));
        var changed = new List<PlayerOptionDef>();
        foreach (var (option, value) in changes)
        {
            if (Bit(words, option) == value)
            {
                continue;
            }

            if (value && Excluded(option) is { } other && Bit(words, other))
            {
                words = WithBit(words, other, false); // CPlayerModule::OnChanged: the inner set runs, and sends, before the outer one's own send
                changed.Remove(other);
                changed.Add(other);
            }

            words = WithBit(words, option, value);
            changed.Remove(option);
            changed.Add(option);
        }

        if (changed.Count == 0)
        {
            return true;
        }

        // A 0x0005 carries the id and the value, so it goes to the Action API, which says whether it may leave; a change that waits for the 0x01A1 needs both words known.
        if (changed.Exists(static o => !o.AutoSave) && WordsMissing() is { } missing)
        {
            _log.Warn("options", $"the options were not set: {missing}");
            return false;
        }

        // The options that wait for the block are the player's at once, as retail's PlayerModule holds them: every reader of the words follows.
        _settingLocally = true;
        try
        {
            foreach (var option in changed)
            {
                if (!option.AutoSave)
                {
                    _session.Actions.SetSessionOption(option.Word, option.Mask, Bit(words, option));
                }
            }
        }
        finally
        {
            _settingLocally = false;
        }

        if (changed.Exists(static o => !o.AutoSave) && !Unsaved)
        {
            Unsaved = true;
            _firstUnsaved = _session.Clock.Now; // OnChanged stamps the first change only
        }

        var q = _session.State.Self.Qualities;
        _known = (q.CharacterOptions1, q.CharacterOptions2);
        var handles = new List<ActionHandle>();
        string? sentWhat = null;
        var refusedFrom = -1;
        for (var i = 0; i < changed.Count; i++)
        {
            var option = changed[i];
            if (!option.AutoSave)
            {
                continue;
            }

            var handle = _session.Actions.SetCharacterOption(option.Id, Bit(words, option), ActionSource.Ui);
            if (!Accepted(handle, handles, option.Name + " (GameAction 0x0005)", ref sentWhat))
            {
                refusedFrom = i;
                break;
            }

            SingleSendCount++;
        }

        if (refusedFrom >= 0)
        {
            // The refused 0x0005 and the ones after it never leave: their options keep their values.
            for (var i = changed.Count - 1; i >= refusedFrom; i--)
            {
                if (changed[i].AutoSave)
                {
                    words = WithBit(words, changed[i], !Bit(words, changed[i]));
                    changed.RemoveAt(i);
                }
            }

            if (changed.Count == 0)
            {
                return false;
            }
        }

        return Finish(words, changed, handles);
    }

    // The read model holds both words once the description arrived in the world (the conditions the Action API's 0x01A1 refuses on).
    private string? WordsMissing()
    {
        var state = _session.State;
        if (!state.IsInWorld || state.Self.Guid == 0)
        {
            return "not in the world";
        }

        return state.Self.Qualities.IsKnown ? null : "the player description has not arrived";
    }

    private bool Save(bool force, string why)
    {
        if (!Unsaved && !force)
        {
            return true;
        }

        var (one, two) = (Word(1), Word(2));
        var handle = _session.Actions.SetCharacterOptions(one, two, ActionSource.Ui);
        if (handle.IsCompleted && Refusal(handle) is { } refusal)
        {
            _log.Warn("options", $"the options block (GameAction 0x01A1) was not sent at {why}: {refusal}; the change waits for the next save");
            return false;
        }

        Unsaved = false;
        SendCount++;
        _log.Info("options", $"the options block (GameAction 0x01A1) goes at {why}: 0x{one:X8} 0x{two:X8}");
        if (!handle.IsCompleted)
        {
            handle.Completed += OnSaveCompleted;
        }

        return true;
    }

    // A block the tick refused never left: the change waits again, from now.
    private void OnSaveCompleted(ActionHandle handle)
    {
        if (Refusal(handle) is not { } refusal)
        {
            return;
        }

        _log.Warn("options", $"the options block (GameAction 0x01A1) was not sent: {refusal}; the change waits for the next save");
        if (!Unsaved)
        {
            Unsaved = true;
            _firstUnsaved = _session.Clock.Now;
        }
    }

    // True when the send was accepted (it goes with the tick); a refusal at once is logged, as a warning naming the sends already accepted when there were some.
    private bool Accepted(ActionHandle handle, List<ActionHandle> handles, string what, ref string? sentWhat)
    {
        if (handle.IsCompleted && Refusal(handle) is { } refusal)
        {
            _log.Warn("options", sentWhat is null
                ? $"the options were not sent: {refusal}"
                : $"{what} was not sent ({refusal}) after {sentWhat} was accepted: the server gets only part of the change");
            return false;
        }

        handles.Add(handle);
        sentWhat = sentWhat is null ? what : sentWhat + ", " + what;
        return true;
    }

    private bool Finish((uint One, uint Two) words, List<PlayerOptionDef> changed, List<ActionHandle> handles)
    {
        if (handles.Count > 0 || _pending is not null)
        {
            _pending = words; // a 0x0005 is on its way (this one or an earlier one): the readers answer from the asked words until the model holds them
        }

        foreach (var handle in handles)
        {
            if (!handle.IsCompleted)
            {
                handle.Completed += h => OnSendCompleted(h, changed); // a refusal comes with the tick (not in the world, no description yet)
            }
        }

        // _known holds the model's words: when the tick applies a 0x0005, OnQualitiesChanged tells its option again, so a reader of the model follows (M5 6 k1 found the vitals did not).
        foreach (var option in changed)
        {
            ChangeCount++;
            var on = Bit(words, option);
            _log.Info("options", $"option {option.Name} is {(on ? "on" : "off")}; {(option.AutoSave ? "sent in GameAction 0x0005" : "set, to go in the next GameAction 0x01A1")}");
            if (!option.Honoured && _effectTodoLogged.Add(option.Name))
            {
                _log.Warn("options", $"TODO(g6-option-effects): the option {option.Name} is set and sent; its client effect is {option.Owner}'s and is not built in this tree ({option.Effect})");
            }

            Changed?.Invoke(option);
        }

        return true;
    }

    // CPlayerModule::OnChanged (0x0059B8F0): IgnoreFellowshipRequests turned on turns FellowshipAutoAcceptRequests off, and the reverse.
    private static PlayerOptionDef? Excluded(PlayerOptionDef option) =>
        option == PlayerOptionTable.IgnoreFellowshipRequests ? PlayerOptionTable.FellowshipAutoAcceptRequests
        : option == PlayerOptionTable.FellowshipAutoAcceptRequests ? PlayerOptionTable.IgnoreFellowshipRequests
        : null;

    private static bool Bit((uint One, uint Two) words, PlayerOptionDef option) => ((option.Word == 1 ? words.One : words.Two) & option.Mask) != 0;

    private static (uint One, uint Two) WithBit((uint One, uint Two) words, PlayerOptionDef option, bool on)
    {
        if (option.Word == 1)
        {
            words.One = on ? words.One | option.Mask : words.One & ~option.Mask;
        }
        else
        {
            words.Two = on ? words.Two | option.Mask : words.Two & ~option.Mask;
        }

        return words;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _subscription.Dispose();
        _logOffSave.Dispose();
    }

    private static string? Refusal(ActionHandle handle) => handle.Outcome is { Kind: ActionOutcomeKind.Refused } o ? o.Detail : null;

    // A 0x0005 the tick refused: its bit never left, so the overlay ends and the readers read the model's words again.
    private void OnSendCompleted(ActionHandle handle, List<PlayerOptionDef> changed)
    {
        if (Refusal(handle) is not { } refusal)
        {
            return;
        }

        _pending = null;
        var q = _session.State.Self.Qualities;
        _known = (q.CharacterOptions1, q.CharacterOptions2); // an earlier send of the Apply may have been applied: the model is the truth from here
        _log.Warn("options", $"the options were not sent: {refusal}");
        foreach (var option in changed)
        {
            Changed?.Invoke(option);
        }
    }

    // The model took the words (the tick sent them, a description arrived, or a waiting change was set): every option whose bit differs from the words last seen is told as changed (the server's
    // description after a login, the stand-in's answer), so the vitals follow without anyone calling Apply.
    private void OnQualitiesChanged(in QualitiesChanged change)
    {
        if (_settingLocally || change.Change is not (QualityChange.Options or QualityChange.Description))
        {
            return; // Set tells its own options once they are all set
        }

        var q = _session.State.Self.Qualities;
        var now = (One: q.CharacterOptions1, Two: q.CharacterOptions2);
        if (change.Change == QualityChange.Description || _pending == now)
        {
            _pending = null; // the server's truth, or the model holds every word asked: with several sends in one Apply, the first one's apply must not end the overlay
        }
        else if (_pending is not null)
        {
            return; // a send of the same Apply is still on its way: the readers keep the asked words and are told once the model holds them all
        }

        var before = _known;
        _known = now;
        if (now == before)
        {
            return;
        }

        foreach (var option in PlayerOptionTable.Every)
        {
            var was = ((option.Word == 1 ? before.One : before.Two) & option.Mask) != 0;
            var isNow = ((option.Word == 1 ? now.One : now.Two) & option.Mask) != 0;
            if (was != isNow)
            {
                Changed?.Invoke(option);
            }
        }
    }

    private uint Word(int word)
    {
        if (_pending is { } pending)
        {
            return word == 1 ? pending.One : pending.Two;
        }

        var q = _session.State.Self.Qualities;
        return word == 1 ? q.CharacterOptions1 : q.CharacterOptions2;
    }
}
