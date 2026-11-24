using System.Collections.Immutable;
using System.Reflection;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Ui;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// Local speech's poses (docs/retail-ui.md section 21.2): <c>PublicChat</c> (11.6096 0x00581F70) walks the line's <c>*word*</c> and <c>&lt;word&gt;</c> marks as <c>RemoveTextBetween</c> (0x00581E50)
/// does, <c>Pose</c> (0x00581190) starts the motion, sends the others' line with <c>%p</c> filled and shows the player's own, and what is left is Talk; and <c>DoLoc</c>'s position line
/// (<c>Position::ToString</c> 0x005AA3E0). No dats: a synthetic pose table (its lines invented here), the recording Action API and a reducer harness's state.
/// </summary>
public sealed class ChatPoseTests
{
    private const uint Wave = 0x13000087;
    private const uint BowDeep = 0x1300007D;

    private static readonly ChatPoseTableData Table = ChatPoseTableData.FromParts(
        new Dictionary<string, string> { ["wave"] = "Wave", ["bow"] = "BowDeep", ["shrug"] = "Shrug", ["odd"] = "NoSuchCommand", ["quiet"] = "Wave" },
        new Dictionary<string, ChatEmoteText>
        {
            ["Wave"] = new("flap about.", "flaps about."),
            ["BowDeep"] = new("fold in half.", "folds %p middle in half."),
            ["Shrug"] = new("'s shoulders rise.", string.Empty),
            ["NoSuchCommand"] = new("try something.", "tries %p thing."),
        });

    private static (ChatCommands Commands, ChatCommandsTests.Recorder Recorder, List<uint> Motions, ReducerHarness Harness) Make(bool retail = false, int? gender = null)
    {
        var h = new ReducerHarness();
        h.EnterWorld();
        var ints = gender is { } g ? ImmutableDictionary<uint, int>.Empty.Add(ChatCommands.GenderProperty, g) : ImmutableDictionary<uint, int>.Empty;
        h.Reducer.OnPlayerDescription(h.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { IntProperties = ints });
        var actions = DispatchProxy.Create<IActionApi, ChatCommandsTests.Recorder>();
        var recorder = (ChatCommandsTests.Recorder)(object)actions;
        var motions = new List<uint>();
        var commands = new ChatCommands(actions, () => null, () => false)
        {
            State = () => h.State,
            Poses = () => Table,
            RetailQuirks = retail,
            PoseMotion = m =>
            {
                motions.Add(m);
                return new ActionHandle(1000 + motions.Count, ActionKind.MoveIntent, ActionSource.Ui, "pose", 0);
            },
        };
        return (commands, recorder, motions, h);
    }

    private static string Sent(ChatCommandsTests.Recorder recorder) =>
        string.Join(" | ", recorder.Calls.Select(c => c.Name == nameof(IActionApi.CommandAction) ? "soul " + c.Args[0] : c.Name.ToLowerInvariant() + " " + c.Args[0]));

    // Each row: the line typed in a floating chat (local speech whatever the focus), the motions started, the actions sent in order, and the player's own lines.
    [Theory]
    [InlineData("*wave* hi", "Wave", "soul 0x01E1 s:flaps about. | talk hi", "You flap about.")]
    [InlineData("hi *WAVE*", "Wave", "soul 0x01E1 s:flaps about. | talk hi", "You flap about.")] // the pose word is matched case-blind
    [InlineData("<wave>", "Wave", "soul 0x01E1 s:flaps about.", "You flap about.")] // nothing is left, so nothing is said
    [InlineData("*really* fine", "", "talk *really* fine", "")] // no pose: the marks and the word stay
    [InlineData("a <b *wave* c", "Wave", "soul 0x01E1 s:flaps about. | talk a <b  c", "You flap about.")] // a '<' with no '>' ends the walk; the gap the pose leaves stays inside the line
    [InlineData("<wave> *bow*", "BowDeep,Wave", "soul 0x01E1 s:folds his middle in half. | soul 0x01E1 s:flaps about.", "You fold in half.|You flap about.")] // each round tries '*' before '<'
    [InlineData("*shrug* ok", "Shrug", "talk ok", "You's shoulders rise.")] // no others' line; an own line starting with an apostrophe takes no space
    [InlineData("*odd* x", "", "soul 0x01E1 s:tries his thing. | talk *odd* x", "You try something.")] // string2command knows no such command: the lines go but the word stays (Pose says false)
    [InlineData("**wave*", "Wave", "soul 0x01E1 s:flaps about. | talk *", "You flap about.")] // the empty pair is no pose; the walk goes on from its second mark
    [InlineData("*wave* hi *bow*", "Wave,BowDeep", "soul 0x01E1 s:flaps about. | soul 0x01E1 s:folds his middle in half. | talk hi", "You flap about.|You fold in half.")]
    public void A_lines_poses_act_and_leave_it_and_the_rest_is_said(string line, string motions, string sent, string own)
    {
        var (commands, recorder, started, _) = Make();
        var result = commands.Submit(line, 3, TalkFocus.All, null);
        Assert.Equal(motions, string.Join(",", started.Select(m => m == Wave ? "Wave" : m == BowDeep ? "BowDeep" : Lifestone.Data.Animation.MotionCommandTable.NameOf(m))));
        Assert.Equal(sent, Sent(recorder));
        Assert.Equal(own, string.Join("|", result.Lines.Select(l => l.Text)));
        Assert.All(result.Lines, l => Assert.Equal(ChatTextTypes.Emote, l.Type));
        Assert.Null(result.TodoKey);
        Assert.NotNull(result.Handle);
    }

