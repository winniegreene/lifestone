using System.Globalization;
using Godot;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.RetailUi.LifestonePanels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Game.Core;
using Lifestone.Game.RetailUi;
using Lifestone.Game.Sessions;

namespace Lifestone.Game.Diagnostics;

/// <summary>
/// The clock from her creation to a level (docs/hero-video.md section 10), drawn under the indicators window at the top left, plain text with a thin outline (no box, no background). <c>--video-timer[=LEVEL]</c> or
/// her settings file's <c>timer_to_level</c> asks for it; off by default. <see cref="LevelClock"/> decides what it reads, from the live state and the level message; this node draws it and logs each first. Hidden until
/// the game screen and her creation time are known. Lifestone's own text, not a retail element.
/// <para>M6 onscreen start (<c>--login-check=climber-start</c>, the run that creates her in the window): before her creation time is known the clock reads 0:00:00, at the top left of the character screen and character creation
/// (and under the indicators until the description arrives), so the take shows the clock from its first screens; once she is in the world it counts from her creation, as it always does.</para>
/// </summary>
public sealed partial class VideoTimer : CanvasLayer
{
    /// <summary>The clock's place on the screens before the world, in window pixels from the top left (Lifestone's own, clear of retail's character list and character creation's title).</summary>
    public static readonly Vector2 ScreensPosition = new(8f, 6f);

    private readonly bool _beforeBirth;
    private bool _bornKnown;
    private bool _screensLogged;
    /// <summary>The level the clock stops at without a value: the sprint's top level.</summary>
    public const int DefaultLevel = Lifestone.Client.Session.Autopilot.AutopilotSettingsFile.SprintTopLevel;

    /// <summary>Above the retail UI (10), below the sync marker (127).</summary>
    public const int LayerSlot = 11;

    /// <summary>The creation time's property (PropertyInt.CreationTimestamp).</summary>
    public const uint CreationTimestampProperty = 0x62;

    private readonly int _level;
    private LevelClock? _clock;
    private Label _label = null!;
    private Lifestone.Client.Session.GameSession? _watched;
    private IDisposable? _levelMessages;

    private VideoTimer(int level, bool beforeBirth)
    {
        _level = level;
        _beforeBirth = beforeBirth;
    }

    /// <summary>The level the run asked the clock to stop at, or null when <c>--video-timer</c> is not given (a bad value is a warning and the default).</summary>
    public static int? Requested()
    {
        foreach (var argument in CommandLineArgument.ParseAll(OS.GetCmdlineUserArgs()))
        {
            if (argument.Name != "--video-timer")
            {
                continue;
            }

            if (string.IsNullOrEmpty(argument.Value))
            {
                return DefaultLevel;
            }

            if (int.TryParse(argument.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) && level is >= 2 and <= 275)
            {
                return level;
            }

            Log.Warn("video", "--video-timer takes no value or a level from 2 to 275; the default is used", ("value", argument.Value), ("default", DefaultLevel));
            return DefaultLevel;
        }

        return null;
    }

    /// <summary>Adds the clock to <paramref name="main"/>.</summary>
    /// <param name="main">The main scene.</param>
    /// <param name="level">The level it stops at.</param>
    /// <param name="beforeBirth">True when the run creates the character in this window (<c>--login-check=climber-start</c>): 0:00:00 shows on the screens before she exists.</param>
    public static void Attach(Node main, int level, bool beforeBirth = false)
    {
        ArgumentNullException.ThrowIfNull(main);
        main.AddChild(new VideoTimer(level, beforeBirth) { Name = "VideoTimer", Layer = LayerSlot });
        Log.Info("video", "--video-timer: a clock since the character's creation under the indicators, stopping at the level", ("level", level), ("before_birth", beforeBirth ? "0:00:00 on the screens until her creation time is known" : "hidden until the game screen"));
    }

    /// <summary>
    /// The clock her settings file's <c>timer_to_level</c> asks for, added to <paramref name="main"/> unless <c>--video-timer</c> added one already (the option wins for the run, and a line says so).
    /// </summary>
    public static void AttachFromSettings(Node main, int level, string file)
    {
        ArgumentNullException.ThrowIfNull(main);
        if (main.GetNodeOrNull<VideoTimer>("VideoTimer") is { } given)
        {
            if (given._level != level)
            {
                Log.Warn("video", "autopilot settings: --video-timer overrides the settings file's timer_to_level for this run", ("file", file), ("timer_to_level", level), ("video_timer", given._level));
            }

            return;
        }

        main.AddChild(new VideoTimer(level, false) { Name = "VideoTimer", Layer = LayerSlot });
        Log.Info("video", "autopilot settings: timer_to_level: a clock since the character's creation under the indicators, stopping at the level", ("file", file), ("level", level));
    }

