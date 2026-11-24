using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The stand-in's one name registry (ACE's <c>PlayerManager.FindByName</c>, read by both <c>HandleActionAddFriend</c> and <c>SquelchManager</c>), its SoulEmote echo and its answer to a server command
/// it has no handler for (<c>StandInWorld.Chat.cs</c>, <c>StandInWorld.Social.cs</c>, <c>StandInWorld.cs</c>), read back through the real Action API and the read model.
/// </summary>
public sealed class StandInSocialChatTests
{
    private const string Self = "Stand-in Alpha";
    private const string Alt = "Stand-in Beta";

    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig()
        {
            var visit = new StandInVisit { EnterAfter = 0.2, UnhideAfter = 1.0 };
            Session = GameSession.Offline(
                h =>
                {
                    StandInSessions.CharacterSelect(h, new StandInCharacter(Self), new StandInCharacter(Alt));
                    StandInSessions.PlayerVisits(h, visit);
                    StandInSessions.AnswerWorld(h, visit);
                },
                _time,
                new RecordingLogSink());
            Run(3.0);
        }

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

        public IEnumerable<ChatLine> Chat() => Enumerable.Range(0, Session.State.Chat.Count).Select(i => Session.State.Chat[i]);

        public void Type(string line) => Session.Actions.Talk(line, ActionSource.Ui);

        public void Squelch(bool on, string name) =>
            Session.Actions.CommandAction(CommandMessage.Of(CommandOpcodes.ModifyCharacterSquelch, CommandField.Flag(on), CommandField.U32(0), CommandField.Str(name), CommandField.U32(1)));

        public void SquelchAccount(bool on, string name) =>
            Session.Actions.CommandAction(CommandMessage.Of(CommandOpcodes.ModifyAccountSquelch, CommandField.Flag(on), CommandField.Str(name)));

