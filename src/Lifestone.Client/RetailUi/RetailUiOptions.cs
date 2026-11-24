using Lifestone.Client.Options;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;

namespace Lifestone.Client.RetailUi;

/// <summary>How the main scene runs the retail UI (<c>--retail-ui</c>).</summary>
public enum RetailUiMode
{
    /// <summary>No retail UI is installed: the main scene is M1's explore mode, unchanged (the default).</summary>
    Off,

    /// <summary>
    /// The retail screens run on stand-ins: with no live session the screens' own logic answers the way a server would
    /// (the offline stand-in responder of <c>StandInSessions</c>), so every screen can be clicked through. The data check, character
    /// management and the disconnected screen are the real screens (docs/retail-ui.md §18); character creation and the game screen are still
    /// stand-ins (the layouts' art with no behaviour, labelled as a placeholder on screen) until G3 and G4.
    /// </summary>
    StandIn,

    /// <summary>Play mode (<c>--play</c>): the screens run on the live session. Set by the application, never parsed from the command line.</summary>
    Live,
}

/// <summary>Where the in-game shell keeps its window layout files (<c>--layout-store</c>, M5 6 fix, 6-R2).</summary>
public enum LayoutStoreKind
{
    /// <summary>The host chooses: memory for the check suites and the review frames (no file of an earlier run is read), disk for live play and <c>--login-check=keep</c>.</summary>
    Auto,

    /// <summary>The Godot user data (<c>user://UI-...txt</c>), as retail keeps its files beside the client's preferences.</summary>
    Disk,

    /// <summary>A fresh store in memory, shared by the session's logins and gone with the process.</summary>
    Memory,
}

/// <summary>
/// The Retail UI option group's values (registered with their help in <c>OptionCatalog.RetailUi</c>), as the game's retail UI
/// layer parses them (<see cref="Parse(IEnumerable{string})"/>; docs/retail-ui.md §15).
/// </summary>
/// <remarks>
/// <list type="table">
/// <item><term>--retail-ui=off|standin</term><description>Install the retail UI in the main scene (default off: M1's explore mode, unchanged).
/// <c>--retail-ui-start</c>, <c>--retail-ui-frames</c> and <c>--retail-ui-only</c> imply <c>standin</c>; giving them with <c>--retail-ui=off</c> is an error.</description></item>
/// <item><term>--ui-scale=N</term><description>The integer UI scale (default: the largest that leaves at least 800x600 UI pixels,
/// <see cref="UiScalePolicy"/>); <c>--ui-scale=1</c> restores retail's pixel-for-pixel UI.</description></item>
/// <item><term>--retail-ui-start=SCREEN</term><description>The first screen (see <see cref="StartNames"/>; default: the data check, as
/// <c>gmUIFlow</c> starts).</description></item>
/// <item><term>--retail-ui-frames[=DIR]</term><description>Play the login screens offline, capture the review frames to DIR (default <see cref="DefaultFramesDirectory"/> plus a
/// <c>&lt;W&gt;x&lt;H&gt;</c> sub-folder) and quit; implies <c>--retail-ui-only</c>'s empty world.</description></item>
/// <item><term>--retail-ui-only</term><description>Run the retail UI alone: no world, no sky.</description></item>
/// <item><term>--retail-ui-glitches</term><description>Restore the retail glitches Lifestone fixes by default
/// (<see cref="UiRetailGlitches.All"/>; docs/retail-ui.md §14), the fidelity rule's flag.</description></item>
/// <item><term>--examine-icon=on|off</term><description>The examine window's item icon, an addition to retail (default off: the window is drawn as retail draws it).</description></item>
/// <item><term>--layout-store=auto|disk|memory</term><description>Where the window layout files live (default auto: memory for the checks and frames, disk for live play and the keep check).</description></item>
/// <item><term>--retail-disconnect</term><description>Retail's exit from the disconnected screen (D43); by default its button reconnects.</description></item>
/// </list>
/// </remarks>
public sealed record RetailUiOptions
{
    /// <summary>The default folder for <c>--retail-ui-frames</c>, relative to the repository root (gitignored); the runner adds the window's <c>&lt;W&gt;x&lt;H&gt;</c>.</summary>
    public const string DefaultFramesDirectory = "docs/screenshots/m2/ui";

