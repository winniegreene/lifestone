using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Dialogs;

// Re-expressed from KeyStone::OpenHelp (11.6096 0x00557C50) and KeyStone::Init (11.6096 0x00557930).
/// <summary>
/// Retail's Help (input action 0x7B) as Lifestone answers it (docs/retail-ui.md section 19): retail runs the help plug-in of the Keystone browser, which <c>KeyStone::Init</c> loads from
/// <c>keystone.dll</c> and <c>plugins\ACHelpPlugin.dll</c> beside the client; without them <c>OpenHelp</c> does nothing. The help pages are not in the dats and Lifestone loads no third-party
/// plug-in, so a placeholder message says so. One help window: a second request while it is open does nothing (retail re-opens its one window).
/// </summary>
/// <remarks>
/// Character creation's Help button and key reach it (<c>gmCharGenMainUI::ListenToGlobalMessage</c> 0x004E9C90, action 123), and so does the options Gameplay tab's In-Game Help Files 0x10000205
/// (<see cref="Options.GameplayOptionsButtons"/>). In the world F1 opens Lifestone's About panel instead (the world keys' <c>OpenHelp</c>, M2 D41), where retail's
/// <c>ClientUISystem::OnAction</c> (0x00565930 case 0x7B) calls the same <c>KeyStone::OpenHelp</c>.
/// </remarks>
public sealed class RetailHelp
{
    /// <summary>Lifestone's placeholder words (retail shows its Keystone help browser).</summary>
    public const string Text = "Help: the retail client's help is a separate browser plug-in (Keystone), which is not part of the game's data. Lifestone has no help pages to show. (Lifestone placeholder)";

    private readonly UiElementManager _manager;
    private uint _context;

    /// <summary>The help of <paramref name="manager"/>'s screen.</summary>
    public RetailHelp(UiElementManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);
        _manager = manager;
    }

    /// <summary>True while the help message is open.</summary>
    public bool IsOpen => _context != 0 && _manager.Dialogs.Find(_context) is not null;

    /// <summary>How many times the help was asked for.</summary>
    public int Requests { get; private set; }

    /// <summary>Opens the help message, or does nothing while it is open; returns its dialog context.</summary>
    public uint Open()
    {
        Requests++;
        if (IsOpen)
        {
            return _context;
        }

        _manager.LogOnce(
            "help:keystone",
            LogSeverity.Warning,
            "placeholder: Help (action 0x7B, KeyStone::OpenHelp 0x00557C50) is retail's Keystone help browser (keystone.dll and plugins\\ACHelpPlugin.dll beside the client), which is not game data and which Lifestone does not load (third-party code); a message says so");
        var data = UiDialogData.Of(UiDialogType.Message, UiStringRef.FromLiteral(Text)).WithFlag(UiPropertyIds.DialogModal, true);
        _context = _manager.Dialogs.MakeCallbackDialog(data, _ => _context = 0);
        return _context;
    }

    /// <summary>Closes the help message when it is open.</summary>
    public void Close()
    {
        if (_context != 0)
        {
            _manager.Dialogs.CloseDialog(_context);
            _context = 0;
        }
    }
}
