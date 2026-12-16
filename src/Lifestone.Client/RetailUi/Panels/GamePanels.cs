using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The one place the panel slices of M3 2.2 plug in (docs/milestones/m3-plan.md section 4.6, slice s0): controllers (<see cref="IGamePanel"/>) are registered per panel page, and for each page with at least one
/// controller <see cref="GamePanels"/> sets the host's page handler (the page becomes <see cref="PanelPageKind.Built"/>: opening it shows the page with <see cref="GamePanelHost.SetPanelVisibility"/>) and calls the
/// controllers' <see cref="IGamePanel.OnShown"/> and <see cref="IGamePanel.OnHidden"/> as the page shows and hides. A page with no controller answers the NotInM3 message.
/// </summary>
/// <remarks>
/// <para><b>The seam.</b> Each slice owns two partial-class files and nothing else of this class: <c>GamePanels.A1.cs</c> ... <c>GamePanels.C2.cs</c> (the slice's row in section 4.6 names its file). In its file a
/// slice fills <c>Register&lt;Slice&gt;Classes</c> (the UI element classes its page needs, called from <see cref="GamePlayScreen.RegisterClasses"/>) and <c>Queue&lt;Slice&gt;</c> (calls <see cref="Queue"/> once per
/// controller). Nothing in this file changes for a slice.</para>
/// <para><b>The staged wiring.</b> <see cref="Build"/> is an <c>IEnumerator&lt;bool&gt;</c> run from <c>GamePlayScreen.Wire</c> after the shell's other controllers (so the toolbar, the indicators and character information
/// exist; the panel host does too): each queued controller is built in a unit of its own, then the enumerator yields true, so no unit is over 8 ms (a controller builds its
/// first lines when its page first opens, and fills a long list over frames then). A controller that must be whole at login, as the Config tab is, builds over several units (<see cref="QueueSteps"/>).</para>
/// <para><b>Per frame.</b> <see cref="Step"/> loops the controllers of the shown pages (a plain list, no allocation) and calls their <see cref="IGamePanel.Step"/>.</para>
/// </remarks>
public sealed partial class GamePanels : IDisposable
{
    private readonly List<Func<GamePanels, IEnumerable<IGamePanel?>>> _queue = [];
    private readonly Dictionary<uint, List<IGamePanel>> _byPage = [];
    private readonly List<IGamePanel> _shown = new(8);
    private bool _disposed;

