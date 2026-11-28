using Lifestone.Client.Avatars;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Avatars;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.Appearance;
using Lifestone.Data.Motion;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using DatAnimData = DatReaderWriter.Types.AnimData;
using DatMotionData = DatReaderWriter.Types.MotionData;
using DatMotionTable = DatReaderWriter.DBObjs.MotionTable;
using MotionCommand = DatReaderWriter.Enums.MotionCommand;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The doll picture's pose (<see cref="DollStance"/>): the combat stance for what she wields, its default substate and that cycle's animation, read from the motion table, refused <c>no-stance</c> when the table lacks it. The fixture
/// table has a Magic style whose default is Ready (one cycle) and a SwordCombat style with a default but no cycle.
/// </summary>
public sealed class DollStanceTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Table = 0x09FF0101;
    private const uint MagicReady = 0x03FF0101;

    private static MotionTableData Fixture()
    {
        var table = new DatMotionTable { Id = Table, DefaultStyle = (MotionCommand)MotionCommands.NonCombat };
        table.StyleDefaults[(MotionCommand)CombatStances.Magic] = (MotionCommand)MotionCommands.Ready;
        table.StyleDefaults[(MotionCommand)CombatStances.SwordCombat] = (MotionCommand)MotionCommands.Ready;
        table.Cycles[unchecked((int)MotionTableData.Key(CombatStances.Magic, MotionCommands.Ready))] = new DatMotionData
        {
            Anims = { new DatAnimData { AnimId = MagicReady, LowFrame = 0, HighFrame = -1, Framerate = 30f } },
        };
        return MotionTableData.FromDat(table);
    }

    [Fact]
    public void A_stance_resolves_to_its_default_substate_cycle_held_at_the_paperdolls_frame_or_is_refused_by_name()
    {
        var table = Fixture();
        Assert.True(DollStance.TryResolve(table, CombatStances.Magic, out var pose, out var detail));
        Assert.Equal(new DollPose(CombatStances.Magic, MotionCommands.Ready, MagicReady, PaperDollFigure.HeldFrame), pose);
        Assert.Empty(detail);

        Assert.False(DollStance.TryResolve(table, CombatStances.BowCombat, out _, out detail));
        Assert.Contains("no default state for BowCombat", detail, StringComparison.Ordinal);
        Assert.False(DollStance.TryResolve(table, CombatStances.SwordCombat, out _, out detail));
        Assert.Contains("no cycle for SwordCombat", detail, StringComparison.Ordinal);
        Assert.False(DollStance.TryResolve(null, CombatStances.Magic, out _, out detail));
        Assert.Contains("could not be read", detail, StringComparison.Ordinal);
        Assert.Equal((true, true, false), (DollStance.IsKnown("combat"), DollStance.IsKnown("rest"), DollStance.IsKnown("peace")));
    }

    [Fact]
    public void The_combat_pose_is_the_stance_of_what_she_wields_over_her_own_motion_table()
    {
        var table = Fixture();
        var asked = new List<uint>();
        MotionTableData? Tables(uint id)
        {
            asked.Add(id);
            return id == Table ? table : null;
        }

        var wand = Wielding(WieldedSetups.Wand);
        Assert.True(DollStance.TryCombat(wand, Table, Tables, out var pose, out var assumed, out _));
        Assert.Equal((CombatStances.Magic, MagicReady, false), (pose.Style, pose.Animation, assumed));
        Assert.Equal([Table], asked);

        Assert.False(DollStance.TryCombat(Wielding(), Table, Tables, out _, out _, out var detail)); // empty hands: HandCombat, which the fixture lacks
        Assert.Contains("HandCombat", detail, StringComparison.Ordinal);
        Assert.False(DollStance.TryCombat(wand, 0, Tables, out _, out _, out _)); // no motion table named: nothing is read
        Assert.Equal([Table, Table], asked);
    }

    [Fact]
    public void A_preview_holds_another_animation_at_a_frame_as_it_holds_the_rest()
    {
        var preview = CreaturePreview.Create(AvatarRig.Sources(), new CharGenComposition(AvatarRig.Human, AvatarRig.Table, 0, ObjDesc.Empty, 0, AppearanceResult.Success), new PreviewAnimations(AvatarRig.WalkAnim, AvatarRig.ReadyAnim, []), now: 0);
        preview.HoldAnimation(AvatarRig.RunAnim, 1);
        Assert.Equal((AvatarRig.RunAnim, 1, AvatarRig.RunAnim), (preview.Sequence.CurrentNode!.Value.AnimId, preview.HeldFrame, preview.HeldAnimation));
        preview.Advance(1.0);
        Assert.Equal(1, preview.Sequence.FrameNumber); // held at 0 fps

        preview.StopAnimation(PaperDollFigure.HeldFrame);
        Assert.Equal((AvatarRig.ReadyAnim, AvatarRig.ReadyAnim), (preview.Sequence.CurrentNode!.Value.AnimId, preview.HeldAnimation));
    }

    /// <summary>The human motion table of the dats has a ready pose for the stances a mage wields into: Magic, HandCombat and SwordCombat.</summary>
    [RequiresDatsFact]
    public void The_dats_human_motion_table_has_a_ready_pose_for_her_stances()
    {
        var sources = AvatarSources.FromDats(fixture.Dats, new Lifestone.Data.Textures.TextureLoader(fixture.Dats), new Lifestone.Data.Models.GfxObjMeshCache(fixture.Dats));
        var human = sources.GetMotionTable(0x09000001);
        foreach (var style in new[] { CombatStances.Magic, CombatStances.HandCombat, CombatStances.SwordCombat })
        {
            Assert.True(DollStance.TryResolve(human, style, out var pose, out var detail), detail);
            Assert.Equal(MotionCommands.Ready, pose.Substate);
            Assert.NotEqual(0u, pose.Animation);
        }
    }

    private static GameState Wielding(params Piece[] pieces)
    {
        var harness = new ReducerHarness(track: false);
        harness.EnterWorld();
        harness.Reducer.OnPlayerDescription(
            harness.Context,
            new GameEventHeader(ReducerHarness.PlayerGuid, 1, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Equipped = [.. pieces.Select(p => new EquippedDesc(p.Guid, (uint)p.Slot, 0))] });
        foreach (var piece in pieces)
        {
            harness.Reducer.OnCreateObject(harness.Context, ReducerHarness.Create(piece.Guid, ReducerHarness.Stamps(), null, name: piece.Name, itemType: piece.ItemType), isUpdate: false);
        }

        return harness.State;
    }
}
