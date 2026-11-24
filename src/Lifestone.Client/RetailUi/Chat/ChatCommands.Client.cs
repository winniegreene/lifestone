using System.Globalization;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Chat;

// The client commands of retail's table that touch the client alone (docs/retail-ui.md section 21.2): the sky, the frame-rate display, the render preferences, the layout files, the chat copy and the
// command files.
public sealed partial class ChatCommands
{
    /// <summary>The longest layout file name <c>/saveui</c> and <c>/loadui</c> take: retail's line says 16 characters (<c>DoSaveUI</c> 0x00570DC0, <c>DoLoadUI</c> 0x00570F20).</summary>
    public const int MaxLayoutName = 16;

    /// <summary>The special layout name of <c>/saveautoui</c> and <c>/loadautoui</c>: the character's file at the window's size (<c>gmGamePlayUI::CreateScreenLayoutPath</c>, 11.6096 0x004EB320).</summary>
    public const string AutoLayoutName = "#auto";

    /// <summary>The landscape radius <c>/render radius</c> takes (<c>GraphicsOptions::HandleRenderOption</c>, 11.6096 0x00455D50).</summary>
    public const int MinRenderRadius = 5;

    /// <summary>The largest landscape radius <c>/render radius</c> takes.</summary>
    public const int MaxRenderRadius = 25;

    /// <summary>The narrowest field of view <c>/render fov</c> takes, in degrees.</summary>
    public const int MinRenderFov = 10;

    /// <summary>The widest field of view <c>/render fov</c> takes, in degrees.</summary>
    public const int MaxRenderFov = 160;

    /// <summary>Retail's usage text of <c>/render</c> (<c>GraphicsOptions::HandleRenderOption</c>'s usage string, printed in type 0).</summary>
    public const string RenderUsage = "Usage:\n@render <option> <value>\n  radius #        : set landscape radius (between 5 and 25)\n  fov #           : set field of view (between 10 and 160)";

    // Retail's flag of /framerate is a process global (fShowFramerate) while its display is made again at each world entry (gmSmartBoxUI), so after a new entry the first /framerate only clears
    // the flag. Kept for --retail-chat-commands (G9); by default the display's own state is the flag.
    private static bool s_retailShowFramerate;

    /// <summary>The character's options <c>/day</c> sets (the shell's <see cref="GameOptions"/>), or null.</summary>
    public GameOptions? Options { get; set; }

    /// <summary>The window layout files <c>/saveui</c>, <c>/loadui</c>, <c>/saveautoui</c> and <c>/loadautoui</c> post to (the shell's game screen), or null.</summary>
    public IUiLayoutCommands? Layouts { get; set; }

    /// <summary>The SmartBox's frame-rate display <c>/framerate</c> toggles, or null.</summary>
    public IFramerateDisplayCommands? Framerate { get; set; }

    /// <summary>The client preferences <c>/render</c> sets, or null.</summary>
    public Func<UserPreferences?>? Preferences { get; set; }

    /// <summary>The lines the retail client keeps in its exe (<c>/endurance</c>'s text), or null.</summary>
    public Func<RetailExeText>? ExeText { get; set; }

    /// <summary>The chat copy and the command files of <c>/log</c> and <c>/loadfile</c> (the chat's own), or null.</summary>
    public IChatFileCommands? Files { get; set; }

    // DoDay (11.4186 0x005706F0; not in the 11.6096 map): LScape::SetDay flips always-daylight and PlayerModule::SetPersistentAtDay stores it in the PersistentAtDay option, whose change sets the
    // sky again (CPlayerModule::OnChanged); the line says which. The option is the one owner here: the sky follows it (WorldOptionEffects). Arguments are not read.
    private ChatCommandResult Day()
    {
        if (Options is not { } options)
        {
            return Hook("s05-chat-options", "the character's options");
        }

        var on = !options.Get(PlayerOptionTable.PersistentAtDay);
        if (!options.TrySet(PlayerOptionTable.PersistentAtDay, on))
        {
            return Lines(ChatTextTypes.System, "Lifestone: the daylight option could not be set now (the character's options are not known yet); nothing changed.");
        }

        return Lines(ChatTextTypes.SpewBox, on ? "Let there be light!" : "Normality has been restored.", clientHandled: true);
    }

