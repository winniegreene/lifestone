using System.Numerics;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.CharacterCreation;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Appearance;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Models;
using Lifestone.Data.Textures;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The barber window over the real layout and the user's CharGen data, in the stand-in's world (docs/retail-ui.md section 23.22): its place and parts in the gameplay layout, the
/// open on the stand-in's StartBarber with every index recovered, the spinners, wheel, slider and turn, Apply's FinishBarber confirmed by the stand-in's F625, Cancel, the option row of
/// the Undead, Empyreans and Umbraens, the preview's Setup with and without <see cref="UiRetailGlitches.BarberPreviewSetup"/>, and a second open's reset.
/// </summary>
public sealed class GameBarberWindowTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private sealed class Rig(LoginRig login, StandInServer server, StandInDatBarber? barber) : IDisposable
    {
        public LoginRig Login { get; } = login;

        public StandInServer Server { get; } = server;

        public StandInDatBarber? Barber { get; } = barber;

        public GameBarberWindow Window => Assert.IsType<GameBarberWindow>(Assert.IsType<GamePlayScreen>(Login.Flow.CurrentScreen).Root!.GetChildRecursive(GameBarberWindow.WindowId));

        public void Dispose() => Login.Dispose();

        public void Start()
        {
            Assert.True(Server.StartBarber());
            Assert.True(Login.RunUntil(() => Window.Visible, 10), "the barber did not open: " + string.Join(" | ", Login.Log.Lines.Where(static l => l.Contains("barber", StringComparison.OrdinalIgnoreCase))));
        }
    }

    private static CharGenLook Plain(int heritage, int sex) =>
        new(heritage, sex, 0, 0, 0.5, 0, 0, 0, 0, 0.5, GearChoice.None, GearChoice.None, GearChoice.None, GearChoice.None);

    private Rig Enter(CharGenLook? look = null, UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        IInboundMessageHandler? handler = null;
        var login = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, view3D: true, glitches: glitches);
        login.Run(2.5);
        StandInDatBarber? barber = null;
        if (look is { } chosen)
        {
            var data = Cg3DViewData.FromDats(fixture.Dats, new TextureLoader(fixture.Dats), new GfxObjMeshCache(fixture.Dats));
            barber = new StandInDatBarber(data, CharGenCatalog.Load(fixture.Dats), chosen, static desc => new FixedDresser(desc));
        }

        StandInSessions.AnswerWorld(handler!, new StandInVisit { Barber = barber }, TimeSpan.FromSeconds(0.1));
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        login.Frame();
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(login.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        sink.OnPlayerCreate(new InboundContext(0, MessageQueue.SmartBox, 0), new PlayerCreateMsg(ReducerHarness.PlayerGuid));
        login.Frame();
        Assert.True(login.RunUntil(() => (login.Flow.CurrentScreen as GamePlayScreen)?.Root?.GetChildRecursive(GameBarberWindow.WindowId) is GameBarberWindow, 5), "the barber window was not built");
        login.Run(0.5);
        return new Rig(login, StandInSessions.Server(handler!), barber);
    }

    private sealed class FixedDresser(ObjDesc look) : IStandInDresser
    {
        public ObjDesc Player(IReadOnlyList<StandInWorn> worn) => look;

        public ObjDesc Item(StandInWorn piece) => look;
    }

    [RequiresLocalDatsFact]
    public void The_window_is_gmBarberUI_under_the_world_view_hidden_with_its_parts()
    {
        using var rig = Enter();
        var window = rig.Window;
        Assert.False(window.Visible); // ElementHide (0x3B) true in the smartbox's record
        Assert.Equal(0x1000049Au, window.Parent?.ElementId); // gmSmartBoxUI
        Assert.Equal((20, 20, 500, 440), (window.Box.X0, window.Box.Y0, window.Box.Width, window.Box.Height));
        foreach (var part in new[] { CharGenAppearancePart.Hair, CharGenAppearancePart.Eyes, CharGenAppearancePart.Nose, CharGenAppearancePart.Mouth, CharGenAppearancePart.Skin })
        {
            Assert.NotNull(window.Spinner(part));
            Assert.NotNull(window.Arrow(part, CharGenAppearancePage.LeftArrowId));
            Assert.NotNull(window.Arrow(part, CharGenAppearancePage.RightArrowId));
        }

        for (var i = 0; i < GameBarberWindow.SpotCount; i++)
        {
            Assert.NotNull(window.Bullet(i));
            Assert.NotNull(window.Pointer(i));
        }

        Assert.IsType<UiViewport>(window.GetChildRecursive(GameBarberWindow.ViewportId));
        Assert.NotNull(window.ShadeScroll);
        Assert.NotNull(window.GradCircle);
        Assert.NotNull(window.RotateClockButton);
        Assert.NotNull(window.RotateCounterClockButton);
        Assert.Equal((352, 274), (window.ApplyButton!.Box.X0, window.ApplyButton.Box.Y0));
        Assert.Equal((232, 274), (window.CancelButton!.Box.X0, window.CancelButton.Box.Y0));
        for (var i = 0; i < 3; i++)
        {
            Assert.True(window.Option(i)!.InqProperty(UiPropertyIds.ButtonBooleanButton, out _)); // the option checkboxes are toggles
        }

        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(retailui-runtime): class 0x1000004A", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(barber-layout)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void The_stand_ins_start_opens_it_on_the_players_own_face()
    {
        var look = Plain(1, 1) with { HairStyle = 3, EyeStrip = 2, NoseStrip = 4, MouthStrip = 5, HairColor = 1, HairShade = 0.75, EyeColor = 2, SkinShade = 0.6 };
        using var rig = Enter(look);
        rig.Start();
        var window = rig.Window;
        var state = window.Character!;
        var expected = rig.Barber!.LookOf(rig.Barber.Current);
        Assert.Equal((3, 2, 4, 5), (state.HairStyle, state.EyesStrip, state.NoseStrip, state.MouthStrip));
        Assert.Equal((1, 2), (state.HairColor, state.EyeColor));
        Assert.Equal((expected.HairShade, expected.SkinShade), (state.HairShade, state.SkinShade));
        Assert.Equal(-1, state.HeadgearStyle); // the random CharGen outfit, with no hat
        Assert.Equal(CharGenAppearancePart.Hair, window.CurrentPart);
        Assert.Equal(UiStateIds.Highlight, window.Spinner(CharGenAppearancePart.Hair)!.State);
        Assert.Equal(UiStateIds.Normal, window.Spinner(CharGenAppearancePart.Mouth)!.State);
        Assert.True(window.Arrow(CharGenAppearancePart.Skin, CharGenAppearancePage.LeftArrowId)!.Ghosted);
        Assert.False(window.OptionShown);
        Assert.True(window.ShadeScroll!.TryGetFloatProperty(UiPropertyIds.ScrollbarPosition, out var position));
        Assert.Equal((float)state.HairShade, position);
        Assert.Equal(0u, window.View!.AlternateSetupId);
        Assert.Equal(BarberRules.Heading, window.View.Heading);
        Assert.Equal(new Vector3(0f, -0.65f, 1.7f), window.View.CameraPosition);
        Assert.NotNull(window.View.Preview);
        Assert.Equal(1, window.Opens);

        // gmBarberUI never starts or stops the view's animation: the figure keeps the pose gmCG3DView::Update (0x004EF660) makes it in (CPhysicsObj::makeObject of the Setup: its default motion table's
        // default state, else its default animation, else its resting placement), never the CharGen rest animation the character creation view holds.
        Assert.True(window.View.KeepsMadePose);
        Assert.False(window.View.IsAnimating);
        var preview = window.View.Preview!;
        Assert.Equal(0u, preview.Setup.DefaultMotionTableId); // the human CharGen Setup names no motion table
        Assert.DoesNotContain(preview.Sequence.Nodes, n => n.AnimId == preview.Animations.Rest || n.AnimId == preview.Animations.Animation);
        Assert.All(preview.Sequence.Nodes, n => Assert.Equal(preview.Setup.DefaultAnimationId, n.AnimId));
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(barber-view-pose)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Arrows_spots_and_the_slider_change_the_face()
    {
        using var rig = Enter(Plain(1, 1));
        rig.Start();
        var window = rig.Window;
        var state = window.Character!;
        var hairs = window.Choice(CharGenAppearancePart.Hair).NumChoices;
        Assert.True(rig.Login.Click(window.Arrow(CharGenAppearancePart.Hair, CharGenAppearancePage.LeftArrowId)!)); // the window was brought in front of the world viewport (TODO(barber-zorder))
        Assert.Equal(hairs - 1, state.HairStyle); // wraps
        Assert.True(rig.Login.Click(window.Arrow(CharGenAppearancePart.Hair, CharGenAppearancePage.RightArrowId)!));
        Assert.Equal(0, state.HairStyle);

        Assert.True(rig.Login.Click(window.Spinner(CharGenAppearancePart.Nose)!));
        Assert.Equal(CharGenAppearancePart.Nose, window.CurrentPart);
        Assert.Equal(UiStateIds.Normal, window.Spinner(CharGenAppearancePart.Hair)!.State);
        Assert.Equal(UiStateIds.Highlight, window.Spinner(CharGenAppearancePart.Nose)!.State);
        Assert.Equal(1, window.Choice(CharGenAppearancePart.Nose).NumColors); // the one skin swatch
        rig.Login.Manager.BroadcastElementMessage(window.ShadeScroll!, UiMessageIds.ScrollbarPosition, 250, 0);
        Assert.Equal(0.25, state.SkinShade, 6);

        Assert.True(rig.Login.Click(window.Spinner(CharGenAppearancePart.Hair)!));
        var colors = window.Choice(CharGenAppearancePart.Hair).NumColors;
        Assert.True(rig.Login.Click(window.Bullet(colors - 1)!));
        Assert.Equal(colors - 1, state.HairColor);
        Assert.True(window.Pointer(colors - 1)!.Visible);
        Assert.True(rig.Login.Click(window.Bullet(8)!)); // past the hair colours: nothing
        Assert.Equal(colors - 1, state.HairColor);

        Assert.True(rig.Login.Click(window.Spinner(CharGenAppearancePart.Eyes)!));
        Assert.False(window.ShadeScroll!.Visible); // the eyes show the plug and have no slider
    }

    [RequiresLocalDatsFact]
    public void The_figure_turns_once_in_three_seconds_and_the_same_button_stops_it()
    {
        using var rig = Enter(Plain(1, 1));
        rig.Start();
        var window = rig.Window;
        Assert.True(rig.Login.Click(window.RotateClockButton!));
        Assert.True(window.IsRotating);
        rig.Login.Frame();
        var start = window.Heading;
        rig.Login.Run(1.5);
        Assert.InRange((window.Heading - start + 360f) % 360f, 175f, 185f); // half a turn in 1.5 s
        Assert.True(rig.Login.Click(window.RotateCounterClockButton!));
        Assert.True(window.IsRotating); // the other button takes over
        Assert.True(rig.Login.Click(window.RotateCounterClockButton!));
        Assert.False(window.IsRotating);
    }

    [RequiresLocalDatsFact]
    public void Apply_sends_composes_words_the_stand_in_confirms_and_cancel_sends_nothing()
    {
        using var rig = Enter(Plain(1, 1));
        rig.Start();
        var window = rig.Window;
        Assert.True(rig.Login.Click(window.CancelButton!));
        Assert.False(window.Visible);
        Assert.Empty(rig.Server.BarberFinishes);
        Assert.True(rig.Server.BarberActive);

        rig.Window.Open(rig.Barber!.Current);
        Assert.True(rig.Login.Click(window.Arrow(CharGenAppearancePart.Hair, CharGenAppearancePage.RightArrowId)!));
        var look = window.Character!.ToLook();
        Assert.True(rig.Login.Click(window.ApplyButton!));
        Assert.False(window.Visible);
        // This rig's player has no object of its own (no CreateObject), so the stand-in sends no F625 here; the confirmation is BarberSessionTests'.
        Assert.True(rig.Login.RunUntil(() => rig.Server.BarberFinishes.Count > 0, 5), window.LastFinishHandle?.Summary);
        Assert.NotNull(window.LastFinishHandle);
        var received = Assert.Single(rig.Server.BarberFinishes);
        Assert.Null(received.Refusal);
        Assert.Equal(window.LastFinish, received.Requested);
        Assert.Equal(1, rig.Barber.Look.HairStyle);
        Assert.Equal(rig.Barber.IdsOf(look with { Headgear = GearChoice.None }).ToWords()[..13], received.Requested.ToWords()[..13]);
    }

    [RequiresLocalDatsTheory]
    [InlineData(UiRetailGlitches.None)]
    [InlineData(UiRetailGlitches.BarberPreviewSetup)]
    public void An_undead_shows_no_flame_and_its_preview_follows_the_hair_unless_retails(UiRetailGlitches glitches)
    {
        using var rig = Enter(Plain(11, 1), glitches);
        rig.Start();
        var window = rig.Window;
        Assert.True(window.OptionShown);
        Assert.False(window.OptionChecked);
        Assert.Equal((352, 298), (window.ApplyButton!.Box.X0, window.ApplyButton.Box.Y0));
        Assert.Equal(BarberRules.UndeadMaleSkeleton, window.View!.AlternateSetupId); // pinned to the server's Setup

        var zombie = CharGenData.Load(fixture.Dats).GetHeritage(11).Genders[1].HairStyles.ToList().FindIndex(static s => s.AlternateSetup == BarberRules.UndeadMaleZombie);
        window.Step(CharGenAppearancePart.Hair, zombie);
        var retail = glitches == UiRetailGlitches.BarberPreviewSetup;
        Assert.Equal(retail ? BarberRules.UndeadMaleSkeleton : BarberRules.UndeadMaleZombie, window.View.AlternateSetupId);

        Assert.True(rig.Login.Click(window.Option(0)!));
        Assert.True(window.OptionChecked);
        Assert.Equal(BarberRules.UndeadMaleZombieNoFlame, window.View.AlternateSetupId);
        Assert.Equal(BarberRules.UndeadMaleZombieNoFlame, window.View.Preview?.Setup.Id);
        var effects = new List<BarberApply>();
        window.LocalEffects = effects.Add; // the play mode's hook: AvatarSet.BarberLocalEffects on the player
        Assert.True(rig.Login.Click(window.ApplyButton));
        Assert.Equal(BarberRules.UndeadMaleZombieNoFlame, window.LastFinish?.SetupId);
        Assert.Equal(new BarberApply(BarberRules.UndeadMaleZombieNoFlame, 0, 0, true, 0), window.LastApply);
        Assert.Equal([new BarberApply(BarberRules.UndeadMaleZombieNoFlame, 0, 0, true, 0)], effects); // the particles destroyed, no script for no flame
        Assert.Equal(1, window.LocalEffectsApplied);
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(barber-local-effects)", StringComparison.Ordinal));

        // A second open on the no-flame Setup: checked, pinned to it, the heading and camera reset.
        window.Rotate(1); // the turn runs while the window is hidden too
        rig.Login.Run(0.5);
        Assert.NotEqual(BarberRules.Heading, window.View.Heading);
        Assert.True(window.Open(rig.Barber!.Current with { SetupId = BarberRules.UndeadMaleSkeletonNoFlame }));
        Assert.True(window.OptionChecked);
        Assert.Equal(BarberRules.UndeadMaleSkeletonNoFlame, window.View.AlternateSetupId);
        Assert.Equal(BarberRules.Heading, window.View.Heading);
        Assert.Equal(new Vector3(0f, -0.65f, 1.7f), window.View.CameraPosition);
    }

    [RequiresLocalDatsFact]
    public void An_empyrean_shows_its_earthbound_option()
    {
        using var rig = Enter(Plain(9, 2));
        rig.Start();
        var window = rig.Window;
        Assert.True(window.OptionShown);
        Assert.False(window.OptionChecked);
        Assert.Equal(Text(rig, BarberRules.OptionTableEnum, "ID_Barber_Empyrean_Earthbound"), window.Option(0)!.Text);
        Assert.Equal(0u, window.View!.AlternateSetupId); // an Empyrean's view is not pinned
        Assert.True(window.Open(rig.Barber!.Current with { Option1 = 1 }));
        Assert.True(window.OptionChecked);
        Assert.True(rig.Login.Click(window.ApplyButton!));
        Assert.Equal(1u, window.LastFinish?.Option1);
        Assert.Equal(BarberRules.EmpyreanFemaleBoundMotion, window.LastApply?.MotionTableId);
    }

    [RequiresLocalDatsTheory]
    [InlineData(BarberRules.Umbraen, 2u, BarberRules.UmbraenFemaleCrown, BarberRules.UmbraenFemaleNoCrown, BarberRules.UmbraenFemaleNoCrownScript)]
    [InlineData(BarberRules.Penumbraen, 1u, BarberRules.PenumbraenMaleCrown, BarberRules.PenumbraenMaleNoCrown, 0u)]
    public void A_shadow_opens_on_its_crown_and_applies_its_crown_choice(uint heritage, uint gender, uint crown, uint noCrown, uint noCrownScript)
    {
        using var rig = Enter(Plain((int)heritage, (int)gender));
        rig.Start();
        var window = rig.Window;
        Assert.Equal(crown, rig.Barber!.Current.SetupId); // the sex's Setup in the dats is the crown Setup
        Assert.True(window.OptionShown);
        Assert.False(window.OptionChecked);
        Assert.Equal(Text(rig, BarberRules.OptionTableEnum, "ID_Barber_Shadow_NoCrown"), window.Option(0)!.Text);
        Assert.Equal(crown, window.View!.AlternateSetupId); // pinned to the server's Setup

        Assert.True(window.Open(rig.Barber.Current with { SetupId = noCrown }));
        Assert.True(window.OptionChecked);
        Assert.Equal(noCrown, window.View.AlternateSetupId);
        Assert.True(rig.Login.Click(window.ApplyButton!));
        Assert.Equal(noCrown, window.LastFinish?.SetupId);
        Assert.Equal(new BarberApply(noCrown, 0, noCrownScript, true, 0), window.LastApply);
        Assert.True(rig.Login.RunUntil(() => rig.Server.BarberFinishes.Count > 0, 5), window.LastFinishHandle?.Summary);
        Assert.Null(Assert.Single(rig.Server.BarberFinishes).Refusal); // ACE's ValidHeritageSetups takes the no-crown Setup
    }

    [RequiresLocalDatsTheory]
    [InlineData(BarberRules.GearKnight, "ID_CharGen_GearText_HairButton")]
    [InlineData(BarberRules.Olthoi, "ID_CharGen_OlthoiText_HairButton")]
    [InlineData(BarberRules.OlthoiAcid, "ID_CharGen_OlthoiText_HairButton")]
    public void A_gear_knight_or_olthoi_opens_without_nose_or_mouth_and_keeps_its_body_style(uint heritage, string hairToken)
    {
        using var rig = Enter(Plain((int)heritage, 1));
        rig.Start();
        var window = rig.Window;
        Assert.Equal(0u, rig.Barber!.Current.HeadObject); // ACE stores no head object for a body style of several parts (SexCG.GetHeadObject)
        Assert.False(window.Spinner(CharGenAppearancePart.Nose)!.Visible);
        Assert.False(window.Spinner(CharGenAppearancePart.Mouth)!.Visible);
        Assert.Equal(BarberRules.SkinSpinnerRestrictedY, window.Spinner(CharGenAppearancePart.Skin)!.Box.Y0);
        Assert.True(window.Arrow(CharGenAppearancePart.Eyes, CharGenAppearancePage.LeftArrowId)!.Ghosted);
        Assert.True(window.Arrow(CharGenAppearancePart.Eyes, CharGenAppearancePage.RightArrowId)!.Ghosted);
        Assert.Equal(Text(rig, GmUiFlowPregame, hairToken), window.Spinner(CharGenAppearancePart.Hair)!.Text);
        Assert.Equal(new Vector3(0f, -0.8f, 1.5f), window.View!.CameraPosition);
        Assert.False(window.OptionShown);

        var styles = window.Choice(CharGenAppearancePart.Hair).NumChoices;
        if (styles > 1)
        {
            Assert.True(rig.Login.Click(window.Arrow(CharGenAppearancePart.Hair, CharGenAppearancePage.RightArrowId)!));
        }

        Assert.True(rig.Login.Click(window.ApplyButton!));
        Assert.Equal((0u, 0u), (window.LastFinish?.HeadTexture, window.LastFinish?.DefaultHeadTexture));
        Assert.True(rig.Login.RunUntil(() => rig.Server.BarberFinishes.Count > 0, 5), window.LastFinishHandle?.Summary);
        Assert.Null(Assert.Single(rig.Server.BarberFinishes).Refusal);
        Assert.Equal(styles > 1, rig.Login.Log.Lines.Any(static l => l.Contains("TODO(barber-body-style)", StringComparison.Ordinal)));
    }

    [RequiresLocalDatsFact]
    public void The_window_opens_just_in_front_of_the_world_viewport()
    {
        using var rig = Enter(Plain(1, 1));
        var parent = rig.Window.Parent!;
        var viewport = parent.GetChild(GameBarberWindow.WorldViewportId)!;
        var after = parent.Children.SkipWhile(c => !ReferenceEquals(c, viewport)).Skip(1).Where(c => !ReferenceEquals(c, rig.Window)).ToList();
        rig.Start();
        var children = parent.Children.ToList();
        Assert.Equal(children.IndexOf(viewport) + 1, children.IndexOf(rig.Window));
        Assert.Equal(after, children.Skip(children.IndexOf(rig.Window) + 1).ToList()); // the siblings that drew over the viewport still draw over the window
    }

    [RequiresLocalDatsFact]
    public void A_start_already_answered_does_not_reopen_on_a_new_attach()
    {
        using var rig = Enter(Plain(1, 1));
        rig.Start();
        var window = rig.Window;
        Assert.True(rig.Login.Click(window.ApplyButton!));
        Assert.True(rig.Login.RunUntil(() => rig.Server.BarberFinishes.Count > 0, 5), window.LastFinishHandle?.Summary);
        Assert.True(rig.Login.Session.State.BarberStart?.Finished);
        var opens = window.Opens;
        window.Attach(window.Context!);
        Assert.Equal(opens, window.Opens);
        Assert.False(window.Visible);
    }

    private const uint GmUiFlowPregame = Lifestone.Client.RetailUi.Flow.GmUiFlow.PregameTableId;

    private static string Text(Rig rig, uint table, string token)
    {
        var strings = rig.Login.Manager.Services.Strings!;
        var reference = table == GmUiFlowPregame ? new UiStringRef(StringHash.Tokenize(token), table) : Reference(strings, table, token);
        Assert.True(strings.TryGetString(reference, out var text), token);
        return text;
    }

    private static UiStringRef Reference(Lifestone.Client.RetailUi.Text.IUiStringSource strings, uint table, string token)
    {
        Assert.True(strings.TryReference(table, token, out var reference), token);
        return reference;
    }

    [RequiresLocalDatsFact]
    public void Before_the_players_heritage_is_known_the_window_does_not_open()
    {
        using var rig = Enter();
        Assert.False(rig.Window.Open(new BarberIds(0x0400007E, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x02000001, 0, 0)));
        Assert.False(rig.Window.Visible);
        Assert.Single(rig.Login.Log.Lines, static l => l.Contains("TODO(barber-player-unknown)", StringComparison.Ordinal));
    }
}