    /// <summary>The largest <c>--ui-scale</c>: far above any real window (an 8K display wants 8).</summary>
    public const int MaximumScale = 16;

    /// <summary>The screen names <c>--retail-ui-start</c> takes, with the UI mode each starts (<see cref="UiModes"/>).</summary>
    public static IReadOnlyList<(string Name, uint Mode)> Screens { get; } =
    [
        ("datapatch", UiModes.DataPatch),
        ("intro", UiModes.Intro),
        ("charmanage", UiModes.CharacterManagement),
        ("game", UiModes.GamePlay),
        ("epilogue", UiModes.Epilogue),
        ("disconnected", UiModes.Disconnected),
        ("chargen", UiModes.CharGen),
        ("credits", UiModes.Credits),
    ];

    /// <summary>The names of <see cref="Screens"/>, comma separated, for messages.</summary>
    public static string StartNames => string.Join(", ", Screens.Select(s => s.Name));

    /// <summary>Whether and how the retail UI runs (<c>--retail-ui</c>, or implied by the options that need it).</summary>
    public RetailUiMode Mode { get; init; }

    /// <summary>The UI scale given by <c>--ui-scale</c>, or null for <see cref="UiScalePolicy"/>'s rule.</summary>
    public int? ScaleOverride { get; init; }

    /// <summary>The first screen's UI mode (<c>--retail-ui-start</c>), or null for the flow's own first mode.</summary>
    public uint? StartMode { get; init; }

    /// <summary>The folder the review frames go to, or null when <c>--retail-ui-frames</c> was not given.</summary>
    public string? FramesDirectory { get; init; }

    /// <summary>The retail UI runs alone (<c>--retail-ui-only</c>).</summary>
    public bool UiOnly { get; init; }

    /// <summary>The retail glitches the host restores (<c>--retail-ui-glitches</c>: all of them; none by default).</summary>
    public UiRetailGlitches Glitches { get; init; }

    /// <summary>The disconnected screen's button exits, as retail's (<c>--retail-disconnect</c>, D43).</summary>
    public bool RetailDisconnect { get; init; }

    /// <summary><c>--examine-icon on|off</c> (default off, retail): the examine window's item icon, an addition to retail (M4 4.1 fix, review R8; <see cref="UiServices.ExamineIcon"/>).</summary>
    public bool ExamineIcon { get; init; }

    /// <summary><c>--examine-set-details on|off</c> (default off, retail): under "Set: name", the pieces of the set worn and the set's spells by pieces, an addition to retail (M5 7 D137, the lead's decision; <see cref="UiServices.ExamineSetDetails"/>).</summary>
    public bool ExamineSetDetails { get; init; }

    /// <summary><c>--wheel-zoom on|off</c> (default off, retail): the mouse wheel over the world zooms the camera, an addition to retail (<see cref="UiServices.WheelZoom"/>).</summary>
    public bool WheelZoom { get; init; }

    /// <summary><c>--retail-drag-ghost</c>, also set by <c>--retail-ui-glitches</c>: retail's waiting ghost on a drag that sends nothing, kept until the server next answers for the object (<see cref="UiServices.RetailDragGhost"/>).</summary>
    public bool RetailDragGhost { get; init; }

    /// <summary><c>--retail-book-unconfirmed</c> (default off, the fix): the books page keeps its copy after a page write the server refused, as retail (<see cref="UiServices.RetailBookUnconfirmed"/>).</summary>
    public bool RetailBookUnconfirmed { get; init; }

    /// <summary><c>--layout-store auto|disk|memory</c> (default auto, M5 6 fix, 6-R2): where the window layout files live. The host resolves auto: memory for <c>--play-checks</c>, the review frames and the login checks other than keep, disk otherwise.</summary>
    public LayoutStoreKind LayoutStore { get; init; }

    /// <summary><c>--bindings-store auto|disk|memory</c> (default auto, slice S03): where the key map files live; auto as <see cref="LayoutStore"/> (memory for the checks and frames, disk for live play).</summary>
    public LayoutStoreKind KeymapStore { get; init; }

    /// <summary>The problems <see cref="Parse(IEnumerable{string})"/> found, one line each; the option keeps its default.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>True when the main scene installs the retail UI.</summary>
    public bool Enabled => Mode != RetailUiMode.Off;

