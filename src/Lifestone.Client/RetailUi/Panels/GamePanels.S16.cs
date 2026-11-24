using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S16 (paperdoll): The paperdoll's figure selection, slot tooltips and Aetheria slots (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses. S16 adds none: the paperdoll's classes are slice b1's and b2's.
    private static partial void RegisterS16Classes(UiClassRegistry registry)
    {
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    // S16 has no controller of its own: its unit wires the paperdoll B2 built (an earlier unit) to the shell's one selected object (the slots' highlight and the figure's part flash,
    // GamePaperDoll.Selection.cs) and the slots' wear notices to the chat (PaperDollWearRules), and returns null. Retail-gap slice S16, docs/retail-ui.md section 23.5.
    private partial void QueueS16()
    {
        Queue(static p =>
        {
            if (p.ControllersOf(GamePaperDoll.Panel).OfType<GamePaperDoll>().FirstOrDefault() is not { } doll)
            {
                p.Context.Manager.Services.Log.Warn("retailui", "S16: the paperdoll controller is not built (slice b2's unit returned none); its selection and wear notices are not wired");
                return null;
            }

            doll.SelectedProvider = () => p.Screen.SelectionUi?.Selected ?? 0; // ACCWeenieObject::GetSelectedObject, read once per frame while the page shows
            if (p.Screen.Chat is { } chat)
            {
                doll.WireSlotNotices(chat.Local); // "You must remove your %s to wear that", "The %s is already being worn"
            }

            return null;
        });
    }
}
