using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S05 (chat-commands): Chat channels, the rest of the slash commands, the emote prefixes, the @ client commands and the squelch list (gmSquelchUI 0x10000047) (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS05Classes(UiClassRegistry registry)
    {
        // gmSquelchUI::Register (11.6096 0x0048D320): a UIElement_Field window (gmSquelchUI::gmSquelchUI, 0x0048D1B0, builds on it); GameSquelchTab drives it as a controller.
        registry.Register(GameSquelchTab.ClassId, static (in UiElementInit init) => new UiField(init));
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS05()
    {
        Queue(static p => GameSquelchTab.Create(p));
        Queue(static p =>
        {
            p.WireS05ClientCommands();
            return null;
        });
    }

    // The client commands' hooks (docs/retail-ui.md section 21.2): /day sets the character's options, the four layout commands reach the game screen (gmGamePlayUI), /framerate the SmartBox's
    // display (gmSmartBoxUI), /render the client preferences.
    private void WireS05ClientCommands()
    {
        if (Screen.Chat is not { } chat)
        {
            return; // the shell has no chat: GamePlayScreen logged it
        }

        var commands = chat.Commands;
        commands.Options = Screen.Options;
        commands.Layouts = Screen;
        commands.Preferences = () => Context.Manager.Services.Preferences;
        commands.Framerate = new GameFramerateDisplay(Context.Manager, Screen.SmartBox);
    }
}
