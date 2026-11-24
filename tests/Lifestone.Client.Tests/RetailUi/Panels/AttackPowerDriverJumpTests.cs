using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Tools;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Net.Diagnostics;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The jump bar and the shared build (<see cref="AttackPowerDriver"/>'s jump half; docs/retail-ui.md section 23.8.1) over the real Action API, reducer and attack sequence of item 1.2's rig, with a scripted controller bound as
/// the player's: its jump bar begins mode 3, follows the controller's level and ends at the release; the attack side never reads, ends or restarts it, unless <see cref="AttackPowerDriver.RetailSharedBuild"/> restores retail's one build.
/// Nothing here needs the dats.
/// </summary>
public sealed class AttackPowerDriverJumpTests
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

        public AttackSequence Attack => rig.Seq;
    }

    private sealed class Notices : IPowerBarNotices
    {
        public List<string> Log { get; } = [];

        public float Level { get; private set; }

        public void Begin(PowerBarMode mode) => Log.Add("begin " + mode);

        public void SetLevel(PowerBarMode mode, float level)
        {
            Level = level;
            Log.Add($"level {mode} {level:0.00}");
        }

        public void Finish(PowerBarMode mode) => Log.Add("finish " + mode);
    }

    /// <summary>A player controller whose jump bar the test scripts (the real one is <see cref="PlayerMovementController"/>, covered by its own tests).</summary>
    private sealed class Jumper : IPlayerMovementIntents, IPowerBarSource
    {
        public event Action<bool>? JumpBarChanged;

        public bool JumpCharging { get; private set; }

        public float JumpBarLevel { get; set; }

        public uint InterpretedStyle { get; set; } = 0x8000003C;

        public int Stops { get; private set; }

        public int Restarts { get; private set; }

        public CellFrame Position => new(0x860201AD, new AcFrame(Vector3.Zero, Quaternion.Identity));

        public bool OnGround { get; set; } = true;

        public void Charge()
        {
            JumpCharging = true;
            JumpBarLevel = 0f;
            JumpBarChanged?.Invoke(true);
        }

        public void Release()
        {
            JumpCharging = false;
            JumpBarLevel = 0f;
            JumpBarChanged?.Invoke(false);
        }

        public void StopJumpBuild()
        {
            Stops++;
            JumpBarLevel = 0f;
        }

        public void RestartJumpBuild()
        {
            Restarts++;
            JumpBarLevel = 0f;
        }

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

        public void CommenceJump(double now) => Charge();

        public void DoJump(double now) => Release();
    }

    private sealed class Rig : IDisposable
    {
        public Rig(float slider = 0.5f, bool advanced = false, uint selected = AttackRig.Reedshark, int mode = CombatModes.Melee, bool? autoRepeat = null, bool retail = false)
        {
            Attack = new AttackRig();
            Attack.Creature(AttackRig.Reedshark, "Adult Reedshark");
            Attack.Mode(mode);
            Slider = slider;
            Advanced = advanced;
            Selected = selected;
            Attack.Api.Move.Bind(Jumper, runByDefault: false);
            Driver = new AttackPowerDriver(new View(Attack), Notices, () => Now, () => Selected, () => Slider, () => Advanced, Said.Add, null, null, autoRepeat is { } on ? () => on : null)
            {
                RetailSharedBuild = retail,
            };
        }

        public AttackRig Attack { get; }

        public Jumper Jumper { get; } = new();

        public Notices Notices { get; } = new();

        public List<string> Said { get; } = [];

        public AttackPowerDriver Driver { get; }

        public double Now { get; private set; } = 100.0;

        public float Slider { get; set; }

        public bool Advanced { get; set; }

        public uint Selected { get; set; }

        public IReadOnlyList<FakeSend> Melee => Attack.Net.Of(FakeSendKind.MeleeAttack);

        public int Cancels => Attack.Net.Of(FakeSendKind.CancelAttack).Count;

        public void Advance(double seconds)
        {
            Now += seconds;
            Driver.Tick();
            Attack.Tick(seconds);
        }

        public void Dispose() => Driver.Dispose();
    }

    [Fact]
    public void A_jump_begins_mode_3_follows_the_controllers_level_and_the_release_finishes_it()
    {
        using var r = new Rig(autoRepeat: false);
        r.Jumper.Charge();
        Assert.Equal(["begin Jump", "level Jump 0.00"], r.Notices.Log);
        Assert.Equal(PowerBarMode.Jump, r.Driver.Mode);
        Assert.True(r.Driver.Building);

        r.Jumper.JumpBarLevel = 0.4f;
        r.Advance(0.1);
        Assert.Equal(0.4f, r.Notices.Level, 3);
        Assert.Equal(0.4f, r.Driver.LatestLevel, 3);
        r.Jumper.JumpBarLevel = 0.9f;
        r.Advance(0.1);
        Assert.Equal(0.9f, r.Notices.Level, 3);

        r.Jumper.Release();
        Assert.Equal("finish Jump", r.Notices.Log[^1]);
        Assert.Equal(PowerBarMode.Undefined, r.Driver.Mode);
        Assert.False(r.Driver.Building);
        Assert.Equal(0f, r.Driver.LatestLevel);
        Assert.Empty(r.Melee);
    }

    [Theory]
    [InlineData(false, 0.80f, 0.95f)] // the attack's build is held apart: it goes on through the jump
    [InlineData(true, 0.00f, 0.15f)] // retail's one build: FinishJump clears it and the held press builds again from 0
    public void A_jump_during_an_attack_build_takes_the_bar_and_the_held_press_is_shown_again_after_it(bool retail, float afterJump, float later)
    {
        using var r = new Rig(autoRepeat: false, retail: retail);
        r.Driver.PressHeight(AttackHeight.Medium);
        r.Advance(0.3);
        r.Notices.Log.Clear();
        r.Jumper.Charge();
        Assert.Equal(["level Combat 0.00", "begin Jump", "level Jump 0.00"], r.Notices.Log); // the old mode's level to 0, not finished
        r.Jumper.JumpBarLevel = 0.5f;
        r.Advance(0.5);
        Assert.Equal(0.5f, r.Notices.Level, 3);

        r.Notices.Log.Clear();
        r.Jumper.Release();
        Assert.Equal(["finish Jump", "begin Combat", $"level Combat {afterJump:0.00}"], r.Notices.Log);
        Assert.Equal(PowerBarMode.Combat, r.Driver.Mode);
        r.Advance(0.15);
        Assert.Equal(later, r.Notices.Level, 3);
        Assert.Empty(r.Melee);
    }

    [Theory]
    [InlineData(true, CombatModes.Melee, 1)]
    [InlineData(true, CombatModes.NonCombat, 1)] // retail's cancel depends only on the option, not on a run or the mode
    [InlineData(false, CombatModes.Melee, 0)]
    [InlineData(null, CombatModes.Melee, 1)] // no reader: on, as ACE's default word has it
    public void The_jumps_charge_sends_one_CancelAttack_while_AutoRepeatAttack_is_on(bool? autoRepeat, int mode, int cancels)
    {
        using var r = new Rig(autoRepeat: autoRepeat, mode: mode);
        Assert.Equal(autoRepeat ?? true, r.Driver.AutoRepeat);
        r.Jumper.Charge();
        r.Advance(0);
        Assert.Equal(cancels, r.Cancels);
        r.Jumper.Release();
        r.Advance(0);
        Assert.Equal(cancels, r.Cancels); // the release sends none
    }

    [Fact]
    public void The_jumps_cancel_clears_a_running_repeat_so_its_end_hides_nothing_of_the_jump()
    {
        using var r = new Rig(autoRepeat: true);
        r.Attack.Api.Attack(AttackRig.Reedshark, AttackHeight.Medium, 0.4f, ActionSource.Host);
        r.Advance(0);
        Assert.Equal(PowerBarMode.Combat, r.Driver.Mode);
        r.Jumper.Charge();
        r.Attack.OwnMotion(AttackRig.SlashMed, AttackRig.Reedshark);
        r.Attack.Done(AttackRig.Over); // ACE ends the run on the cancel
        Assert.Equal(PowerBarMode.Jump, r.Driver.Mode);
        Assert.DoesNotContain("finish Jump", r.Notices.Log);
    }

    [Theory]
    [InlineData(0.0, 0.3, 0.3f)] // pressed during the charge: the attack's own build from the press
    [InlineData(0.6, 0.3, 0.9f)] // pressed 0.6 s before the jump: that build goes on through it
    public void An_advanced_release_during_the_charge_sends_the_attacks_own_level_and_never_touches_the_jump(double beforeJump, double duringJump, float power)
    {
        using var r = new Rig(advanced: true, autoRepeat: false);
        if (beforeJump > 0)
        {
            r.Driver.PressHeight(AttackHeight.Medium);
            r.Advance(beforeJump);
            r.Jumper.Charge();
        }
        else
        {
            r.Jumper.Charge();
            r.Driver.PressHeight(AttackHeight.Medium);
        }

        r.Jumper.JumpBarLevel = 0.7f;
        r.Advance(duringJump);
        Assert.Equal(0.7f, r.Notices.Level, 3); // the floaty shows the jump, not the attack
        r.Driver.ReleaseHeight(AttackHeight.Medium);
        r.Advance(0);
        Assert.Equal(power, Assert.Single(r.Melee).Extent, 3);
        Assert.Equal(0, r.Jumper.Stops);
        Assert.Equal(PowerBarMode.Jump, r.Driver.Mode);
        Assert.True(r.Driver.Building);
        Assert.DoesNotContain("finish Jump", r.Notices.Log);
    }

    [Fact]
    public void A_basic_click_released_during_the_charge_below_the_slider_is_sent_when_its_own_build_reaches_the_slider_still_during_the_charge()
    {
        using var r = new Rig(slider: 0.5f, autoRepeat: false);
        r.Jumper.Charge();
        r.Jumper.JumpBarLevel = 0.7f;
        r.Advance(0.7);
        r.Driver.PressHeight(AttackHeight.Medium);
        r.Driver.ReleaseHeight(AttackHeight.Medium);
        r.Advance(0);
        Assert.Empty(r.Melee);
        Assert.True(r.Driver.AttackBuildingDuringJump);
        r.Advance(0.4);
        Assert.Empty(r.Melee);
        r.Advance(0.1); // the attack's own level reaches the slider
        Assert.Equal(0.5f, Assert.Single(r.Melee).Extent, 3);
        Assert.False(r.Driver.AttackBuildingDuringJump);
        Assert.Equal(PowerBarMode.Jump, r.Driver.Mode);
        Assert.Equal(0, r.Jumper.Stops);
    }

    [Fact]
    public void A_basic_click_released_before_the_jump_below_the_slider_is_still_sent_at_the_slider_and_under_the_flag_it_is_lost()
    {
        using var r = new Rig(slider: 0.6f, autoRepeat: false);
        r.Driver.PressHeight(AttackHeight.Medium);
        r.Advance(0.2);
        r.Driver.ReleaseHeight(AttackHeight.Medium); // below the slider: the build goes on toward 0.6
        Assert.Empty(r.Melee);
        r.Advance(0.1);
        r.Jumper.Charge(); // the jump takes the bar before the level reaches 0.6
        r.Advance(0.2);
        Assert.Empty(r.Melee);
        r.Advance(0.1); // 0.6 s since the press
        Assert.Equal(0.6f, Assert.Single(r.Melee).Extent, 3);

        using var retail = new Rig(slider: 0.6f, autoRepeat: false, retail: true);
        retail.Driver.PressHeight(AttackHeight.Medium);
        retail.Advance(0.2);
        retail.Driver.ReleaseHeight(AttackHeight.Medium);
        retail.Advance(0.1);
        retail.Jumper.Charge(); // CommenceJump's StartPowerBarBuild takes the one build
        retail.Advance(0.5);
        retail.Jumper.Release();
        retail.Advance(2.0);
        Assert.Empty(retail.Melee);
    }

    [Fact]
    public void A_click_whose_build_crosses_the_jump_waits_for_the_body_to_land_before_it_is_sent()
    {
        using var r = new Rig(slider: 0.6f, autoRepeat: false);
        r.Jumper.Charge();
        r.Advance(0.2);
        r.Driver.PressHeight(AttackHeight.High);
        r.Driver.ReleaseHeight(AttackHeight.High);
        r.Advance(0.1);
        r.Jumper.Release();
        r.Jumper.OnGround = false; // take-off
        r.Advance(0.6); // the level is past 0.6 in the air: ACE would refuse the attack
        Assert.Empty(r.Melee);
        Assert.Equal(0.6f, r.Notices.Level, 3);
        r.Jumper.OnGround = true;
        r.Advance(0);
        var sent = Assert.Single(r.Melee);
        Assert.Equal(0.6f, sent.Extent, 3);
        Assert.Equal(1u, sent.Amount);
    }

    [Fact]
    public void Under_the_retail_flag_a_release_during_the_charge_takes_the_jumps_level_and_clears_the_one_build()
    {
        using var r = new Rig(advanced: true, autoRepeat: false, retail: true);
        r.Jumper.Charge();
        r.Jumper.JumpBarLevel = 0.7f;
        r.Advance(0.7);
        r.Driver.PressHeight(AttackHeight.Medium);
        r.Driver.ReleaseHeight(AttackHeight.Medium);
        r.Advance(0);
        Assert.Equal(0.7f, Assert.Single(r.Melee).Extent, 3); // the jump's level as the attack's power
        Assert.Equal(1, r.Jumper.Stops); // the jump then goes at MIN_JUMP_EXTENT
        Assert.False(r.Driver.Building);

        // With nothing sent (nothing selected, the advanced UI starts the request anyway) no reply is pending, so the jump's bar ends too.
        using var none = new Rig(advanced: true, autoRepeat: false, retail: true, selected: 0);
        none.Jumper.Charge();
        none.Jumper.JumpBarLevel = 0.4f;
        none.Driver.PressHeight(AttackHeight.Medium);
        none.Driver.ReleaseHeight(AttackHeight.Medium);
        Assert.Contains(AttackPowerDriver.NoTargetText, none.Said);
        Assert.Equal("finish Jump", none.Notices.Log[^1]);
        Assert.Equal(PowerBarMode.Undefined, none.Driver.Mode);
        Assert.Equal(1, none.Jumper.Stops);
    }

    [Fact]
    public void A_swings_01A7_never_hides_the_jump_bar_and_under_the_flag_a_repeat_restarts_the_jumps_charge()
    {
        using var r = new Rig(autoRepeat: false);
        r.Attack.Api.Attack(AttackRig.Reedshark, AttackHeight.Medium, 0.4f, ActionSource.Host);
        r.Advance(0);
        r.Jumper.Charge();
        r.Attack.OwnMotion(AttackRig.SlashMed, AttackRig.Reedshark);
        r.Attack.Done(0);
        Assert.Equal(PowerBarMode.Jump, r.Driver.Mode);
        Assert.Equal(0, r.Jumper.Restarts);
        r.Attack.Done(AttackRig.Over);
        Assert.Equal(PowerBarMode.Jump, r.Driver.Mode);
        Assert.True(r.Driver.Building);
        Assert.DoesNotContain("finish Jump", r.Notices.Log);

        // A repeat needs AutoRepeatAttack (ExecuteAttack 0x0056C8C0; ACE repeats only with it), and with it CommenceJump cancels a run begun before the charge, so the run is asked for during it.
        using var retail = new Rig(autoRepeat: true, retail: true);
        retail.Jumper.Charge();
        retail.Jumper.JumpBarLevel = 0.6f;
        retail.Attack.Api.Attack(AttackRig.Reedshark, AttackHeight.Medium, 0.4f, ActionSource.Host);
        retail.Advance(0);
        retail.Attack.OwnMotion(AttackRig.SlashMed, AttackRig.Reedshark);
        retail.Attack.Done(0);
        Assert.Equal(1, retail.Jumper.Restarts); // StartPowerBarBuild: the jump's charge from 0
        Assert.Equal(PowerBarMode.Jump, retail.Driver.Mode);
        Assert.Equal(0f, retail.Notices.Level);
    }

    [Fact]
    public void An_attack_that_never_reaches_the_wire_during_the_charge_leaves_the_jump_bar_shown_and_levelling()
    {
        using var r = new Rig(advanced: true, autoRepeat: false);
        r.Jumper.Charge();
        r.Driver.PressHeight(AttackHeight.Medium);
        r.Driver.ReleaseHeight(AttackHeight.Medium);
        r.Advance(0);
        Assert.Single(r.Melee);
        Assert.True(r.Driver.ResponsePending);
        r.Advance(ActionPolicy.AttackSeconds + 1); // no start ever: the send times out
        r.Advance(0); // the driver's next frame sees it
        Assert.False(r.Driver.ResponsePending);
        Assert.Equal(PowerBarMode.Jump, r.Driver.Mode);
        Assert.DoesNotContain("finish Jump", r.Notices.Log);
        r.Jumper.JumpBarLevel = 0.8f;
        r.Advance(0.1);
        Assert.Equal(0.8f, r.Notices.Level, 3);
    }

    [Fact]
    public void A_basic_click_released_during_the_charge_below_the_slider_is_shown_after_the_jump_and_sent_at_the_slider_and_under_the_flag_it_is_lost()
    {
        using var r = new Rig(slider: 0.6f, autoRepeat: false);
        r.Jumper.Charge();
        r.Advance(0.2);
        r.Driver.PressHeight(AttackHeight.High);
        r.Driver.ReleaseHeight(AttackHeight.High);
        r.Advance(0.2);
        Assert.Empty(r.Melee);

        r.Notices.Log.Clear();
        r.Jumper.Release();
        Assert.Equal(["finish Jump", "begin Combat", "level Combat 0.20"], r.Notices.Log); // the click's own build, from its press
        r.Advance(0.3);
        Assert.Empty(r.Melee);
        r.Advance(0.1); // the level reaches the slider: sent
        var sent = Assert.Single(r.Melee);
        Assert.Equal(0.6f, sent.Extent, 3);
        Assert.Equal(1u, sent.Amount);

        using var retail = new Rig(slider: 0.6f, autoRepeat: false, retail: true);
        retail.Jumper.Charge();
        retail.Jumper.JumpBarLevel = 0.2f;
        retail.Driver.PressHeight(AttackHeight.High);
        retail.Driver.ReleaseHeight(AttackHeight.High);
        Assert.False(retail.Driver.AttackBuildingDuringJump);
        retail.Jumper.Release();
        retail.Advance(2.0);
        Assert.Empty(retail.Melee);
        Assert.Equal(PowerBarMode.Undefined, retail.Driver.Mode);
    }

    [Fact]
    public void A_01B8_with_no_press_during_the_charge_changes_nothing_and_under_the_flag_shows_the_power_on_the_jump_bar()
    {
        using var r = new Rig(slider: 0.5f, autoRepeat: false);
        r.Jumper.Charge();
        r.Jumper.JumpBarLevel = 0.3f;
        r.Advance(0.3);
        r.Attack.Commence();
        Assert.Equal(0.3f, r.Notices.Level, 3);
        Assert.True(r.Driver.Building);
        Assert.Equal(0, r.Jumper.Stops);

        using var retail = new Rig(slider: 0.5f, autoRepeat: false, retail: true);
        retail.Jumper.Charge();
        retail.Jumper.JumpBarLevel = 0.3f;
        retail.Advance(0.3);
        retail.Attack.Commence();
        Assert.Equal(0.5f, retail.Notices.Level, 3); // the slider's power on the jump bar
        Assert.False(retail.Driver.Building);
        Assert.Equal(1, retail.Jumper.Stops);
    }

    [Fact]
    public void A_Host_attack_during_the_charge_leaves_the_jump_bar_alone()
    {
        using var r = new Rig(autoRepeat: false);
        r.Jumper.Charge();
        r.Attack.Api.Attack(AttackRig.Reedshark, AttackHeight.Medium, 0.4f, ActionSource.Host);
        r.Advance(0);
        Assert.Single(r.Melee);
        Assert.Equal(PowerBarMode.Jump, r.Driver.Mode);
        Assert.DoesNotContain("begin Combat", r.Notices.Log);
        Assert.True(r.Driver.ResponsePending);
    }

    [Theory]
    [InlineData(0x8000003Cu, 0.4f)]
    [InlineData(0x80000046u, 0.5f)] // DualWieldCombat: GetPowerBarLevel divides by 0.8
    public void The_attack_bar_fills_in_0_8_s_in_the_dual_wield_style_and_1_s_otherwise(uint style, float level)
    {
        using var r = new Rig(autoRepeat: false);
        r.Jumper.InterpretedStyle = style;
        r.Driver.PressHeight(AttackHeight.Medium);
        r.Advance(0.4);
        Assert.Equal(level, r.Notices.Level, 3);
    }

    [Fact]
    public void Under_the_flag_a_press_while_the_jump_is_still_pending_restarts_the_one_build_the_jump_reads()
    {
        using var r = new Rig(advanced: true, autoRepeat: false, retail: true);
        r.Jumper.Charge();
        r.Jumper.JumpBarLevel = 0.5f;
        r.Advance(0.5);
        r.Driver.PressHeight(AttackHeight.Medium);
        r.Driver.ReleaseHeight(AttackHeight.Medium); // sent at the jump's level; the reply is pending
        r.Advance(0);
        Assert.Single(r.Melee);
        Assert.Equal(1, r.Jumper.Stops);
        r.Driver.PressHeight(AttackHeight.Medium); // the attack's new build is retail's one build: the jump's charge starts again with it
        Assert.Equal(1, r.Jumper.Restarts);
        Assert.Equal(PowerBarMode.Advanced, r.Driver.Mode);
    }

    [Fact]
    public void A_rebind_to_a_controller_already_charging_shows_its_bar_but_sends_no_CancelAttack()
    {
        using var r = new Rig(autoRepeat: true);
        var other = new Jumper();
        other.Charge(); // not bound yet: nothing is heard
        r.Attack.Api.Move.Bind(other, runByDefault: false);
        r.Advance(0);
        Assert.Equal(PowerBarMode.Jump, r.Driver.Mode);
        Assert.Equal(0, r.Cancels); // no CommenceJump was made
        r.Attack.Api.Move.Bind(r.Jumper, runByDefault: false);
        r.Jumper.Charge();
        r.Advance(0);
        Assert.Equal(1, r.Cancels); // a real charge
    }

    [Fact]
    public void Binding_another_controller_mid_charge_ends_the_jump_bar()

    {
        using var r = new Rig(autoRepeat: false);
        r.Jumper.Charge();
        r.Attack.Api.Move.Bind(new Jumper(), runByDefault: false);
        Assert.Equal("finish Jump", r.Notices.Log[^1]);
        Assert.Equal(PowerBarMode.Undefined, r.Driver.Mode);
        r.Jumper.Release(); // the old controller is no longer heard
        Assert.Single(r.Notices.Log, static l => l == "finish Jump");
    }
}
