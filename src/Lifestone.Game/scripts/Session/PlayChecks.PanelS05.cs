using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S05 (chat-commands): Chat channels, the rest of the slash commands, the emote prefixes, the @ client commands and the squelch list (gmSquelchUI 0x10000047). This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks.
// Each check types into the main chat as a person does, waits for the stand-in's answer (StandInWorld.Chat.cs, ACE's answers for a character with no allegiance, fellowship or house) and reads the chat's
// text, the session state and the squelch tab (docs/retail-ui.md sections 21.2 and 23.17). The page's frame (12d-squelch) is taken afterwards with the other pages'.
public sealed partial class PlayChecks
{
    // The one character of another account the stand-in's registry knows from the start (StandInWorld.KnownName, internal to the client assembly; a placeholder name).
    private const string StandInKnownName = "Lifestone Tools";

    private async Task PanelS05ChecksAsync(GamePlayScreen shell)
    {
        const string prefixName = "slash-commands-go-through-retails-table";
        const string fellowName = "a-fellowship-channel-line-gets-aces-answer";
        const string roomName = "general-chat-joins-speaks-and-shows-the-room";
        const string focusName = "the-talk-focus-routes-to-general";
        const string squelchName = "squelch-command-and-tab-agree";
        const string ageName = "age-and-birth-answer";
        const string unknownName = "unknown-names-reach-the-server";
        if (shell.Chat is not { Main: { } main } chat)
        {
            foreach (var name in (ReadOnlySpan<string>)[prefixName, fellowName, roomName, focusName, squelchName, ageName, unknownName])
            {
                Check(name, false, "the shell has no main chat");
            }

            return;
        }

        // The spam counter (IsMessageSpam) reads this clock while the checks run, so a room line never meets the one-second wait whatever the frame rate; each Type moves it 2 s on.
        var spamClock = 1000.0;
        var realTime = chat.Commands.RealTime;
        chat.Commands.RealTime = () => spamClock;

        async Task Type(string line)
        {
            spamClock += 2;
            main.TypeIntoEntry(line);
            main.ProcessCommand();
            await Frames(2);
        }

        // Type-26 lines (the WeenieErrors 0x052B and 0x050F) go to the spew box, not the main chat (GameChat.Show).
        bool SpewHas(string text) => chat.Spew?.Lines.Any(l => l.Contains(text, StringComparison.Ordinal)) == true;

        try
        {
            await PanelS05TypedChecksAsync(shell, chat, main, Type, SpewHas);
        }
        finally
        {
            chat.Commands.RealTime = realTime;
        }
    }

