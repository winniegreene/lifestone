using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Panels;

// The map page (page 16: gmMapUI class 0x10000026 element 0x100001F6, the map tab; gmHouseUI class 0x10000025 element 0x100001F7, the house tab), docs/retail-ui.md section 23.15. This file is the map page's seam:
// fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the map page needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterF1Classes(UiClassRegistry registry)
    {
        // gmMapUI::Register (11.6096 0x004A1EC0) and gmHouseUI::Register (0x004A2AC0): both are UIElement_Field windows; GameMapPage drives the map tab and GameHouseTab the house tab, each as a controller.
        registry.Register(GameMapPage.ClassId, static (in UiElementInit init) => new UiField(init));
        registry.Register(GameMapPage.HouseClassId, static (in UiElementInit init) => new UiField(init));
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueF1()
    {
        Queue(static p => GameMapPage.Create(p));
        Queue(static p => GameHouseTab.Create(p));
    }
}
