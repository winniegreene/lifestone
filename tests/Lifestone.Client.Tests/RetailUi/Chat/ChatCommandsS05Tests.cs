using System.Reflection;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// S05 chat-commands (docs/retail-ui.md section 21.2): retail's table (<c>InitializeCommands</c>, 11.6096 0x005827F0), the prefixes of <c>OnChatCommand</c> (0x005821A0), the group channels and the
/// rooms (<c>DoChannelCommand</c>, <c>SendTurbineChat</c>), the squelch, allegiance, house and character families, and the 0x26 rule. No dats: the Action API is the recording proxy and the state a
/// reducer harness's.
/// </summary>
public sealed class ChatCommandsS05Tests
{
    private static (ChatCommands Commands, ChatCommandsTests.Recorder Recorder, ReducerHarness Harness) Make(bool turbine = true, bool rooms = true, uint options2 = 0x100 | 0x200 | 0x400, string? lastTeller = null)
    {
        var h = new ReducerHarness();
        h.Reducer.OnCharacterList(h.Context, new CharacterListMsg(0, [], 0, 11, "a", turbine ? 1u : 0u, 1));
        h.EnterWorld();
        h.Reducer.OnPlayerDescription(h.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { Options1 = 0x40000000, Options2 = options2 });
        if (rooms)
        {
            h.Reducer.OnTurbineChatChannels(h.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, 0x0295), new TurbineChatChannelsEvent(0, 2, 3, 4, 5, 10, 0, 7, 8, 9));
        }

