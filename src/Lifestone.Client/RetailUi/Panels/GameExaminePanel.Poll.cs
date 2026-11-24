using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// gmExaminationUI's two ids, the busy count, the re-ask and the selection (docs/retail-ui.md section 23, "The re-ask, the creature view and the words"): RecvNotice_ExamineObject (11.6096 0x004ABB30) makes the id the awaited
// one and raises the busy count when nothing was awaited; SetAppraiseInfo (0x004ADE60) takes an answer for the awaited or the current id; UseTime (0x004AB8B0) re-asks a creature every 0.75 s out of peace; and
// RecvNotice_SelectionChanged (0x004AB750) follows the selection. The frame listener lives as long as the panel, as retail's PostInit (0x004ADA20) registers global message 3 once.
public sealed partial class GameExaminePanel
{
    private readonly PollTick _tick;
    private bool _tickRegistered;
    private double _nextPoll;
    private uint _lastSelected;
    private IdentifyHandle? _lastPoll;
    private bool _busyHeld;
    private uint _lastItemFill;

    /// <summary>The id asked about and not yet answered (<c>awaiting_appraisal_ID</c>), 0 for none.</summary>
    public uint AwaitingGuid { get; private set; }

    /// <summary>The id whose answer the window shows (<c>current_appraisal_ID</c>), 0 before the first answer.</summary>
    public uint CurrentGuid { get; private set; }

    /// <summary>How many re-asks <c>UseTime</c> sent.</summary>
    public int Polls { get; private set; }

    /// <summary>The last re-ask sent, or null.</summary>
    public IdentifyHandle? LastPoll => _lastPoll;

    /// <summary>The selected object (<c>ACCWeenieObject::selectedID</c>, 0 for none), read each frame; the shell's seam gives the toolbar's selection. Null: the window does not follow the selection.</summary>
    public Func<uint>? SelectionSource { get; set; }

    /// <summary>The seam's wiring (GamePanels.S17): the selection to follow, and the creature view, which is attached to the host's viewport at the first creature answer.</summary>
    public void ConnectShell(Func<uint> selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        SelectionSource = selection;
        _lastSelected = selection();
        _viewWanted = true; // the view is handed to the host at the first creature answer
    }

    private void RegisterTick()
    {
        if (!_tickRegistered)
        {
            _tickRegistered = true;
            _context.Manager.RegisterForGlobalMessage(_tick, UiGlobalMessageIds.Frame);
        }
    }

    private void UnregisterTick()
    {
        if (_tickRegistered)
        {
            _tickRegistered = false;
            _context.Manager.UnregisterForGlobalMessage(_tick, UiGlobalMessageIds.Frame);
        }
    }

    /// <summary><c>RecvNotice_ExamineObject</c>: the busy count goes up when nothing was awaited, the id becomes the awaited one and the current id clears.</summary>
    private void Await(uint guid)
    {
        if (!_busyHeld) // retail: when nothing was awaited; a wait the action layer ended has released its count already
        {
            _busyHeld = true;
            _context.Manager.Busy.Increment();
        }

        AwaitingGuid = guid;
        CurrentGuid = 0;
    }

    /// <summary>The awaited answer came, or the wait ended without one: the busy count goes down (<c>DecrementBusyCount</c>, 11.6096 0x00565630).</summary>
    private void ReleaseBusy()
    {
        if (_busyHeld)
        {
            _busyHeld = false;
            _context.Manager.Busy.Decrement();
        }
    }

    /// <summary>
    /// Which answer <paramref name="guid"/> is: true for the awaited one (a first answer: the awaited id clears, the busy count goes down, the id becomes current), false for the current one (a re-ask's), null for neither (ignored).
    /// </summary>
    private bool? Accept(uint guid)
    {
        if (guid == 0)
        {
            return null;
        }

        if (guid == AwaitingGuid)
        {
            AwaitingGuid = 0;
            ReleaseBusy();
            CurrentGuid = guid;
            return true;
        }

        return guid == CurrentGuid ? false : null;
    }

    /// <summary>The frame: the teardown when the window was deleted, the awaited Identify that ended unanswered, the re-ask, the selection, the creature view's animation and the spell window's icons and marks. Allocation-free unless it logs.</summary>
    private void OnFrame()
    {
        if (_window.IsDeleted)
        {
            Dispose(); // the shell ended (a log off): the panel would otherwise hear the next login's answers
            return;
        }

        var now = _context.Manager.Now;
        if (_busyHeld && AwaitingGuid != 0 && LastIdentify is { IsCompleted: true } awaited && awaited.Result is null)
        {
            // The action layer refused the Identify or it timed out: retail's wait cannot end that way, but the busy count must not stay up (a Lifestone guard). The id stays awaited, so a late answer still fills the window.
            _context.Manager.Services.Log.Warn("retailui", string.Create(CultureInfo.InvariantCulture, $"examine: the Identify of 0x{AwaitingGuid:X8} ended without an answer ({awaited.Outcome}); the busy count is released"));
            ReleaseBusy();
        }

        var combatMode = _context.Session.State.Self.Qualities.CombatMode;
        if (ExaminePollRules.PollDue(_window.Visible, now, _nextPoll, combatMode))
        {
            if (ExaminePollRules.PollAsks(Kind, CurrentGuid))
            {
                if (_lastPoll is null || _lastPoll.IsCompleted)
                {
                    _lastPoll = _context.Session.Actions.Identify(CurrentGuid, ActionSource.Ui);
                    Polls++;
                    _context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"examine poll guid=0x{CurrentGuid:X8} mode={combatMode} polls={Polls}"));
                }
                else
                {
                    _context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"examine poll skipped guid=0x{CurrentGuid:X8}: the last re-ask is unanswered"));
                }
            }

            _nextPoll = now + ExaminePollRules.PollSeconds;
        }

        if (SelectionSource is { } source)
        {
            var selected = source();
            var follow = ExaminePollRules.Follow(_window.Visible, selected, _lastSelected, ShownGuid, AwaitingGuid);
            _lastSelected = selected;
            if (follow == ExamineFollow.Examine)
            {
                Open(selected);
            }
            else if (follow == ExamineFollow.Hide)
            {
                Close();
            }
        }

        if (_window.Visible && Kind == ExamineKind.Creature)
        {
            AdvanceView(now);
        }

        if (_spellPending || _pendingSpellIcons.Count > 0 || _componentsDirty)
        {
            RetrySpellIcons();
        }
    }

    /// <summary>A NotFound answer to a re-ask (ACE's empty reply for an object it no longer has): the window keeps what it shows (a Lifestone guard; retail flips to an empty item page while the client still holds the object).</summary>
    private void KeepOnNotFound(uint guid) =>
        _context.Manager.LogOnce("examine:notfound:" + guid.ToString("X8", CultureInfo.InvariantCulture), LogSeverity.Info, $"examine: the server no longer knows 0x{guid:X8}; the window keeps its last answer");

    /// <summary>The item text's scroll: to the top for a new object (<c>ItemExamineUI::SetAppraiseInfo</c> 0x004B7ED0's <c>is_new</c>), else where it was.</summary>
    private bool IsNewItem(uint guid)
    {
        var isNew = guid != _lastItemFill;
        _lastItemFill = guid;
        return isNew;
    }

    private sealed class PollTick(GameExaminePanel panel) : IUiGlobalListener
    {
        public void ListenToGlobalMessage(uint messageId, int data)
        {
            if (messageId == UiGlobalMessageIds.Frame)
            {
                panel.OnFrame();
            }
        }
    }
}
