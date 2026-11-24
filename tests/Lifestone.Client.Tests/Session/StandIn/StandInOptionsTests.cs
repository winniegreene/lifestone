using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session.StandIn;

/// <summary>
/// The stand-in's GameAction 0x0005 (<c>StandInWorld.Options.cs</c>, ACE's <c>GameActionSetSingleCharacterOption</c>): the bit is stored, the next visit's description carries it, an unknown id
/// is recorded and ignored, and the option-toggle resolver flips its option through it.
/// </summary>
public sealed class StandInOptionsTests
{
    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig()
        {
            Log = new RecordingLogSink();
            var v = new StandInVisit { EnterAfter = 0.2, UnhideAfter = 1.0, Stats = new StandInPlayerStats { Level = 40 } };
            Session = GameSession.Offline(
                h =>
                {
                    StandInSessions.CharacterSelect(h, new StandInCharacter("Stand-in Alpha"));
                    StandInSessions.PlayerVisits(h, v);
                    StandInSessions.AnswerWorld(h, v);
                },
                _time,
                Log);
            Run(3.0);
        }

        public RecordingLogSink Log { get; }

        public GameSession Session { get; }

        public StandInWorld World => Session.Reducer.LocalResponder!.World!;

        public void Run(double seconds)
        {
            for (var t = 0.0; t < seconds - 1e-9; t += 0.1)
            {
                _time.Advance(TimeSpan.FromSeconds(0.1));
                Session.Tick(Session.Clock.Now);
            }
        }

        public void Dispose() => Session.Dispose();
    }

    [Fact]
    public void A_single_option_is_stored_and_rides_the_next_visits_description()
    {
        using var rig = new Rig();
        var before = rig.Session.State.Self.Qualities.CharacterOptions1;
        Assert.NotEqual(0u, before & PlayerOptionTable.AutoRepeatAttack.Mask);
        var send = rig.Session.Actions.SetCharacterOption(PlayerOptionTable.AutoRepeatAttack.Id, false, ActionSource.Ui);
        rig.Run(0.5);
        Assert.Equal(ActionOutcomeKind.Sent, send.Outcome!.Value.Kind);
        Assert.Equal([(0x00u, false)], rig.World.SingleOptionSends);
        Assert.Equal(0, rig.World.OptionSends); // no 0x01A1
        Assert.Equal(before & ~PlayerOptionTable.AutoRepeatAttack.Mask, rig.Session.State.Self.Qualities.CharacterOptions1);

        rig.Session.Reconnect();
        rig.Run(4.0);
        Assert.Equal(before & ~PlayerOptionTable.AutoRepeatAttack.Mask, rig.Session.State.Self.Qualities.CharacterOptions1); // the responder kept it, as ACE's database
    }

    [Fact]
    public void Show_cloak_goes_as_0x0005_and_the_stand_in_names_the_look_it_does_not_send()
    {
        using var rig = new Rig();
        using var options = new GameOptions(rig.Session, rig.Log);
        var was = options.Get(PlayerOptionTable.ShowCloak);
        Assert.True(options.TrySet(PlayerOptionTable.ShowCloak, !was));
        rig.Run(0.5);
        Assert.Equal([(0x32u, !was)], rig.World.SingleOptionSends);
        Assert.Equal(!was, options.Get(PlayerOptionTable.ShowCloak));
        Assert.Equal(1, options.SingleSendCount);
    }

    [Fact]
    public void A_toggle_key_flips_its_option_and_the_cloaks_unhandled_action_is_named_once()
    {
        using var rig = new Rig();
        using var options = new GameOptions(rig.Session, rig.Log);
        var keys = new OptionToggleKeys(options, rig.Log);
        var run = options.Get(PlayerOptionTable.ToggleRun);

        Assert.True(keys.TryToggle(PlayerOptionTable.ToggleRun.ToggleAction));
        rig.Run(0.5);
        Assert.Equal(!run, options.Get(PlayerOptionTable.ToggleRun));
        Assert.Equal(0, rig.World.OptionSends); // ToggleRun is not auto-save: set, and the block waits for a save
        Assert.True(options.Unsaved);

        Assert.True(keys.TryToggle(0x10000071)); // AutoRepeatAttack
        rig.Run(0.5);
        Assert.Equal([(0x00u, false)], rig.World.SingleOptionSends);

        Assert.False(keys.TryToggle(PlayerOptionTable.UnhandledCloakToggleAction));
        Assert.False(keys.TryToggle(PlayerOptionTable.UnhandledCloakToggleAction));
        Assert.False(keys.TryToggle(0x10000001)); // not an option toggle
        Assert.Equal(2, keys.Toggles);
        Assert.Single(rig.Log.Lines, static l => l.Contains("the cloak's toggle key (0x1000012F) does nothing, as in retail", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("TODO(s23-cloak-toggle-action)", StringComparison.Ordinal));
    }
}
