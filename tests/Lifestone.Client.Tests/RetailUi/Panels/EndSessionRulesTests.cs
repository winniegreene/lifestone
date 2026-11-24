using Lifestone.Client.Movement;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Ui;
using Lifestone.Data.World;
using Lifestone.Net.Diagnostics;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The retail UI's end of a session (<see cref="EndSessionRules"/>, through the log-off key <see cref="EndSessionKey"/>): retail's <c>gmGamePlayUI::UseTime</c> (11.6096 0x004EB030) refuses a log off
/// while the player's transient state lacks Contact with the spew-box line "Cannot log off while in mid-air.", checks each request once, and sends nothing more once a log off is under way. The
/// session is ACE's reducer and the real Action API over a fake network; the body is a fake bound to <c>Actions.Move</c>.
/// </summary>
public sealed class EndSessionRulesTests
{
    private static readonly RetailActivation Press = new(true, 1f, RetailToggleType.Impulse, 1, 0x80000000);

    private static (WorldActionRig Rig, View Session, Notices Notices, EndSessionKey Key, Body Body) Setup(bool bind = true)
    {
        var r = new WorldActionRig();
        var view = new View(r.H);
        var notices = new Notices();
        var body = new Body();
        if (bind)
        {
            r.Api.Move.Bind(body, runByDefault: false);
        }

        return (r, view, notices, new EndSessionKey(view, r.H.Log, () => notices), body);
    }

    private static int LogOffsSent(WorldActionRig r)
    {
        r.Tick();
        return r.H.Net.Of(FakeSendKind.LogOff).Count;
    }

    [Fact]
    public void In_contact_the_key_logs_off()
    {
        var (r, _, notices, key, _) = Setup();

        Assert.True(key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press));

