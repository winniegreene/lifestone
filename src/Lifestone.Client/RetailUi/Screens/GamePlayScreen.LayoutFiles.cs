using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Screens;

// The layout files the chat names (/saveui, /loadui, /saveautoui, /loadautoui; docs/retail-ui.md section 21.2): gmGamePlayUI's RecvNotice_SaveUI and RecvNotice_LoadUI over the same keeper and store
// as the layout kept between logins.
public sealed partial class GamePlayScreen : IUiLayoutCommands
{
    /// <summary>The file of an empty name (<c>CreateScreenLayoutPath</c>'s <c>UI-Default.txt</c>).</summary>
    public const string DefaultLayoutFile = "UI-Default.txt";

    /// <summary>How many layout files the chat's commands wrote or read on this screen.</summary>
    public int CommandLayoutFiles { get; private set; }

    /// <summary>
    /// <c>gmGamePlayUI::CreateScreenLayoutPath</c> (11.6096 0x004EB320): <see cref="ChatCommands.AutoLayoutName"/> is the character's file at the game window's size (the one kept between logins), an
    /// empty name <see cref="DefaultLayoutFile"/>, any other name NAME.txt; all in the layout store's folder, beside the preferences.
    /// </summary>
    public string LayoutFileOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name == ChatCommands.AutoLayoutName ? LayoutNameAt(_context.Manager.DisplaySize) : name.Length == 0 ? DefaultLayoutFile : name + ".txt";
    }

    /// <summary><c>gmGamePlayUI::RecvNotice_SaveUI</c> (11.6096 0x004EC290), then <c>SaveScreenLayout</c> (0x004EB9E0): every window's place to the file; nothing is printed.</summary>
    public void SaveLayoutFile(string name)
    {
        if (!LayoutReady(name, "saved"))
        {
            return;
        }

        var file = LayoutFileOf(name);
        if (Layout!.Save(file, Root!, ChatMasks()))
        {
            CommandLayoutFiles++;
        }
    }

    /// <summary>
    /// <c>gmGamePlayUI::RecvNotice_LoadUI</c> (11.6096 0x004EC2C0), then <c>LoadScreenLayout</c> (0x004EB580): the file's places to the windows; a missing file changes nothing and nothing is printed.
    /// </summary>
    public void LoadLayoutFile(string name)
    {
        if (!LayoutReady(name, "loaded"))
        {
            return;
        }

        var file = LayoutFileOf(name);
        if (Layout!.Load(file, Root!, ChatMasks()).Found)
        {
            CommandLayoutFiles++;
        }
    }

    // The keeper exists once the world entry read the character's layout (TryLoadLayout); a host with no store has none, and the command is logged once and does nothing.
    private bool LayoutReady(string name, string what)
    {
        if (Layout is not null && Root is not null && LayoutLoaded && !_disposed)
        {
            return true;
        }

        _context.Manager.LogOnce(
            "gameplay:layout-command",
            LogSeverity.Warning,
            $"the window layout '{name}' was not {what}: the shell has no layout store or has not read the character's layout yet (TODO(g6-layout-store))");
        return false;
    }
}
