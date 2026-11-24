using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Screens;

/// <summary>
/// The intro (retail's <c>gmIntroUI</c>, which plays the opening movies and then starts character management): skipped in M2 (D38).
/// The screen makes no element; its first frame says so and starts character management.
/// </summary>
public sealed class IntroSkippedScreen(UiLoginContext context) : IUiScreen
{
    private bool _started;

    /// <inheritdoc/>
    public void DisplayError(in UiStringRef text)
    {
    }

    /// <inheritdoc/>
    public void Update()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        context.Manager.Services.Log.Info(UiElementManager.Category, "intro movies are skipped in M2 (D38): going to character management");
        context.Flow.QueueUIMode(UiModes.CharacterManagement);
    }

    /// <inheritdoc/>
    public void Show(bool visible)
    {
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}

/// <summary>
/// The epilogue (retail's <c>gmEpilogueUI</c>, layout enum 0x10000037 root 0x10000399, which ends the game on the field's message 0x10000002 or global message 1): every way out of the game queues it.
/// A live session is ended first (<c>CPlayerSystem::LogOffCharacter</c> in the constructor; here <see cref="IActionApi.Quit"/>), then the application closes (<c>Device::Done</c>) at once. The
/// end-of-retail dats give the field no movie (docs/retail-ui.md section 18, "Movies").
/// </summary>
public sealed class EpilogueScreen : IUiScreen
{
    private readonly UiLoginContext _context;
    private bool _exited;

    /// <summary>The epilogue over <paramref name="context"/>: ends a live session now.</summary>
    public EpilogueScreen(UiLoginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        if (!context.Session.State.IsOffline)
        {
            context.Session.Actions.Quit(ActionSource.Ui);
        }
    }

    /// <summary>True once the application was asked to close.</summary>
    public bool Exited => _exited;

    /// <inheritdoc/>
    public void DisplayError(in UiStringRef text)
    {
    }

    /// <inheritdoc/>
    public void Update()
    {
        if (_exited)
        {
            return;
        }

        _exited = true;
        _context.Manager.Services.Log.Info(UiElementManager.Category, "epilogue: the application closes");
        _context.Host.Exit();
    }

    /// <inheritdoc/>
    public void Show(bool visible)
    {
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
