using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Options;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S02 (config-tab): The options page's Config tab (gmConfigUI 0x10000028): sound, graphics, camera and mouse settings, and its widgets (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS02Classes(UiClassRegistry registry)
    {
        UiConfigPage.Register(registry); // gmConfigUI::Register (11.6096 0x0049EB50)
        UiOptionCheckboxSlider.Register(registry); // UIOption_CheckboxSlider::Register (0x00484DF0)
        UiOptionSlider.Register(registry); // UIOption_Slider::Register (0x004855E0)
        UiOptionMenu.Register(registry); // UIOption_Menu::Register (0x00484720)
        UiOptionCheckboxBitfield.Register(registry); // UIOption_CheckboxBitfield::Register (0x00486830)
        UiOptionCheckboxBitfield64.Register(registry); // UIOption_CheckboxBitfield64::Register (0x00486290)
    }

    // The Config tab builds over several staged units (a header's rows a unit): made cold in one unit it took 10 to 11 ms and put the first UI step after Enter over 12 ms.
    private partial void QueueS02()
    {
        QueueSteps(static p => GameConfigTab.Build(p));
    }
}
