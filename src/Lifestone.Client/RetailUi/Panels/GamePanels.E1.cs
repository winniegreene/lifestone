using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Quest page slice e1 (the Contracts tab of the quest page (page 25, gmContractsUI class 0x1000004B, element 0x100005D4)), docs/retail-ui.md section 23.14. This file is the slice's alone (the quest page's seam): fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice's page needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterE1Classes(UiClassRegistry registry)
    {
        // gmContractsUI::Register (11.6096 0x00499F60): the tab's page is a plain window that GameContractsTab drives as a controller.
        registry.Register(GameContractsTab.ClassId, static (in UiElementInit init) => new UiElement(init));
    }

    // One Queue call per controller, e.g. Queue(static p => new Game...(p)); each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueE1()
    {
        Queue(static p => GameContractsTab.Create(p));
    }
}
