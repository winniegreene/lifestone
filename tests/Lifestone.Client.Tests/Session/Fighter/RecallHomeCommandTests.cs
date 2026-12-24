using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Vitals;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>The way home of a role that takes /lifestone, against a server that answers it as ACE does (Player.HandleActionTeleToLifestone, Player_Location.cs:135-195 @95ef426d): a refusal at once, or the motion to its end.</summary>
public sealed class RecallHomeCommandTests
{
    private const uint Busy = 0x001D, Moved = 0x0498, Pk = 0x04CC, Academy = 0x055D, NoSanctuary = 1, Lands = 0;

    private sealed class Rig
    {
        private readonly Queue<uint> _answers;
        private int _seen;
        private (double At, uint Answer)? _due;
        private double? _unhideAt;

        public Rig(params uint[] answers)
        {
            _answers = new Queue<uint>(answers);
            Him = new FieldHealRig(30, 60).Enter();
            Recall = RecallHome.ForCharacter(Him.Session, "Tester", Him.R.H.Log, notNow: () => NotNow?.Invoke())!;
        }

        public Func<string?>? NotNow { get; set; }

        public FieldHealRig Him { get; }

        public RecallHome Recall { get; }

        public uint Cell { get; init; } = 0xA9B40019;

        public int Sent => Him.R.H.Net.Of(FakeSendKind.TeleToLifestone).Count;

        public RecallStatus Run(double seconds = 120)
        {
            Assert.True(Recall.Begin(Him.Now));
            for (var end = Him.Now + seconds; Recall.Status == RecallStatus.Running && Him.Now < end;)
            {
                Him.Run(0.05, Frame);
            }

            return Recall.Status;
        }

        private void Frame()
        {
            if (Sent > _seen)
            {
                _seen++;
                var answer = _answers.Count > 0 ? _answers.Dequeue() : Lands;
                _due = (Him.Now + (answer is Lands or Moved ? RemedyTimes.Lifestone : 0.1), answer);
            }

            if (_due is { } due && Him.Now >= due.At)
            {
                _due = null;
                var r = Him.R.H.R;
                switch (due.Answer)
                {
                    case Lands:
                        r.Reducer.OnPlayerTeleport(r.Context, new PlayerTeleportMsg(3));
                        r.Reducer.OnUpdatePosition(r.Context, ReducerHarness.Move(WorldActionRig.Player, 1, 3, 3, 1, cell: Cell));
                        _unhideAt = Him.Now + 1;
                        break;
                    case NoSanctuary:
                        Him.R.H.ServerMessage(RecallTracker.NoSanctuaryLine, 1);
                        break;
                    default:
                        Him.R.WeenieError(due.Answer);
                        break;
                }
            }

            if (Him.Now >= _unhideAt)
            {
                _unhideAt = null;
                Him.R.H.Unhide(3);
            }

            Recall.Step(Him.Now);
        }
    }

    /// <summary>He goes home by the command whatever his book holds, casts nothing and asks for no stance.</summary>
    [Fact]
    public void The_role_goes_home_by_the_command()
    {
        var rig = new Rig();
        Assert.Equal(RecallStatus.Done, rig.Run());
        Assert.Equal((1, 1, 0u), (rig.Sent, rig.Recall.Recalls, rig.Recall.Refusal));
        Assert.True(rig.Recall.Seconds > RemedyTimes.Lifestone);
        Assert.DoesNotContain(rig.Him.R.H.Net.Sends, s => s.Kind is FakeSendKind.ChangeCombatMode or FakeSendKind.CastUntargetedSpell or FakeSendKind.CastTargetedSpell);
    }

    /// <summary>Too busy and moved too far are each answered once by the same command again; the second time, and every other refusal at once, ends the recall by name.</summary>
    [Theory]
    [InlineData(new[] { Busy }, 2, null, 0u)]
    [InlineData(new[] { Moved }, 2, null, 0u)]
    [InlineData(new[] { Busy, Moved }, 3, null, 0u)]
    [InlineData(new[] { Busy, Busy }, 2, "YoureTooBusy", Busy)]
    [InlineData(new[] { Moved, Moved }, 2, "YouHaveMovedTooFar", Moved)]
    [InlineData(new[] { Pk }, 1, "YouHaveBeenInPKBattleTooRecently", Pk)]
    [InlineData(new[] { Academy }, 1, "ExitTrainingAcademyToUseCommand", Academy)]
    [InlineData(new[] { NoSanctuary }, 1, "sanctuary", RecallRefusal.NoLifestoneTie)]
    public void A_refusal_is_answered_or_named(uint[] answers, int sent, string? named, uint refusal)
    {
        var rig = new Rig(answers);
        Assert.Equal(named is null ? RecallStatus.Done : RecallStatus.Failed, rig.Run());
        Assert.Equal((sent, refusal), (rig.Sent, rig.Recall.Refusal));
        if (named is not null)
        {
            Assert.Equal("recall:cast", rig.Recall.Failure);
            Assert.Contains(named, rig.Recall.Detail, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Whether his health lasts the command is asked right before each send, the one sent again after a refusal included. A no ends the recall with nothing sent and no refusal of the server's, and the next one asks afresh.
    /// </summary>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void A_command_his_health_does_not_last_is_not_sent(bool afterABusyAnswer, int sentBefore)
    {
        var rig = afterABusyAnswer ? new Rig(Busy) : new Rig();
        rig.NotNow = () => rig.Sent == sentBefore ? "/lifestone costs 40 health and 10 is left" : null;
        Assert.Equal(RecallStatus.Failed, rig.Run());
        Assert.Equal((sentBefore, true, "recall:health", 0u), (rig.Sent, rig.Recall.HealthShort, rig.Recall.Failure, rig.Recall.Refusal));
        Assert.Contains("10 is left", rig.Recall.Detail, StringComparison.Ordinal);

        rig.NotNow = () => null;
        Assert.Equal(RecallStatus.Done, rig.Run());
        Assert.Equal((sentBefore + 1, false), (rig.Sent, rig.Recall.HealthShort));
    }

    [Fact]
    public void A_sanctuary_elsewhere_is_named_by_where_he_stands()
    {
        var rig = new Rig { Cell = 0x7F0301AD };
        Assert.Equal((RecallStatus.Failed, "recall:arrival"), (rig.Run(), rig.Recall.Failure));
        Assert.Contains("0x7F03", rig.Recall.Detail, StringComparison.Ordinal);
    }

    /// <summary>The one read of the way home counts the command without a spell, a component or mana, until the server said he is attuned to no lifestone.</summary>
    [Fact]
    public void The_command_is_read_as_his_way_home()
    {
        var him = new FieldHealRig(30, 60).Enter();
        var facts = new JourneyFacts();
        var read = RecallReadiness.Of(him.Session.State, facts, null);
        Assert.Equal((true, null, "lifestone_recall=command"), (read.Castable, read.WhyNot, read.Fields));

        Assert.True(facts.NoteRecallRefused(RecallRefusal.NoLifestoneTie, teleportBegan: false));
        Assert.False(RecallReadiness.Of(him.Session.State, facts, null).Castable);
        facts.Bound = true;
        Assert.True(RecallReadiness.Of(him.Session.State, facts, null).Castable);

        him.R.H.State.Policy = CharacterPolicy.Other;
        Assert.False(RecallReadiness.Of(him.Session.State, new JourneyFacts(), null).Castable);
    }
}