    private async Task PanelS05TypedChecksAsync(GamePlayScreen shell, Lifestone.Client.RetailUi.Chat.GameChat chat, Lifestone.Client.RetailUi.Chat.GameChatWindow main, Func<string, Task> typeLine, Func<string, bool> spewHas)
    {
        const string prefixName = "slash-commands-go-through-retails-table";
        const string fellowName = "a-fellowship-channel-line-gets-aces-answer";
        const string roomName = "general-chat-joins-speaks-and-shows-the-room";
        const string focusName = "the-talk-focus-routes-to-general";
        const string squelchName = "squelch-command-and-tab-agree";
        const string ageName = "age-and-birth-answer";
        const string unknownName = "unknown-names-reach-the-server";

        // 1. '@tell' is DoTell (the stand-in answers WeenieError 0x052B, its character is not online), ':waves' an emote (the 0x01E0 echo).
        await typeLine("@tell " + StandInKnownName + ", hi");
        var tellRefused = await WaitFor(() => spewHas("That person is not available now."), 5.0); // WeenieError 0x052B, type 26
        await typeLine(":waves");
        var emoted = await WaitFor(() => main.LogText.Contains("waves", StringComparison.Ordinal), 5.0);
        Check(prefixName, tellRefused && emoted, $"tell_answered={tellRefused} emote_shown={emoted}");

        await PanelS05PoseReportAsync(chat, main, typeLine);

        // 2. /f with no fellowship: ACE's WeenieError 0x050F.
        await typeLine("/f hello");
        var fellow = await WaitFor(() => spewHas("You do not belong to a Fellowship."), 5.0); // WeenieError 0x050F, type 26
        Check(fellowName, fellow, $"line_shown={fellow}");

        // 3. The General room: preconditions named, then leave (0x051C), the not-listening line, join (0x051B) and speak (the room's line in type 27); the session is left joined, as it
        //    began (the stand-in's character hears General: ACE's CharacterOptions2.Default). A join or leave of a room already so sends nothing (SetHear*Chat), so the order matters.
        if (_host.Session?.State is not { } state)
        {
            foreach (var name in (ReadOnlySpan<string>)[roomName, focusName, squelchName, ageName, unknownName])
            {
                Check(name, false, "the host has no session");
            }

            return;
        }

        var turbine = state.Characters.UseTurbineChat;
        var hears = PlayerOptionTable.HearGeneralChat.IsOn(state.Self.Qualities);
        if (!hears)
        {
            await typeLine("/join General"); // the precondition: heard, so the leave below sends
            await WaitFor(() => PlayerOptionTable.HearGeneralChat.IsOn(state.Self.Qualities), 5.0);
        }

        await typeLine("/leave General");
        var left = await WaitFor(() => main.LogText.Contains("You have left the General channel.", StringComparison.Ordinal), 5.0);
        await typeLine("/general again");
        var notListening = await WaitFor(() => main.LogText.Contains("You are not listening to the General channel!", StringComparison.Ordinal), 5.0);
        await typeLine("/join General");
        var joined = await WaitFor(() => main.LogText.Contains("You have entered the General channel.", StringComparison.Ordinal), 5.0);
        await typeLine("/general hello room");
        var spoke = await WaitFor(() => main.LogText.Contains("[General] " + state.Self.Name + " says, \"hello room\"", StringComparison.Ordinal), 5.0);
        Check(roomName, turbine && joined && spoke && left && notListening, $"use_turbine_chat={turbine} heard_at_start={hears} left={left} not_listening={notListening} joined={joined} spoke={spoke}");

        // 4. The talk focus: General (enabled while heard) carries a plain line to the room (the room's own line comes back, never local speech's "You say"); leaving it while chosen puts
        //    the focus back on All (gmMainChatUI::EnableSelection).
        chat.SelectFocus(TalkFocus.General);
        var chose = chat.Focus == TalkFocus.General;
        var roomLine = "[General] " + state.Self.Name + " says, \"focus line\"";
        await typeLine("focus line");
        var routed = await WaitFor(() => main.LogText.Contains(roomLine, StringComparison.Ordinal), 5.0) && !main.LogText.Contains("You say, \"focus line\"", StringComparison.Ordinal);
        await typeLine("/leave General");
        var fellBack = await WaitFor(() => chat.Focus == TalkFocus.All, 5.0);
        await typeLine("/join General");
        await WaitFor(() => PlayerOptionTable.HearGeneralChat.IsOn(state.Self.Qualities), 5.0);
        Check(focusName, chose && routed && fellBack, $"chose={chose} routed_as_room_line={routed} fell_back_to_all={fellBack} focus={chat.Focus}");

        // 5. /squelch and the squelch tab agree: the stand-in's SetSquelchDB adds the row (character state); Remove takes it away; the squelch buttons are off with an empty name.
        var tab = shell.PanelControllers?.ControllersOf(GameSquelchTab.Page).OfType<GameSquelchTab>().FirstOrDefault();
        if (tab is null)
        {
            Check(squelchName, false, "the social page has no squelch tab controller");
        }
        else
        {
            await typeLine("/squelch " + StandInKnownName);
            var added = await WaitFor(() => tab.Rows.Count == 1 && !tab.Rows[0].Account && tab.Rows[0].Name == StandInKnownName, 5.0);
            var opened = await OpenPanelAsync(shell, GameSquelchTab.Page, 8);
            var panel = shell.PanelHost?.ElementFor(GameSquelchTab.Page) as Lifestone.Client.RetailUi.Widgets.UiPanel;
            var tabOpened = panel?.OpenTab(GameSquelchTab.TabButtonId) == true;
            await Frames(4);
            var list = panel?.GetChildRecursive(GameSquelchTab.ListId) as Lifestone.Client.RetailUi.Widgets.UiListBox;
            list?.SetSelectedIndex(0, true);
            await Frames(2);
            var removed = tab.Remove() is not null && await WaitFor(() => tab.Rows.Count == 0, 5.0);
            var buttonsOff = tab.Buttons.SquelchCharacter == SquelchRules.Disabled && tab.Buttons.SquelchAccount == SquelchRules.Disabled;
            await ClosePanelAsync(shell, GameSquelchTab.Page);
            Check(squelchName, added && opened && tabOpened && removed && buttonsOff, $"row_added={added} page={opened} tab={tabOpened} removed={removed} buttons_off={buttonsOff}");
        }

        // 6. /age and /birth: the stand-in's QueryAgeResponse and ACE's birth line.
        await typeLine("/age");
        var age = await WaitFor(() => main.LogText.Contains("You have played for", StringComparison.Ordinal), 5.0);
        await typeLine("/birth");
        var birth = await WaitFor(() => main.LogText.Contains("You were born on", StringComparison.Ordinal), 5.0);
        Check(ageName, age && birth, $"age={age} birth={birth}");

        // 7. A help-only name goes to the server as the Talk "@commands": ACE has no "commands" handler, so it answers "Unknown command: commands" (GameActionTalk.cs 86), as the stand-in does.
        var before = chat.TalkSent;
        await typeLine("/commands");
        var answered = await WaitFor(() => main.LogText.Contains("Unknown command: commands", StringComparison.Ordinal), 5.0);
        Check(unknownName, chat.TalkSent == before + 1 && answered, $"talk_sent={chat.TalkSent - before} unknown_command_line={answered}");

        await PanelS05WindowCommandChecksAsync(shell, chat, main, typeLine, spewHas);
    }