    // DoEndurance (11.6096 0x0057D3C0): retail's paragraph about the endurance attribute in type 0, whatever the arguments. Its text is the exe's (RetailExeText.EnduranceHelpText), read at run time.
    // The paragraph ends with a line break, which AddTextToScroll (0x005649F0) trims off both ends before the copy and the display; the chat window adds its own break.
    private ChatCommandResult Endurance()
    {
        var exe = ExeText?.Invoke();
        if (exe?.Line(RetailExeText.EnduranceHelpText) is { } text)
        {
            return Lines(0, text.Trim('\n'), clientHandled: true);
        }

        var why = exe?.Problem ?? "no acclient.exe beside the dats";
        return new ChatCommandResult
        {
            Lines = [new ChatCommandLine(ChatTextTypes.System, "Lifestone: /endurance prints retail's text from acclient.exe, which could not be read (" + why + "); nothing to show.")],
            TodoKey = "chat:endurance-exe",
            TodoMessage = "TODO(s05-endurance-exe): /endurance's text is read from the user's acclient.exe (11.6096 0x007DF318, pushed by DoEndurance 0x0057D3C0) and the read failed: " + why,
        };
    }

    // DoFrameRate (11.6096 0x005715A0): any argument is retail's line in type 0x1A; else the flag flips and CM_UI::SendNotice_SetFramerateDisplay (0x0047A450) shows or hides the display. Prints nothing.
    private ChatCommandResult FrameRate(string[] args)
    {
        if (args.Length > 0)
        {
            return Lines(ChatTextTypes.SpewBox, "Unexpected arguments to @framerate");
        }

        if (Framerate is not { } display)
        {
            return Hook("s05-framerate-display", "the SmartBox's frame-rate display");
        }

        bool show;
        if (RetailQuirks)
        {
            s_retailShowFramerate = !s_retailShowFramerate;
            show = s_retailShowFramerate;
        }
        else
        {
            show = !display.Shown;
        }

        display.SetFramerateDisplay(show);
        return new ChatCommandResult { ClientHandled = true };
    }

    /// <summary>
    /// <c>/render</c> (<c>DoRenderOption</c> 11.6096 0x0057EE30 over <c>GraphicsOptions::HandleRenderOption</c> 0x00455D50): <c>radius N</c> sets the landscape draw distance preference
    /// (<c>Render.LandscapeDrawDistance</c>, 5 to 25) and <c>fov N</c> the field of view (<c>Render.FieldOfView</c>, 10 to 160), through <c>UIPreferences::ModifyPreference</c>; the number is C's
    /// <c>atoi</c>, so a word that is not one reads as 0 and is refused. The status line is type 0x1A, the usage text type 0. No option word, <c>usage</c>, or a word the function does not know: the
    /// usage text for the first two, nothing for the last, and the command is false only for the first two (then the 0x26 line follows under G3).
    /// </summary>
    /// <remarks>
    /// Retail hands the function the words after the command but the function reads them from index 1, as if index 0 were the command's name: <c>@render radius 10</c> reads "10" as the option and
    /// changes nothing, and only <c>@render x radius 10</c> sets the radius. Lifestone reads the option from the first word; <c>--retail-chat-commands</c> restores the shift (G10).
    /// </remarks>
    private ChatCommandResult Render(string[] args)
    {
        var words = RetailQuirks ? args : ["render", .. args];
        if (words.Length < 2 || words[1].Equals("usage", StringComparison.OrdinalIgnoreCase))
        {
            return new ChatCommandResult { Lines = [new ChatCommandLine(0, RenderUsage)], Failed = true };
        }

        var option = words[1].ToLowerInvariant();
        if (option is not ("radius" or "fov"))
        {
            return new ChatCommandResult { ClientHandled = true };
        }

        var radius = option == "radius";
        if (words.Length < 3)
        {
            return Lines(ChatTextTypes.SpewBox, radius ? "Must specify a radius" : "Must specify a field of view");
        }

        var value = Atoi(words[2]);
        var (min, max) = radius ? (MinRenderRadius, MaxRenderRadius) : (MinRenderFov, MaxRenderFov);
        if (value < min || value > max)
        {
            return Lines(ChatTextTypes.SpewBox, radius ? "Radius must be between 5 and 25" : "Field of view must be between 10 and 160");
        }

        if (Preferences?.Invoke() is not { } prefs)
        {
            return Hook("s05-render-preferences", "the client preferences");
        }

        // Render.LandscapeDrawDistance holds the radius itself (its choice values are radii); Render.FieldOfView is degrees.
        var name = radius ? "Render.LandscapeDrawDistance" : "Render.FieldOfView";
        prefs.Set(name, radius ? (object)(uint)value : (float)value, userRequested: true);
        return Lines(ChatTextTypes.SpewBox, radius ? "Landscape radius set" : "Field of view set", clientHandled: true);
    }

