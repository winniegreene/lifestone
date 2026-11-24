using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S09 (spells-shortcuts): Spellbook delete and filter, the component buy rate, spells on the shortcut bar and the shortcut select keys (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses. S09 adds no class: its behaviour lives in the spellbook page, the spellcasting window and the hotbar.
    private static partial void RegisterS09Classes(UiClassRegistry registry)
    {
    }

    // One unit after B3 (the spell page) and C2 (the spellcasting window) were built: the spellbook's double click adds to the open spell bar (CM_Magic::SendNotice_AddSpellShortcut, 11.6096 0x006A4190, heard by
    // gmSpellcastingUI::RecvNotice_AddSpellShortcut 0x004C8660), and the hotbar's select keys and presses select through the shell's selection (ACCWeenieObject::SetSelectedObject), as the paperdoll's figure does (B2).
    private partial void QueueS09()
    {
        Queue(static p =>
        {
            var log = p.Context.Manager.Services.Log;
            GameSpellbookPage? book = null;
            foreach (var controller in p.ControllersOf(GameSpellbookPage.Page))
            {
                if (controller is GameSpellbookPage page)
                {
                    book = page;
                    break;
                }
            }

            if (book is null)
            {
                log.Error(UiElementManager.Category, "retail gap S09: the spell page has no spellbook controller; the spellbook's double click adds nothing to a spell bar");
            }
            else if (p.Screen.Root?.GetChildRecursive(GameSpellcastingPanel.WindowId) is GameSpellcastingPanel window)
            {
                book.AddToSpellBar = id => window.AddSpellToOpenTab(id);
            }
            else
            {
                log.Error(UiElementManager.Category, "retail gap S09: the gameplay layout has no spellcasting window 0x10000061; the spellbook's double click adds nothing to a spell bar");
            }

            if (p.Screen.ToolbarUi?.Hotbar is { } hotbar)
            {
                var screen = p.Screen;
                // The select keys and a press on a slot (0 clears the selection). False while the shell has no selection attached, which the hotbar logs once.
                hotbar.SelectRequester = guid =>
                {
                    if (screen.SelectionUi?.SelectRequester is not { } select)
                    {
                        return false;
                    }

                    select(guid);
                    return true;
                };
            }
            else
            {
                log.Error(UiElementManager.Category, "retail gap S09: the toolbar has no shortcut bar; the shortcut select keys select nothing");
            }

            return null;
        });
    }
}