    // The commands that post to other windows (docs/retail-ui.md section 21.2): /friends to the friends tab (the stand-in answers ACE's AddFriend and RemoveFriend lines) and its old message 0xF7CD,
    // /lockui to the window lock, /fillcomps to the vendor window (no vendor is open: retail's line) and its clear.
    private async Task PanelS05WindowCommandChecksAsync(GamePlayScreen shell, Lifestone.Client.RetailUi.Chat.GameChat chat, Lifestone.Client.RetailUi.Chat.GameChatWindow main, Func<string, Task> typeLine, Func<string, bool> spewHas)
    {
        const string friendsName = "friends-commands-reach-the-friends-tab-and-ace";
        const string lockName = "lockui-toggles-the-window-lock-twice";
        const string fillName = "fillcomps-needs-a-vendor-and-clear-empties-the-book";

        // 8. /friends add, the list, remove, then old: the stand-in's other character is added and listed offline, then removed; 0xF7CD gets ACE's FriendsOldHandler line.
        await typeLine("/friends add " + StandInKnownName);
        var added = await WaitFor(() => main.LogText.Contains(StandInKnownName + " has been added to your friends list.", StringComparison.Ordinal), 5.0);
        await typeLine("/friends");
        var listed = await WaitFor(() => main.LogText.Contains("Your friends:", StringComparison.Ordinal) && main.LogText.Contains("  " + StandInKnownName, StringComparison.Ordinal), 5.0);
        await typeLine("/friends remove " + StandInKnownName);
        var removed = await WaitFor(() => main.LogText.Contains(StandInKnownName + " has been removed from your friends list.", StringComparison.Ordinal), 5.0);
        await typeLine("/friends old");
        var old = await WaitFor(() => main.LogText.Contains("That command is not used in the emulator.", StringComparison.Ordinal), 5.0);
        Check(friendsName, added && listed && removed && old, $"added={added} listed={listed} removed={removed} old_answered={old}");

        // 9. /lockui flips the lock the radar's button flips; a second /lockui puts it back.
        if (shell.PanelControllers?.WindowLocks is not { } locks)
        {
            Check(lockName, false, "the shell has no window lock");
        }
        else
        {
            var was = locks.Locked;
            var toggles = locks.Toggles;
            await typeLine("/lockui");
            var flipped = await WaitFor(() => locks.Locked != was, 5.0);
            await typeLine("/lockui");
            var back = await WaitFor(() => locks.Locked == was, 5.0);
            Check(lockName, flipped && back && locks.Toggles == toggles + 2, $"locked_at_start={was} flipped={flipped} back={back} toggles={locks.Toggles - toggles}");
        }

        // 10. /fillcomps with no vendor open is retail's line (type 0x1A, the spew box); /fillcomps clear empties the book's desired components and says so.
        await typeLine("/fillcomps");
        var needVendor = await WaitFor(() => spewHas(GameVendorPanel.NeedVendorText), 5.0);
        await typeLine("/fillcomps clear");
        var cleared = await WaitFor(() => spewHas("Component list cleared.") && _host.Session?.State.Self.Spellbook.DesiredComponents.IsEmpty == true, 5.0);
        Check(fillName, needVendor && cleared, $"need_vendor_line={needVendor} cleared={cleared}");
    }