    [Fact]
    public void Retails_loop_acts_only_the_first_star_pose_of_a_line_with_no_angle_pose_after_it()
    {
        // The loop is driven by the '<' pass: with none left, it ends after the first '*' round (--retail-chat-commands).
        var (commands, recorder, started, _) = Make(retail: true);
        commands.Submit("*wave* hi *bow*", 3, TalkFocus.All, null);
        Assert.Equal([Wave], started);
        Assert.Equal("soul 0x01E1 s:flaps about. | talk hi *bow*", Sent(recorder));

        (commands, recorder, started, _) = Make(retail: true);
        commands.Submit("*wave* <bow> *wave*", 3, TalkFocus.All, null); // a '<' pose keeps the rounds going, so the second '*' pose acts too
        Assert.Equal([Wave, BowDeep, Wave], started);
    }

    // Each row: the line, the loop (retail's or the default), the motions started and the actions sent. Retail's next round starts where the '<' pass stopped, so the '*' poses between a round's
    // first and the '<...>' pair that pass found are skipped; the default starts at the nearer of the two passes' places.
    [Theory]
    [InlineData("*wave* *bow* <x>", true, "Wave", "soul 0x01E1 s:flaps about. | talk *bow* <x>")]
    [InlineData("*wave* *bow* <x>", false, "Wave,BowDeep", "soul 0x01E1 s:flaps about. | soul 0x01E1 s:folds his middle in half. | talk <x>")]
    [InlineData("*wave* *bow* <shrug>", true, "Wave,Shrug", "soul 0x01E1 s:flaps about. | talk *bow*")]
    [InlineData("*wave* *bow* <shrug>", false, "Wave,Shrug,BowDeep", "soul 0x01E1 s:flaps about. | soul 0x01E1 s:folds his middle in half.")]
    public void Star_poses_before_an_angle_pair_act_unless_retails_loop_skips_them(string line, bool retail, string motions, string sent)
    {
        var (commands, recorder, started, _) = Make(retail: retail);
        commands.Submit(line, 3, TalkFocus.All, null);
        Assert.Equal(motions, string.Join(",", started.Select(m => m == Wave ? "Wave" : m == BowDeep ? "BowDeep" : Lifestone.Data.Animation.MotionCommandTable.NameOf(m))));
        Assert.Equal(sent, Sent(recorder));
    }

    [Theory]
    [InlineData(null, "his")] // no gender quality: Pose's default of 1
    [InlineData(1, "his")]
    [InlineData(2, "her")]
    [InlineData(0, "her")]
    public void The_others_line_names_his_or_her_by_the_gender_quality(int? gender, string word)
    {
        var (commands, recorder, _, _) = Make(gender: gender);
        commands.Submit("*bow*", 3, TalkFocus.All, null);
        Assert.Equal("soul 0x01E1 s:folds " + word + " middle in half.", Sent(recorder));
    }

    [Fact]
    public void The_main_chats_all_focus_and_say_take_the_same_path_and_without_a_table_no_word_is_a_pose()
    {
        var (commands, recorder, started, _) = Make();
        commands.Submit("*wave* hey", 1, TalkFocus.All, null);
        commands.Run("/say *bow* there");
        Assert.Equal([Wave, BowDeep], started);
        Assert.Equal(["hey", "there"], recorder.Calls.Where(c => c.Name == nameof(IActionApi.Talk)).Select(c => c.Args[0]));

        var todos = new List<string>();
        (commands, recorder, started, _) = Make();
        commands.Poses = null;
        commands.TodoLog = (_, message) => todos.Add(message);
        commands.Submit("*wave* hey", 3, TalkFocus.All, null);
        commands.Submit("*wave* again", 3, TalkFocus.All, null);
        Assert.Empty(started);
        Assert.Equal("talk *wave* hey | talk *wave* again", Sent(recorder));
        Assert.Contains("ChatPoseTable", Assert.Single(todos), StringComparison.Ordinal);
    }

    [Fact]
    public void Loc_writes_position_to_string_of_the_players_cell_origin_and_rotation()
    {
        // DoLoc (11.6096 0x0057B020) with Position::ToString's "0x%08X [%f %f %f] %f %f %f %f": the harness enters the world at 0x860201AD (10, 20, 30), facing the identity rotation.
        var (commands, _, _, _) = Make();
        var line = Assert.Single(commands.Run("/loc").Lines);
        Assert.Equal((0, "Your location is: 0x860201AD [10.000000 20.000000 30.000000] 1.000000 0.000000 0.000000 0.000000"), (line.Type, line.Text));
        Assert.Equal("Unexpected arguments to @loc", Assert.Single(commands.Run("/loc here").Lines).Text);
    }
}
