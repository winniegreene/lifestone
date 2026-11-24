using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S14 (trade): The secure trade window (gmSecureTradeUI 0x10000012) (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS14Classes(UiClassRegistry registry)
    {
        registry.Register(GameSecureTradePanel.RetailClassId, static (in UiElementInit init) => new GameSecureTradePanel(init)); // gmSecureTradeUI::Register, 11.6096 0x004CA8B0
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS14()
    {
        // The secure trade window (gmSecureTradeUI, window 0x1000005F of the environment floaty) follows the session's trade model (GameState.Trade).
        Queue(static p =>
        {
            if (p.Screen.Root?.GetChildRecursive(GameSecureTradePanel.WindowId) is GameSecureTradePanel window)
            {
                window.Attach(p.Context);
                var state = p.Context.Session.State;
                if (p.WorldDrop is { } world)
                {
                    // ItemHolder::AttemptPlaceIn3D's trade branch (11.6096 0x00589430): the DragItemOnPlayerOpensSecureTrade option.
                    world.TradesWith = target => SecureTradeRules.DropTrades(state, target);
                    world.TradeWith = (player, item) => window.TradeItemWith(player, item);
                }

                if (p.Screen.SelectionUi?.Split is { } split)
                {
                    split.IsTraded = item => state.Trade.IsOpen && state.Trade.IsMine(item); // the drops' trade test (GameStackWiring's Traded)
                    window.SplitOf = split.AmountFor; // ItemHolder::GetObjectSplitSize: TradeAnItemForDummies' split test
                }

                // CPlayerSystem::UsingItem's result 5 (11.6096 0x00563D10): the item use (queued before this unit) asks another player for a trade; a use the trade rule does not take is the plain use.
                if (p.Context.Manager.ItemUse is GameItemUse use)
                {
                    var actions = p.Context.Session.Actions;
                    use.OpenTrade = guid =>
                    {
                        if (!window.UseOpensTrade(guid))
                        {
                            actions.Use(guid, ActionSource.Ui);
                        }

                        return true;
                    };
                    use.InTrade = item => state.Trade.IsOpen && state.Trade.IsMine(item);
                }
            }
            else
            {
                p.Context.Manager.Services.Log.Error(UiElementManager.Category, "gmSecureTradeUI: the gameplay layout has no secure trade window 0x1000005F; there is no trade window (TODO(trade-window-missing))");
            }

            return null;
        });
    }
}
