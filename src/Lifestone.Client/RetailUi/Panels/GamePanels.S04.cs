using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S04 (input-keys): the world keys retail has and we lacked (docs/retail-ui.md section 10.1). This file is the slice's seam. The keys are no window: GameWorldKeys registers the
// input maps 0x10000007, 0x10000008 and 0x10000009 and disposes itself when the shell's mode ends.
public sealed partial class GamePanels
{
    /// <summary>The world keys (<see cref="GameWorldKeys"/>), or null before the staged wiring has run.</summary>
    public GameWorldKeys? WorldKeys { get; private set; }

    private static partial void RegisterS04Classes(UiClassRegistry registry)
    {
    }

    private partial void QueueS04()
    {
        Queue(static p =>
        {
            p.WorldKeys = GameWorldKeys.Create(p);
            return null;
        });
    }
}