    // C's atoi: leading spaces, a sign, then decimal digits until the first other character; nothing read is 0. A value past the int range is clamped here (the C library's is undefined).
    private static int Atoi(string word)
    {
        var i = 0;
        while (i < word.Length && char.IsWhiteSpace(word[i]))
        {
            i++;
        }

        var negative = false;
        if (i < word.Length && word[i] is '+' or '-')
        {
            negative = word[i] == '-';
            i++;
        }

        long value = 0;
        while (i < word.Length && word[i] is >= '0' and <= '9' && value <= int.MaxValue)
        {
            value = (value * 10) + (word[i] - '0');
            i++;
        }

        return (int)Math.Clamp(negative ? -value : value, int.MinValue, int.MaxValue);
    }

    // DoSaveUI (11.6096 0x00570DC0) and DoLoadUI (0x00570F20): more than one word is the usage line; no word is the default file, one word that file. Retail refuses a name whose length with its
    // terminator passes 16, so a 16-character name is refused although the line allows it (G11, restored by --retail-chat-commands). A name with a folder, a drive or ".." is Lifestone's refusal.
    // Then CM_UI::SendNotice_SaveUI or LoadUI (0x0047A300, 0x0047A110) to gmGamePlayUI, which prints nothing.
    private ChatCommandResult LayoutFile(string[] args, bool save)
    {
        if (args.Length > 1)
        {
            return Lines(ChatTextTypes.SpewBox, save ? "Please use @help saveui for proper usage." : "Please use @help loadui for proper usage.");
        }

        var name = args.Length == 0 ? string.Empty : args[0];
        if (name.Length > (RetailQuirks ? MaxLayoutName - 1 : MaxLayoutName))
        {
            return Lines(ChatTextTypes.SpewBox, "The file name must be 16 characters or less.");
        }

        if (name.Length > 0 && name != AutoLayoutName && !ChatFiles.IsBareName(name))
        {
            return Lines(ChatTextTypes.System, "Lifestone: a layout is kept in Lifestone's user data under a plain file name; '" + name + "' holds a folder, a drive or \"..\", so nothing was " + (save ? "saved." : "loaded."));
        }

        return ToLayouts(name, save);
    }

    // DoSaveAutoUI (11.6096 0x00571080) and DoLoadAutoUI (0x00571100): any word is the usage line; else the "#auto" file (the character's at this window size).
    private ChatCommandResult AutoLayoutFile(string[] args, bool save)
    {
        if (args.Length > 0)
        {
            return Lines(ChatTextTypes.SpewBox, save ? "Please use @help saveautoui for proper usage." : "Please use @help loadautoui for proper usage.");
        }

        return ToLayouts(AutoLayoutName, save);
    }

    private ChatCommandResult ToLayouts(string name, bool save)
    {
        if (Layouts is not { } layouts)
        {
            return Hook("s05-layout-files", "the game screen's window layout");
        }

        if (save)
        {
            layouts.SaveLayoutFile(name);
        }
        else
        {
            layouts.LoadLayoutFile(name);
        }

        return new ChatCommandResult { ClientHandled = true };
    }

