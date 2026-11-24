using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// Retail-gap S07, the stand-in's allegiance (<c>StandInWorld.Allegiance.cs</c>): ACE's no-allegiance answer, a scripted tree in ACE's record order (the patron flattened under the monarch), swear and break
/// through the real Action API, a swear request answered Yes, a login notice, and the info answer's rules.
/// </summary>
public sealed class StandInAllegianceTests
{
    private const uint Monarch = 0x7E000101;
    private const uint Patron = 0x7E000102;
    private const uint VassalA = 0x7E000201;
    private const uint Candidate = 0x7E000301;

    private static readonly StandInAllegiance FourLevels = new(
        "(stand-in) Order",
        new StandInAllegianceMember(Monarch, "(stand-in) Monarch", 4, 80),
        new StandInAllegianceMember(Patron, "(stand-in) Patron", 2, 40),
        [new StandInAllegianceMember(VassalA, "(stand-in) Vassal A", 1, 10, CpTithed: 55)],
        PlayerPassUp: 9,
        Between: 1);

    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig(StandInAllegiance? allegiance = null, bool candidate = false)
        {
            Log = new RecordingLogSink();
            var visit = new StandInVisit
            {
                EnterAfter = 0.2,
                UnhideAfter = 1.0,
                Allegiance = allegiance,
                Objects = candidate ? [new StandInObject(Candidate, "(stand-in) Candidate", new System.Numerics.Vector3(1, 1, 0), DescriptionFlags: 0x8)] : [],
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

        public uint Self => Session.State.Self.Guid;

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
    public void An_update_request_with_no_allegiance_gets_aces_empty_form_then_the_done()
    {
        using var rig = new Rig();
        var request = rig.Session.Actions.RequestAllegianceUpdate(true, ActionSource.Client);
        rig.Run(1.0);

        Assert.Equal(ActionOutcomeKind.Confirmed, request.Outcome!.Value.Kind);
        var profile = rig.Session.State.Allegiance!;
        Assert.Null(profile.Monarch);
        Assert.Equal((0u, 0u), (profile.TotalMembers, profile.TotalVassals));
        Assert.Equal(0x000B, profile.Hierarchy.OldVersion);
        Assert.Equal(0u, profile.ChatRoomId);
        var log = string.Join(",", rig.World.AnswerLog);
        Assert.Contains("0020,01C8", log, StringComparison.Ordinal);
    }

    [Fact]
    public void A_four_level_tree_sends_aces_records_with_the_patron_under_the_monarch()
    {
        using var rig = new Rig(FourLevels);
        rig.Session.Actions.RequestAllegianceUpdate(true, ActionSource.Client);
        rig.Run(1.0);

        var nodes = rig.Session.State.Allegiance!.Hierarchy.Nodes;
        Assert.Equal([Monarch, Patron, rig.Self, VassalA], nodes.Select(static n => n.Data.Id));
        Assert.Equal([0u, Monarch, Patron, rig.Self], nodes.Select(static n => n.Parent)); // ACE flattens: the patron's parent is the monarch
        var profile = rig.Session.State.Allegiance!;
        Assert.Equal(5u, profile.TotalMembers); // the monarch, one between, the patron, the player, one vassal
        Assert.Equal(1u, profile.TotalVassals);
        Assert.Equal(9u, profile.Get(rig.Self)!.CpTithed);
        Assert.Equal(StandInWorld.StandInAllegianceRoom, profile.ChatRoomId);
        Assert.Equal(1, profile.Get(rig.Self)!.Rank); // CalculateRank over one vassal of rank 1
    }

    [Fact]
    public void Ace_calculates_a_rank_from_the_two_highest_vassals()
    {
        Assert.Equal(1, StandInWorld.CalculateRank([]));
        Assert.Equal(1, StandInWorld.CalculateRank([1])); // max(min(1, 0) + 1, 1): one vassal of rank 1 leaves the patron at 1
        Assert.Equal(2, StandInWorld.CalculateRank([1, 1])); // max(1 + 1, 1)
        Assert.Equal(3, StandInWorld.CalculateRank([3, 1]));
        Assert.Equal(4, StandInWorld.CalculateRank([3, 3, 1]));
        Assert.Equal(10, StandInWorld.CalculateRank([10, 10]));
    }

    [Fact]
    public void A_swear_to_a_stand_in_player_is_accepted_and_a_break_undoes_it()
    {
        using var rig = new Rig(candidate: true);
        var swear = rig.Session.Actions.SwearAllegiance(Candidate, ActionSource.Ui);
        rig.Run(1.0);

        Assert.Equal(ActionOutcomeKind.Confirmed, swear.Outcome!.Value.Kind);
        Assert.Equal(Candidate, rig.Session.State.Allegiance!.PatronOf(rig.Self)!.Guid);
        Assert.Contains("(stand-in) Candidate has accepted your oath of Allegiance!", Lines(rig));
        Assert.True(rig.World.AnswerLog.Contains("02DA") && rig.World.AnswerLog.Contains("02CD"), string.Join(",", rig.World.AnswerLog)); // the Monarch instance id and the rank
        Assert.Equal(Candidate, rig.Session.State.Self.Qualities.TryGetInstanceId(26, out var monarch) ? monarch : 0);

        var again = rig.Session.Actions.SwearAllegiance(Candidate, ActionSource.Ui);
        rig.Run(1.0);
        Assert.Contains("You've already sworn allegiance.", Lines(rig));
        Assert.False(again.IsCompleted);

        var breakUp = rig.Session.Actions.BreakAllegiance(Candidate, ActionSource.Ui);
        rig.Run(1.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, breakUp.Outcome!.Value.Kind);
        Assert.Null(rig.Session.State.Allegiance!.Monarch);
        Assert.Contains("You have broken your Allegiance to (stand-in) Candidate!", Lines(rig));
    }

    [Fact]
    public void A_swear_to_oneself_is_refused_and_a_swear_to_a_non_player_gets_nothing()
    {
        using var rig = new Rig();
        rig.Session.Actions.SwearAllegiance(rig.Self, ActionSource.Ui);
        rig.Run(1.0);
        Assert.Contains("You cannot swear allegiance to yourself.", Lines(rig));
        var count = rig.Session.State.Chat.Count;
        rig.Session.Actions.SwearAllegiance(0x7E00FFFF, ActionSource.Ui);
        rig.Run(1.0);
        Assert.Equal(count, rig.Session.State.Chat.Count);
    }

    [Fact]
    public void A_swear_request_answered_yes_adds_the_vassal()
    {
        using var rig = new Rig();
        var context = rig.World.AskSwearRequest("(stand-in) Hopeful");
        rig.Run(0.5);
        var question = Assert.Single(rig.Session.State.PendingConfirmations);
        Assert.Equal((1u, context, "(stand-in) Hopeful"), (question.Type, question.Context, question.Text)); // ACE's text is the bare name
        rig.Session.Actions.RespondToConfirmation(1, context, true, ActionSource.Ui);
        rig.Run(1.0);

        Assert.Contains((1u, context, true), rig.World.QuestionAnswers);
        var vassal = Assert.Single(rig.Session.State.Allegiance!.VassalsOf(rig.Self));
        Assert.Equal("(stand-in) Hopeful", vassal.Name);
        Assert.Contains("(stand-in) Hopeful has sworn Allegiance to you.", Lines(rig));
    }

    [Fact]
    public void A_login_notice_reaches_the_session_as_retails_line()
    {
        using var rig = new Rig(FourLevels);
        rig.Session.Actions.RequestAllegianceUpdate(true, ActionSource.Client);
        rig.Run(1.0);
        rig.World.SendAllegianceLogin(Patron, false);
        rig.Run(0.5);
        Assert.Contains("(stand-in) Patron has logged out.", Lines(rig));
    }

    [Fact]
    public void The_info_answer_follows_aces_rules()
    {
        using var rig = new Rig();
        var sink = (Lifestone.Net.Dispatch.IAcSessionSink)rig.Session.Reducer;
        rig.World.AnswerAllegianceInfo(sink, "anyone");
        rig.Run(0.2);
        Assert.DoesNotContain("027C", rig.World.AnswerLog); // not in an allegiance: WeenieError 0x0414 only

        rig.World.SetAllegiance(new StandInAllegiance("(stand-in) House", null, null, [new StandInAllegianceMember(VassalA, "(stand-in) Vassal A", 1, 10)]));
        rig.World.AnswerAllegianceInfo(sink, "nobody");
        rig.Run(0.2);
        Assert.Contains("nobody not found", Lines(rig));

        var before = rig.Session.State.Chat.Count;
        rig.World.AnswerAllegianceInfo(sink, "(stand-in) Vassal A");
        rig.Run(0.2);
        var lines = Lines(rig).Skip(before).ToList();
        Assert.Equal("Note: An asterisk (*) indicates that the character is currently online.", lines[0]);
        Assert.EndsWith("(stand-in) Vassal A *:", lines[1], StringComparison.Ordinal);
        Assert.Contains("027C", rig.World.AnswerLog);

        // About the monarch (the player): ACE builds the monarch's own node, so its vassals are listed under it.
        before = rig.Session.State.Chat.Count;
        rig.World.AnswerAllegianceInfo(sink, "Stand-in Alpha");
        rig.Run(0.2);
        lines = Lines(rig).Skip(before).ToList();
        Assert.True(lines.Count >= 3, string.Join(" | ", lines));
        Assert.Contains("Stand-in Alpha", lines[1], StringComparison.Ordinal);
        Assert.Contains(lines.Skip(2), static l => l.Contains("(stand-in) Vassal A", StringComparison.Ordinal));
    }

    [Fact]
    public void The_chat_commands_info_request_is_answered_by_the_allegiances_rules()
    {
        using var rig = new Rig(new StandInAllegiance("(stand-in) House", null, null, [new StandInAllegianceMember(VassalA, "(stand-in) Vassal A", 1, 10)]));
        var handle = rig.Session.Actions.CommandAction(CommandMessage.Of(0x027B, CommandField.Str("(stand-in) Vassal A")), ActionSource.Client);
        rig.Run(0.5);
        Assert.NotEqual(ActionOutcomeKind.Refused, handle.Outcome?.Kind);
        Assert.Contains("027C", rig.World.AnswerLog);
        Assert.Contains("Note: An asterisk (*) indicates that the character is currently online.", Lines(rig));
    }

    private static List<string> Lines(Rig rig)
    {
        var chat = rig.Session.State.Chat;
        return [.. Enumerable.Range(0, chat.Count).Select(i => chat[i].Text)];
    }
}
