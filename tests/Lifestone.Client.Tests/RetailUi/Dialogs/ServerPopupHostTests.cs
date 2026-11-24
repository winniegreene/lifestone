using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Dialogs;

/// <summary>
/// A server pop-up outside a world entry (<see cref="RetailUiScreenHost"/>): retail shows it as its message box on the current screen (<c>Handle_Communication__PopUpString</c>, 11.6096 0x00580B90,
/// through <c>DialogFactory::MakeDialogInCurrentUI</c> 0x00478810), and so does the host; the session's chat log keeps the line.
/// </summary>
public sealed class ServerPopupHostTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresLocalDatsFact]
    public void A_popup_at_character_management_shows_as_retails_message_box_and_stays_in_the_chat_log()
    {
        IInboundMessageHandler? handler = null;
        using var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.CharacterSelect(h, new StandInCharacter("Popup Reader"));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        });
        rig.ToCharacterManagement();

        for (var i = 0; i < 2; i++)
        {
            handler!.OnPopup(new InboundContext(0, MessageQueue.Ui, 0), new GameEventHeader(0, (uint)(i + 1), GameEventTypes.PopupString), new PopupEvent("A dat warning"));
            rig.Frame();
        }

        // Two boxes at once (queue 1), each a type 3 message with the server's text.
        var boxes = rig.Manager.Dialogs.OpenDialogs.ToArray();
        Assert.Equal(2, boxes.Length);
        Assert.All(boxes, b => Assert.IsType<UiMessageDialog>(b));
        Assert.All(boxes, b => Assert.Equal("A dat warning", Assert.IsType<UiTextElement>(b.GetChildRecursive(UiDialog.TextElement)).Text));
        Assert.Equal(2, rig.Screens.PopupsShown);
        Assert.IsType<CharacterManagementScreen>(rig.Flow.CurrentScreen);
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("TODO(s19-popup-outside-world)", StringComparison.Ordinal));
        var chat = rig.Session.State.Chat;
        Assert.Equal(2, Enumerable.Range(0, chat.Count).Count(i => chat[i] is { Kind: ChatKind.Popup, Text: "A dat warning" }));

        rig.Click(Assert.IsAssignableFrom<UiElement>(boxes[0].GetChildRecursive(UiMessageDialog.OkButton)));
        rig.Frame();
        Assert.Single(rig.Manager.Dialogs.OpenDialogs);
    }
}