    /// <summary>The panels of the shell <paramref name="screen"/>; <paramref name="host"/> is its panel host.</summary>
    public GamePanels(UiLoginContext context, GamePanelHost host, GamePlayScreen screen)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(screen);
        Context = context;
        Host = host;
        Screen = screen;
        host.PageVisibilityChanged += OnPageVisibilityChanged;
    }

    /// <summary>The login context: the manager, the session (<c>Session.State</c>, <c>Session.Actions</c>) and the dialogs.</summary>
    public UiLoginContext Context { get; }

    /// <summary>The panel host: <see cref="GamePanelHost.ElementFor"/> finds a page's element.</summary>
    public GamePanelHost Host { get; }

    /// <summary>The shell that is being wired: its toolbar, indicators and character information exist when a controller is built.</summary>
    public GamePlayScreen Screen { get; }

    /// <summary>The panel ids that have at least one controller.</summary>
    public IReadOnlyCollection<uint> RegisteredPages => _byPage.Keys;

    /// <summary>The controllers of the page <paramref name="panelId"/> (empty when it has none).</summary>
    public IReadOnlyList<IGamePanel> ControllersOf(uint panelId) => _byPage.TryGetValue(panelId, out var list) ? list : [];

    /// <summary>The number of controllers registered in all.</summary>
    public int ControllerCount { get; private set; }

    /// <summary>
    /// Registers the element classes the panel slices need (their <c>Register&lt;Slice&gt;Classes</c> hooks); called from <see cref="GamePlayScreen.RegisterClasses"/>, by the screen and by the shell warm-up.
    /// </summary>
    public static void RegisterClasses(UiClassRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        RegisterA1Classes(registry);
        RegisterA2Classes(registry);
        RegisterA3Classes(registry);
        RegisterB1Classes(registry);
        RegisterB2Classes(registry);
        RegisterB3Classes(registry);
        RegisterC1Classes(registry);
        RegisterC2Classes(registry);
        RegisterD1Classes(registry);
        RegisterE1Classes(registry);
        RegisterE2Classes(registry);
        RegisterF1Classes(registry);
        RegisterS01Classes(registry);
        RegisterS02Classes(registry);
        RegisterS03Classes(registry);
        RegisterS04Classes(registry);
        RegisterS05Classes(registry);
        RegisterS06Classes(registry);
        RegisterS07Classes(registry);
        RegisterS08Classes(registry);
        RegisterS09Classes(registry);
        RegisterS10Classes(registry);
        RegisterS11Classes(registry);
        RegisterS12Classes(registry);
        RegisterS13Classes(registry);
        RegisterS14Classes(registry);
        RegisterS15Classes(registry);
        RegisterS16Classes(registry);
        RegisterS17Classes(registry);
        RegisterS18Classes(registry);
        RegisterS19Classes(registry);
        RegisterS20Classes(registry);
        RegisterS21Classes(registry);
        RegisterS22Classes(registry);
        RegisterS23Classes(registry);
        RegisterS24Classes(registry);
        registry.Register(UiFloatyExamination.RetailClassId, static (in UiElementInit init) => new UiFloatyExamination(init)); // gmFloatyExaminationUI::Register (11.6096 0x004D4B30; M5 7 S4)
    }

    private static partial void RegisterA1Classes(UiClassRegistry registry);

    private static partial void RegisterA2Classes(UiClassRegistry registry);

    private static partial void RegisterA3Classes(UiClassRegistry registry);

    private static partial void RegisterB1Classes(UiClassRegistry registry);

    private static partial void RegisterB2Classes(UiClassRegistry registry);

    private static partial void RegisterB3Classes(UiClassRegistry registry);

    private static partial void RegisterC1Classes(UiClassRegistry registry);

    private static partial void RegisterC2Classes(UiClassRegistry registry);

    private static partial void RegisterD1Classes(UiClassRegistry registry);

    private static partial void RegisterE1Classes(UiClassRegistry registry);

    private static partial void RegisterE2Classes(UiClassRegistry registry);

    private static partial void RegisterF1Classes(UiClassRegistry registry);

    private partial void QueueA1();

    private partial void QueueA2();

    private partial void QueueA3();

    private partial void QueueB1();

    private partial void QueueB2();

    private partial void QueueB3();

    private partial void QueueC1();

    private partial void QueueC2();

    private partial void QueueD1();

    private partial void QueueD2();

    private partial void QueueE1();

    private partial void QueueE2();

    private partial void QueueF1();

    private static partial void RegisterS01Classes(UiClassRegistry registry);

    private partial void QueueS01();

    private static partial void RegisterS02Classes(UiClassRegistry registry);

    private partial void QueueS02();

    private static partial void RegisterS03Classes(UiClassRegistry registry);

    private partial void QueueS03();

    private static partial void RegisterS04Classes(UiClassRegistry registry);

    private partial void QueueS04();

    private static partial void RegisterS05Classes(UiClassRegistry registry);

    private partial void QueueS05();

    private static partial void RegisterS06Classes(UiClassRegistry registry);

    private partial void QueueS06();

    private static partial void RegisterS07Classes(UiClassRegistry registry);

    private partial void QueueS07();

    private static partial void RegisterS08Classes(UiClassRegistry registry);

    private partial void QueueS08();

    private static partial void RegisterS09Classes(UiClassRegistry registry);

    private partial void QueueS09();

    private static partial void RegisterS10Classes(UiClassRegistry registry);

    private partial void QueueS10();

    private static partial void RegisterS11Classes(UiClassRegistry registry);

    private partial void QueueS11();

    private static partial void RegisterS12Classes(UiClassRegistry registry);

    private partial void QueueS12();

    private static partial void RegisterS13Classes(UiClassRegistry registry);

    private partial void QueueS13();

    private static partial void RegisterS14Classes(UiClassRegistry registry);

    private partial void QueueS14();

    private static partial void RegisterS15Classes(UiClassRegistry registry);

    private partial void QueueS15();

    private static partial void RegisterS16Classes(UiClassRegistry registry);

    private partial void QueueS16();

    private static partial void RegisterS17Classes(UiClassRegistry registry);

    private partial void QueueS17();

    private static partial void RegisterS18Classes(UiClassRegistry registry);

    private partial void QueueS18();

    private static partial void RegisterS19Classes(UiClassRegistry registry);

    private partial void QueueS19();

    private static partial void RegisterS20Classes(UiClassRegistry registry);

    private partial void QueueS20();

    private static partial void RegisterS21Classes(UiClassRegistry registry);

    private partial void QueueS21();

    private static partial void RegisterS22Classes(UiClassRegistry registry);

    private partial void QueueS22();

    private static partial void RegisterS23Classes(UiClassRegistry registry);

    private partial void QueueS23();

    private static partial void RegisterS24Classes(UiClassRegistry registry);

    private partial void QueueS24();

    /// <summary>Queues one controller for the staged wiring (called from a slice's <c>Queue&lt;Slice&gt;</c>): <paramref name="build"/> runs in a unit of its own and returns the controller, or null when its page is missing from the layout (log why).</summary>
    public void Queue(Func<GamePanels, IGamePanel?> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        _queue.Add(p => build(p) is { } panel ? [panel] : []);
    }

    /// <summary>
    /// Queues one controller whose build is too long for one unit: each step of <paramref name="steps"/> runs in a unit of its own. Every step yields null until the last, which yields the controller; a
    /// build whose page is missing from the layout ends without one (log why). The controller is registered after its last step.
    /// </summary>
    public void QueueSteps(Func<GamePanels, IEnumerable<IGamePanel?>> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        _queue.Add(steps);
    }

    /// <summary>
    /// Registers <paramref name="panel"/> for the page <paramref name="panelId"/>, several controllers a page allowed. The first controller of a page makes it <see cref="PanelPageKind.Built"/> (the host's handler shows the
    /// page). <see cref="Build"/> calls this for what a queued factory returns; a controller built elsewhere may call it too.
    /// </summary>
    public void RegisterPage(uint panelId, IGamePanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (!_byPage.TryGetValue(panelId, out var list))
        {
            list = new List<IGamePanel>(2);
            _byPage[panelId] = list;
            Host.SetPageHandler(panelId, () => Host.SetPanelVisibility(panelId, true));
        }

        list.Add(panel);
        ControllerCount++;
    }

    /// <summary>Report-only: the slowest controller's build unit so far and its type (the live gate's 12 ms UI-step rule names the shell build's slow unit by it).</summary>
    public double LongestControllerMilliseconds { get; private set; }

    /// <summary>The clock the build units are timed with (Stopwatch ticks); the tests script it.</summary>
    public Func<long> Timestamp { get; set; } = System.Diagnostics.Stopwatch.GetTimestamp;

    /// <summary>The type name of the controller behind <see cref="LongestControllerMilliseconds"/>.</summary>
    public string LongestControllerName { get; private set; } = string.Empty;

    /// <summary>The staged wiring: asks every slice to queue its controllers, then builds them one per unit (yield true after each), registering what they return.</summary>
    public IEnumerator<bool> Build()
    {
        QueueA1();
        QueueA2();
        QueueA3();
        QueueB1();
        QueueB2();
        QueueB3();
        QueueC1();
        QueueC2();
        QueueD1();
        QueueD2();
        QueueE1();
        QueueE2();
        QueueF1();
        QueueS01();
        QueueS02();
        QueueS03();
        QueueS04();
        QueueS05();
        QueueS06();
        QueueS07();
        QueueS08();
        QueueS09();
        QueueS10();
        QueueS11();
        QueueS12();
        QueueS13();
        QueueS14();
        QueueS15();
        QueueS16();
        QueueS17();
        QueueS18();
        QueueS19();
        QueueS20();
        QueueS21();
        QueueS22();
        QueueS23();
        QueueS24();
        for (var i = 0; i < _queue.Count; i++)
        {
            IGamePanel? panel = null;
            IEnumerator<IGamePanel?>? steps = null;
            var step = 0;
            var longestStep = 0;
            try
            {
                while (panel is null)
                {
                    var unitStart = Timestamp();
                    steps ??= _queue[i](this).GetEnumerator();
                    var more = steps.MoveNext();
                    step++;
                    panel = more ? steps.Current : null;
                    var unitMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(unitStart, Timestamp()).TotalMilliseconds;
                    if (unitMilliseconds > LongestControllerMilliseconds)
                    {
                        LongestControllerMilliseconds = unitMilliseconds;
                        longestStep = step;
                    }

                    if (!more)
                    {
                        break;
                    }

                    if (panel is null)
                    {
                        yield return true;
                    }
                }
            }
            finally
            {
                steps?.Dispose();
            }

            if (longestStep > 0)
            {
                LongestControllerName = (panel?.GetType().Name ?? $"queued #{i + 1} (page missing)") + (step > 1 ? $" step {longestStep} of {step}" : string.Empty);
            }

            if (panel is not null)
            {
                RegisterPage(panel.PanelId, panel);
            }

            yield return true;
        }

        _queue.Clear();
    }

    /// <summary>Once per shell frame: <see cref="IGamePanel.Step"/> of the controllers of the pages that are shown. Allocation-free.</summary>
    public void Step(double now)
    {
        var shown = _shown;
        for (var i = 0; i < shown.Count; i++)
        {
            shown[i].Step(now);
        }
    }

    /// <summary>
    /// Ends the shell's panels with the screen (review 2.2-R2): unsubscribes the host's page events and disposes every controller that is <see cref="IDisposable"/>, which unsubscribes it from the session (the session and its
    /// context outlive a log off, so a controller left subscribed would hear the next login's events) and, for the paperdoll, takes its figure out of the viewport. Safe to call twice.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Host.PageVisibilityChanged -= OnPageVisibilityChanged;
        foreach (var controllers in _byPage.Values)
        {
            for (var i = 0; i < controllers.Count; i++)
            {
                (controllers[i] as IDisposable)?.Dispose();
            }
        }

        _shown.Clear();
        _queue.Clear();
        DisposeD2();
    }

    private void OnPageVisibilityChanged(uint panelId, bool visible)
    {
        if (!_byPage.TryGetValue(panelId, out var controllers))
        {
            return;
        }

        for (var i = 0; i < controllers.Count; i++)
        {
            var controller = controllers[i];
            if (visible)
            {
                _shown.Add(controller);
                controller.OnShown();
            }
            else
            {
                _shown.Remove(controller);
                controller.OnHidden();
            }
        }
    }
}
