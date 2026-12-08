using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>The main chat's default place (<see cref="VideoChatPlace"/>): the larger box while the chat stands at the layout's own place in a window wide enough, and never over a place the player chose.</summary>
public sealed class VideoChatPlaceTests
{
    private const uint Chat = 0x10000601;
    private static readonly (int X, int Y, int Width, int Height) Layout = (0, 980, 410, 100); // the layout's own chat at 1920x1080 (the BSD Mage's saved default)

    private static (UiScene Scene, UiElement Chat) Scene(int width, int height, (int X, int Y, int Width, int Height) chat)
    {
        var scene = new UiScene([UiDescs.Element(Chat, UiClassIds.Field, chat.X, chat.Y, chat.Width, chat.Height)]);
        scene.Root.ResizeTo(width, height);
        var element = scene.Root.GetChildRecursive(Chat)!;
        element.ResizeTo(chat.Width, chat.Height);
        element.MoveTo(chat.X, chat.Y);
        return (scene, element);
    }

    private static (int, int, int, int) Box(UiElement e) => (e.Box.X0, e.Box.Y0, e.Box.Width, e.Box.Height);

    [Theory]
    [InlineData(1920, 1080, false, true, 0, 980, 410, 100, 0, 680, 755, 400)] // the default: the box of the owner's saved layout at 1920x1080
    [InlineData(1920, 1080, false, true, 0, 700, 500, 380, 0, 700, 500, 380)] // a place the player chose and saved stays
    [InlineData(1920, 1080, false, false, 0, 980, 410, 100, 0, 980, 410, 100)] // --retail-chat-size
    [InlineData(1920, 1080, true, false, 0, 700, 500, 380, 0, 680, 755, 400)] // --video-chat: over a saved place too
    [InlineData(800, 600, false, true, 0, 980, 410, 100, 0, 980, 410, 100)] // a small window: the box would be narrower than the layout's (286 against 410)
    public void The_chat_takes_the_larger_box_by_default_only_from_the_layouts_own_place_in_a_window_wide_enough(
        int rootW, int rootH, bool forced, bool byDefault, int x, int y, int w, int h, int ex, int ey, int ew, int eh)
    {
        var (scene, chat) = Scene(rootW, rootH, (x, y, w, h));

        VideoChatPlace.Apply(scene.Root, chat, Layout, scene.Log, forced, byDefault);

        Assert.Equal((ex, ey, ew, eh), Box(chat));
        Assert.Equal((ex, ey, ew, eh) != (x, y, w, h), scene.Log.Entries.Any(e => e.Message.Contains(forced ? "--video-chat" : "the chat's default place", StringComparison.Ordinal)));
    }
}
