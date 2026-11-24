using System.Collections.Immutable;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The floaty power bar (<c>gmFloatyPowerBarUI</c>, window 0x10000613) over the real gameplay layout (docs/retail-ui.md section 23.8.1): it is window 13 of the gameplay root with its two border sets, the advanced attack and the
/// jump show on it in their states with the dats' captions, the SmartBox strip 0x10000044 stays hidden, and the AdvancedCombatUI option acts at once (at the next mode change under <c>--retail-power-bar</c>).
/// </summary>
public sealed class UiFloatyPowerBarTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Player = 0x50000001;
    private static readonly InboundContext Context = new(0, MessageQueue.SmartBox, 0);

    private static PlayerDescriptionMsg Description(uint options1, bool recklessnessTrained = false, int mode = 0) => new()
    {
        Options1 = options1,
        Options2 = PlayerOptionTable.DefaultWord2,
        IntProperties = mode == 0
            ? ImmutableDictionary<uint, int>.Empty.Add(24, 5).Add(PlayerQualities.LevelProperty, 50)
            : ImmutableDictionary<uint, int>.Empty.Add(24, 5).Add(PlayerQualities.LevelProperty, 50).Add(CombatModes.Property, mode),
        Int64Properties = ImmutableDictionary<uint, long>.Empty.Add(2, 1000).Add(1, 5_000_000),
        Attributes =
        [
            new AttributeDesc(1, 0, 90, 0), new AttributeDesc(2, 0, 80, 0), new AttributeDesc(3, 0, 80, 0),
            new AttributeDesc(4, 0, 90, 0), new AttributeDesc(5, 0, 70, 0), new AttributeDesc(6, 0, 100, 0),
        ],
        Vitals = [new VitalDesc(1, 5, 0, 0, 52), new VitalDesc(3, 0, 0, 0, 120), new VitalDesc(5, 0, 0, 0, 75)],
        Skills = recklessnessTrained ? [new SkillDesc(GameCombatPanel.RecklessnessSkill, 0, 0, 2, 0, 0, 0, 0)] : [],
        Enchantments = [],
        EnchantmentMask = 0,
        Equipped = [],
    };

    private sealed record Setup(LoginRig Rig, GamePlayScreen Screen, IInboundMessageHandler Handler) : IDisposable
    {
        public UiFloatyPowerBar Floaty => Assert.IsType<UiFloatyPowerBar>(Screen.Root!.GetChildRecursive(UiFloatyPowerBar.FloatyWindowId));

        public GamePowerBar Strip => Assert.IsType<GamePowerBar>(Screen.Root!.GetChildRecursive(GamePowerBar.WindowId));

        public GameCombatPanel Combat => Assert.IsType<GameCombatPanel>(Screen.Root!.GetChildRecursive(GameCombatPanel.WindowId));

        public byte Sequence { get; set; }

        public void ChangeMode(CombatMode mode)
        {
            Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceWireWriters.PrivateUpdatePropertyInt(++Sequence, CombatModes.Property, (int)mode), Handler).Outcome);
            Rig.Frame();
        }

        public void Describe(uint options1, bool recklessnessTrained = false)
        {
            Handler.OnPlayerDescription(Context, new GameEventHeader(1, 1, 0x0013), Description(options1, recklessnessTrained, Rig.Session.State.Self.Qualities.CombatMode)); // the mode the player is in: a description carries it
            Rig.Frame();
        }

        public void Dispose() => Rig.Dispose();
    }

    private Setup Enter(uint options1 = StandInPlayerStats.AceDefaultOptions1, bool recklessnessTrained = false, UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        handler!.OnPlayerCreate(Context, new PlayerCreateMsg(Player));
        handler.OnCreateObject(Context, ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), state: PhysicsState.Hidden | PhysicsState.Gravity, name: "Tester"), isUpdate: false);
        var s = new Setup(rig, screen, handler);
        s.Describe(options1, recklessnessTrained);
        return s;
    }

    // The text element's caption for the floaty's state, rendered from the dats' string table: never typed here.
    private static string StateCaption(Setup s, uint state)
    {
        var text = s.Floaty.GetChildRecursive(GamePowerBar.TextId)!;
        Assert.True(text.Desc.States.TryGetValue(state, out var desc), $"the text element has no state 0x{state:X8}");
        var info = Assert.IsType<UiStringInfoProperty>(desc.Properties[UiPropertyIds.TextEntry]);
        Assert.True(s.Rig.Manager.Services.Strings!.TryGetString(info.Value, out var caption));
        return caption;
    }

    [RequiresLocalDatsFact]
    public void The_floaty_power_bar_is_window_13_of_the_gameplay_root_hidden_with_its_bars_shown_and_locked_fields_hidden()
    {
        using var s = Enter();
        var floaty = s.Floaty;
        Assert.Same(s.Screen.Root, floaty.Parent);
        Assert.True(floaty.TryGetEnumProperty(UiFloatyPowerBar.WindowIdProperty, out var kind));
        Assert.Equal(kind, floaty.WindowKind);
        Assert.Equal(13u, floaty.WindowKind); // the layout's window id for the power bar (property 0x1000007E)
        Assert.False(floaty.Visible);
        Assert.Equal(PowerBarMode.Undefined, floaty.CurrentMode);
        Assert.False(floaty.RecklessnessField!.Visible);
        Assert.False(floaty.Locked);
        Assert.All(UiFloatyPowerBar.BorderIds, id => Assert.True(floaty.GetChildRecursive(id)!.Visible));
        Assert.All(UiFloatyPowerBar.LockedBorderIds, id => Assert.False(floaty.GetChildRecursive(id)!.Visible));

        floaty.UpdateLockedStatus(true);
        Assert.All(UiFloatyPowerBar.BorderIds, id => Assert.False(floaty.GetChildRecursive(id)!.Visible));
        Assert.All(UiFloatyPowerBar.LockedBorderIds, id => Assert.True(floaty.GetChildRecursive(id)!.Visible));
        floaty.UpdateLockedStatus(false);
        Assert.False(s.Strip.Visible);
        Assert.IsNotType<UiFloatyPowerBar>(s.Strip); // the strip is plain gmPowerbarUI
    }

    [RequiresLocalDatsFact]
    public void Each_begin_shows_the_floaty_in_its_state_with_that_states_caption_and_the_strip_stays_hidden()
    {
        using var s = Enter(recklessnessTrained: true);
        var floaty = s.Floaty;

        floaty.Begin(PowerBarMode.Jump);
        Assert.True(floaty.Visible);
        Assert.Equal(GamePowerBar.JumpState, floaty.State);
        Assert.NotEmpty(floaty.Caption);
        Assert.Equal(StateCaption(s, GamePowerBar.JumpState), floaty.Caption); // the state reaches the text (PassToChildren)
        Assert.False(floaty.RecklessnessField!.Visible);
        floaty.Finish(PowerBarMode.Jump);
        Assert.False(floaty.Visible);

        s.ChangeMode(CombatMode.Melee);
        floaty.Begin(PowerBarMode.Advanced);
        Assert.Equal(GamePowerBar.MeleeState, floaty.State);
        Assert.Equal(StateCaption(s, GamePowerBar.MeleeState), floaty.Caption);
        Assert.True(floaty.RecklessnessField!.Visible); // the skill is trained
        floaty.Finish(PowerBarMode.Advanced);

        s.ChangeMode(CombatMode.Missile);
        floaty.Begin(PowerBarMode.Advanced);
        Assert.Equal(GamePowerBar.MissileState, floaty.State);
        Assert.Equal(StateCaption(s, GamePowerBar.MissileState), floaty.Caption);
        Assert.False(floaty.RecklessnessField!.Visible);
        Assert.NotEqual(StateCaption(s, GamePowerBar.JumpState), floaty.Caption);
        floaty.Finish(PowerBarMode.Advanced);
        Assert.False(floaty.Visible);
        Assert.False(s.Strip.Visible);
    }

    [RequiresLocalDatsFact]
    public void An_attack_under_the_advanced_option_charges_the_floaty_and_the_combat_window_stays_hidden()
    {
        using var s = Enter(StandInPlayerStats.AceDefaultOptions1 | PlayerOptionTable.AdvancedCombatUI.Mask);
        s.ChangeMode(CombatMode.Melee);
        Assert.True(s.Combat.AdvancedCombatUi);
        Assert.False(s.Combat.Visible);
        s.Combat.SelectedProvider = () => 0u;
        var said = new List<string>();
        s.Combat.ChatNotice = said.Add;

        var attacks = s.Combat.Attacks!;
        attacks.PressHeight(AttackHeight.Medium);
        Assert.DoesNotContain(AttackPowerDriver.NoTargetText, said); // the advanced UI starts the request with nothing selected
        Assert.Equal(PowerBarMode.Advanced, attacks.Mode);
        Assert.True(s.Floaty.Visible);
        Assert.Equal(GamePowerBar.MeleeState, s.Floaty.State);
        s.Rig.Run(0.4);
        Assert.InRange(s.Floaty.Level, 0.3f, 1f);
        Assert.Equal(attacks.LatestLevel, s.Floaty.Level);

        attacks.ReleaseHeight(AttackHeight.Medium);
        Assert.Contains(AttackPowerDriver.NoTargetText, said);
        Assert.False(s.Floaty.Visible);
        Assert.False(s.Strip.Visible);
    }

    [RequiresLocalDatsFact]
    public void The_option_change_applies_at_once_and_under_the_flag_at_the_next_mode_change()
    {
        var off = StandInPlayerStats.AceDefaultOptions1 & ~PlayerOptionTable.AdvancedCombatUI.Mask;
        var on = off | PlayerOptionTable.AdvancedCombatUI.Mask;

        using (var s = Enter(off))
        {
            s.ChangeMode(CombatMode.Melee);
            Assert.True(s.Combat.Visible);
            s.Describe(on); // the words come back with the option on
            Assert.True(s.Combat.AdvancedCombatUi);
            Assert.False(s.Combat.Visible);
            s.Describe(off);
            Assert.True(s.Combat.Visible);
        }

        using (var s = Enter(off, glitches: UiRetailGlitches.PowerBar))
        {
            s.ChangeMode(CombatMode.Melee);
            Assert.True(s.Combat.Visible);
            s.Describe(on);
            Assert.False(s.Combat.AdvancedCombatUi); // retail's latch: the mode did not change
            Assert.True(s.Combat.Visible);
            s.ChangeMode(CombatMode.Missile);
            Assert.True(s.Combat.AdvancedCombatUi);
            Assert.False(s.Combat.Visible);
        }
    }

    [RequiresLocalDatsFact]
    public void The_floaty_is_kept_inside_the_root_when_moved()
    {
        using var s = Enter();
        var floaty = s.Floaty;
        var root = s.Screen.Root!;
        floaty.MoveTo(root.Box.Width + 500, root.Box.Height + 500);
        Assert.Equal(root.Box.Width - floaty.Box.Width, floaty.Box.X0);
        Assert.Equal(root.Box.Height - floaty.Box.Height, floaty.Box.Y0);
        floaty.MoveTo(-40, -40);
        Assert.Equal(0, floaty.Box.X0);
        Assert.Equal(0, floaty.Box.Y0);
    }

    [Fact]
    public void The_floaty_power_bars_review_frames_are_named_for_the_jump_and_the_advanced_attack()
    {
        Assert.Equal(["s22-powerbar-jump", "s22-powerbar-advanced"], PanelFramesPlan.PowerBarFrames);
        Assert.Equal(PanelFramesPlan.PowerBarJumpFrame, PanelFramesPlan.PowerBarFrames[0]);
        Assert.DoesNotContain(PanelFramesPlan.AllWindowFrames, f => f.WindowId == UiFloatyPowerBar.FloatyWindowId); // taken by the slice's own play checks, not the combat window's loop
    }
}
