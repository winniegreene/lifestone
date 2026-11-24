using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Options;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S23 (option-effects): The Character tab's options taking effect in the client (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // No element class: the options' effects build no window of their own.
    private static partial void RegisterS23Classes(UiClassRegistry registry)
    {
    }

    // MainPackPreferred's pick-up (CPlayerSystem::PlaceInBackpack, 11.6096 0x0055E5E0) is the stack wiring's (GamePanels.S10.cs gives its drops the options model); the container window's double click goes through it.
    private partial void QueueS23()
    {
        // The options' shell effects (docs/retail-ui.md section 21.8): the toggle keys' resolver, the world tooltip over the cursor's hover object and the main chat's language filter; on the options
        // page, so it is disposed with the shell.
        Queue(static p =>
        {
            if (p.Screen.Options is not { } options || p.Screen.OptionsPanel is null)
            {
                return null; // no options model: the shell has no root (logged by the shell)
            }

            var effects = new OptionEffectsController(p.Context, p.Screen, options);
            if (p.WorldKeys is { } keys)
            {
                keys.OptionToggles = effects.Toggles; // map 0x10000008 has one sink, the world keys, and its actions go to the resolver
            }

            return effects;
        });
    }
}
