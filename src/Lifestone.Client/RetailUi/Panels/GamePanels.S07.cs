using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S07 (allegiance): The social page's allegiance tab (gmAllegianceUI 0x1000002C) (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS07Classes(UiClassRegistry registry)
    {
        // gmAllegianceUI::Register (11.6096 0x004914D0): a UIElement_Field window; GameAllegianceTab drives it as a controller (docs/retail-ui.md section 23.18.1).
        registry.Register(GameAllegianceTab.ClassId, static (in UiElementInit init) => new UiField(init));
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS07()
    {
        Queue(static p =>
        {
            var tab = GameAllegianceTab.Create(p);
            if (tab is not null && p.Screen.Chat is { } chat)
            {
                // gmCCommunicationSystem::SetTalkFocusEnabled (11.6096 0x00589EB0): the tab's three enables drive the main chat's Patron, Monarch and Vassals rows.
                tab.TalkFocusEnabled += (focus, enabled) =>
                {
                    chat.FocusRules.SetEnabled(focus, enabled);
                    chat.RefreshFocusRows();
                };
                var now = tab.TalkFocusNow;
                chat.FocusRules.SetEnabled(TalkFocus.Patron, now.Patron);
                chat.FocusRules.SetEnabled(TalkFocus.Monarch, now.Monarch);
                chat.FocusRules.SetEnabled(TalkFocus.Vassals, now.Vassals);
                chat.RefreshFocusRows();
            }

            return tab;
        });
    }
}
