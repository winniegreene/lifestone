using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Net.Session;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// Quest page e1, the stand-in's contracts (<c>StandInWorld.Contracts.cs</c>): a visit's placeholder trackers arrive in the login burst as ACE's GameEvent 0x0314, and an abandon through the real
/// Action API is ACE's erase (the 0x0315 with the delete word), read back through the read model.
/// </summary>
public sealed class StandInContractTests
{
    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig(bool contracts = true)
        {
            Log = new RecordingLogSink();
            var visit = new StandInVisit
            {
                EnterAfter = 0.2,
                UnhideAfter = 1.0,
                Stats = new StandInPlayerStats { Level = 40 },
                Contracts = contracts ? StandInContract.Placeholders : [],
            };
            Session = GameSession.Offline(
                h =>
                {
                    StandInSessions.CharacterSelect(h, new StandInCharacter("Stand-in Alpha"));
                    StandInSessions.PlayerVisits(h, visit);
                    StandInSessions.AnswerWorld(h, visit);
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
    public void The_visit_s_placeholder_contracts_arrive_at_world_entry_and_are_logged_as_placeholders()
    {
        using var rig = new Rig();

        Assert.Equal(SessionPhase.InWorld, rig.Session.State.Phase);
        Assert.Equal(StandInContract.Placeholders.Select(static c => c.ContractId).Order(), rig.Session.State.Contracts.Keys.Order());
        Assert.Equal(72_000, rig.Session.State.Contracts[50].TimeWhenRepeats);
        Assert.Equal(11u, rig.Session.State.Contracts[297].Stage);
        Assert.Contains("0314", rig.World.AnswerLog);
        Assert.Single(rig.Log.Entries, e => e.Message.Contains("TODO(quest-standin-contracts)", StringComparison.Ordinal));
    }

    [Fact]
    public void An_abandon_is_answered_with_ACE_s_delete_and_a_visit_without_contracts_sends_no_table()
    {
        using var rig = new Rig();
        var abandon = rig.Session.Actions.AbandonContract(183, ActionSource.Ui);
        rig.Run(1.0);

        Assert.Equal([183u], rig.World.Abandons);
        Assert.Equal(ActionOutcomeKind.Confirmed, abandon.Outcome!.Value.Kind);
        Assert.False(rig.Session.State.Contracts.ContainsKey(183));
        Assert.Contains("0315", rig.World.AnswerLog);

        using var none = new Rig(contracts: false);
        Assert.Empty(none.Session.State.Contracts);
        Assert.DoesNotContain("0314", none.World.AnswerLog);
    }
}
