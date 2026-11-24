using System.Linq;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S08 (fellowship-friends): The social page's fellowship (gmFellowshipUI 0x1000002D) and friends (gmFriendsUI 0x10000045) tabs (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS08Classes(UiClassRegistry registry)
    {
        // gmFellowshipUI and gmFriendsUI are UIElement_Field windows (their constructors, 11.6096 0x0048E610 and 0x0048E380); GameFellowshipTab and GameFriendsTab drive them as controllers of page 12.
        registry.Register(GameFellowshipTab.ClassId, static (in UiElementInit init) => new UiField(init));
        registry.Register(GameFriendsTab.ClassId, static (in UiElementInit init) => new UiField(init));
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS08()
    {
        Queue(static p =>
        {
            var tab = GameFellowshipTab.Create(p);
            if (tab is not null && p.Screen.Chat is { } chat)
            {
                // gmCCommunicationSystem::SetTalkFocusEnabled(3, ...) (11.6096 0x00589EB0): the tab's enable drives the main chat's Fellows row.
                tab.TalkFocusEnabled += enabled =>
                {
                    chat.FocusRules.SetEnabled(TalkFocus.Fellows, enabled);
                    chat.RefreshFocusRows();
                };
                chat.FocusRules.SetEnabled(TalkFocus.Fellows, tab.TalkFocusNow);
                chat.RefreshFocusRows();
            }

            // The fellow keys (0x1000003C, 0x1000003D) walk ClientFellowshipSystem's order (SelectNextFellow 0x0056A290, SelectPreviousFellow 0x0056A360); the world keys are built by the S04 seam,
            // queued before this one.
            if (p.WorldKeys is { } keys)
            {
                var session = p.Context.Session;
                keys.FellowMembers = () => session.State.Fellowship is { } fellowship ? [.. fellowship.SystemOrder.Select(static f => f.Guid)] : null;
            }

            return tab;
        });
        Queue(static p =>
        {
            var tab = GameFriendsTab.Create(p);
            if (tab is not null && p.Screen.Chat is { } chat)
            {
                chat.Commands.Friends = tab; // the /friends commands post their notices to gmFriendsUI (CM_Social::SendNotice_ChatCommand_*)
            }

            return tab;
        });
        Queue(static p => SocialTabPlaceholders.Create(p)); // a tab whose class no slice registers; quiet while all four are
    }
}
