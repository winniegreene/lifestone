using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Tools;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Diagnostics;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The AutoRepeatAttack option in the power bar's driver (docs/retail-ui.md section 23.8): a run repeats only with it (<c>ClientCombatSystem::ExecuteAttack</c> 0x0056C8C0), a selection change during a
/// person's repeating run cancels it (<c>RecvNotice_SelectionChanged</c> 0x0056CAD0), the five failure codes abort it (<c>HandleFailureEvent</c> 0x00572760, <c>Handle_Item__UseDone</c> 0x005656A0), and a
/// Host run sees none of those cancels.
/// </summary>
public sealed class AttackPowerDriverOptionTests
{
    private sealed class View(AttackRig rig) : IGameSessionView
    {
        public GameState State => rig.W.H.State;

        public IEventBus Events => rig.W.H.R.Bus;

        public IActionApi Actions => rig.Api;

        public PlayerTools Tools => rig.Api.Tools;

        public SessionClock Clock => rig.W.H.R.Clock;

        public ActionLog ActionLog => rig.W.H.ActionLog;

        public LinkStats Link => default;
    }

    private sealed class Notices : IPowerBarNotices
    {
        public float Level { get; private set; }

        public void Begin(PowerBarMode mode)
        {
        }

        public void SetLevel(PowerBarMode mode, float level) => Level = level;

        public void Finish(PowerBarMode mode)
        {
        }
    }

    private sealed class Rig : IDisposable
    {
        public Rig(bool autoRepeat, bool advanced = false)
        {
            Attack = new AttackRig();
            Attack.Creature(AttackRig.Reedshark, "Adult Reedshark");
            Attack.Mode(CombatModes.Melee);
            AutoRepeat = autoRepeat;
            Driver = new AttackPowerDriver(new View(Attack), new Notices(), () => Now, () => AttackRig.Reedshark, () => 0.5f, () => advanced, null, null, null, () => AutoRepeat);
        }

        public AttackRig Attack { get; }

        public AttackPowerDriver Driver { get; }

        public bool AutoRepeat { get; set; }

        public double Now { get; private set; } = 100.0;

        public int Melee => Attack.Net.Of(FakeSendKind.MeleeAttack).Count;

        // The CancelAttacks the driver asked for (the Action API queues each in the attack lane behind the attack it cancels).
        public int Cancels => Driver.Cancels;

        public void Advance(double seconds)
        {
            Now += seconds;
            Driver.Tick();
            Attack.Tick(seconds);
        }

        // A person's click: charged to the slider and sent.
        public void Click()
        {
            Driver.PressHeight(AttackHeight.Medium);
            Driver.ReleaseHeight(AttackHeight.Medium);
            Advance(0.5);
        }

        public void Dispose() => Driver.Dispose();
    }

    [Fact]
    public void With_the_option_off_a_swings_answer_ends_the_run_and_nothing_repeats()
    {
        using var r = new Rig(autoRepeat: false);
        r.Click();
        Assert.Equal(1, r.Melee);
        Assert.False(r.Driver.RepeatAttackInProgress);
        r.Attack.OwnMotion(AttackRig.SlashMed, AttackRig.Reedshark);
        r.Attack.Done(0);
        r.Advance(0.1);
        Assert.Equal(PowerBarMode.Undefined, r.Driver.Mode); // the bar is hidden after one swing
        Assert.False(r.Driver.Building);
        Assert.Equal(1, r.Melee);
    }

    [Fact]
    public void With_the_option_off_a_Host_run_is_not_repeating()
    {
        using var r = new Rig(autoRepeat: false);
        r.Attack.Api.Attack(AttackRig.Reedshark, AttackHeight.Medium, 0.4f, ActionSource.Host);
        r.Advance(0);
        r.Attack.OwnMotion(AttackRig.SlashMed, AttackRig.Reedshark);
        r.Attack.Done(0);
        Assert.Equal(PowerBarMode.Undefined, r.Driver.Mode);
    }

    [Fact]
    public void A_selection_change_between_two_swings_cancels_the_persons_repeating_run_once()
    {
        using var r = new Rig(autoRepeat: true);
        r.Click();
        r.Attack.OwnMotion(AttackRig.SlashMed, AttackRig.Reedshark);
        r.Attack.Done(0); // the swing is over; the run repeats at the server
        r.Attack.Commence(); // the next swing begins: no build, a reply pending
        Assert.True(r.Driver.RepeatAttackInProgress);
        Assert.False(r.Driver.Building);

        r.Driver.OnSelectionChanged();
        r.Advance(0);
        Assert.Equal(1, r.Cancels);
        r.Driver.OnSelectionChanged(); // the repeat is over but the reply is still pending: retail cancels again
        Assert.Equal(2, r.Cancels);
        r.Attack.Done(AttackRig.Over);
        r.Advance(0);
        Assert.Equal(2, r.Attack.Net.Kinds().Count(static k => k == FakeSendKind.CancelAttack)); // both went, in the attack lane, once the attack ended
        r.Driver.OnSelectionChanged(); // nothing goes now
        Assert.Equal(2, r.Cancels);
    }

