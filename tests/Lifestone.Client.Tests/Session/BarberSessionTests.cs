using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Recording;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Session.State;
using Lifestone.Data.Appearance;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The barber in the session and the stand-in (docs/retail-ui.md section 23.22): the reducer keeps the StartBarber and publishes it, the FinishBarber action refuses before a
/// StartBarber, is confirmed by the stand-in's F625 and times out on ACE's silent refusal; the stand-in sends ints 113 and 188 when its description lacks them, ignores a FinishBarber
/// without BarberActive, and its <see cref="StandInBarberCheck"/> copies ACE's validators (<c>Player_Character.cs</c> 598-765), the first-match hair rule and the throw at 728
/// included. A made-up barber and sex: nothing here reads the dats.
/// </summary>
public sealed class BarberSessionTests
{
    private const uint BadSetup = 0x0200BAD0;

    private static readonly BarberIds Ids = new(0x0400007E, 0x01000010, 0x05000011, 0x05000001, 0x05000101, 0x05000100, 0x05000201, 0x05000200, 0x05000301, 0x05000300, 0x04000101, 0x04000201, 0x04000401, 0x02000001, 0, 0);

    private sealed class FakeBarber : IStandInBarber
    {
        public uint Heritage => 1;

        public uint Gender => 1;

        public BarberIds Current { get; private set; } = Ids;

        public bool Throws { get; init; }

        public StandInBarberRefusal? Refusal(in BarberIds requested) =>
            requested.SetupId == BadSetup ? new StandInBarberRefusal("ACE refuses the setup", Throws) : null;

        public IStandInDresser Restyle(in BarberIds requested)
        {
            Current = requested;
            return new Dresser(requested);
        }
    }

    /// <summary>Draws the player as ACE's <c>AddBaseModelData</c> does an applied request: the head object as part 16, the hair palette at 0x18 (<c>WorldObject_Networking.cs</c> 984-1011).</summary>
    private sealed class Dresser(BarberIds look) : IStandInDresser
    {
        public ObjDesc Player(IReadOnlyList<StandInWorn> worn)
        {
            var builder = new ObjDescBuilder { PaletteId = look.BasePalette };
            builder.AddSubPalette(new Lifestone.Data.Textures.SubPalette(look.HairPalette, 0x18 * 8, 8 * 8));
            builder.AddAnimPartChange(new Lifestone.Data.Appearance.AnimPartChange(16, look.HeadObject));
            return builder.Build();
        }

        public ObjDesc Item(StandInWorn piece) => new ObjDescBuilder().Build();
    }

    private sealed class Rig : IDisposable
    {
        public Rig(IStandInBarber? barber)
        {
            Cast = new CastRig(new StandInVisit { EnterAfter = 0.2, UnhideAfter = 1.0, Barber = barber });
            Server = StandInSessions.Server(Cast.Session.Reducer);
            Cast.Session.Events.Subscribe((in BarberStarted e) => Started.Add(e.Appearance));
        }

        public CastRig Cast { get; }

        public StandInServer Server { get; }

        public List<BarberIds> Started { get; } = [];

        public GameState State => Cast.Session.State;

        public void Dispose() => Cast.Dispose();
    }