    /// <summary>
    /// <c>/log</c> (<c>DoSetOutput</c>, 11.6096 0x0057F200): the words joined are the file; a name with no extension gets <c>.txt</c> (<c>PSUtils::get_extension</c> 0x0040CE00); the copy moves to it
    /// (<c>StartCopyOutputToFile</c> 0x0057D670, which closes the open copy first with its own line) and the line says so, or that it failed (type 0). No words close the open copy
    /// (<c>CloseLogFile</c> 0x0057BA90, its own line) and then say the chat goes to the screen only, and with none open ask for a file. Every line in type 0.
    /// </summary>
    private ChatCommandResult Log(string[] args)
    {
        if (Files is not { } files)
        {
            return Hook("s05-chat-files", "the chat's files");
        }

        var name = Join(args);
        if (name.Length == 0)
        {
            return Lines(0, files.CloseCopy() ? "Chat output now directed only to the screen." : "Please specify a file to append chat messages to.", clientHandled: true);
        }

        if (!HasExtension(name))
        {
            name += ".txt";
        }

        if (!ChatFiles.IsBareName(name))
        {
            return BareNameRefusal(name, "/log");
        }

        var opened = files.StartCopy(name);
        return Lines(0, opened ? "Copying chat to " + name + ".  Run command again with no arguments to turn off logging." : "Failed to redirect to file " + name + "!", clientHandled: true);
    }

    /// <summary>
    /// <c>/loadfile</c> (<c>DoLoadFile</c>, 11.6096 0x005826F0): the words joined are the file; none is "You must provide a file name." and a file that cannot be opened "Cannot open file NAME", both type
    /// 0x1A. The chat runs the file (<c>LoadFile</c> 0x00582590: each line shown in type 0, then taken as typed; <see cref="LoadFileLine"/>).
    /// </summary>
    private ChatCommandResult LoadFile(string[] args, uint windowId)
    {
        var name = Join(args);
        if (name.Length == 0)
        {
            return Lines(ChatTextTypes.SpewBox, "You must provide a file name.");
        }

        if (Files is not { } files)
        {
            return Hook("s05-chat-files", "the chat's files");
        }

        if (!ChatFiles.IsBareName(name))
        {
            return BareNameRefusal(name, "/loadfile");
        }

        return files.LoadFile(name, windowId) switch
        {
            ChatFileLoad.Loaded => new ChatCommandResult { ClientHandled = true },
            ChatFileLoad.TooDeep => Lines(ChatTextTypes.System, "Lifestone: /loadfile runs files at most " + MaxLoadFileDepth + " deep (retail has no limit and a file that loads itself never ends); " + name + " was not run."),
            ChatFileLoad.TooLarge => Lines(ChatTextTypes.System, "Lifestone: /loadfile reads files of at most " + ChatFiles.MaxReadBytes + " bytes; " + name + " was not run."),
            _ => Lines(ChatTextTypes.SpewBox, "Cannot open file " + name),
        };
    }

    /// <summary>How deep <c>/loadfile</c> runs files that load files (Lifestone's guard: retail recurses until its stack ends).</summary>
    public const int MaxLoadFileDepth = 8;

    /// <summary>The longest piece of a line <c>LoadFile</c> reads at once (<c>fgets</c> into a 1,024-byte buffer: 1,023 characters and the terminator).</summary>
    public const int LoadFileReadChars = 1023;

    /// <summary>
    /// The pieces <c>LoadFile</c> reads from <paramref name="text"/>, each after <c>MakeLoadFileVariableSubstitutions</c> (11.6096 0x00581450): <c>fgets</c> stops after a line's end or 1,023 characters
    /// (a longer line is read in pieces, each its own line), the line end is removed and every <c>%DATE%</c> becomes the local date as <c>strftime("%Y-%m-%d-%a")</c> writes it.
    /// </summary>
    public static IEnumerable<string> LoadFileLines(string text, DateTime localNow)
    {
        ArgumentNullException.ThrowIfNull(text);
        var date = localNow.ToString("yyyy-MM-dd-", CultureInfo.InvariantCulture) + CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedDayName(localNow.DayOfWeek);
        var normalised = text.Replace("\r\n", "\n", StringComparison.Ordinal); // the file is opened as text ("rt"): a CR LF reads as LF
        var start = 0;
        while (start < normalised.Length)
        {
            var end = normalised.IndexOf('\n', start);
            var take = end < 0 ? normalised.Length - start : end - start + 1;
            take = Math.Min(take, LoadFileReadChars);
            var piece = normalised.Substring(start, take);
            start += take;
            yield return LoadFileLine(piece, date);
        }
    }