    [Fact]
    public void On_the_advanced_bar_a_selection_change_cancels_only_once_the_server_has_commenced_the_swing()
    {
        // RecvNotice_SelectionChanged (0x0056CAD0) tests attackInProgress, which HandleCommenceAttackEvent (0x0056BA60) sets; ExecuteAttack sets only the response pending.
        using var r = new Rig(autoRepeat: true, advanced: true);
        r.Click();
        Assert.Equal(1, r.Melee);
        Assert.True(r.Driver.ResponsePending);
        Assert.False(r.Driver.AttackInProgress);
        r.Driver.OnSelectionChanged();
        r.Advance(0);
        Assert.Equal(0, r.Cancels); // sent, not yet commenced: retail does nothing

        r.Attack.Commence();
        r.Driver.OnSelectionChanged();
        r.Advance(0);
        Assert.Equal(1, r.Cancels);
    }

    [Fact]
    public void A_click_still_charging_to_the_slider_with_nothing_sent_is_not_cancelled_by_a_selection_change()
    {
        // The basic bar (mode 1) passes RecvNotice_SelectionChanged's first test, but none of AbortAutomaticAttack's four fields (0x0056BBD0) is up: no reply pending, no press, no attack, no repeat.
        using var r = new Rig(autoRepeat: true);
        r.Click();
        r.Attack.OwnMotion(AttackRig.SlashMed, AttackRig.Reedshark);
        r.Attack.Done(AttackRig.Over); // the person's first run is over
        r.Advance(0);
        Assert.Equal(1, r.Melee);

        r.Driver.PressHeight(AttackHeight.Medium);
        r.Driver.ReleaseHeight(AttackHeight.Medium); // the bar is below the slider's 0.5: it goes on charging
        Assert.True(r.Driver.Building);
        Assert.Equal(PowerBarMode.Combat, r.Driver.Mode);
        Assert.False(r.Driver.ResponsePending);
        r.Driver.OnSelectionChanged();
        Assert.Equal(0, r.Cancels);
        Assert.True(r.Driver.Building);
        r.Advance(0.6);
        Assert.Equal(2, r.Melee); // the click is sent when the bar reaches the slider
    }

    [Fact]
    public void A_selection_change_with_the_option_off_or_under_a_Host_run_sends_nothing()
    {
        using var off = new Rig(autoRepeat: false);
        off.Click();
        off.Driver.OnSelectionChanged();
        off.Advance(0);
        Assert.Equal(0, off.Cancels);

        using var host = new Rig(autoRepeat: true);
        host.Attack.Api.Attack(AttackRig.Reedshark, AttackHeight.Medium, 0.4f, ActionSource.Host);
        host.Advance(0);
        Assert.True(host.Driver.RepeatAttackInProgress);
        host.Driver.OnSelectionChanged();
        host.Attack.W.WeenieError(0x3E);
        host.Advance(0);
        Assert.Equal(0, host.Cancels); // the hunt's run is its own
    }

    [Fact]
    public void A_failure_code_aborts_a_repeating_run_and_another_code_does_not()
    {
        using var r = new Rig(autoRepeat: true);
        r.Click();
        r.Attack.W.WeenieError(0x0414);
        r.Advance(0);
        Assert.Equal(0, r.Cancels);
        r.Attack.W.WeenieError(0x3E); // YouAreTooTiredToDoThat
        r.Advance(0);
        Assert.Equal(1, r.Cancels);

        using var use = new Rig(autoRepeat: true);
        use.Click();
        use.Attack.W.UseDone(0x36); // ActionCancelled, in a UseDone
        use.Advance(0);
        Assert.Equal(1, use.Cancels);
    }

    [Fact]
    public void Escape_and_the_jump_cancel_as_retail_and_an_idle_abort_sends_nothing()
    {
        using var r = new Rig(autoRepeat: true);
        r.Driver.AbortAutomaticAttack();
        r.Advance(0);
        Assert.Equal(0, r.Cancels);
        r.Click();
        r.Driver.AbortAutomaticAttack();
        r.Advance(0);
        Assert.Equal(1, r.Cancels);

        r.Driver.OnJumpStarted();
        r.Advance(0);
        Assert.Equal(2, r.Cancels);
        r.AutoRepeat = false;
        Assert.False(r.Driver.AutoRepeat);
        Assert.False(r.Driver.RepeatAttackInProgress);
        r.Driver.OnJumpStarted();
        r.Advance(0);
        Assert.Equal(2, r.Cancels);
    }
}