        var actions = DispatchProxy.Create<IActionApi, ChatCommandsTests.Recorder>();
        var recorder = (ChatCommandsTests.Recorder)(object)actions;
        var clock = 1000.0;
        var commands = new ChatCommands(actions, () => lastTeller, () => false) { State = () => h.State, RealTime = () => clock };
        return (commands, recorder, h);
    }

    private static string Invalid
    {
        get
        {
            WeenieErrorText.TryFormat(0x0026, null, out _, out var text);
            return text;
        }
    }

    // ------------------------------------------------------------------ the table and the prefixes

    [Theory]
    [InlineData(":waves")]
    [InlineData(";waves")]
    [InlineData("@emote waves")]
    [InlineData("/e waves")]
    public void The_emote_prefixes_and_the_at_sign_run_the_emote(string line)
    {
        var (commands, recorder, _) = Make();
        commands.Submit(line, 1, TalkFocus.All, null);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal(("Emote", "waves"), (call.Name, call.Args[0]));
    }

    [Fact]
    public void An_at_tell_is_the_tell_and_an_unknown_at_name_goes_on_as_typed()
    {
        var (commands, recorder, _) = Make();
        commands.Submit("@tell Bob, hi", 1, TalkFocus.All, null);
        commands.Submit("@unknownthing x", 1, TalkFocus.All, null);
        Assert.Equal("Tell", recorder.Calls[0].Name);
        Assert.Equal(["@unknownthing x"], recorder.Calls[1].Args);
    }

    [Fact]
    public void A_floating_chats_plain_text_is_local_speech_whatever_the_focus()
    {
        var (commands, recorder, _) = Make();
        commands.Submit("hello all", 3, TalkFocus.General, null);
        Assert.Equal(("Talk", "hello all"), (recorder.Calls[0].Name, recorder.Calls[0].Args[0]));
    }

    [Fact]
    public void Say_with_no_text_is_retails_line()
    {
        var (commands, recorder, _) = Make();
        Assert.Equal("You must specify the text you wish to say!", Assert.Single(commands.Run("/say").Lines).Text);
        Assert.Empty(recorder.Calls);
    }

    [Theory]
    [InlineData("commands")]
    [InlineData("channels")]
    [InlineData("status")]
    [InlineData("death")]
    [InlineData("text")]
    public void A_help_only_row_goes_to_the_server_as_typed(string name)
    {
        var (commands, recorder, _) = Make();
        commands.Run("/" + name + " now");
        Assert.Equal(["@" + name + " now"], Assert.Single(recorder.Calls).Args);
    }

    [Fact]
    public void The_room_rows_appear_only_when_TurbineChat_is_on_and_a_changes_meaning()
    {
        var (on, onRec, _) = Make();
        WeenieErrorText.TryFormat(0x0414, null, out _, out var notInAllegiance);
        Assert.Equal(notInAllegiance, Assert.Single(on.Run("/a hello").Lines).Text); // the allegiance room is 0: DoTurbineChat_Allegiance's 0x414 line
        Assert.Empty(onRec.Calls);

        var (off, offRec, _) = Make(turbine: false);
        off.Run("/a hello");
        var call = Assert.Single(offRec.Calls);
        Assert.Equal(("ChatChannel", "33554432"), (call.Name, call.Args[0])); // the allegiance broadcast channel 0x02000000
        Assert.False(off.HasRow("general", out _));
        Assert.True(on.HasRow("general", out var handler) && handler);
    }

    [Fact]
    public void The_autopilots_names_do_not_collide_with_retails_table()
    {
        string[] orders = ["trip", "sell", "restock", "learn", "buy", "rebuff", "buff", "heal", "rest", "dance", "home", "recall", "go", "walk", "ladder", "den", "hunt", "quest", "quest-step", "combine", "equip", "wear", "xp", "train", "use", "give", "pickup", "villa", "stop", "pause", "resume", "queue", "cancel"];
        Assert.Empty(orders.Intersect(ChatCommands.RetailNames.Concat(ChatCommands.TurbineNames)));
    }

    // ------------------------------------------------------------------ channels

    [Theory]
    [InlineData("/f hi there", 0x800u)]
    [InlineData("/fellowship hi there", 0x800u)]
    [InlineData("/g hi there", 0x800u)]
    [InlineData("/p hi there", 0x2000u)]
    [InlineData("/m hi there", 0x4000u)]
    [InlineData("/v hi there", 0x1000u)]
    [InlineData("/c hi there", 0x01000000u)]
    [InlineData("/ab hi there", 0x02000000u)]
    [InlineData("/av hi there", 0x8u)]
    [InlineData("/sentinel hi there", 0x200u)]
    public void A_channel_name_sends_its_id_and_the_joined_text(string line, uint channel)
    {
        var (commands, recorder, _) = Make();
        commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal(("ChatChannel", channel.ToString(System.Globalization.CultureInfo.InvariantCulture), "hi there"), (call.Name, call.Args[0], call.Args[1]));
    }

    [Fact]
    public void A_channel_hack_with_no_text_prints_its_own_line_only_and_av_alone_is_talk()
    {
        var (commands, recorder, _) = Make();
        Assert.Equal("You must specify the text you wish to broadcast!", Assert.Single(commands.Run("/f").Lines).Text);
        commands.Run("/av");
        Assert.Equal(["@av"], Assert.Single(recorder.Calls).Args);
    }

    [Fact]
    public void Help_is_never_sent_as_a_channel()
    {
        var (commands, recorder, _) = Make();
        commands.Run("/help hi");
        Assert.Empty(recorder.Calls); // the help row answers
    }

    [Fact]
    public void A_room_line_sends_the_rooms_id_and_type()
    {
        var (commands, recorder, _) = Make();
        commands.Run("/general hello");
        var call = Assert.Single(recorder.Calls);
        Assert.Equal(("TurbineChat", "2", "2", "hello"), (call.Name, call.Args[0], call.Args[1], call.Args[2]));
    }

    [Fact]
    public void Turbine_chat_off_says_not_available_and_only_the_flag_adds_the_invalid_line()
    {
        var (commands, _, _) = Make(rooms: false);
        Assert.Equal(["Turbine chat is not available."], commands.Run("/trade wts").Lines.Select(static l => l.Text));
        Assert.Equal(["Turbine chat is not available."], commands.Say(TalkFocus.Trade, "wts", null).Lines.Select(static l => l.Text)); // through the focus: never the invalid line

        var (rooms, _, _) = Make(rooms: false);
        rooms.RetailQuirks = true;
        Assert.Equal(["Turbine chat is not available.", Invalid], rooms.Run("/trade wts").Lines.Select(static l => l.Text));
    }

    [Fact]
    public void Not_listening_names_the_room_once()
    {
        var (commands, recorder, _) = Make(options2: 0x100);
        var result = commands.Run("/trade wts");
        Assert.Equal("You are not listening to the Trade channel!", Assert.Single(result.Lines).Text);
        Assert.Empty(recorder.Calls);
    }

    [Theory]
    [InlineData("hi <TELL:x>")]
    [InlineData("hi <tell:x>")]
    public void An_unsafe_line_is_refused_with_the_invalid_line(string text)
    {
        var (commands, recorder, _) = Make();
        Assert.Equal(Invalid, Assert.Single(commands.Run("/general " + text).Lines).Text);
        Assert.Empty(recorder.Calls);
    }

    [Fact]
    public void The_spam_counter_lets_the_first_through_refuses_a_second_in_the_same_second_and_one_a_second_after()
    {
        var (commands, recorder, _) = Make();
        var now = 1000.0;
        commands.RealTime = () => now;
        commands.Run("/general one");
        var spam = commands.Run("/general two");
        Assert.Equal("You must wait 1s before communicating again!", spam.Lines[0].Text);
        now += 2;
        commands.Run("/general three");
        now += 1;
        commands.Run("/general four");
        Assert.Equal(["one", "three", "four"], recorder.Calls.Select(static c => c.Args[2]));

        commands.RetailQuirks = true;
        Assert.Equal("You must wait 0s before communicating again!", commands.Run("/general five").Lines[0].Text); // G2
    }

    [Fact]
    public void The_focus_rooms_test_their_own_listen_option_unless_the_flag_restores_retails_shared_tail()
    {
        var (commands, recorder, _) = Make(options2: 0x200); // Trade heard, General not; allegiance heard (options1)
        Assert.Equal("You are not listening to the General channel!", Assert.Single(commands.Say(TalkFocus.General, "x", null).Lines).Text);
        commands.RetailQuirks = true; // G1: the allegiance option and type
        commands.Say(TalkFocus.General, "y", null);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal(("2", "1"), (call.Args[0], call.Args[1]));
    }

    [Theory]
    [InlineData(TalkFocus.Fellows, 0x800u)]
    [InlineData(TalkFocus.Patron, 0x2000u)]
    [InlineData(TalkFocus.Monarch, 0x4000u)]
    [InlineData(TalkFocus.Vassals, 0x1000u)]
    public void The_group_foci_send_their_channel(TalkFocus focus, uint channel)
    {
        var (commands, recorder, _) = Make();
        commands.Say(focus, "hi", null);
        Assert.Equal(channel.ToString(System.Globalization.CultureInfo.InvariantCulture), Assert.Single(recorder.Calls).Args[0]);
    }

    [Theory]
    [InlineData("/leave General", "35", "False")]
    [InlineData("/join Soc", "46", "True")]
    [InlineData("/leave allegiance", "27", "False")]
    [InlineData("/join Roleplay", "38", "True")]
    public void Join_and_leave_set_the_listen_option(string line, string option, string value)
    {
        var (commands, recorder, _) = Make(); // General, Trade, LFG and allegiance heard; Roleplay and Society not
        commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal(("SetCharacterOption", option, value), (call.Name, call.Args[0], call.Args[1]));
    }

    [Theory]
    [InlineData("/join General")]
    [InlineData("/leave Soc")]
    [InlineData("/allegiance chat on")]
    public void An_option_already_so_sends_nothing_and_says_nothing(string line)
    {
        var (commands, recorder, _) = Make(); // PlayerModule::SetHear*Chat sends only a change
        Assert.Empty(commands.Run(line).Lines);
        Assert.Empty(recorder.Calls);
    }

    [Fact]
    public void Consent_on_shows_its_line_and_sends_only_a_change()
    {
        var (commands, recorder, _) = Make(); // AcceptLootPermits (0x80000) is off
        Assert.Equal("You are no longer accepting corpse looting permissions from other players.", Assert.Single(commands.Run("/consent off").Lines).Text);
        Assert.Empty(recorder.Calls);
        Assert.Equal("You can now accept corpse looting permissions from other players.", Assert.Single(commands.Run("/consent on").Lines).Text);
        Assert.Equal(("SetCharacterOption", "16", "True"), (Assert.Single(recorder.Calls).Name, recorder.Calls[0].Args[0], recorder.Calls[0].Args[1]));
    }

    [Fact]
    public void Join_an_unknown_room_is_the_invalid_line()
    {
        var (commands, recorder, _) = Make();
        Assert.Equal(Invalid, Assert.Single(commands.Run("/join Nowhere").Lines).Text);
        Assert.Empty(recorder.Calls);
    }

    [Theory]
    [InlineData("/chat on", "0x005B u:0 u:2")]
    [InlineData("/chat off", "0x005B u:1 u:2")]
    [InlineData("/notell on", "0x005B u:1 u:3")]
    [InlineData("/notell off", "0x005B u:0 u:3")]
    public void Chat_and_notell_send_the_global_squelch(string line, string message)
    {
        var (commands, recorder, _) = Make();
        commands.Run(line);
        Assert.Equal(message, Assert.Single(recorder.Calls).Args[0]);
    }

    [Fact]
    public void Notell_with_a_stray_word_prints_the_usage_unless_the_flag_restores_retails_squelch()
    {
        var (commands, recorder, _) = Make();
        Assert.Equal("Please specify if you want tells on or off.", Assert.Single(commands.Run("/notell maybe").Lines).Text);
        Assert.Equal("Please specify if you want chat text on or off.", Assert.Single(commands.Run("/chat").Lines).Text);
        Assert.Equal("Please specify on or off.", Assert.Single(commands.Run("/chat maybe").Lines).Text);
        Assert.Empty(recorder.Calls);
        commands.RetailQuirks = true;
        commands.Run("/notell maybe");
        Assert.Equal("0x005B u:1 u:3", Assert.Single(recorder.Calls).Args[0]); // G6
    }

    // ------------------------------------------------------------------ squelch

    [Theory]
    [InlineData("/squelch Bob", "0x0058 u:1 u:0 s:Bob u:1")]
    [InlineData("/unsquelch Bob Smith", "0x0058 u:0 u:0 s:Bob Smith u:1")]
    [InlineData("/squelch -speech Bob", "0x0058 u:1 u:0 s:Bob u:2")]
    [InlineData("/squelch -account Bob", "0x0059 u:1 s:Bob")]
    [InlineData("/squelch -system Bob", "0x0058 u:1 u:0 s:Bob u:5")] // known but not legal: sent, ACE refuses it
    [InlineData("/squelch -all Bob", "0x0058 u:1 u:0 s:Bob u:1")] // LogTextTypeFromString's "All"
    [InlineData("/squelch -assessment Bob", "0x0058 u:1 u:0 s:Bob u:16")] // its second name of Appraisal
    [InlineData("/squelch +Bob", "0x0058 u:1 u:0 s:Bob u:1")] // JoinArgsAsName drops the '+'

    public void Squelch_builds_retails_messages(string line, string message)
    {
        var (commands, recorder, _) = Make();
        commands.Run(line);
        Assert.Equal(message, Assert.Single(recorder.Calls).Args[0]);
    }

    [Fact]
    public void Squelch_reply_takes_the_last_teller_and_refuses_without_one()
    {
        var (commands, recorder, _) = Make(lastTeller: "Zed");
        commands.Run("/squelch -reply anything");
        Assert.Equal("0x0058 u:1 u:0 s:Zed u:1", Assert.Single(recorder.Calls).Args[0]);
        var (none, _, _) = Make();
        Assert.Equal("A player must @tell you before you can squelch them with this command.", none.Run("/squelch -reply").Lines[0].Text);
    }

    [Fact]
    public void Squelch_with_an_unknown_category_or_no_name_prints_its_line_once()
    {
        var (commands, recorder, _) = Make();
        Assert.Equal(["\"-nonsense\" is not a valid squelch category."], commands.Run("/squelch -nonsense Bob").Lines.Select(static l => l.Text));
        Assert.Equal(["You have not specified a squelch target."], commands.Run("/squelch -speech").Lines.Select(static l => l.Text));
        Assert.Equal(["\"-nonsense\" is not a valid squelch category."], commands.Run("/filter -nonsense").Lines.Select(static l => l.Text));
        Assert.Empty(recorder.Calls);

        // DoSquelch and PerformGlobalSquelchMod return true, so even retail prints no 0x26 line; retail does send the squelch with an empty name (G7).
        commands.RetailQuirks = true;
        Assert.Single(commands.Run("/squelch -nonsense Bob").Lines);
        Assert.Single(commands.Run("/filter -nonsense").Lines);
        Assert.Empty(recorder.Calls);
        Assert.Equal(["You have not specified a squelch target."], commands.Run("/squelch -speech").Lines.Select(static l => l.Text));
        Assert.Equal("0x0058 u:1 u:0 s: u:2", Assert.Single(recorder.Calls).Args[0]);
    }

    [Fact]
    public void The_squelch_query_lists_the_db_and_the_filter_query_the_globals()
    {
        var (commands, _, h) = Make();
        Assert.Equal("none", commands.Run("/squelch").Lines[^1].Text);
        h.Reducer.OnSetSquelchDb(h.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, 0x01F4), new SquelchDbEvent(
            [],
            [(0x50000002u, new SquelchInfoWire([1u << 2 | 1u << 3, 0, 0, 0], "Bob", false)), (0x50000003u, new SquelchInfoWire([uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue], "Zed", true))],
            new SquelchInfoWire([1u << 6], string.Empty, false)));
        // DoSquelchQuery: the three header lines, a blank line, then "  " and ConvertSQToPString's text ("Name: ", the name, " (account) ", a space, the types).
        Assert.Equal(
            [
                "(account) denotes a character whose account has also been squelched.",
                "Format: Name : List of squelched message types.",
                "--------",
                string.Empty,
                "  Name: Bob Speech, Tell",
                "  Name: Zed (account)  All message types",
            ],
            commands.Run("/squelch").Lines.Select(static l => l.Text));
        Assert.Equal("Combat", commands.Run("/filter").Lines[1].Text);
        h.Reducer.OnSetSquelchDb(h.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, 0x01F4), new SquelchDbEvent(
            [], [], new SquelchInfoWire([uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue], string.Empty, false)));
        Assert.Equal("All message types", commands.Run("/filter").Lines[1].Text);
    }

    [Theory]
    [InlineData("/filter -combat", "0x005B u:1 u:6")]
    [InlineData("/unfilter -tell", "0x005B u:0 u:3")]
    public void Filter_sends_the_global_squelch(string line, string message)
    {
        var (commands, recorder, _) = Make();
        commands.Run(line);
        Assert.Equal(message, Assert.Single(recorder.Calls).Args[0]);
    }

    [Theory]
    [InlineData("/filter combat", "You must specify a valid message type prefixed by a dash.")]
    [InlineData("/filter -account", "Incorrect usage, use @help for proper arguements.")]
    [InlineData("/filter -combat Bob", "Incorrect usage, use @help for proper arguements.")]
    public void Filter_misuse_prints_retails_lines(string line, string text)
    {
        var (commands, recorder, _) = Make();
        Assert.Equal(text, Assert.Single(commands.Run(line).Lines).Text);
        Assert.Empty(recorder.Calls);
    }

    [Fact]
    public void Messagetypes_lists_the_legal_categories()
    {
        var (commands, _, _) = Make();
        var lines = commands.Run("/messagetypes").Lines;
        Assert.Equal("Squelch channels are as follows:", lines[0].Text);
        Assert.Contains("Speech", lines[1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("System", lines[1].Text, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ allegiance, house, character

    [Theory]
    [InlineData("/allegiance info Bob", "0x027B s:Bob")]
    [InlineData("/allegiance chat kick Bob", "0x02A0 s:Bob s:No reason given.")]
    [InlineData("/allegiance chat kick Bob Smith", "0x02A0 s:Bob Smith s:No reason given.")] // no comma: the whole text is the name
    [InlineData("/allegiance chat kick Bob Smith , too loud", "0x02A0 s:Bob Smith s:too loud")] // split at the first comma, both trimmed
    [InlineData("/allegiance chat gag Bob", "0x0041 s:Bob u:1")]
    [InlineData("/allegiance ban list", "0x02A3")]
    [InlineData("/allegiance officer set 2 Bob Smith", "0x003B s:Bob Smith u:2")] // the level first (strtol), then the name
    [InlineData("/allegiance officer add 0x3 Bob", "0x003B s:Bob u:3")] // strtol base 0 reads hexadecimal
    [InlineData("/allegiance officer remove +Bob", "0x02A5 s:Bob")]
    [InlineData("/allegiance title set 3 Knight", "0x003C u:3 s:Knight")]
    [InlineData("/allegiance hometown", "0x02AB")]
    [InlineData("/allegiance motd set Hello all", "0x0254 s:Hello all")]
    [InlineData("/allegiance name clear", "0x0031")]
    [InlineData("/allegiance lock toggle", "0x003F u:3")]
    [InlineData("/allegiance lock bypass Bob", "0x0040 s:Bob")]
    [InlineData("/allegiance house storage open", "0x0042 u:4")]
    [InlineData("/allegiance boot Bob -account", "0x0277 s:Bob u:1")]
    [InlineData("/allegiance boot -account Bob Smith", "0x0277 s:Bob Smith u:1")] // "-account" anywhere
    [InlineData("/alh", "0x02AB")]
    [InlineData("/motd", "0x0255")]
    public void The_allegiance_family_builds_ACEs_messages(string line, string message)
    {
        var (commands, recorder, _) = Make();
        commands.Run(line);
        Assert.Equal(message, Assert.Single(recorder.Calls).Args[0]);
    }

    [Fact]
    public void Allegiance_chat_on_sets_the_listen_option_and_officer_level_must_be_1_to_3()
    {
        var (commands, recorder, _) = Make();
        commands.Run("/allegiance chat off");
        Assert.Equal(("SetCharacterOption", "27", "False"), (recorder.Calls[0].Name, recorder.Calls[0].Args[0], recorder.Calls[0].Args[1]));
        Assert.StartsWith("Please specify a valid officer level", Assert.Single(commands.Run("/allegiance officer set 4 Bob").Lines).Text, StringComparison.Ordinal);
        Assert.StartsWith("Please specify a valid officer level", Assert.Single(commands.Run("/allegiance officer set Bob 2").Lines).Text, StringComparison.Ordinal); // retail's order is LEVEL NAME
        Assert.Equal("This command takes no arguments!", Assert.Single(commands.Run("/alh now").Lines).Text);
    }

    [Theory]
    [InlineData("/house open", "0x0247 u:1")]
    [InlineData("/house guest add Bob", "0x0245 s:Bob")]
    [InlineData("/house guest remove_all", "0x025E")]
    [InlineData("/house storage add Bob", "0x0249 s:Bob u:1")]
    [InlineData("/house storage add -all", "0x025C")]
    [InlineData("/house boot Bob", "0x024A s:Bob")]
    [InlineData("/house boot -all", "0x025F")]
    [InlineData("/house remove Bob", "0x024A s:Bob")] // DoHouse sends remove to DoHouseBoot too
    [InlineData("/house available villa", "0x0270 u:2")]
    [InlineData("/hslist mansion", "0x0270 u:3")]
    [InlineData("/house hooks off", "0x0266 u:0")]
    [InlineData("/hom", "0x0278")]
    public void The_house_family_builds_ACEs_messages(string line, string message)
    {
        var (commands, recorder, _) = Make();
        commands.Run(line);
        Assert.Equal(message, Assert.Single(recorder.Calls).Args[0]);
    }

    [Fact]
    public void House_abandon_asks_twice_before_it_sends()
    {
        var (commands, recorder, _) = Make();
        var first = commands.Run("/house abandon").Dialog!;
        Assert.StartsWith("Do you really want to abandon your house?", first.Text, StringComparison.Ordinal);
        var second = first.Yes().Dialog!;
        Assert.StartsWith("Are you absolutely certain", second.Text, StringComparison.Ordinal);
        Assert.Empty(recorder.Calls);
        second.Yes();
        Assert.Equal("0x021F", Assert.Single(recorder.Calls).Args[0]);
    }

    [Fact]
    public void Die_asks_then_sends_the_suicide()
    {
        var (commands, recorder, _) = Make();
        var dialog = commands.Run("/die").Dialog!;
        Assert.StartsWith("Do you really want to kill your character?", dialog.Text, StringComparison.Ordinal);
        Assert.Empty(recorder.Calls);
        dialog.Yes();
        Assert.Equal("Suicide", Assert.Single(recorder.Calls).Name);
    }

    [Theory]
    [InlineData("/age", "0x01C2 u:0")]
    [InlineData("/birth", "0x01C4 u:0")]
    [InlineData("/consent who", "0x0217")]
    [InlineData("/consent remove Bob", "0x0218 s:Bob")]
    [InlineData("/permit add Bob", "0x0219 s:Bob")]
    [InlineData("/index", "0x0149")]
    [InlineData("/on fellowship", "0x0145 u:2048")]
    [InlineData("/permit remove +Bob", "0x021A s:Bob")]
    public void The_character_family_builds_ACEs_messages(string line, string message)
    {
        var (commands, recorder, _) = Make();
        commands.Run(line);
        Assert.Equal(message, Assert.Single(recorder.Calls).Args[0]);
    }

    [Fact]
    public void Version_says_turbine_chat_first_and_an_argument_gets_only_retails_line()
    {
        var (commands, _, _) = Make();
        var lines = commands.Run("/version").Lines;
        Assert.Equal("Using Turbine Chat.", lines[0].Text);
        Assert.StartsWith("Client version ", lines[1].Text, StringComparison.Ordinal);
        Assert.Equal("Unexpected arguments to @version", Assert.Single(commands.Run("/version x").Lines).Text);
        var (off, _, _) = Make(turbine: false);
        Assert.Single(off.Run("/version").Lines);
    }

    [Fact]
    public void Pk_commands_check_the_status_the_description_carries()
    {
        var (commands, recorder, h) = Make();
        commands.Run("/pkarena"); // no status known: ACE checks
        Assert.Equal("0x0027", Assert.Single(recorder.Calls).Args[0]);
        var q = h.State.Self.Qualities;
        Assert.False(q.TryGetInt(134, out _));
        Assert.StartsWith("Please see @help pklite", Assert.Single(commands.Run("/pklite now").Lines).Text, StringComparison.Ordinal);
    }

    // The windows the commands post to, recording each notice.
    private sealed class Windows : IFriendsChatCommands, IUiLockCommands, IComponentChatCommands
    {
        public List<string> Notices { get; } = [];

        public void Add(string name) => Notices.Add("add:" + name);

        public void Remove(string name) => Notices.Add("remove:" + name);

        public void RemoveAll() => Notices.Add("remove-all");

        public void Display(bool onlineOnly) => Notices.Add(onlineOnly ? "display:online" : "display:all");

        public bool ToggleLock()
        {
            Notices.Add("lock");
            return true;
        }

        public void FillComponentBuyList(int category, int maxToSpend) => Notices.Add("fill:" + category + ":" + maxToSpend);
    }

    private static (ChatCommands Commands, ChatCommandsTests.Recorder Recorder, Windows Windows) Wired()
    {
        var (commands, recorder, _) = Make();
        var windows = new Windows();
        commands.Friends = windows;
        commands.UiLock = windows;
        commands.Components = windows;
        return (commands, recorder, windows);
    }

    [Fact]
    public void A_command_whose_window_the_shell_lacks_says_so_and_names_the_window_s_todo()
    {
        var (commands, recorder, _) = Make();
        Assert.Contains("TODO(social-layout)", Assert.Single(commands.Run("/friends").Lines).Text, StringComparison.Ordinal);
        Assert.Contains("TODO(s18-window-lock-layout)", Assert.Single(commands.Run("/lockui").Lines).Text, StringComparison.Ordinal);
        Assert.Contains("TODO(m4-vendor-window-missing)", Assert.Single(commands.Run("/fillcomps").Lines).Text, StringComparison.Ordinal);
        Assert.Equal("This command must be issued from a popup chat window.", Assert.Single(commands.Run("/title x").Lines).Text);
        Assert.Empty(recorder.Calls);
    }

    // DoFriends (11.6096 0x0057C9D0), DoFriendsAdd (0x00579D80) and DoFriendsRemove (0x00579E50): the notice each line posts, or the line it writes in type 0x1A instead.
    [Theory]
    [InlineData("/friends", "display:all", null)]
    [InlineData("/friends online", "display:online", null)]
    [InlineData("@FRIENDS Online and more", "display:online", null)]
    [InlineData("/friends add Bob Smith", "add:Bob Smith", null)]
    [InlineData("/friends ADD ++Bob", "add:Bob", null)]
    [InlineData("/friends_add Bob", "add:Bob", null)]
    [InlineData("/friends remove Bob", "remove:Bob", null)]
    [InlineData("/friends_remove Bob Smith", "remove:Bob Smith", null)]
    [InlineData("/friends remove -ALL", "remove-all", null)]
    [InlineData("/friends_remove -all", "remove-all", null)]
    [InlineData("/friends remove -all now", "remove:-all now", null)]
    [InlineData("/friends bogus", null, "Invalid friends command specified.")]
    [InlineData("/friends add", null, "You must specify the name of the friend you wish to add.")]
    [InlineData("/friends_add +", null, "You must specify the name of the friend you wish to add.")]
    [InlineData("/friends remove", null, "You must specify the name of the friend you wish to remove.")]
    [InlineData("/friends_remove", null, "You must specify the name of the friend you wish to remove.")]
    public void The_friends_commands_parse_as_retail_and_post_their_notice(string line, string? notice, string? text)
    {
        var (commands, recorder, windows) = Wired();
        var result = commands.Run(line);
        Assert.Equal(notice is null ? [] : [notice], windows.Notices);
        Assert.Equal(text is null ? [] : [new ChatCommandLine(ChatTextTypes.SpewBox, text)], result.Lines);
        Assert.False(result.Failed);
        Assert.Empty(recorder.Calls); // the tab sends AddFriend and RemoveFriend itself
    }

    [Theory]
    [InlineData("/friends old")]
    [InlineData("@FRIENDS OLD and more")]
    public void Friends_old_sends_retails_old_friends_message_and_prints_nothing_itself(string line)
    {
        // Proto_UI::SendFriendsCommand(0, "") (11.6096 0x00547810): message 0xF7CD; ACE's FriendsOldHandler answers with its own chat line, which the action waits for.
        var (commands, recorder, windows) = Wired();
        var result = commands.Run(line);
        Assert.Equal(nameof(IActionApi.FriendsOld), Assert.Single(recorder.Calls).Name);
        Assert.Empty(result.Lines);
        Assert.NotNull(result.Handle);
        Assert.Empty(windows.Notices);
    }

    [Theory]
    [InlineData("/lockui", true)]
    [InlineData("@LOCKUI", true)]
    [InlineData("/lockui now", false)]
    public void Lockui_toggles_the_lock_and_prints_nothing_and_an_argument_is_the_usage_line(string line, bool toggles)
    {
        // DoLockUI (11.6096 0x00571180).
        var (commands, recorder, windows) = Wired();
        var result = commands.Run(line);
        Assert.Equal(toggles ? ["lock"] : [], windows.Notices);
        Assert.Equal(toggles ? [] : [new ChatCommandLine(ChatTextTypes.SpewBox, "Please use @help lockui for proper usage.")], result.Lines);
        Assert.Empty(recorder.Calls);
    }

    // DoFillComponents (11.6096 0x00570B20): the category word (SpellComponentCategoryFromString 0x0056F040) and the number (PSUtils::is_int32 0x0056F7F0: strtol with base 0, whole word, no range error).
    [Theory]
    [InlineData("/fillcomps", "fill:8:0", null)]
    [InlineData("/fillcomps herbs", "fill:1:0", null)]
    [InlineData("/fillcomps Scarab 500", "fill:0:500", null)]
    [InlineData("/fillcomps PowderedGems 0x10", "fill:2:16", null)]
    [InlineData("/fillcomps powder 010", "fill:2:8", null)]
    [InlineData("/fillcomps AlchemicalSubstance 1", "fill:3:1", null)]
    [InlineData("/fillcomps potions 2147483647", "fill:3:2147483647", null)]
    [InlineData("/fillcomps talisman", "fill:4:0", null)]
    [InlineData("/fillcomps taper foo", "fill:5:0", null)]
    [InlineData("/fillcomps peas", "fill:6:0", null)]
    [InlineData("/fillcomps 250", "fill:8:250", null)]
    [InlineData("/fillcomps 250 herbs", "fill:8:250", null)]
    [InlineData("/fillcomps +7", "fill:8:7", null)]
    [InlineData("/fillcomps 0", null, "Please specify a value greater than 0.")]
    [InlineData("/fillcomps herb -5", null, "Please specify a value greater than 0.")]
    [InlineData("/fillcomps -2147483648", null, "Please specify a value greater than 0.")]
    [InlineData("/fillcomps 2147483648", null, "Invalid component type specified.")]
    [InlineData("/fillcomps 12abc", null, "Invalid component type specified.")]
    [InlineData("/fillcomps 08", null, "Invalid component type specified.")]
    [InlineData("/fillcomps bogus", null, "Invalid component type specified.")]
    [InlineData("/fillcomps herb 5 more", null, "Please use @help fillcomps for proper usage.")]
    public void Fillcomps_parses_as_retail_and_posts_the_buy_list_notice(string line, string? notice, string? text)
    {
        var (commands, recorder, windows) = Wired();
        var result = commands.Run(line);
        Assert.Equal(notice is null ? [] : [notice], windows.Notices);
        Assert.Equal(text is null ? [] : [new ChatCommandLine(ChatTextTypes.SpewBox, text)], result.Lines);
        Assert.Empty(recorder.Calls);
    }

    [Theory]
    [InlineData("/fillcomps clear")]
    [InlineData("/fillcomps CLEAR herbs")]
    public void Fillcomps_clear_sends_retail_s_clear_and_says_so(string line)
    {
        // CM_Character::Event_SetDesiredComponentLevel(0, -1), then PlayerModule::ClearDesiredCompList and "Component list cleared." in type 0x1A; the vendor window is not asked.
        var (commands, recorder, windows) = Wired();
        var result = commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal((nameof(IActionApi.SetDesiredComponentLevel), "0", "-1"), (call.Name, call.Args[0], call.Args[1]));
        Assert.Equal([new ChatCommandLine(ChatTextTypes.SpewBox, "Component list cleared.")], result.Lines);
        Assert.Empty(windows.Notices);
    }

    [Fact]
    public void Fillcomps_clear_then_sets_each_listed_component_to_0_for_aces_gap()
    {
        // ACE's HandleSetDesiredComponentLevel drops wcid 0, so after retail's {0, -1} each row the book listed goes as {wcid, 0}, which ACE removes (an ACE-gap fill, not retail's).
        var (commands, recorder, h) = Make();
        var book = h.State.Self.Spellbook;
        Assert.True(book.SetDesiredComponent(691, 10));
        Assert.True(book.SetDesiredComponent(774, 5));
        commands.Run("/fillcomps clear");
        Assert.Equal([("0", "-1"), ("691", "0"), ("774", "0")], recorder.Calls.Select(static c => (c.Args[0], c.Args[1])));
        Assert.All(recorder.Calls, static c => Assert.Equal(nameof(IActionApi.SetDesiredComponentLevel), c.Name));
    }

    [Fact]
    public void The_available_houses_print_as_retail_prints_them()
    {
        // Cell 0x7D640013: landblock (0x7D, 0x64), cell 0x13 = column 2, row 2 of the block (gid_to_lcoord): lcoord x = 0x7D * 8 + 2 = 1002, y = 0x64 * 8 + 2 = 802.
        var lines = ChatCommands.AvailableHousesLines(2, [0x7D640013], 5);
        Assert.Equal("There are 5 villas available.", lines[0].Text);
        Assert.Equal("     21.7S, 1.7W", lines[1].Text); // |802 - 1024| x 0.1 + 0.5 -> |-21.7|; |1002 - 1024| x 0.1 + 0.5 -> |-1.7|
        Assert.Equal(2, lines.Count);
        Assert.Single(ChatCommands.AvailableHousesLines(4, [0x7D640013], 1)); // apartments get no list

        // Every location received is printed, and the note follows when the total is above 400.
        var many = ChatCommands.AvailableHousesLines(1, [.. Enumerable.Repeat(0x7D640013u, 401)], 401);
        Assert.Equal(403, many.Count);
        Assert.StartsWith("There were too many houses", many[^1].Text, StringComparison.Ordinal);
        Assert.StartsWith("There were too many houses", ChatCommands.AvailableHousesLines(1, [0x7D640013], 900)[^1].Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2", 2)]
    [InlineData("  +3x", 3)]
    [InlineData("0x2", 2)]
    [InlineData("010", 8)]
    [InlineData("-1", -1)]
    [InlineData("Bob", 0)]
    [InlineData("", 0)]
    public void Strtol_reads_as_c_with_base_0(string text, long value) => Assert.Equal(value, ChatCommands.Strtol(text));

    [Fact]
    public void Title_counts_the_terminator_and_speaks_in_type_0()
    {
        var (commands, _, _) = Make();
        var main = Assert.Single(commands.Run("/title x", 1).Lines);
        Assert.Equal((0, "This command must be issued from a popup chat window."), (main.Type, main.Text));
        var tooLong = Assert.Single(commands.Run("/title " + new string('a', 99), 3).Lines);
        Assert.Equal((0, "Window title length cannot exceed 100 characters."), (tooLong.Type, tooLong.Text));
    }

    [Fact]
    public void Speaker_and_the_spam_line_are_type_0()
    {
        var (commands, _, _) = Make();
        Assert.Equal((0, "This command is no longer in use, please see @allegiance officer."), (Assert.Single(commands.Run("/speaker").Lines).Type, commands.Run("/speaker").Lines[0].Text));
        commands.Run("/general one");
        Assert.Equal(0, commands.Run("/general two").Lines[0].Type);
    }

    [Fact]
    public void The_olthoi_names_are_the_olthoi_channel_without_turbine_chat()
    {
        var (commands, recorder, _) = Make(turbine: false, rooms: false);
        commands.Run("/ol hi");
        Assert.Equal(("ChatChannel", "1073741824", "hi"), (Assert.Single(recorder.Calls).Name, recorder.Calls[0].Args[0], recorder.Calls[0].Args[1]));
    }

    [Fact]
    public void A_room_command_with_no_text_prints_the_invalid_line_once_and_retail_twice()
    {
        var (commands, _, _) = Make();
        Assert.Equal([Invalid], commands.Run("/general").Lines.Select(static l => l.Text));
        commands.RetailQuirks = true; // G3: DoTurbineChat_General prints it, then DoCommand
        Assert.Equal([Invalid, Invalid], commands.Run("/general").Lines.Select(static l => l.Text));
    }

    [Fact]
    public void The_allegiance_room_0_line_gets_the_invalid_line_only_under_the_flag()
    {
        var (commands, _, h) = Make();
        h.Reducer.OnTurbineChatChannels(h.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, 0x0295), new TurbineChatChannelsEvent(0, 2, 3, 4, 5, 10, 0, 7, 8, 9));
        Assert.Single(commands.Run("/a hello").Lines);
        commands.RetailQuirks = true;
        Assert.Equal(Invalid, commands.Run("/a hello").Lines[^1].Text);
    }

    [Fact]
    public void Chat_and_channel_switches_need_exactly_one_word()
    {
        var (commands, recorder, _) = Make();
        Assert.Equal("Please specify if you want chat text on or off.", Assert.Single(commands.Run("/chat on now").Lines).Text);
        Assert.Equal("Please specify the channel name.", Assert.Single(commands.Run("/clist fellowship extra").Lines).Text);
        Assert.Empty(recorder.Calls);
    }

    [Fact]
    public void At_lifestone_with_a_mod_verb_goes_to_the_server_as_talk()
    {
        var (commands, recorder, _) = Make();
        commands.Run("@lifestone status");
        Assert.Equal(("Talk", "@lifestone status"), (Assert.Single(recorder.Calls).Name, recorder.Calls[0].Args[0]));
        Assert.StartsWith("Please see @help lifestone", Assert.Single(commands.Run("/lifestone status").Lines).Text, StringComparison.Ordinal); // a '/' line is retail's DoLifestone
        Assert.StartsWith("Please see @help lifestone", Assert.Single(commands.Run("@lifestone nonsense").Lines).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pose_or_angle_bracket_line_without_a_pose_table_goes_as_typed()
    {
        // PublicChat's passes find no pose without the ChatPoseTable (ChatPoseTests has them with one).
        var (commands, recorder, _) = Make();
        Assert.Null(commands.Say(TalkFocus.All, "hello <b>there</b>", null).TodoKey);
        Assert.Null(commands.Say(TalkFocus.All, "*waves*", null).TodoKey);
        Assert.Equal(["hello <b>there</b>", "*waves*"], recorder.Calls.Select(c => c.Args[0]));
    }

    [Fact]
    public void A_monarch_line_from_another_keeps_the_name_for_the_reply_key()
    {
        var (commands, _, _) = Make();
        commands.NoteReceived(new ChatLine(0, ChatKind.ChannelBroadcast, 0x4000, "Bob", 0, "hi"));
        commands.NoteReceived(new ChatLine(0, ChatKind.ChannelBroadcast, 0x2000, "Zed", 0, "hi"));
        Assert.Equal(("Bob", "Zed"), (commands.LastAtMonarchName, commands.LastAtPatronName));
    }
}