    private static string LoadFileLine(string piece, string date) => piece.Replace("\n", string.Empty, StringComparison.Ordinal).Replace("%DATE%", date, StringComparison.Ordinal);

    // PSUtils::get_extension: the text after the last dot of the name; none (or an empty one) and DoSetOutput adds ".txt".
    private static bool HasExtension(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot >= 0 && dot < name.Length - 1;
    }

    private static ChatCommandResult BareNameRefusal(string name, string command) =>
        Lines(ChatTextTypes.System, "Lifestone: " + command + " keeps its files in the " + ChatFiles.Folder + " folder of Lifestone's user data and takes a plain file name; '" + name + "' holds a folder, a drive or \"..\", so nothing was done.");
}

/// <summary>The window layout files (<c>CM_UI::SendNotice_SaveUI</c> 0x0047A300 and <c>SendNotice_LoadUI</c> 0x0047A110, received by <c>gmGamePlayUI::RecvNotice_SaveUI</c> 0x004EC290 and <c>RecvNotice_LoadUI</c> 0x004EC2C0).</summary>
public interface IUiLayoutCommands
{
    /// <summary><c>gmGamePlayUI::SaveScreenLayout</c> (0x004EB9E0) under <paramref name="name"/>: "" the default file, <see cref="ChatCommands.AutoLayoutName"/> the character's at this size, else the name.</summary>
    void SaveLayoutFile(string name);

    /// <summary><c>gmGamePlayUI::LoadScreenLayout</c> (0x004EB580) from <paramref name="name"/>, named as <see cref="SaveLayoutFile"/> names it; a missing file changes nothing.</summary>
    void LoadLayoutFile(string name);
}

/// <summary>The SmartBox's frame-rate display (<c>gmSmartBoxUI::RecvNotice_SetFramerateDisplay</c>, 11.6096 0x004D7240).</summary>
public interface IFramerateDisplayCommands
{
    /// <summary>True while the display is shown.</summary>
    bool Shown { get; }

    /// <summary>Shows or hides the display.</summary>
    void SetFramerateDisplay(bool show);
}

/// <summary>What <see cref="IChatFileCommands.LoadFile"/> did.</summary>
public enum ChatFileLoad
{
    /// <summary>The file was read and its lines run.</summary>
    Loaded,

    /// <summary>The file is missing or could not be read (retail's "Cannot open file").</summary>
    NotOpened,

    /// <summary>The file was not run: it would pass <see cref="ChatCommands.MaxLoadFileDepth"/> (Lifestone's guard).</summary>
    TooDeep,

    /// <summary>The file was not run: it is larger than <see cref="ChatFiles.MaxReadBytes"/> (Lifestone's guard).</summary>
    TooLarge,
}

/// <summary>The chat's copy to a file and its command files (<c>/log</c> and <c>/loadfile</c>); the chat implements it over the process's <see cref="ChatFiles"/>.</summary>
public interface IChatFileCommands
{
    /// <summary><c>StartCopyOutputToFile</c>: closes the open copy (with its line), then copies the chat to <paramref name="name"/>; false when the file cannot be opened.</summary>
    bool StartCopy(string name);

    /// <summary><c>CloseLogFile</c>: the open copy's "Chat log NAME closed." line, then the close; false when no copy was open.</summary>
    bool CloseCopy();

    /// <summary><c>LoadFile</c>: shows and runs each line of <paramref name="name"/> as typed in the chat window <paramref name="windowId"/>.</summary>
    ChatFileLoad LoadFile(string name, uint windowId);
}
