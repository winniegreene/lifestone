using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap S12 (books): The books page (page 2, gmBookUI 0x10000019): reading and writing books, notes and scrolls (cache/ui/retail-gap-review-2026-11-22.md; docs/retail-ui.md section 23.19). This file is the slice's seam:
// fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS12Classes(UiClassRegistry registry)
    {
        // gmBookUI::Register (11.6096 0x004BBB00): a UIElement_Field window; GameBookPage drives it as a controller.
        registry.Register(GameBookPage.ClassId, static (in UiElementInit init) => new UiField(init));
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS12()
    {
        Queue(static p => GameBookPage.Create(p));
    }
}
