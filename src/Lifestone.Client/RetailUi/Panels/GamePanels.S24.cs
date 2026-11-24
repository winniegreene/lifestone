using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Indicators;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S24 (chess): the mini-game page (page 9, gmMiniGameUI 0x1000001E) and its indicator (gmUIElement_MiniGameIndicator 0x10000004), docs/retail-ui.md section 23.24. This file is the
// slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS24Classes(UiClassRegistry registry)
    {
        // gmMiniGameUI::Register (11.6096 0x004A84A0): a UIElement_Field whose behaviour is GameMiniGamePage's. gmUIElement_MiniGameIndicator::Register (0x004E7180): a button whose state the page sets.
        registry.Register(GameMiniGamePage.ClassId, static (in UiElementInit init) => new UiField(init));
        registry.Register(GameMiniGamePage.IndicatorClassId, static (in UiElementInit init) => new UiStateIndicator(init));
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS24() => Queue(static p =>
    {
        var page = GameMiniGamePage.Create(p);
        if (page is null)
        {
            return null;
        }

        // CPlayerSystem::UsingItem's result 7 (11.6096 0x00563D10, a stuck game board) is the BeginGame notice: the item use (queued before this unit) calls the page's BeginGame and sends no Use.
        if (p.Context.Manager.ItemUse is GameItemUse use)
        {
            use.BeginGame = page.BeginGame;
        }
        else
        {
            p.Context.Manager.LogOnce(
                "chess:begin-game-hook",
                LogSeverity.Warning,
                "gmMiniGameUI: the shell has no item use, so a Use of a game board sends a plain Use (0x0036), which ACE turns into a join the page never hears; the page opens and joins only through BeginGame (TODO(chess-begin-game-hook))");
        }

        return page;
    });
}
