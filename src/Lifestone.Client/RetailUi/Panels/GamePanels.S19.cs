using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S19 (dialogs-misc). It has no panel page, so both hooks stay empty: its pop-ups are built beside ServerConfirmation in GamePlayScreen (ServerPopup), its log-off rule is EndSessionRules, and its credits are a login screen (CreditsScreen).
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS19Classes(UiClassRegistry registry)
    {
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS19()
    {
    }
}
