using Lifestone.Client.Camera;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Tools;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Play;

/// <summary>
/// The ViewCombatTarget option's camera (<see cref="CombatTargetTracking"/>; <c>ClientCombatSystem::UpdateTargetTracking</c> 11.6096 0x0056B690): tracked with the option, melee or missile and an
/// attackable selection, and stopped by each of the three changes.
/// </summary>
public sealed class CombatTargetTrackingTests
{
    private const uint Drudge = 0x80000B01;
    private const uint Gem = 0x80000B05;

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

    private static void Describe(AttackRig a, bool view) => a.W.H.Describe(new PlayerDescriptionMsg
    {
        Options1 = view ? PlayerOptionTable.DefaultWord1 | PlayerOptionTable.ViewCombatTarget.Mask : PlayerOptionTable.DefaultWord1 & ~PlayerOptionTable.ViewCombatTarget.Mask,
        Options2 = PlayerOptionTable.DefaultWord2,
    });

    [Fact]
    public void The_camera_tracks_an_attackable_selection_in_melee_with_the_option_and_lets_go_on_each_change()
    {
        var a = new AttackRig();
        Describe(a, view: true);
        a.Creature(Drudge, "Drudge");
        var basis = ReducerHarness.Create(Gem, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD, 12, 20), name: "Gem");
        a.W.H.R.Reducer.OnCreateObject(a.W.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x800 } }, isUpdate: false);
        using var selection = new ObjectSelection();
        var camera = new ChaseCameraModel();
        using var tracking = new CombatTargetTracking(new View(a.W.H), selection, camera);
        tracking.Attach();

        selection.Select(Drudge);
        Assert.Equal(0u, tracking.Tracked); // peace
        a.Mode(CombatModes.Melee);
        Assert.Equal(Drudge, tracking.Tracked);
        Assert.Equal(CameraTargets.LookAtPivot | CameraTargets.LookAtObject, camera.Targets);

        selection.Select(Gem);
        Assert.Equal(0u, tracking.Tracked); // an item cannot be attacked
        selection.Select(Drudge);
        Assert.Equal(Drudge, tracking.Tracked);
        selection.Clear();
        Assert.Equal(0u, tracking.Tracked);
        selection.Select(Drudge);
        a.Mode(CombatModes.Magic);
        Assert.Equal(0u, tracking.Tracked);
        a.Mode(CombatModes.Missile);
        Assert.Equal(Drudge, tracking.Tracked);
        Describe(a, view: false);
        Assert.Equal(0u, tracking.Tracked); // the option off
    }

    [Fact]
    public void A_part_selected_in_melee_tracks_its_owner()
    {
        // UpdateTargetTracking (0x0056B690) tracks GetAttackTarget (0x0056B630), which gives an attached part's parent.
        var a = new AttackRig();
        Describe(a, view: true);
        a.Creature(Drudge, "Drudge");
        const uint part = 0x80000B06;
        a.W.H.R.Reducer.OnCreateObject(a.W.H.R.Context, ReducerHarness.Create(part, ReducerHarness.Stamps()), isUpdate: false);
        a.W.H.R.Reducer.OnParentEvent(a.W.H.R.Context, new ParentEventMsg(Drudge, part, 1, 0, 1, 2)); // held in the drudge's right hand
        using var selection = new ObjectSelection();
        var camera = new ChaseCameraModel();
        using var tracking = new CombatTargetTracking(new View(a.W.H), selection, camera);
        tracking.Attach();
        a.Mode(CombatModes.Melee);
        selection.Select(part);
        Assert.Equal(part, selection.Selected); // already in melee: SetCombatMode's rule does not run
        Assert.Equal(Drudge, tracking.Tracked);
    }

    [Fact]
    public void The_camera_never_tracks_a_town_npc()
    {
        var a = new AttackRig();
        Describe(a, view: true);
        const uint npc = 0x80000C09;
        var basis = ReducerHarness.Create(npc, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD, 12, 20), name: "Scrivener");
        a.W.H.R.Reducer.OnCreateObject(a.W.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x10, ObjectDescriptionFlags = 0 } }, isUpdate: false); // a creature, the attackable bit clear
        using var selection = new ObjectSelection();
        var camera = new ChaseCameraModel();
        using var tracking = new CombatTargetTracking(new View(a.W.H), selection, camera);
        tracking.Attach();
        selection.Select(npc);
        a.Mode(CombatModes.Melee);
        Assert.Equal(0u, tracking.Tracked); // UpdateTargetTracking 0x0056B690 tracks only what ObjectIsAttackable passes
    }
}
