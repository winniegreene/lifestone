using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap S15 (character-stats): The titles tab, attribute and skill tooltips, the heritage line, augmentation bonuses, the player-killer line, character information's augmentation lines (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS15Classes(UiClassRegistry registry)
    {
        // gmCharacterTitleUI::Register (11.6096 0x0049AE10): its constructor (0x0049ACD0) builds on UIElement_Field; GameCharacterTitlesTab drives it as a controller.
        registry.Register(GameAttributesTab.TitlesClassId, static (in UiElementInit init) => new UiField(init));
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS15()
    {
        Queue(static p => GameCharacterTitlesTab.Create(p));
    }
}
