using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>The steer desk's view of the in-game paper doll and examination window (<see cref="ISteerDollUi"/>), over whichever gameplay screen shows now; null for each while there is none.</summary>
/// <param name="screen">The gameplay screen now, or null when another screen shows.</param>
public sealed class SteerDollWindows(Func<GamePlayScreen?> screen) : ISteerDollUi
{
    private readonly Func<GamePlayScreen?> _screen = screen ?? throw new ArgumentNullException(nameof(screen));

    /// <inheritdoc/>
    public SteerDollLayout? Doll() => _screen()?.PanelControllers?.ControllersOf(GamePaperDoll.Panel).OfType<GamePaperDoll>().FirstOrDefault()?.Layout();

    /// <inheritdoc/>
    public SteerExamineWindow? ExamineWindow() => _screen()?.PanelHost?.Examine?.WindowLayout();

    /// <inheritdoc/>
    public IReadOnlyList<SteerExamineLine>? ItemLines(uint guid, Appraisal appraisal) => _screen()?.PanelHost?.Examine?.SheetLines(guid, appraisal);
}
