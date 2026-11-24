using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Tools;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Play;

/// <summary>
/// The AutoTarget option's triggers (<see cref="AutoTargetTriggers"/>; <c>ClientCombatSystem::AutoTarget</c> 11.6096 0x0056C9D0): the attacker within 15 s, else S04's closest compass item, on a defender
/// notice with nothing selected, on entering melee or missile, and on every clear except one the player made on purpose or one while the player is not present.
/// </summary>
public sealed class AutoTargetTriggersTests
{
    private const uint Drudge = 0x80000B01;
    private const uint Other = 0x80000B02;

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

    private sealed class Rig : IDisposable
    {
        public Rig(int mode = CombatModes.Melee, bool option = true)
        {
            A = new AttackRig();
            A.W.H.Describe(new PlayerDescriptionMsg
            {
                Options1 = option ? PlayerOptionTable.DefaultWord1 : PlayerOptionTable.DefaultWord1 & ~PlayerOptionTable.AutoTarget.Mask,
                Options2 = PlayerOptionTable.DefaultWord2,
            });
            A.Creature(Drudge, "Drudge");
            A.Creature(Other, "Drudge", y: 20f);
            Selection.Attach(A.W.H.R.Bus);
            Triggers = new AutoTargetTriggers(new View(A.W.H), Selection, () => A.W.H.R.Clock.Now, A.W.H.Log); // the session's clock, which the reducer stamps the defender notices with
            Triggers.Attach();
            A.Mode(mode);
        }

        public AttackRig A { get; }

        public ObjectSelection Selection { get; } = new();

        public AutoTargetTriggers Triggers { get; }

        public void Attacker(uint guid) => A.W.H.R.Reducer.OnPrivatePropertyInstanceId(A.W.H.R.Context, new PrivatePropertyUpdate<uint>(1, AutoTargetTriggers.CurrentAttackerKey, guid));

