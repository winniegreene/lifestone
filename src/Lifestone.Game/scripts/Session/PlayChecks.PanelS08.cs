using System.Globalization;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.StandIn;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S08 (fellowship-friends): The social page's fellowship (gmFellowshipUI 0x1000002D) and friends (gmFriendsUI 0x10000045) tabs (docs/retail-ui.md sections 23.18.2 and 23.18.3). This file is
// the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks. The panel frames loop takes 12a-12d afterwards;
// 12a (allegiance) and 12d (squelch) show whatever S07 and S05 built (art only until they merge).
public sealed partial class PlayChecks
{
    // What ParkMouseOverWorldAsync returns when no grid point is the world's.
    private const string NoWorldPoint = "none(no-world-point-to-park-the-mouse)";

    private async Task PanelS08ChecksAsync(GamePlayScreen shell)
    {
        const string openName = "the-social-page-opens-and-the-fellowship-tab-shows-the-create-form";
        const string createName = "creating-a-fellowship-lists-the-player-with-vitals";
        const string openessName = "the-open-button-toggles-through-the-server";
        const string disbandName = "disband-returns-to-the-create-form";
        const string inviteName = "an-invitation-is-the-fellowship-dialog-and-yes-joins";
        const string friendsName = "the-friends-tab-adds-and-removes-a-friend";
        const string offlineName = "appear-offline-sends-the-single-option";
        string[] all = [openName, createName, openessName, disbandName, inviteName, friendsName, offlineName];
        var fellowship = shell.PanelControllers?.ControllersOf(GameFellowshipTab.Page).OfType<GameFellowshipTab>().FirstOrDefault();
        var friends = shell.PanelControllers?.ControllersOf(GameFellowshipTab.Page).OfType<GameFriendsTab>().FirstOrDefault();
        var server = _host.StandIn;
        var session = _host.Session;
        if (fellowship is null || friends is null || server is null || session is null || _ui?.Manager is not { } manager)
        {
            foreach (var name in all)
            {
                Check(name, false, $"fellowship_tab={fellowship is not null} friends_tab={friends is not null} server={server is not null} session={session is not null}");
            }

            return;
        }

        var opened = await OpenPanelAsync(shell, GameFellowshipTab.Page, 8);
        var panel = shell.PanelHost?.ElementFor(GameFellowshipTab.Page) as UiPanel;
        var openedTab = panel?.OpenTab(GameFellowshipTab.TabId) == true;
        await Frames(4);

        // The rows read the buttons' resting states. Quit and Disband have ButtonRollover (0x13), so a mouse left over one by an earlier click shows it NormalRollover
        // (UIElement_Button::MouseOverTop, 11.6096 0x004725B0); the mouse is parked over the world first, and both fellowship rows fail by name when no world point was found.
        var parked = await ParkMouseOverWorldAsync(shell, manager);
        var mouseParked = parked != NoWorldPoint;
        var requested = server.SocialSends.TryGetValue(StandInServer.FellowshipUpdateRequestAction, out var requests) && requests > 0;
        Check(
            openName,
            opened && openedTab && fellowship.Tab.IsShown && !fellowship.InFellowship && fellowship.Element(GameFellowshipTab.NotInFrameId)?.Visible == true
                && fellowship.Element(GameFellowshipTab.CreateId)?.State == UiStateIds.Ghosted && requested,
            $"opened={opened} tab={openedTab} shown={fellowship.Tab.IsShown} in={fellowship.InFellowship} create_state={fellowship.Element(GameFellowshipTab.CreateId)?.State} update_requests={requests}");

        // Create: a name typed, Create pressed; the stand-in answers ACE's FullUpdate (one member, the player). Placeholder: the stand-in's fellowship.
        if (fellowship.Element(GameFellowshipTab.NameEntryId) is UiTextElement entry && fellowship.Element(GameFellowshipTab.CreateId) is { } create)
        {
            entry.SetText("stand-in wanderers");
            fellowship.ListenToElementMessage(new UiElementMessage(entry, UiMessageIds.CharacterTyped, 0, 0));
            fellowship.ListenToElementMessage(new UiElementMessage(create, UiMessageIds.ButtonClick, 0, 0));
        }

        for (var i = 0; i < 120 && !fellowship.InFellowship; i++)
        {
            await Frames(1);
        }

        await Frames(2);
        var row = fellowship.Rows.Count > 0 ? fellowship.Rows[0] : null;
        var player = session.State.Self.Guid;
        var states = fellowship.ButtonStates;
        Check(
            createName,
            mouseParked && fellowship.InFellowship && fellowship.RowGuids.SequenceEqual([player]) && row is not null && GameFellowshipTab.RowText(row, 0x10000283).Length > 0
                && GameFellowshipTab.RowText(row, 0x10000286).Length > 0 && states.GetValueOrDefault(GameFellowshipTab.QuitId) == UiStateIds.Normal
                && states.GetValueOrDefault(GameFellowshipTab.DisbandId) == UiStateIds.Normal && fellowship.Lines.Any(static l => l.StartsWith("You have created the Fellowship of ", StringComparison.Ordinal)),
            string.Create(CultureInfo.InvariantCulture, $"in={fellowship.InFellowship} rows={fellowship.Rows.Count} name='{(row is null ? string.Empty : GameFellowshipTab.RowText(row, 0x10000283))}' stats='{(row is null ? string.Empty : GameFellowshipTab.RowText(row, 0x10000284))}' health='{(row is null ? string.Empty : GameFellowshipTab.RowText(row, 0x10000286))}' lines={fellowship.Lines.Count} {ButtonsS08(fellowship)} parked={parked}"));
        if (_framesDirectory is not null)
        {
            await Frames(10);
            SaveExtraFrame(PanelFramesPlan.FellowshipMembersFrame);
        }

        // Open, then Close: each through the server's FullUpdate.
        var closedWord = fellowship.OpenText;
        ClickS08(fellowship, GameFellowshipTab.OpenId);
        for (var i = 0; i < 120 && session.State.Fellowship?.Open != true; i++)
        {
            await Frames(1);
        }

        var openWord = fellowship.OpenText;
        ClickS08(fellowship, GameFellowshipTab.OpenId);
        for (var i = 0; i < 120 && session.State.Fellowship?.Open != false; i++)
        {
            await Frames(1);
        }

        await Frames(1);
        Check(openessName, server.SocialSends.GetValueOrDefault(StandInServer.FellowshipChangeOpennessAction) >= 2 && openWord != closedWord && fellowship.OpenText == closedWord, $"closed='{closedWord}' open='{openWord}' now='{fellowship.OpenText}' sends={server.SocialSends.GetValueOrDefault(StandInServer.FellowshipChangeOpennessAction)}");

        // Disband: back to the create form.
        ClickS08(fellowship, GameFellowshipTab.DisbandId);
        for (var i = 0; i < 120 && fellowship.InFellowship; i++)
        {
            await Frames(1);
        }

        await Frames(1);
        Check(disbandName, !fellowship.InFellowship && fellowship.Element(GameFellowshipTab.NotInFrameId)?.Visible == true && fellowship.Lines.Count > 0 && fellowship.Lines[^1] == "You have disbanded your Fellowship.", $"in={fellowship.InFellowship} last='{(fellowship.Lines.Count > 0 ? fellowship.Lines[^1] : string.Empty)}'");

        // An invitation from the stand-in's placeholder fellow: the tab's own dialog (not the generic Yes/No), Yes joins a two-member fellowship at the even share (75), Quit leaves it.
        var context = server.AskFellowshipInvite("Stand-in Fellow");
        for (var i = 0; i < 120 && !fellowship.RequestDialogOpen; i++)
        {
            await Frames(1);
        }

        var dialogText = fellowship.RequestDialogOpen && manager.Dialogs.Find(fellowship.RequestDialog)?.GetChildRecursive(UiDialog.TextElement) is UiTextElement text ? text.Text : string.Empty;
        var generic = shell.Confirmations?.Open ?? -1;
        fellowship.AnswerRequest(true);
        for (var i = 0; i < 120 && !fellowship.InFellowship; i++)
        {
            await Frames(1);
        }

        await Frames(2);
        var evenShares = fellowship.Rows.Count == 2 && fellowship.Rows.All(static r => GameFellowshipTab.RowText(r, 0x10000284).Contains("75", StringComparison.Ordinal));
        states = fellowship.ButtonStates;
        var nonLeader = states.GetValueOrDefault(GameFellowshipTab.DisbandId) == UiStateIds.Ghosted && states.GetValueOrDefault(GameFellowshipTab.QuitId) == UiStateIds.Normal;
        var buttonsAtJoin = ButtonsS08(fellowship);
        var recruited = fellowship.Lines.Any(static l => l.StartsWith("You have been recruited into the ", StringComparison.Ordinal));
        ClickS08(fellowship, GameFellowshipTab.QuitId);
        for (var i = 0; i < 120 && fellowship.InFellowship; i++)
        {
            await Frames(1);
        }

        var answered = server.QuestionAnswers.Count > 0 && server.QuestionAnswers[^1] == (4u, context, true);
        Check(
            inviteName,
            mouseParked && context != 0 && dialogText.Contains("Stand-in Fellow", StringComparison.Ordinal) && generic == 0 && answered && evenShares && nonLeader && recruited && !fellowship.InFellowship
                && fellowship.Lines[^1].StartsWith("You are no longer a member of the ", StringComparison.Ordinal),
            $"context={context} dialog='{dialogText}' generic={generic} answered={answered} even75={evenShares} non_leader={nonLeader} recruited={recruited} in={fellowship.InFellowship} {buttonsAtJoin} parked={parked}");

        // The friends tab: a name not on the list gets ACE's line; one of the stand-in's characters is added (offline: never online here) and removed.
        var openedFriends = panel?.OpenTab(GameFriendsTab.TabId) == true;
        await Frames(4);
        var other = session.State.Characters.Entries.Select(static c => c.Name).FirstOrDefault(n => !string.Equals(n, session.State.Self.Name, StringComparison.OrdinalIgnoreCase));
        var friendsOk = false;
        var friendsDetail = $"opened={openedFriends} other='{other}'";
        if (other is not null)
        {
            friends.Add(other);
            for (var i = 0; i < 120 && friends.Rows.Count == 0; i++)
            {
                await Frames(1);
            }

            var added = friends.Rows.Count == 1 && friends.Rows[0].Name == other && !friends.Rows[0].Online;
            var tellGhosted = friends.Element(GameFriendsTab.TellId)?.State == UiStateIds.Ghosted;
            if (friends.Element(GameFriendsTab.ListId) is UiListBox list && friends.RowElements.Count > 0)
            {
                list.SetSelectedItem(friends.RowElements[0], broadcast: true);
            }

            await Frames(1);
            var removeNormal = friends.Element(GameFriendsTab.RemoveId)?.State == UiStateIds.Normal;
            ClickS08(friends, GameFriendsTab.RemoveId);
            for (var i = 0; i < 120 && friends.Rows.Count != 0; i++)
            {
                await Frames(1);
            }

            friendsOk = openedFriends && added && tellGhosted && removeNormal && friends.Rows.Count == 0;
            friendsDetail += $" added={added} tell_ghosted={tellGhosted} remove_normal={removeNormal} rows_after={friends.Rows.Count}";
        }
        else
        {
            friendsDetail += " (the stand-in list has no other character to befriend)";
        }

        Check(friendsName, friendsOk, friendsDetail);

        // Appear Offline: one SetSingleCharacterOption {0x27, 1}, the stand-in's stored word 2 takes bit 0x1000; then back off. The box (0x1000052C) has ButtonBooleanButton (0x0B), so its flip is
        // UIElement_Button's on the mouse's release (UiButton.MouseUp): it is clicked through the input, on the friends tab.
        var friendsTabShown = panel?.OpenTab(GameFriendsTab.TabId) == true;
        await Frames(2);
        var sendsBefore = server.SocialSends.GetValueOrDefault(StandInServer.SetSingleCharacterOptionAction);
        var box = friends.Element(GameFriendsTab.AppearOfflineId) as UiOptionCheckbox;
        var boxHit = false;
        if (box is not null)
        {
            var b = box.ScreenBox;
            boxHit = ReferenceEquals(manager.HitTest((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2), box);
            await ClickAsync(this, manager, box);
        }

        await Frames(6);
        var stored = server.StoredOptions?.Two ?? 0;
        var on = box?.Current == true && (stored & 0x1000) != 0 && server.SocialSends.GetValueOrDefault(StandInServer.SetSingleCharacterOptionAction) == sendsBefore + 1;
        if (box is not null)
        {
            await ClickAsync(this, manager, box);
        }

        await Frames(6);
        var off = box?.Current == false && ((server.StoredOptions?.Two ?? 0) & 0x1000) == 0;
        Check(offlineName, on && off, string.Create(CultureInfo.InvariantCulture, $"box={box is not null} tab={friendsTabShown} box_under_mouse={boxHit} on={on} off={off} stored2=0x{stored:X8}"));
        await ParkMouseOverWorldAsync(shell, manager);

        panel?.OpenTab(GameFellowshipTab.TabId);
        await ClosePanelAsync(shell, GameFellowshipTab.Page);
    }

    // Each fellowship button's state and whether the mouse is over it (a rollover button's state follows the mouse).
    private static string ButtonsS08(GameFellowshipTab tab) => string.Join(' ', new[] { ("quit", GameFellowshipTab.QuitId), ("disband", GameFellowshipTab.DisbandId) }.Select(b =>
        tab.Element(b.Item2) is { } e ? string.Create(CultureInfo.InvariantCulture, $"{b.Item1}_state={e.State} {b.Item1}_mouse_over={e.IsMouseOverTop}") : b.Item1 + "=none"));

    /// <summary>
    /// Moves the mouse to the first point of a 20-pixel grid over the world: where the hit is the SmartBox's viewport (0x10000436, the hole the world shows through), the SmartBox itself, the root, or
    /// no element. Returns the point and the hit element's id, or <see cref="NoWorldPoint"/> when no point is the world's (the mouse stays).
    /// </summary>
    private async Task<string> ParkMouseOverWorldAsync(GamePlayScreen shell, UiElementManager manager)
    {
        var (ox, oy) = manager.DisplayOrigin;
        var (w, h) = manager.DisplaySize;
        for (var y = oy + 10; y < oy + h; y += 20)
        {
            for (var x = ox + 10; x < ox + w; x += 20)
            {
                var hit = manager.HitTest(x, y);
                if (hit is null || ReferenceEquals(hit, shell.SmartBoxViewport) || ReferenceEquals(hit, shell.SmartBox) || ReferenceEquals(hit, manager.RootElement))
                {
                    manager.Input.MouseMove(x, y);
                    await Frames(2);
                    return string.Create(CultureInfo.InvariantCulture, $"{x},{y}:0x{hit?.ElementId ?? 0:X8}");
                }
            }
        }

        return NoWorldPoint;
    }

    private static void ClickS08(IUiElementListener tab, uint buttonId)
    {
        var element = tab switch
        {
            GameFellowshipTab f => f.Element(buttonId),
            GameFriendsTab f => f.Element(buttonId),
            _ => null,
        };
        if (element is not null)
        {
            tab.ListenToElementMessage(new UiElementMessage(element, UiMessageIds.ButtonClick, 0, 0));
        }
    }
}
