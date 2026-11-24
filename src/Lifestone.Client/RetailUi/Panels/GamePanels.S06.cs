using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Options;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S06 (chat-windows): The chat options tab (gmChatOptionsUI 0x10000042), the floating chat windows, time stamps, opacity, clickable names, chat history and the chat-mode keys (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS06Classes(UiClassRegistry registry)
    {
        // gmFloatyChatUI (0x10000040) and gmFloatyMainChatUI (0x10000050), both ChatInterfaces: their input actions reach the GameChatWindow over them (docs/retail-ui.md section 21.2.1). Registered after the
        // shell's plain controller classes, so these win.
        registry.Register(UiChatWindowElement.FloatyChatClass, static (in UiElementInit init) => new UiChatWindowElement(init));
        registry.Register(UiChatWindowElement.MainChatClass, static (in UiElementInit init) => new UiChatWindowElement(init));

        // gmChatOptionsUI::Register (11.6096 0x0049FF00): the Chat tab is an option page over the option widgets UIOption_Slider (0x10000037) and UIOption_CheckboxBitfield64 (0x10000044), registered by GamePanels.S02.cs, whose hook runs first.
        UiChatOptionsPage.Register(registry);
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS06()
    {
        Queue(static p =>
        {
            if (p.Screen.Chat is { } chat)
            {
                chat.Options ??= p.Screen.Options; // the shell makes GameOptions after GameChat: the chat reads Display Time Stamps and Stay in Chat Mode through them
            }

            return GameChatOptionsTab.Create(p);
        });
    }
}