        /// <summary>A creature with <paramref name="flags"/> as its ObjectDescriptionFlags (0: a town NPC, the attackable bit clear).</summary>
        public void Npc(uint guid, uint flags = 0)
        {
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD, 10, 10f), name: "Scrivener");
            A.W.H.R.Reducer.OnCreateObject(A.W.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x10, ObjectDescriptionFlags = flags } }, isUpdate: false);
        }

        public void HitBy(string name) => A.W.Server((p, s) => AceM3Writers.DefenderNotification(p, s, name, 4, 0.1, 5, 4, false, 0));

        public void Dispose()
        {
            Triggers.Dispose();
            Selection.Dispose();
        }
    }

    [Fact]
    public void A_defender_notice_with_nothing_selected_selects_the_current_attacker()
    {
        using var r = new Rig();
        r.Attacker(Other);
        r.HitBy("Drudge");
        Assert.Equal(Other, r.Selection.Selected); // the instance id, not the nearer of the name
        Assert.Equal(1, r.Triggers.Selections);

        r.Selection.Select(Drudge);
        r.HitBy("Drudge");
        Assert.Equal(Drudge, r.Selection.Selected); // something selected: no change
    }

    [Fact]
    public void A_kill_in_melee_selects_the_attacker_of_the_last_15_seconds_else_the_compass_hook()
    {
        using var r = new Rig();
        r.Attacker(Other);
        r.Selection.Select(Drudge);
        r.HitBy("Drudge"); // 5 s before the kill
        r.A.Tick(5);
        r.A.W.H.R.Reducer.OnDeleteObject(r.A.W.H.R.Context, new DeleteObjectMsg(Drudge, 1)); // the selected creature dies and goes
        Assert.Equal(Other, r.Selection.Selected);

        r.A.Tick(20); // the last notice is 25 s old
        r.Triggers.ClosestCompassItem = () => Drudge;
        r.Selection.Clear(); // a click on nothing
        Assert.Equal(Drudge, r.Selection.Selected); // the compass hook's answer (the drudge's object is gone; the hook is the world keys')
    }

    [Fact]
    public void Without_the_compass_hook_nothing_is_selected_and_the_missing_hook_is_said_once()
    {
        using var r = new Rig();
        r.Selection.Select(Drudge);
        r.Selection.Clear();
        r.Selection.Select(Drudge);
        r.Selection.Clear();
        Assert.Equal(0u, r.Selection.Selected);
        Assert.Single(r.A.W.H.Log.Lines, static l => l.Contains("AutoTargetTriggers.ClosestCompassItem is not set", StringComparison.Ordinal));
    }

    [Fact]
    public void The_option_off_or_magic_mode_never_auto_targets()
    {
        using var off = new Rig(option: false);
        off.Triggers.ClosestCompassItem = () => Drudge;
        off.Selection.Select(Other);
        off.Selection.Clear();
        Assert.Equal(0u, off.Selection.Selected);

        using var magic = new Rig(mode: CombatModes.Magic);
        magic.Triggers.ClosestCompassItem = () => Drudge;
        magic.Selection.Select(Other);
        magic.Selection.Clear();
        Assert.Equal(0u, magic.Selection.Selected);
    }

    [Fact]
    public void A_clear_the_player_made_on_purpose_is_left_alone_once()
    {
        using var r = new Rig();
        r.Triggers.ClosestCompassItem = () => Drudge;
        r.Selection.Select(Other);
        r.Triggers.NoteWillinglyLost(); // Escape's deselect
        r.Selection.Clear();
        Assert.Equal(0u, r.Selection.Selected);

        r.Selection.Select(Other);
        r.Selection.Clear(); // the flag was used once
        Assert.Equal(Drudge, r.Selection.Selected);
    }

    [Fact]
    public void A_teleports_clear_never_auto_targets()
    {
        using var r = new Rig();
        r.Triggers.ClosestCompassItem = () => Drudge;
        r.Selection.Select(Other);
        r.A.W.H.R.Reducer.OnPlayerTeleport(r.A.W.H.R.Context, new PlayerTeleportMsg(2)); // ObjectSelection clears on the announce
        Assert.Equal(0u, r.Selection.Selected);
    }

    [Fact]
    public void Entering_melee_with_nothing_attackable_selected_auto_targets()
    {
        using var r = new Rig(mode: CombatModes.NonCombat);
        r.Triggers.ClosestCompassItem = () => Drudge;
        r.A.Mode(CombatModes.Missile);
        Assert.Equal(Drudge, r.Selection.Selected);

        r.Triggers.ClosestCompassItem = () => Other;
        r.A.Mode(CombatModes.NonCombat);
        r.A.Mode(CombatModes.Melee); // the selection is attackable: kept
        Assert.Equal(Drudge, r.Selection.Selected);
        Assert.True(AutoTargetTriggers.IsAttackable(r.A.W.H.State, Drudge));
        Assert.False(AutoTargetTriggers.IsAttackable(r.A.W.H.State, r.A.W.H.State.Self.Guid));
    }

    private const uint Npc = 0x80000B03;

    [Fact]
    public void An_npc_selected_on_entering_melee_is_not_attackable_so_auto_target_runs()
    {
        using var r = new Rig(mode: CombatModes.NonCombat);
        r.Npc(Npc);
        r.Triggers.ClosestCompassItem = () => Drudge;
        r.Selection.Select(Npc);
        Assert.False(AutoTargetTriggers.IsAttackable(r.A.W.H.State, Npc)); // ObjectIsAttackable 0x0056B340: the attackable bit clear
        r.A.Mode(CombatModes.Melee);
        Assert.Equal(Drudge, r.Selection.Selected);
    }

    [Fact]
    public void A_player_is_attackable_only_with_a_free_player_killer_bit_and_the_unread_rule_is_named_once()
    {
        using var r = new Rig(mode: CombatModes.NonCombat);
        r.Npc(Npc, WorldObjectTable.PlayerFlag | WorldObjectTable.AttackableFlag);
        r.Npc(Npc + 1, WorldObjectTable.PlayerFlag | AutoTargetTriggers.FreePkStatusFlag);
        Assert.False(AutoTargetTriggers.IsAttackable(r.A.W.H.State, Npc, out var unread));
        Assert.True(unread);
        Assert.True(AutoTargetTriggers.IsAttackable(r.A.W.H.State, Npc + 1, out unread));
        Assert.False(unread);

        r.Selection.Select(Npc);
        r.A.Mode(CombatModes.Melee);
        r.A.Mode(CombatModes.NonCombat);
        r.Selection.Select(Npc);
        r.A.Mode(CombatModes.Melee);
        Assert.Single(r.A.W.H.Log.Lines, static l => l.Contains("TODO(m3-attackable-rule)", StringComparison.Ordinal));
    }

    // ClientCombatSystem::SetCombatMode (11.6096 0x0056CB80) over GetAttackTarget (0x0056B630) and ObjectIsAttackable (0x0056B340), with the AutoTarget option off: only the selection rule runs.
    public static TheoryData<string, int, bool> ModeSelections => new()
    {
        { "npc", CombatModes.Melee, false }, // not attackable: let go
        { "npc", CombatModes.Missile, false },
        { "npc", CombatModes.Magic, true }, // magic is neither melee nor missile: kept
        { "drudge", CombatModes.Melee, true }, // attackable: kept
        { "pack", CombatModes.Melee, false }, // the player's own: no target, let go
        { "self", CombatModes.Melee, true }, // the player himself is never let go
    };

    [Theory]
    [MemberData(nameof(ModeSelections))]
    public void Entering_melee_or_missile_lets_go_of_a_selection_that_is_not_an_attack_target_whatever_the_option(string what, int mode, bool kept)
    {
        using var r = new Rig(mode: CombatModes.NonCombat, option: false);
        r.Npc(Npc);
        var self = r.A.W.H.State.Self.Guid;
        var pack = ReducerHarness.Create(Npc + 5, ReducerHarness.Stamps());
        r.A.W.H.R.Reducer.OnCreateObject(r.A.W.H.R.Context, pack with { Weenie = pack.Weenie with { ContainerId = self } }, isUpdate: false);
        var guid = what switch { "npc" => Npc, "drudge" => Drudge, "pack" => Npc + 5, _ => self };
        r.Selection.Select(guid);
        r.A.Mode(mode);
        Assert.Equal(kept ? guid : 0u, r.Selection.Selected);
        Assert.Equal(0, r.Triggers.Selections);
        Assert.DoesNotContain(r.A.W.H.Log.Lines, static l => l.Contains("TODO(m3-combat-mode-selection)", StringComparison.Ordinal));
    }

    [Fact]
    public void Entering_melee_with_a_part_selected_selects_its_owner()
    {
        using var r = new Rig(mode: CombatModes.NonCombat, option: false);
        var part = ReducerHarness.Create(Npc + 6, ReducerHarness.Stamps());
        r.A.W.H.R.Reducer.OnCreateObject(r.A.W.H.R.Context, part, isUpdate: false);
        r.A.W.H.R.Reducer.OnParentEvent(r.A.W.H.R.Context, new ParentEventMsg(Drudge, Npc + 6, 1, 0, 1, 2)); // the part held in the drudge's right hand
        Assert.Equal(Drudge, AutoTargetTriggers.AttackTarget(r.A.W.H.State, Npc + 6));
        r.Selection.Select(Npc + 6);
        r.A.Mode(CombatModes.Melee);
        Assert.Equal(Drudge, r.Selection.Selected);
    }

    [Fact]
    public void The_attacker_flag_todo_is_named_once_when_the_attacker_is_picked()
    {
        using var r = new Rig();
        r.Attacker(Other);
        r.HitBy("Drudge");
        r.Selection.Clear();
        r.HitBy("Drudge");
        Assert.Equal(Other, r.Selection.Selected);
        Assert.Single(r.A.W.H.Log.Lines, static l => l.Contains("TODO(m3-autotarget-attacker-flag)", StringComparison.Ordinal));
    }
}