        public void Dispose() => Session.Dispose();
    }

    [Fact]
    public void An_add_of_the_known_name_is_found_by_the_one_registry_and_listed()
    {
        using var rig = new Rig();
        Assert.Equal(Self, rig.Session.State.Self.Name);
        Assert.NotEqual(StandInWorld.PlaceholderFellowGuid, StandInWorld.KnownGuid); // two characters, two ids

        var add = rig.Session.Actions.AddFriend("  " + StandInWorld.KnownName.ToUpperInvariant() + " ", ActionSource.Ui); // GameActionAddFriend trims; FindByName matches case-blind
        rig.Run(1.0);
        Assert.True(add.IsCompleted);
        Assert.Equal(ActionOutcomeKind.Confirmed, add.Outcome!.Value.Kind);
        var friend = rig.Session.State.Friends.Find(StandInWorld.KnownGuid);
        Assert.NotNull(friend);
        Assert.Equal((StandInWorld.KnownName, false), (friend.Name, friend.Online));
        Assert.Contains(rig.Chat(), l => l.Text == StandInWorld.KnownName + " has been added to your friends list.");

        var alt = rig.Session.Actions.AddFriend(Alt, ActionSource.Ui); // a character of the list: the same registry
        rig.Run(1.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, alt.Outcome!.Value.Kind);
        Assert.Equal(2, rig.World.KeptFriends.Count);
    }

    [Theory]
    [InlineData("Nobody Here", "That character does not exist")]
    [InlineData(Self, "Sorry, but you can't be friends with yourself.")]
    public void A_refusal_line_ends_the_add_as_a_server_error_at_once(string name, string line)
    {
        using var rig = new Rig();
        var add = rig.Session.Actions.AddFriend(name, ActionSource.Ui);
        rig.Run(1.0); // well inside the 5 s the add would otherwise wait
        Assert.True(add.IsCompleted);
        Assert.Equal((ActionOutcomeKind.ServerError, line), (add.Outcome!.Value.Kind, add.Outcome.Value.Detail));
        Assert.Empty(rig.World.KeptFriends);

        if (name == Self)
        {
            return;
        }

        var first = rig.Session.Actions.AddFriend(Alt, ActionSource.Ui);
        rig.Run(1.0);
        var again = rig.Session.Actions.AddFriend(Alt, ActionSource.Ui);
        rig.Run(1.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, first.Outcome!.Value.Kind);
        Assert.Equal((ActionOutcomeKind.ServerError, "That character is already in your friends list"), (again.Outcome!.Value.Kind, again.Outcome.Value.Detail));
    }

    [Fact]
    public void The_squelches_read_the_same_registry_and_an_own_account_character_is_yourself()
    {
        using var rig = new Rig();
        rig.Squelch(true, Alt);
        rig.SquelchAccount(true, Alt);
        rig.SquelchAccount(true, StandInWorld.KnownName);
        rig.Squelch(true, "Nobody Here");
        rig.Run(1.0);
        var lines = rig.Chat().Select(static l => l.Text).ToList();
        Assert.Contains(Alt + " has been squelched.", lines);
        Assert.Contains("You can't squelch yourself!", lines); // SquelchManager compares the accounts: Beta is the player's own
        Assert.Contains(StandInWorld.KnownName + "'s account has been squelched.", lines);
        Assert.Contains("Nobody Here not found.", lines);
        var rows = rig.Session.State.Squelches.Characters;
        Assert.Contains(rows, r => r.Name == Alt && !r.Account);
        Assert.Contains(rows, r => r.Name == StandInWorld.KnownName && r.Account);
    }

    [Fact]
    public void A_soul_emote_is_echoed_to_its_sender_as_ace_broadcasts_it()
    {
        using var rig = new Rig();
        var sent = rig.Session.Actions.CommandAction(CommandMessage.Of(0x01E1, CommandField.Str("waves happily")));
        rig.Run(1.0);
        Assert.Equal(ActionOutcomeKind.Sent, sent.Outcome!.Value.Kind);
        Assert.Contains("01E2", rig.World.AnswerLog);
        var echo = Assert.Single(rig.Chat(), static l => l.Kind == ChatKind.SoulEmote);
        Assert.Equal((rig.Session.State.Self.Guid, Self, "waves happily"), (echo.SenderGuid, echo.Sender, echo.Text));
    }

    [Theory]
    [InlineData("@commands", "Unknown command: commands")]
    [InlineData("@/age now", "Unknown command: age")] // ParseCommand drops a leading '/' or '@' of the word
    [InlineData("@", "Unknown command: ")] // ParseCommand's null command
    [InlineData("@sudo", "Unknown command: sudo")] // GetCommandHandler finds no word after sudo; the line names the typed word
    [InlineData("@Sudo nothere", "Unknown command: Sudo")]
    public void A_server_command_with_no_handler_gets_aces_unknown_command_line(string talk, string line)
    {
        using var rig = new Rig();
        rig.Type(talk);
        rig.Run(1.0);
        var answer = Assert.Single(rig.Chat(), l => l.Text == line);
        Assert.Equal((ChatKind.System, 0x0Fu), (answer.Kind, answer.ChatType)); // ChatMessageType.Help
    }

    [Theory]
    [InlineData("@pop")] // PlayerCommands.cs [CommandHandler("pop", AccessLevel.Player, ...)]
    [InlineData("@CONFIG list")]
    [InlineData("@sudo myquests")] // a Player word through sudo runs as SudoOk
    public void A_player_level_ace_command_is_refused_as_not_built_and_never_called_unknown(string talk)
    {
        using var rig = new Rig();
        var sent = rig.Session.Actions.Talk(talk, ActionSource.Ui);
        rig.Run(1.0);
        Assert.Equal(ActionOutcomeKind.NotImplemented, sent.Outcome!.Value.Kind);
        Assert.Contains("TODO(stand-in-ace-commands)", sent.Outcome.Value.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(rig.Chat(), static l => l.Text.StartsWith("Unknown command", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("@teleto Someone")] // AccessLevel.Developer
    [InlineData("@sudo ban Someone")] // AccessLevel.Sentinel: sudo is no help to a Player account
    public void A_staff_command_is_not_authorized_and_answered_with_nothing(string talk)
    {
        using var rig = new Rig();
        var before = rig.Session.State.Chat.Count;
        var sent = rig.Session.Actions.Talk(talk, ActionSource.Ui);
        rig.Run(1.0);
        Assert.NotEqual(ActionOutcomeKind.NotImplemented, sent.Outcome?.Kind);
        Assert.Equal(before, rig.Session.State.Chat.Count);
        Assert.DoesNotContain("F7E0", rig.World.AnswerLog);
    }

    [Fact]
    public void The_placeholder_fellow_is_in_the_registry_online_from_its_invitation_on()
    {
        using var rig = new Rig();
        var early = rig.Session.Actions.AddFriend("Wandering Fellow", ActionSource.Ui);
        rig.Run(1.0);
        Assert.Equal((ActionOutcomeKind.ServerError, "That character does not exist"), (early.Outcome!.Value.Kind, early.Outcome.Value.Detail));

        Assert.NotEqual(0u, rig.World.AskFellowshipInvite("Wandering Fellow"));
        var add = rig.Session.Actions.AddFriend("wandering fellow", ActionSource.Ui);
        rig.Run(1.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, add.Outcome!.Value.Kind);
        var friend = rig.Session.State.Friends.Find(StandInWorld.PlaceholderFellowGuid);
        Assert.NotNull(friend);
        Assert.Equal(("Wandering Fellow", true), (friend.Name, friend.Online)); // ACE reads the bit from PlayerManager.FindByGuid
        Assert.Equal(0u, Assert.Single(rig.World.KeptFriends).IsOnline); // a later visit lists it before any invitation

        rig.Squelch(true, "Wandering Fellow");
        rig.Run(1.0);
        Assert.Contains(rig.Chat(), static l => l.Text == "Wandering Fellow has been squelched.");
    }

    [Fact]
    public void A_blank_command_is_answered_with_nothing_and_the_mods_word_alone_is_the_mods()
    {
        using var rig = new Rig();
        var before = rig.Session.State.Chat.Count;
        rig.Type("@   "); // ParseCommand throws on it; ACE logs the exception and answers nothing
        rig.Run(1.0);
        Assert.Equal(before, rig.Session.State.Chat.Count);

        rig.Type("@LIFESTONE"); // ACE's handler table is matched case-blind: the server mod's own reply, never "Unknown command"
        rig.Run(1.0);
        Assert.DoesNotContain(rig.Chat(), static l => l.Text.StartsWith("Unknown command", StringComparison.Ordinal));
        Assert.True(rig.Session.State.Chat.Count > before);
    }
}