    /// <summary>
    /// Parses the group's options with the shared tokenizer and value parsers (<see cref="CommandLineArgument"/>,
    /// <see cref="OptionValues"/>): a value that does not parse is added to <see cref="Errors"/> and the option keeps its
    /// default. Other groups' arguments are skipped.
    /// </summary>
    public static RetailUiOptions Parse(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = new RetailUiOptions();
        var errors = new List<string>();
        var explicitOff = false;
        string? needsUi = null;
        foreach (var argument in CommandLineArgument.ParseAll(args))
        {
            switch (argument.Name)
            {
                case "--retail-ui":
                    var mode = OptionValues.Choice(argument, errors, options.Mode, ("off", RetailUiMode.Off), ("standin", RetailUiMode.StandIn));
                    explicitOff = argument.Value == "off";
                    options = options with { Mode = mode };
                    break;
                case "--ui-scale":
                    var problems = errors.Count;
                    var scale = OptionValues.Int(argument, errors, 0);
                    if (errors.Count == problems)
                    {
                        if (scale is >= 1 and <= MaximumScale)
                        {
                            options = options with { ScaleOverride = scale };
                        }
                        else
                        {
                            errors.Add($"--ui-scale: {scale} is not a whole number from 1 to {MaximumScale}");
                        }
                    }

                    break;
                case "--retail-ui-start":
                    needsUi ??= argument.Name;
                    var found = Screens.FirstOrDefault(s => string.Equals(s.Name, argument.Value, StringComparison.Ordinal));
                    if (found.Name is null)
                    {
                        errors.Add($"--retail-ui-start: '{argument.Value}' is not one of {StartNames}");
                    }
                    else
                    {
                        options = options with { StartMode = found.Mode };
                    }

                    break;
                case "--retail-ui-frames":
                    needsUi ??= argument.Name;
                    options = options with { FramesDirectory = argument.Value.Length == 0 ? DefaultFramesDirectory : argument.Value };
                    break;
                case "--retail-ui-only":
                    needsUi ??= argument.Name;
                    options = options with { UiOnly = true };
                    break;
                case "--retail-ui-glitches":
                    options = options with { Glitches = UiRetailGlitches.All, RetailDragGhost = true, RetailBookUnconfirmed = true }; // the drag ghost and the books page's unconfirmed write have flags of their own, no bit
                    break;
                case "--retail-effects-stale-info":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.EffectsStaleInfo };
                    break;
                case "--retail-confirm-slot":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ConfirmationSingleSlot };
                    break;
                case "--retail-stack-count":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.StackCountClip };
                    break;
                case "--retail-journal-double-click":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.JournalDoubleClick };
                    break;
                case "--retail-journal-timer-fields":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.JournalTimerFields };
                    break;
                case "--retail-contracts-stale-details":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ContractsStaleDetails };
                    break;
                case "--retail-contracts-row-selection":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ContractsRowSelection };
                    break;
                case "--retail-house-tab-text":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.HouseTabText };
                    break;
                case "--retail-target-use":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.TargetUse };
                    break;
                case "--wheel-zoom":
                    options = options with { WheelZoom = OptionValues.Choice(argument, errors, options.WheelZoom, ("on", true), ("off", false)) };
                    break;
                case "--retail-spellbook-delete":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.SpellbookDelete };
                    break;
                case "--retail-buy-rate-parse":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.BuyRateParse };
                    break;
                case "--retail-hotbar-magic-ghost":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.HotbarMagicGhost };
                    break;
                case "--retail-stack-entry-octal":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.StackEntryOctal };
                    break;
                case "--retail-stale-coin-total":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.StaleCoinTotal };
                    break;
                case "--retail-drop-cross-list-no-move":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.DropCrossListNoMove };
                    break;
                case "--retail-vendor-window":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.VendorWindow };
                    break;
                case "--retail-object-plural":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ObjectPlural };
                    break;
                case "--retail-examine-view-rebuild":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ExamineViewRebuild };
                    break;
                case "--retail-examine-window":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ExamineWindowLifecycle };
                    break;
                case "--retail-radar-coordinates":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.RadarCoordinatesCache };
                    break;
                case "--retail-radar-tooltip":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.RadarTooltipChurn };
                    break;
                case "--retail-radar-blank-pick":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.RadarBlankPick };
                    break;
                case "--retail-radar-lock-press":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.RadarLockPress };
                    break;
                case "--retail-power-bar":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.PowerBar };
                    break;
                case "--retail-credits-pictures":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.CreditsPictures };
                    break;
                case "--retail-interface-volume":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.InterfaceVolume };
                    break;
                case "--retail-ambient-volume":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.AmbientVolume };
                    break;
                case "--retail-mouse-turning-text":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.MouseTurningText };
                    break;
                case "--retail-option-slider-state":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.OptionSliderState };
                    break;
                case "--retail-option-stale-rows":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.OptionStaleRows };
                    break;
                case "--retail-chat-commands":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ChatCommands };
                    break;
                case "--retail-fillcomps":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.FillComponents };
                    break;
                case "--retail-chat-message-tags":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ChatMessageTags };
                    break;
                case "--retail-chat-floaty-opacity":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ChatFloatyOpacityAtLogin };
                    break;
                case "--retail-allegiance-tab":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.AllegianceTab };
                    break;
                case "--retail-fellowship-tab":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.FellowshipTab };
                    break;
                case "--retail-friends-tab":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.FriendsTab };
                    break;
                case "--retail-book-stale-page":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.BookStalePage };
                    break;
                case "--retail-book-blank-jump":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.BookBlankJump };
                    break;
                case "--retail-book-wait":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.BookUnansweredWait };
                    break;
                case "--retail-book-unconfirmed":
                    options = options with { RetailBookUnconfirmed = true };
                    break;
                case "--retail-salvage-list":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.SalvageList };
                    break;
                case "--retail-trade-close-stays-open":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.TradeCloseStaysOpen };
                    break;
                case "--retail-trade-hidden-while-open":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.TradeHiddenWhileOpen };
                    break;
                case "--retail-barber-preview":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.BarberPreviewSetup };
                    break;
                case "--retail-link-loss-units":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.LinkLossUnits };
                    break;
                case "--retail-number-carry":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.NumberCarry };
                    break;
                case "--retail-chess-rules":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ChessRules };
                    break;
                case "--retail-chess-page":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.ChessPage };
                    break;
                case "--retail-language-filter-substrings":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.LanguageFilterSubstrings };
                    break;
                case "--retail-option-stale-text":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.OptionStaleText };
                    break;
                case "--retail-paperdoll-ready-line":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.PaperDollReadyLine };
                    break;
                case "--retail-option-bitfield-check":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.OptionBitfieldStaleCheck };
                    break;
                case "--examine-icon":
                    options = options with { ExamineIcon = OptionValues.Choice(argument, errors, options.ExamineIcon, ("on", true), ("off", false)) };
                    break;
                case "--examine-set-details":
                    options = options with { ExamineSetDetails = OptionValues.Choice(argument, errors, options.ExamineSetDetails, ("on", true), ("off", false)) };
                    break;
                case "--retail-binding-defaults":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.KeymapDefaults };
                    break;
                case "--retail-binding-refusal-release":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.KeymapRefusalRelease };
                    break;
                case "--retail-bindings-file-overwrite":
                    options = options with { Glitches = options.Glitches | UiRetailGlitches.KeymapOverwriteRejected };
                    break;
                case "--bindings-store":
                    options = options with { KeymapStore = OptionValues.Choice(argument, errors, options.KeymapStore, ("auto", LayoutStoreKind.Auto), ("disk", LayoutStoreKind.Disk), ("memory", LayoutStoreKind.Memory)) };
                    break;
                case "--layout-store":
                    options = options with { LayoutStore = OptionValues.Choice(argument, errors, options.LayoutStore, ("auto", LayoutStoreKind.Auto), ("disk", LayoutStoreKind.Disk), ("memory", LayoutStoreKind.Memory)) };
                    break;
                case "--retail-disconnect":
                    options = options with { RetailDisconnect = true };
                    break;
                case "--retail-drag-ghost":
                    options = options with { RetailDragGhost = true };
                    break;
            }
        }

        if (needsUi is not null)
        {
            if (explicitOff)
            {
                errors.Add($"{needsUi} needs the retail UI, but --retail-ui=off was given; the retail UI stays off");
            }
            else if (options.Mode == RetailUiMode.Off)
            {
                options = options with { Mode = RetailUiMode.StandIn };
            }
        }

        return options with { Errors = errors };
    }
}