    public override void _Ready()
    {
        _label = new Label { Name = "Clock", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _label.AddThemeColorOverride("font_color", new Color(1f, 1f, 1f));
        _label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
        _label.AddThemeConstantOverride("outline_size", 4);
        AddChild(_label);
    }

    public override void _Process(double delta)
    {
        Step();
        Publish();
    }

    public override void _ExitTree()
    {
        _levelMessages?.Dispose();
        _levelMessages = null;
        AutopilotHudPlace.TimerBottom = null;
        AutopilotHudPlace.TimerWidth = 0;
    }

    /// <summary>Tells the autopilot HUD where the clock ends, in UI pixels, so the HUD starts under it.</summary>
    private void Publish()
    {
        if (_label.Visible && RetailUiLayer.Current is { Scale: > 0 } ui)
        {
            var size = _label.GetCombinedMinimumSize();
            AutopilotHudPlace.TimerBottom = (int)Math.Ceiling((_label.Position.Y + size.Y) / ui.Scale);
            AutopilotHudPlace.TimerWidth = (int)Math.Ceiling((_label.Position.X + size.X) / ui.Scale);
        }
        else
        {
            AutopilotHudPlace.TimerBottom = null;
            AutopilotHudPlace.TimerWidth = 0;
        }
    }

    private void Step()
    {
        if (RetailUiLayer.Current is not { } ui || ui.Screens?.Flow.CurrentScreen is not GamePlayScreen { Indicators: { } indicators }
            || SessionHost.Instance?.Session is not { } session)
        {
            if (_beforeBirth && !_bornKnown && RetailUiLayer.Current is { Screens.Flow.CurrentScreen: not null } screens)
            {
                ShowZero(screens, ScreensPosition, true); // the character screen and character creation: she does not exist yet
                return;
            }

            _label.Visible = false;
            return;
        }

        var clock = _clock ??= new LevelClock(_level, ui.Manager?.Services.ScreenLayouts, Lifestone.Client.Session.Autopilot.AutopilotPlain.Clock); // the store beside her settings file keeps the time to the level for a reload
        Watch(session, clock);
        var qualities = session.State.Self.Qualities;
        long? born = qualities.TryGetInt(CreationTimestampProperty, out var created) && created > 0 ? created : null;
        if (born is null && _beforeBirth && !_bornKnown)
        {
            var under = new Vector2((indicators.Box.X0 * ui.Scale) + 6, ((indicators.Box.Y0 + indicators.Box.Height) * ui.Scale) + 4);
            ShowZero(ui, under, indicators.Visible); // in the world before her description: still 0:00:00, where the clock will count
            return;
        }

        var reading = clock.Read(session.State.Self.Name, born, qualities.Level, (long)Time.GetUnixTimeFromSystem());
        LogNote(reading, born, qualities.Level);
        if (!reading.Shown)
        {
            _label.Visible = false;
            return;
        }

        _bornKnown = true;

        // Under the indicators window, at its left edge, in window pixels (the UI's pixels times its whole-number scale); the text grows with the window's height, 22 px at 1080.
        var scale = ui.Scale;
        var box = indicators.Box;
        var height = ui.WindowSize.Y;
        var size = Math.Max(14, (int)Math.Round(height / 49.0));
        _label.AddThemeFontSizeOverride("font_size", size);
        _label.Position = new Vector2((box.X0 * scale) + 6, ((box.Y0 + box.Height) * scale) + 4);
        _label.Text = reading.Text;
        _label.Visible = indicators.Visible;
    }

    // The level message (PrivateUpdatePropertyInt of PropertyInt 25) is the moment she reaches the level; the subscription follows the session.
    private void Watch(Lifestone.Client.Session.GameSession session, LevelClock clock)
    {
        if (ReferenceEquals(_watched, session))
        {
            return;
        }

        _levelMessages?.Dispose();
        _watched = session;
        clock.Saw(session.State.Self.Qualities.Level);
        _levelMessages = session.Events.Subscribe<QualitiesChanged>((in QualitiesChanged e) =>
        {
            if (e.Change == QualityChange.Int && e.Key == PlayerQualities.LevelProperty)
            {
                clock.LevelMessage(session.State.Self.Qualities.Level, (long)Time.GetUnixTimeFromSystem());
            }
        });
    }

    private void LogNote(in LevelClockReading reading, long? born, int level)
    {
        switch (reading.Note)
        {
            case LevelClockNote.Counting:
                Log.Info("video", "video timer: shown", ("created_unix", born), ("since", AutopilotPlain.ClockTime(reading.Seconds ?? 0)), ("level", level), ("stops_at", _level));
                break;
            case LevelClockNote.Stopped:
                Log.Info("video", "video timer: stopped at the level by the level message, the time kept for a reload", ("level", level), ("stops_at", _level), ("time", AutopilotPlain.ClockTime(reading.Seconds ?? 0)), ("seconds", reading.Seconds), ("created_unix", born));
                break;
            case LevelClockNote.Recalled:
                Log.Info("video", "video timer: at the level or past it on arrival: the kept time to the level", ("level", level), ("stops_at", _level), ("time", AutopilotPlain.ClockTime(reading.Seconds ?? 0)), ("seconds", reading.Seconds), ("created_unix", born));
                break;
            case LevelClockNote.NoCreationTime:
                Log.Error("video", "TODO(m6-video-timer-birth): the character's description has no CreationTimestamp, so the clock is not shown", ("level", level));
                break;
            case LevelClockNote.StopTimeNotKnown:
                Log.Error("video", "TODO(m6-video-timer-stop-unknown): she is at the clock's level or past it, no level message took her there this session and no time to it is kept, so the clock says the time is not known", ("level", level), ("stops_at", _level), ("created_unix", born));
                break;
        }
    }

    /// <summary>The clock at 0:00:00 (the climber start, before her creation time is known), at <paramref name="position"/> in window pixels, in the size the counting clock uses.</summary>
    private void ShowZero(RetailUiLayer ui, Vector2 position, bool visible)
    {
        if (!_screensLogged)
        {
            _screensLogged = true;
            Log.Info("video", "video timer: 0:00:00 before the character exists (the climber start creates her in this window); it counts from her creation once she is in the world", ("stops_at", _level));
        }

        var size = Math.Max(14, (int)Math.Round(ui.WindowSize.Y / 49.0));
        _label.AddThemeFontSizeOverride("font_size", size);
        _label.Position = position;
        _label.Text = AutopilotPlain.ClockCaption(_level) + AutopilotPlain.ClockTime(0);
        _label.Visible = visible;
    }
}
