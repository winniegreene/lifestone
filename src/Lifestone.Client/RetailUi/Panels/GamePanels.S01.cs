using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S01 (target-use): Use one item on another: target mode 3 (tool mode), the target-mode pointers, the busy pointer (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses: none (the item use has no window of its own).
    private static partial void RegisterS01Classes(UiClassRegistry registry)
    {
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS01()
    {
        // ItemHolder (docs/retail-ui.md, "Using one item on another"): registered on the inventory page so the shell disposes it (OnEndCharacterSession); it attaches itself to the manager's ItemUse.
        Queue(static p => GameItemUse.Create(p));
    }
}
