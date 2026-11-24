using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Options.Keyboard;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S03 (keyboard-config): The keyboard configuration window (gmKeyboardUI 0x1000000E, UIOption_ActionKeyMap 0x10000034) and the options page's Gameplay tab buttons (cache/ui/retail-gap-review-2026-11-22.md). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
// docs/retail-ui.md section 21.8.2. The window and its rows are element classes (their lifetime is the shell's elements'); the Gameplay buttons are wired in one staged unit.
public sealed partial class GamePanels
{
    /// <summary>The keyboard configuration window's page (element 0x10000020 of the window 0x100004A8), or null before the staged wiring or when the layout lacks it.</summary>
    public UiKeyboardPage? Keyboard { get; private set; }

    /// <summary>The Gameplay tab's buttons slice S03 owns, or null before the staged wiring or when the options page lacks the tab.</summary>
    public GameplayOptionsButtons? GameplayButtons { get; private set; }

    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS03Classes(UiClassRegistry registry)
    {
        registry.Register(0x1000000E, static (in UiElementInit init) => new UiKeyboardPage(init)); // gmKeyboardUI
        registry.Register(0x10000034, static (in UiElementInit init) => new UiOptionActionKeyMap(init)); // UIOption_ActionKeyMap
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS03()
    {
        Queue(static p =>
        {
            p.WireS03();
            return null;
        });
    }

    private void WireS03()
    {
        var log = Context.Manager.Services.Log;
        Keyboard = Screen.Root?.GetChildRecursive(UiKeyboardPage.WindowId)?.GetChildRecursive(UiKeyboardPage.PageId) as UiKeyboardPage;
        if (Keyboard is null)
        {
            log.Error("retailui", "the gameplay layout has no keyboard configuration window 0x100004A8 with a gmKeyboardUI page 0x10000020; Configure Keyboard shows nothing (TODO(s03-keyboard-window))");
        }

        if (Host.ElementFor(GameOptionsPanel.PanelId)?.GetChildRecursive(GameplayOptionsButtons.GameplayPageId) is { } gameplay)
        {
            GameplayButtons = new GameplayOptionsButtons(Context, gameplay, OpenSupportPage);
            Keyboard?.DisposeWithShell(GameplayButtons); // the shell's root deletion reaches the window; without it the buttons let go of the router at its next action
        }
        else
        {
            log.Error("retailui", "the options page has no Gameplay tab 0x10000212; its mouse-turning, help and support buttons do nothing (TODO(s03-gameplay-tab))");
        }
    }

    // A support button opens its page through the host's toggle, as the toolbar does (the page's controller shows it); a page already shown stays open. True when the toggle was answered.
    private bool OpenSupportPage(uint panelId) => (Host.CurrentPanel == panelId && Host.IsOpen) || Host.Toggle(panelId);
}
