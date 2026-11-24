using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Data.Textures;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The examine window in the shell over the user's dats: the two ids and the busy count (<c>gmExaminationUI::RecvNotice_ExamineObject</c> 11.6096 0x004ABB30, <c>SetAppraiseInfo</c> 0x004ADE60), the re-ask while it stays open out of
/// peace (<c>UseTime</c> 0x004AB8B0), the selection it follows (<c>RecvNotice_SelectionChanged</c> 0x004AB750) and the 3D creature view (<c>BasicCreatureExamineUI::Init</c> 0x004ABD40). The answers are scripted 00C9s for an NPC's
/// guid (D23: no creature is spawned).
/// </summary>
public sealed class ExaminePollTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Player = 0x50000001;
    private const uint Kit = 0x80000A02;
    private const uint Npc = 0x7A9B4027;
    private const uint Other = 0x7A9B4028;

    private static AceAppraisal CreatureAnswer(int health) => new()
    {
        Success = true,
        Ints = new Dictionary<uint, int> { [AppraisalIds.ItemType] = 0x10, [AppraisalIds.Level] = 8 },
        Strings = new Dictionary<uint, string> { [AppraisalIds.Name] = "Thelnoth Cort the Healer" },
        Creature = new AceCreatureProfile((uint)health, 60) { Attributes = [20, 60, 60, 75, 90, 65, 70, 50, 80, 60] },
    };

    // A character's page (PropertyInt 261 makes it one, ExamineCreatureLines.KindOf): an allegiance rank and name fill the allegiance text 0x1000053A, and the monarch, patron, age and deaths fill the information rows.
    private static AceAppraisal CharacterAnswer(int health) => new()
    {
        Success = true,
        Ints = new Dictionary<uint, int>
        {
            [AppraisalIds.ItemType] = 0x10, [AppraisalIds.Level] = 8, [ExamineCreatureLines.CharacterTitleId] = 1, [ExamineCreatureLines.GenderId] = 1, [ExamineCreatureLines.HeritageId] = 1,
            [ExamineCreatureLines.AllegianceRankId] = 3, [ExamineCreatureLines.AgeId] = 93_784, [ExamineCreatureLines.DeathsId] = 0,
        },
        Strings = new Dictionary<uint, string>
        {
            [AppraisalIds.Name] = "Thelnoth Cort the Healer", [ExamineCreatureLines.AllegianceNameId] = "Order of the Stone", [ExamineCreatureLines.MonarchId] = "King Ardent", [ExamineCreatureLines.PatronId] = "Thane Brisk",
        },
        Creature = new AceCreatureProfile((uint)health, 60) { Attributes = [20, 60, 60, 75, 90, 65, 70, 50, 80, 60] },
    };

    private static AceAppraisal KitAnswer() => new()
    {
        Success = true,
        Ints = new Dictionary<uint, int> { [AppraisalIds.ItemType] = 0x8000, [AppraisalIds.Value] = 1200 },
        Strings = new Dictionary<uint, string> { [AppraisalIds.Name] = "Handy Healing Kit" },
    };

    private sealed class Game(LoginRig rig, GamePlayScreen screen, IInboundMessageHandler handler, RecordingViewHost views) : IDisposable
    {
        private uint _sequence = 100;
        private byte _qualities = 10;

        public uint Selected { get; set; }

        public LoginRig Rig => rig;

        public GamePlayScreen Screen => screen;

        public RecordingViewHost Views => views;

        public InboundContext Context => new(0, MessageQueue.SmartBox, 0);

        public GameExaminePanel Examine => Assert.IsType<GameExaminePanel>(screen.PanelHost!.Examine);

        public int Busy => rig.Manager.Busy.Count;

        public void Create(CreateObjectMsg message) => handler.OnCreateObject(Context, message, isUpdate: false);

        public void Answer(uint guid, AceAppraisal info) =>
            Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceVendorWriters.IdentifyResponse(Player, ++_sequence, guid, info), handler).Outcome);

        public void Put(uint item, uint container) => handler.OnInventoryPutObjInContainer(Context, new GameEventHeader(Player, ++_sequence, 0x0022), new InventoryPutObjInContainerEvent(item, container, 0, 0));

        public void NotFound(uint guid) => Answer(guid, new AceAppraisal { Success = false });

        public void Mode(int mode) => handler.OnPrivateUpdate(Context, new PrivateUpdateMsg(PrivateUpdateKind.PropertyInt, ++_qualities, CombatModes.Property, mode, default, default, default));

        public void Frames(int n)
        {
            for (var i = 0; i < n; i++)
            {
                rig.Frame();
            }
        }

        public void Seconds(double seconds) => Frames((int)Math.Ceiling(seconds / LoginRig.Step));

        public void Dispose() => rig.Dispose();
    }

    private static CreateObjectMsg Item(uint guid, string name, uint itemType, uint? container)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), container is null ? ReducerHarness.Position(0x860201AD) : null, name: name);
        return basis with { Weenie = basis.Weenie with { IconId = 0x060011D0, ItemType = itemType, ContainerId = container } };
    }

    private Game Enter(bool view = false, UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        IInboundMessageHandler? handler = null;
        var views = new RecordingViewHost();
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, view3D: view, viewHost: view ? views : null, glitches: glitches);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        var game = new Game(rig, screen, handler!, views);
        screen.SelectionUi!.SelectedProvider = () => game.Selected;
        handler!.OnPlayerCreate(game.Context, new PlayerCreateMsg(Player));
        game.Create(ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), state: PhysicsState.Hidden | PhysicsState.Gravity, name: "Tester"));
        game.Create(Item(Kit, "Handy Healing Kit", 0x8000, Player));
        game.Create(Item(Npc, "Thelnoth Cort the Healer", 0x10, null));
        game.Create(Item(Other, "Lady Gwyneth", 0x10, null));
        handler.OnPlayerDescription(game.Context, new GameEventHeader(Player, 1, 0x0013), new PlayerDescriptionMsg { Attributes = [new AttributeDesc(1, 0, 100, 0)], Inventory = [new ContentDesc(Kit, 0)] });
        game.Frames(2);
        return game;
    }

    [RequiresLocalDatsFact]
    public void Open_awaits_the_id_and_raises_the_busy_count_once_and_the_answer_makes_it_current_and_releases_it()
    {
        using var g = Enter();
        var examine = g.Examine;
        var before = g.Busy;
        Assert.True(examine.Open(Npc));
        Assert.Equal(Npc, examine.AwaitingGuid);
        Assert.Equal(0u, examine.CurrentGuid);
        Assert.Equal(before + 1, g.Busy);
        Assert.True(examine.Open(Other)); // a second examine while the first is awaited: the count stays at one (RecvNotice_ExamineObject raises it only when nothing was awaited)
        Assert.Equal(before + 1, g.Busy);
        Assert.Equal(Other, examine.AwaitingGuid);

        g.Answer(Npc, CreatureAnswer(55)); // the first object's late answer: neither awaited nor current
        Assert.Equal(0, examine.Fills);
        g.Answer(Other, CreatureAnswer(40));
        Assert.Equal(1, examine.Fills);
        Assert.Equal(0u, examine.AwaitingGuid);
        Assert.Equal(Other, examine.CurrentGuid);
        Assert.Equal(before, g.Busy);
        examine.Close();
    }

    [RequiresLocalDatsFact]
    public void A_creature_is_asked_again_on_the_first_frame_out_of_peace_and_then_every_three_quarters_of_a_second_never_in_peace()
    {
        using var g = Enter();
        var examine = g.Examine;
        g.Mode(1); // peace
        examine.Open(Npc);
        g.Answer(Npc, CreatureAnswer(55));
        g.Seconds(1.5);
        Assert.Equal(0, examine.Polls); // peace: nothing asked, the timer not re-armed

        g.Mode(2); // melee (0x02CD)
        g.Frames(1);
        Assert.Equal(1, examine.Polls); // the first frame in combat asks at once: m_timeNextUpdate ran out long ago
        var poll = Assert.IsAssignableFrom<IdentifyHandle>(examine.LastPoll);
        Assert.Equal((ActionKind.Identify, ActionSource.Ui), (poll.Kind, poll.Source));
        g.Answer(Npc, CreatureAnswer(50)); // the re-ask's answer fills the window again
        Assert.Equal("Health: 50/60 (83 %)", examine.VitalLines[0]);
        Assert.Equal(2, examine.Fills);
        g.Seconds(0.7);
        Assert.Equal(1, examine.Polls); // not before 0.75 s
        g.Seconds(0.1);
        Assert.Equal(2, examine.Polls);
        g.Answer(Npc, CreatureAnswer(49));

        g.Mode(1);
        g.Seconds(1.5);
        Assert.Equal(2, examine.Polls); // back in peace: no more
        examine.Close();
    }

    [RequiresLocalDatsFact]
    public void Mode_zero_before_any_0x02CD_counts_as_peace_and_items_are_never_asked_again()
    {
        using var g = Enter();
        var examine = g.Examine;
        Assert.Equal(0, g.Rig.Session!.State.Self.Qualities.CombatMode);
        examine.Open(Npc);
        g.Answer(Npc, CreatureAnswer(55));
        g.Seconds(1.5);
        Assert.Equal(0, examine.Polls);

        g.Mode(2);
        examine.Open(Kit);
        g.Answer(Kit, KitAnswer());
        g.Seconds(1.5);
        Assert.Equal(0, examine.Polls); // an item: UseTime asks only the creature and character windows
        examine.Close();
    }

    [RequiresLocalDatsFact]
    public void A_not_found_answer_to_a_re_ask_keeps_the_window_and_an_answer_for_another_guid_is_ignored()
    {
        using var g = Enter();
        var examine = g.Examine;
        g.Mode(2);
        examine.Open(Npc);
        g.Answer(Npc, CreatureAnswer(55));
        var lines = examine.VitalLines;
        g.Answer(Other, CreatureAnswer(10));
        Assert.Same(lines, examine.VitalLines);
        g.Frames(1);
        g.NotFound(Npc); // ACE's empty answer for an object it destroyed (GameEventIdentifyObjectResponse with no section)
        Assert.Same(lines, examine.VitalLines);
        Assert.Equal(ExamineKind.Creature, examine.Kind);
        Assert.True(examine.IsOpen);
        examine.Close();
    }

    [RequiresLocalDatsFact]
    public void The_window_follows_the_selection_while_it_shows_and_hides_when_the_selection_clears()
    {
        using var g = Enter();
        var examine = g.Examine;
        g.Selected = Npc; // selected while the window is hidden: not followed
        g.Frames(2);
        Assert.False(examine.IsOpen);

        examine.Open(Kit); // the player examines an item: the first frame keeps it (the selection did not change since the last frame)
        g.Frames(2);
        Assert.Equal(Kit, examine.ShownGuid);
        Assert.Equal(1, examine.Opens);

        g.Selected = Other;
        g.Frames(2);
        Assert.Equal(Other, examine.ShownGuid);
        Assert.Equal(2, examine.Opens);
        g.Selected = Other; // the same again: nothing
        g.Frames(2);
        Assert.Equal(2, examine.Opens);

        g.Selected = 0;
        g.Frames(2);
        Assert.False(examine.IsOpen);
    }

    [RequiresLocalDatsFact]
    public void Close_while_awaiting_releases_the_busy_count_and_a_late_answer_does_not_reopen_the_window()
    {
        using var g = Enter();
        var examine = g.Examine;
        var before = g.Busy;
        examine.Open(Npc);
        Assert.Equal(before + 1, g.Busy);
        examine.Close();
        Assert.Equal(before, g.Busy);
        Assert.Equal(0u, examine.AwaitingGuid);
        g.Answer(Npc, CreatureAnswer(55));
        Assert.False(examine.IsOpen);
        Assert.Equal(0, examine.Fills);
    }

    [RequiresLocalDatsFact]
    public void With_the_retail_window_flag_the_window_shows_at_the_first_answer_a_close_only_hides_and_an_empty_re_ask_flips_to_an_item_page()
    {
        using var g = Enter(glitches: UiRetailGlitches.ExamineWindowLifecycle);
        var examine = g.Examine;
        var before = g.Busy;
        examine.Open(Npc);
        Assert.False(examine.IsOpen); // SetAppraiseInfo 0x004ADE60 shows the window for a first answer
        g.Answer(Npc, CreatureAnswer(55));
        Assert.True(examine.IsOpen);
        var lines = examine.VitalLines;

        examine.Open(Other); // the last object's page stays until the answer
        Assert.Same(lines, examine.VitalLines);
        Assert.True(examine.IsOpen);
        examine.Close(); // only hides: the wait and the busy count stay
        Assert.False(examine.IsOpen);
        Assert.Equal(Other, examine.AwaitingGuid);
        Assert.Equal(before + 1, g.Busy);
        g.Answer(Other, CreatureAnswer(40)); // the late first answer shows the window again
        Assert.True(examine.IsOpen);
        Assert.Equal(before, g.Busy);
        Assert.StartsWith("Health: 40/60 ", examine.VitalLines[0], StringComparison.Ordinal);

        g.Mode(2);
        g.Frames(1);
        g.NotFound(Other); // the re-ask's empty answer about a held creature: retail picks the item window (no creature profile)
        Assert.Equal(ExamineKind.Item, examine.Kind);
        Assert.True(examine.IsOpen);
    }

    [RequiresLocalDatsFact]
    public void The_screen_ending_tears_the_panel_down_and_releases_its_busy_count()
    {
        using var g = Enter();
        var examine = g.Examine;
        var before = g.Busy;
        examine.Open(Npc);
        Assert.Equal(before + 1, g.Busy);
        g.Rig.Flow.QueueUIMode(UiModes.CharacterManagement);
        g.Frames(4);
        Assert.Equal(before, g.Busy);
        Assert.Null(GameExaminePanel.Of(g.Screen.PanelControllers!.Context));
    }

    [RequiresLocalDatsFact]
    public void The_shown_item_moving_into_the_pack_makes_its_inscription_writable_while_the_window_stays_open()
    {
        // gmExaminationUI::RecvNotice_ServerSaysMoveItem (11.6096 0x004ADB80) re-runs SetInscriptionEditableState.
        using var g = Enter();
        const uint Ring = 0x80000A08;
        var ring = Item(Ring, "Silver Ring", 0x8, null);
        g.Create(ring with { Weenie = ring.Weenie with { ObjectDescriptionFlags = GameExaminePanel.InscribableFlag } });
        g.Frames(1);
        var examine = g.Examine;
        examine.Open(Ring);
        g.Answer(Ring, new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [AppraisalIds.Value] = 5 } });
        Assert.False(examine.InscriptionEditable); // on the ground
        g.Put(Ring, Player); // 0x0022 InventoryPutObjInContainer: picked up into the main pack
        g.Frames(1);
        Assert.True(examine.InscriptionEditable);
        examine.Close();
    }

    // ------------------------------------------------------------------ the creature view

    [RequiresLocalDatsFact]
    public void The_examined_creature_is_copied_into_the_viewport_framed_by_its_box_and_not_rebuilt_by_a_re_ask()
    {
        using var g = Enter(view: true);
        var examine = g.Examine;
        Assert.DoesNotContain(g.Views.AttachedFigures, static f => f.ViewportId == GameExaminePanel.ViewportId); // nothing before the first creature
        g.Mode(2);
        examine.Open(Npc);
        g.Answer(Npc, CreatureAnswer(55));
        var (_, attached) = Assert.Single(g.Views.AttachedFigures, static f => f.ViewportId == GameExaminePanel.ViewportId);
        var view = Assert.IsType<ExamineCreatureView>(attached);
        Assert.Same(examine.View, view);
        var preview = Assert.IsType<Lifestone.Client.Avatars.CreaturePreview>(view.Preview);
        Assert.Equal(0x02000001u, preview.Setup.Id); // the object's Setup
        Assert.Equal(ExamineViewCamera.Heading, preview.Heading);
        Assert.Equal(1, examine.ViewBuilds);
        Assert.Equal(45f, view.FieldOfViewRadians * 180f / MathF.PI, 3);

        // The camera from the copy's own box at the viewport's live size, behind the box along -Y.
        var viewport = g.Screen.Root!.GetChildRecursive(GameExaminePanel.ViewportId)!;
        Assert.Equal(ExamineViewCamera.Fit(view.Box, viewport.Box.Width, viewport.Box.Height), view.CameraPosition);
        Assert.True(view.CameraPosition.Y < view.Box.Min.Y);
        Assert.True(view.Box.Size.Z > 1f); // a human is taller than a metre

        g.Frames(1);
        Assert.Equal(1, examine.Polls);
        g.Answer(Npc, CreatureAnswer(50));
        Assert.Equal(1, examine.ViewBuilds); // the default: the same object, Setup and appearance

        examine.Close();
        Assert.Null(view.Preview); // RemoveAllObjects
    }

    [RequiresLocalDatsFact]
    public void With_the_retail_rebuild_flag_every_answer_makes_the_copy_again()
    {
        using var g = Enter(view: true, glitches: UiRetailGlitches.ExamineViewRebuild);
        var examine = g.Examine;
        g.Mode(2);
        examine.Open(Npc);
        g.Answer(Npc, CreatureAnswer(55));
        g.Frames(1);
        g.Answer(Npc, CreatureAnswer(50));
        Assert.Equal(2, examine.ViewBuilds);
        examine.Close();
    }

    [RequiresLocalDatsFact]
    public void The_rows_over_the_picture_own_their_surfaces_and_a_press_on_the_picture_is_not_a_world_press()
    {
        using var g = Enter(view: true);
        var examine = g.Examine;
        examine.Open(Npc);
        g.Answer(Npc, CreatureAnswer(55));
        g.Frames(1);
        var root = g.Screen.Root!;
        var viewport = root.GetChildRecursive(GameExaminePanel.ViewportId)!;
        foreach (var id in new[] { GameExaminePanel.StatsListId, GameExaminePanel.InfoListId, GameExaminePanel.AllegianceTextId })
        {
            Assert.True(root.GetChildRecursive(id)!.OwnsSurface, $"0x{id:X8} owns a surface over the picture");
        }

        Assert.Contains(GameExaminePanel.StatsListId, examine.ViewOverlays); // the one the dat leaves without

        var box = viewport.ScreenBox;
        var hit = g.Rig.Manager.HitTest((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        Assert.NotNull(hit);
        Assert.NotSame(viewport, hit); // the stat list over the picture takes the press, as retail's z order does
        examine.Close();
    }

    /// <summary>
    /// Every surface over the picture, after re-asks' answers and a close and reopen, holds what a whole paint from nothing draws. The stat rows' backing is translucent (alpha 175 in a whole paint); a surface that does not
    /// erase blends each repaint over the last. The character's answer also fills the information list 0x10000335 and the allegiance text 0x1000053A, whose surfaces erase in the dat (property 0x51).
    /// </summary>
    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_creature_answered_again_and_reopened_repaints_the_rows_over_the_picture_as_a_whole_paint_does(bool character)
    {
        using var g = Enter(view: true);
        var images = new DatUiImageSource(new TextureLoader(fixture.Dats), g.Rig.Log);
        var live = new UiCompositor(images, g.Rig.Log);
        live.Attach(g.Rig.Manager);
        Settle(live);
        var examine = g.Examine;
        Func<int, AceAppraisal> answer = character ? CharacterAnswer : CreatureAnswer;
        examine.Open(Npc);
        foreach (var health in (ReadOnlySpan<int>)[55, 50, 45, 40])
        {
            g.Answer(Npc, answer(health)); // the first answer, then three re-asks' answers: each refills the rows
            g.Frames(1);
            Settle(live);
        }

        examine.Close();
        g.Frames(1);
        Settle(live);
        examine.Open(Npc); // the pending page clears the rows and the texts
        g.Frames(1);
        Settle(live);
        g.Answer(Npc, answer(35));
        g.Frames(1);
        Settle(live);

        if (character)
        {
            Assert.Equal(ExamineCreatureKind.Character, examine.CreaturePage!.Kind);
            Assert.Contains(new ExamineRow("Monarch:", "King Ardent", ExamineColor.Normal), examine.CreaturePage.Info);
            Assert.Equal("Order of the Stone", examine.CreaturePage.AllegianceNameText);
        }

        var surfaces = new List<IUiRegionView>();
        g.Rig.Manager.CollectSurfaces(surfaces);
        var painted = surfaces.Select(s => live.GetSurface(s)!.Pixels.ToArray()).ToList();

        // The same window painted whole, from nothing.
        var fresh = new UiCompositor(images, g.Rig.Log);
        fresh.Attach(g.Rig.Manager);
        Settle(fresh);
        for (var i = 0; i < surfaces.Count; i++)
        {
            var whole = fresh.GetSurface(surfaces[i])!;
            for (var p = 0; p < whole.Pixels.Length; p += 4)
            {
                if (whole.Pixels[p + 3] != painted[i][p + 3] || (whole.Pixels[p + 3] != 0 && !whole.Pixels.AsSpan(p, 3).SequenceEqual(painted[i].AsSpan(p, 3))))
                {
                    var at = p / 4;
                    Assert.Fail($"surface 0x{surfaces[i].ElementId:X8}: the repaint differs from a whole paint first at ({at % whole.Width}, {at / whole.Width}): alpha {painted[i][p + 3]}, whole {whole.Pixels[p + 3]}");
                }
            }
        }

        foreach (var id in new[] { GameExaminePanel.StatsListId, GameExaminePanel.InfoListId, GameExaminePanel.AllegianceTextId })
        {
            var element = g.Screen.Root!.GetChildRecursive(id)!;
            Assert.True(element.OwnsSurface && element.ShouldEraseBackground, $"0x{id:X8} owns a surface that erases");
        }

        examine.Close();
    }

    private static void Settle(UiCompositor compositor)
    {
        for (var i = 0; i < 2000 && (compositor.HasPendingWork || i == 0); i++)
        {
            if (!compositor.Composite(long.MaxValue))
            {
                Thread.Sleep(2);
            }
        }

        Assert.False(compositor.HasPendingWork);
    }
}