        Assert.NotNull(key.Last);
        Assert.Equal(1, LogOffsSent(r));
        Assert.Equal(0, key.Refused);
        Assert.Empty(notices.Lines);
    }

    [Fact]
    public void Without_contact_the_key_is_refused_with_retails_spew_line_and_a_later_press_is_checked_again()
    {
        var (r, _, notices, key, body) = Setup();
        body.Contact = false;

        Assert.True(key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press));

        Assert.Null(key.Last);
        Assert.Equal(1, key.Refused);
        Assert.Equal(0, LogOffsSent(r));
        Assert.Equal([(UiNoticeRouter.SpewBoxTextType, "Cannot log off while in mid-air.")], notices.Lines);
        Assert.Contains(r.H.Log.Lines, static l => l.Contains("refused: the body has no ground contact", StringComparison.Ordinal));

        body.Contact = true; // landed: retail cleared m_doEndSession, so the next request is checked afresh
        Assert.True(key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press));
        Assert.NotNull(key.Last);
        Assert.Equal(1, LogOffsSent(r));
        Assert.Equal(2, key.Requests);
    }

    [Fact]
    public void Contact_on_unwalkable_ground_is_enough()
    {
        var (r, _, notices, key, body) = Setup();
        body.Ground = false; // a steep slope: Contact without OnWalkable (retail's rule reads Contact only)

        key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press);

        Assert.Equal(1, LogOffsSent(r));
        Assert.Empty(notices.Lines);
    }

    [Fact]
    public void With_no_controller_bound_the_key_logs_off()
    {
        var (r, _, notices, key, _) = Setup(bind: false);

        key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press);

        Assert.Equal(1, LogOffsSent(r));
        Assert.Empty(notices.Lines);
    }

    [Fact]
    public void The_action_APIs_LogOff_is_not_gated()
    {
        var (r, _, notices, _, body) = Setup();
        body.Contact = false;

        Assert.NotNull(r.Api.LogOff(ActionSource.Automation)); // the autopilot, the MCP and the tools panel: Lifestone's own, ACE has no airborne rule

        Assert.Equal(1, LogOffsSent(r));
        Assert.Empty(notices.Lines);
    }

    [Fact]
    public void A_second_request_while_logging_off_sends_nothing()
    {
        var (r, view, notices, key, _) = Setup();

        key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press);
        var first = key.Last;
        Assert.Equal(1, LogOffsSent(r));
        Assert.True(EndSessionRules.Ending(view));

        key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press); // the key again
        Assert.Null(EndSessionRules.EndSession(view, notices, r.H.Log, ActionSource.Client, "the logout confirmation", out var refused)); // and the panel's Yes

        Assert.False(refused);
        Assert.Same(first, key.Last);
        Assert.Equal(1, LogOffsSent(r));
        Assert.Empty(notices.Lines);
        Assert.Contains(r.H.Log.Lines, static l => l.Contains("already under way", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, 1, 0)]
    [InlineData(false, 0, 1)]
    public void An_unplaced_body_is_judged_by_its_contact_alone(bool contact, int sent, int refusals)
    {
        // The rule reads InContact only; what the controller answers for a body in the lost cell is ServerPositionPolicyTests'.
        var (r, _, notices, key, body) = Setup();
        body.IsPlaced = false;
        body.Contact = contact;

        key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press);

        Assert.Equal(sent, LogOffsSent(r));
        Assert.Equal(refusals, notices.Lines.Count);
        Assert.DoesNotContain(r.H.Log.Lines, static l => l.Contains("TODO(s19-logoff-unplaced)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_refused_press_after_a_finished_log_off_reports_no_new_log_off()
    {
        // The live runners read Sent, not Requests: a press refused in mid-air counts as a request but leaves Last on the earlier, finished log off.
        var (r, _, _, key, body) = Setup();
        key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press);
        var first = key.Last;
        Assert.Equal(1, LogOffsSent(r));
        r.Tick(31); // the log off times out (ActionPolicy.LogOffSeconds): its handle completes
        Assert.True(first!.IsCompleted);

        body.Contact = false;
        key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press);

        Assert.Equal(2, key.Requests);
        Assert.Equal(1, key.Sent);
        Assert.Equal(1, key.Refused);
        Assert.Same(first, key.Last);
        Assert.Single(r.H.Net.Of(FakeSendKind.LogOff));
    }

    [Fact]
    public void While_the_logout_question_is_open_the_key_sends_nothing_and_the_questions_Yes_logs_off()
    {
        // gmGamePlayUI::RecvNotice_EndCharacterSession (11.6096 0x004ECB30) opens the question with the end requested and not confirmed, so the next UseTime (0x004EB030) sets m_endingSession
        // without ending; the key's HandleKeyPress (0x004EAA80) request is then skipped until RecvNotice_CloseDialog (0x004EB180) clears the flag. The G6 shell rig's session sits at character
        // select, where the key is not taken, so the question is a flag here and its Yes is EndSessionRules' confirmation path.
        var r = new WorldActionRig();
        var view = new View(r.H);
        var notices = new Notices();
        r.Api.Move.Bind(new Body(), runByDefault: false);
        var open = true;
        var key = new EndSessionKey(view, r.H.Log, () => notices, () => open);

        Assert.True(key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press));

        Assert.Equal(0, LogOffsSent(r));
        Assert.Equal(1, key.HeldByQuestion);
        Assert.Equal(0, key.Sent);
        Assert.Null(key.Last);
        Assert.Contains(r.H.Log.Lines, static l => l.Contains("while the logout confirmation is open", StringComparison.Ordinal));

        open = false; // Yes closes the question and ends the session
        Assert.NotNull(EndSessionRules.EndSession(view, notices, r.H.Log, ActionSource.Client, "the logout confirmation", out var refused));
        Assert.False(refused);
        Assert.Equal(1, LogOffsSent(r));
        Assert.Empty(notices.Lines);
    }

    [Fact]
    public void Out_of_the_world_the_key_is_not_taken()
    {
        var r = new WorldActionRig(present: false);
        var key = new EndSessionKey(new View(r.H), r.H.Log);

        Assert.False(key.OnInputAction(EndSessionKey.InputMap, EndSessionKey.Action, Press));
        Assert.Equal(0, key.Requests);
    }

    private sealed class Notices : IUiNoticeSink
    {
        public List<(int Type, string Text)> Lines { get; } = [];

        public void DisplayStringInfo(int textType, in UiStringRef text) => Lines.Add((textType, text.Literal ?? text.ToString()));
    }

    /// <summary>A body whose contact, walkable ground and placement the test sets.</summary>
    internal sealed class Body : IPlayerMovementIntents
    {
        public bool Contact { get; set; } = true;

        public bool Ground { get; set; } = true;

        public bool IsPlaced { get; set; } = true;

        public CellFrame Position => default;

        public bool OnGround => Contact && Ground;

        public bool InContact => Contact;

        public bool Placed => IsPlaced;

        public void HandleCommand(uint command, bool start, float speed = 1f)
        {
        }

        public void SetHoldRun(bool on)
        {
        }

        public void SetHoldSidestep(bool on)
        {
        }

        public void ToggleAutoRun()
        {
        }

        public void CommenceJump(double now)
        {
        }

        public void DoJump(double now)
        {
        }
    }

    private sealed class View(ActionHarness h) : IGameSessionView
    {
        public GameState State => h.State;

        public IEventBus Events => h.R.Bus;

        public IActionApi Actions => h.Api;

        public PlayerTools Tools => null!;

        public SessionClock Clock => h.R.Clock;

        public ActionLog ActionLog => h.ActionLog;

        public LinkStats Link => default;
    }
}
