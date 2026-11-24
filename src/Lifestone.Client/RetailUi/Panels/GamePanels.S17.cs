using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S17 (examine): The examine window's 3D creature view, its re-ask while open and its word tables (docs/retail-ui.md section 23, "The re-ask, the creature view and the words"). This file is the slice's seam: fill
// the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The examine window needs no class of its own: its viewport 0x10000148 is class 0xD, the runtime's UiViewport.
    private static partial void RegisterS17Classes(UiClassRegistry registry)
    {
    }

    // The examine window is no page (GamePanelHost makes it); this unit connects it to the shell: the selection it follows and the host's creature view. It returns no controller.
    private partial void QueueS17() => Queue(static p =>
    {
        p.WireExamineS17();
        return null;
    });

    private void WireExamineS17() => Host.Examine?.ConnectShell(() => Screen.SelectionUi?.Selected ?? 0);
}