    [Fact]
    public void A_start_sends_ints_113_and_188_first_then_0x0075_which_the_session_keeps_and_publishes()
    {
        using var rig = new Rig(new FakeBarber());
        Assert.False(rig.State.Self.Qualities.TryGetInt(188, out _)); // the stand-in's description has no heritage
        Assert.True(rig.Server.StartBarber());
        rig.Cast.Run(1.0);
        Assert.True(rig.State.Self.Qualities.TryGetInt(113, out var gender) && gender == 1);
        Assert.True(rig.State.Self.Qualities.TryGetInt(188, out var heritage) && heritage == 1);
        Assert.Equal(Ids, rig.State.BarberStart?.Appearance);
        Assert.Equal(1, rig.State.BarberStart?.Revision);
        Assert.Equal([Ids], rig.Started);
        Assert.Contains("0075", rig.Cast.World.AnswerLog);
        Assert.True(rig.Server.BarberActive);
        Assert.Contains(rig.Cast.Log.Lines, static l => l.Contains("TODO(barber-standin-description)", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_a_barber_a_start_sends_nothing_and_says_so()
    {
        using var rig = new Rig(null);
        Assert.False(rig.Server.StartBarber());
        rig.Cast.Run(1.0);
        Assert.Null(rig.State.BarberStart);
        Assert.Equal(0, rig.Server.BarberStarts);
        Assert.Contains(rig.Cast.Log.Lines, static l => l.Contains("TODO(barber-standin-hook)", StringComparison.Ordinal));
    }

    [Fact]
    public void Finish_is_refused_before_a_start_and_the_stand_in_ignores_one_without_barber_active()
    {
        using var rig = new Rig(new FakeBarber());
        var early = rig.Cast.Session.Actions.FinishBarber(Ids, ActionSource.Host);
        rig.Cast.Run(0.2);
        Assert.Equal(ActionOutcomeKind.Refused, early.Outcome?.Kind);
        Assert.Contains("no StartBarber", early.Outcome?.Detail, StringComparison.Ordinal);

        rig.Cast.World.FinishBarber(BarberAppearance.FromWords(Ids.ToWords()));
        Assert.True(Assert.Single(rig.Server.BarberFinishes).Ignored); // ACE: if (!BarberActive) return (Player_Character.cs 406)
    }

    [Fact]
    public void A_valid_finish_is_confirmed_by_the_f625_and_clears_barber_active()
    {
        using var rig = new Rig(new FakeBarber());
        rig.Server.StartBarber();
        rig.Cast.Run(1.0);
        var stamp = rig.State.Self.Stamps.ObjDesc;
        var changed = Ids with { HairPalette = 0x04000202 };
        var finish = rig.Cast.Session.Actions.FinishBarber(changed, ActionSource.Ui);
        rig.Cast.Run(1.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, finish.Outcome?.Kind);
        Assert.NotEqual(stamp, rig.State.Self.Stamps.ObjDesc);
        var received = Assert.Single(rig.Server.BarberFinishes);
        Assert.Equal(changed, received.Requested);
        Assert.Null(received.Refusal);
        Assert.False(rig.Server.BarberActive);
        Assert.Contains("F625", rig.Cast.World.AnswerLog);
    }

    // The reducer's first block (1-15) is full, so BarberFinished opens its second block (256-511), clear of the Action API's codes from 16.
    [Theory]
    [InlineData(SessionNotices.LastReducerCode, true)]
    [InlineData(ActionNotices.First, false)]
    [InlineData(ActionNotices.Last, false)]
    [InlineData(SessionNotices.SecondBlockFirst - 1, false)]
    [InlineData(SessionNotices.BarberFinished, true)]
    [InlineData(SessionNotices.SecondBlockLast, true)]
    [InlineData(SessionNotices.SecondBlockLast + 1, false)]
    public void The_barber_notice_is_a_reducer_code_of_the_second_block_and_the_gap_stays_the_action_apis(int code, bool reducer)
    {
        Assert.Equal(reducer, SessionNotices.IsReducerCode((ushort)code));
        var harness = new ReducerHarness();
        if (reducer)
        {
            harness.Reducer.ApplyLocal(new RecordingNotice(SessionNotices.BarberFinished, 1, null)); // no start: nothing changes, nothing throws
            Assert.Null(harness.Reducer.State.BarberStart);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => harness.Reducer.ApplyLocal(new RecordingNotice((ushort)code, 0, null)));
        }
    }

    [Fact]
    public void A_second_finish_for_the_same_start_is_refused_at_once_and_a_new_start_allows_one()
    {
        using var rig = new Rig(new FakeBarber());
        rig.Server.StartBarber();
        rig.Cast.Run(1.0);
        var first = rig.Cast.Session.Actions.FinishBarber(Ids with { HairPalette = 0x04000202 }, ActionSource.Ui);
        rig.Cast.Run(1.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, first.Outcome?.Kind);
        Assert.True(rig.State.BarberStart?.Finished);

        var second = rig.Cast.Session.Actions.FinishBarber(Ids, ActionSource.Host);
        rig.Cast.Run(0.2);
        Assert.Equal(ActionOutcomeKind.Refused, second.Outcome?.Kind);
        Assert.Contains("ACE closed the barber at the last FinishBarber", second.Outcome?.Detail, StringComparison.Ordinal);
        Assert.Single(rig.Server.BarberFinishes); // nothing more was sent

        rig.Server.StartBarber();
        rig.Cast.Run(1.0);
        Assert.Equal((2, false), (rig.State.BarberStart?.Revision, rig.State.BarberStart?.Finished));
        var third = rig.Cast.Session.Actions.FinishBarber(Ids with { HairPalette = 0x04000203 }, ActionSource.Ui);
        rig.Cast.Run(1.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, third.Outcome?.Kind);
        Assert.Equal(2, rig.Server.BarberFinishes.Count);
    }

    [Fact]
    public void Only_a_model_that_carries_the_request_confirms_it()
    {
        var model = new ModelData(0x0400007E, [new SubPaletteSwap(0x04000201, 0x18, 8)], [], [new Lifestone.Net.Types.AnimPartChange(16, 0x01000010)]);
        Assert.True(FinishBarberTracker.CarriesRequest(model, Ids, 1));
        Assert.False(FinishBarberTracker.CarriesRequest(model, Ids with { HairPalette = 0x04000202 }, 1)); // an unrelated F625 keeps the old hair
        Assert.False(FinishBarberTracker.CarriesRequest(model, Ids with { HeadObject = 0x01000020 }, 1));
        Assert.True(FinishBarberTracker.CarriesRequest(model, Ids with { HeadObject = 0x01000020 }, 12)); // an Olthoi's body style is drawn from PropertyInt Hairstyle
        Assert.True(FinishBarberTracker.CarriesRequest(model, Ids with { HeadObject = 0 }, 6));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_invalid_finish_is_refused_silently_and_times_out(bool throws)
    {
        using var rig = new Rig(new FakeBarber { Throws = throws });
        rig.Server.StartBarber();
        rig.Cast.Run(1.0);
        var looks = rig.Cast.World.AnswerLog.Count(static t => t == "F625");
        var finish = rig.Cast.Session.Actions.FinishBarber(Ids with { SetupId = BadSetup }, ActionSource.Ui);
        rig.Cast.Run(4.5);
        Assert.False(finish.IsCompleted);
        rig.Cast.Run(1.0);
        Assert.Equal(ActionOutcomeKind.TimedOut, finish.Outcome?.Kind);
        Assert.Equal(looks, rig.Cast.World.AnswerLog.Count(static t => t == "F625"));
        Assert.NotNull(Assert.Single(rig.Server.BarberFinishes).Refusal);
        Assert.Equal(throws, rig.Server.BarberActive); // a throwing check returns before ACE clears BarberActive
    }

    // ---------------------------------------------------------------- ACE's validators

    private static CharGenObjDesc Desc(uint[] parts, params (uint Old, uint New)[] textures) =>
        new(0, [], [.. textures.Select(static t => new CharGenTextureChange(16, t.Old, t.New))], [.. parts.Select(static p => new CharGenAnimPartChange(16, p))]);

    /// <summary>Style 0 non-bald and style 1 bald share head object 0x01000010; style 2 is a zombie style with its own.</summary>
    private static CharGenGender Sex() => new(
        1, "Test", 100, 0x02000001, 0, 0, 0x0400007E, 0x0F000001, 0, 0, 0, CharGenObjDesc.Empty,
        [0x0F000002],
        [
            new CharGenHairStyle(0, false, 0, Desc([0x01000010], (0x05000001, 0x05000011))),
            new CharGenHairStyle(0, true, 0, Desc([0x01000010], (0x05000001, CharGenAppearanceIds.BaldTexture))),
            new CharGenHairStyle(0, false, 0x02001A9D, Desc([0x01000020], (0x05000002, 0x05000022))),
        ],
        [0x04000401],
        [new CharGenEyeStrip(0, 0, Desc([], (0x05000100, 0x05000101)), Desc([], (0x05000100, 0x05000181)))],
        [new CharGenFaceStrip(0, Desc([], (0x05000200, 0x05000201)))],
        [new CharGenFaceStrip(0, Desc([], (0x05000300, 0x05000301)))],
        [], [], [], [], []);

    private static IReadOnlyList<uint>? Sets(uint id) => id switch { 0x0F000001 => [0x04000101], 0x0F000002 => [0x04000201], _ => null };

    [Fact]
    public void Ace_accepts_a_valid_request_and_names_every_field_it_refuses()
    {
        Assert.Null(StandInBarberCheck.Refusal(1, Sex(), Ids, Sets));
        var bad = Ids with { BasePalette = 1, NoseTexture = 2, SkinPalette = 3, SetupId = 4 };
        var refusal = StandInBarberCheck.Refusal(1, Sex(), bad, Sets);
        Assert.Equal("ACE refuses the base palette, nose texture, skin palette, setup", refusal?.Reason);
        Assert.False(refusal?.AceThrows);
    }

    [Fact]
    public void Ace_takes_the_first_style_with_the_head_object_so_the_bald_twin_is_refused()
    {
        // The bald style 1: ACE's ValidateHairStyle finds style 0 first, then checks the bald texture against style 0's changes and the eyes as not bald.
        var bald = Ids with { HeadTexture = CharGenAppearanceIds.BaldTexture, EyesTexture = 0x05000181 };
        Assert.Equal("ACE refuses the eyes texture, hair texture", StandInBarberCheck.Refusal(1, Sex(), bald, Sets)?.Reason);
    }

    [Fact]
    public void A_style_alternate_setup_and_aces_extra_setups_are_valid()
    {
        var zombie = Ids with { HeadObject = 0x01000020, HeadTexture = 0x05000022, DefaultHeadTexture = 0x05000002, SetupId = 0x02001A9D };
        Assert.Null(StandInBarberCheck.Refusal(1, Sex(), zombie, Sets));
        Assert.Null(StandInBarberCheck.Refusal(11, Sex(), zombie with { SetupId = 0x02001A96 }, Sets)); // ValidHeritageSetups: the male zombie without its flame
        Assert.NotNull(StandInBarberCheck.Refusal(1, Sex(), zombie with { SetupId = 0x02001A96 }, Sets));
    }

    [Fact]
    public void A_null_head_is_free_for_the_gear_knights_and_olthoi_and_throws_for_the_others()
    {
        var headless = Ids with { HeadObject = 0, HeadTexture = 0, DefaultHeadTexture = 0 };
        Assert.Null(StandInBarberCheck.Refusal(6, Sex(), headless, Sets));
        Assert.Null(StandInBarberCheck.Refusal(12, Sex(), headless, Sets));
        var thrown = StandInBarberCheck.Refusal(1, Sex(), headless, Sets);
        Assert.True(thrown?.AceThrows);
        Assert.StartsWith("ACE throws here (Player_Character.cs 728)", thrown?.Reason, StringComparison.Ordinal);
    }
}