    // Report-only (a new judge, its first gate): a *pose* word of the user's ChatPoseTable for the Wave command (PublicChat 0x00581F70) shows the player's own line, leaves the spoken line, and
    // its SoulEmote echo (ACE sends it back to the sender) is not shown a second time (HearSoulEmote 0x0057DDF0).
    private async Task PanelS05PoseReportAsync(Lifestone.Client.RetailUi.Chat.GameChat chat, Lifestone.Client.RetailUi.Chat.GameChatWindow main, Func<string, Task> typeLine)
    {
        const string poseName = "a-pose-word-acts-and-leaves-the-line";
        var poses = chat.Commands.Poses?.Invoke();
        var pose = poses?.Poses.FirstOrDefault(p => p.Value == "Wave" && !p.Key.Contains(' ', StringComparison.Ordinal)).Key;
        if (poses is null || pose is null || !poses.TryGetPose(pose, out _, out var emote))
        {
            Log.Warn(LogCategory, $"{poseName} (report-only): FAIL: " + (poses is null ? "no ChatPoseTable is loaded" : "the ChatPoseTable has no one-word pose for the Wave command"));
            return;
        }

        await typeLine("*" + pose + "* posed");
        var shown = await WaitFor(() => main.LogText.Contains("You " + emote.MyEmote, StringComparison.Ordinal), 5.0);
        var wordGone = !main.LogText.Contains("*" + pose + "*", StringComparison.Ordinal);
        await Frames(30); // the echo, when the server sends one, arrives with the speech; nothing waits on it
        var name = _host.Session?.State.Self.Name;
        var echoShown = name is { Length: > 0 } && emote.OtherEmote.Length > 0
            && (main.LogText.Contains(name + " " + emote.OtherEmote.Replace("%p", "his", StringComparison.Ordinal), StringComparison.Ordinal)
                || main.LogText.Contains(name + " " + emote.OtherEmote.Replace("%p", "her", StringComparison.Ordinal), StringComparison.Ordinal));
        var detail = $"pose='{pose}' own_line={shown} word_gone={wordGone} echo_shown={echoShown}";
        if (shown && wordGone && !echoShown)
        {
            Log.Info(LogCategory, $"{poseName} (report-only): pass: {detail}");
        }
        else
        {
            Log.Warn(LogCategory, $"{poseName} (report-only): FAIL: {detail}");
        }
    }
}
