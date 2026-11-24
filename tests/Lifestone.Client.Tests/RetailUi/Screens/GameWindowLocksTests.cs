using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Screens;

/// <summary>
/// The UI lock over the real shell (docs/retail-ui.md section 21.4, "The lock"; <c>PlayerModule::LockUI</c> and each lockable window's <c>UpdateLockedStatus</c>): the window table pinned to the
/// layout, the look from the description's options word 2, the radar's lock button toggling it and the server keeping it, a locked window that does not move, and the lock button's look after a
/// press released off it.
/// </summary>
public sealed class GameWindowLocksTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint PlayerGuid = 0x50000001;
    private static readonly InboundContext Context = new(0, MessageQueue.SmartBox, 0);
    private static readonly StandInVisit Visit = new() { EnterAfter = 0.2, UnhideAfter = 1.0, LogOffDelay = 1.0 };

    private (LoginRig Rig, GamePlayScreen Screen, IInboundMessageHandler Handler) EnterShell(UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, glitches: glitches, liveGame: true);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        handler!.OnPlayerCreate(Context, new PlayerCreateMsg(PlayerGuid));
        handler.OnCreateObject(Context, ReducerHarness.Create(PlayerGuid, ReducerHarness.Stamps(), ReducerHarness.Position(0xA9B40001), name: "Tester"), isUpdate: false);
        rig.Run(0.5);
        return (rig, screen, handler);
    }

    // The stand-in visit with its world (it stores the 0x01A1 words, as ACE does).
    private (LoginRig Rig, GamePlayScreen Screen, StandInServer Server) EnterVisit(StandInVisit? visit = null)
    {
        visit ??= Visit;
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(
            fixture,
            h =>
            {
                handler = h;
                StandInSessions.CharacterSelect(h);
                StandInSessions.PlayerVisits(h, visit);
                StandInSessions.AnswerWorld(h, visit, TimeSpan.FromSeconds(0.1));
            },
            startMode: UiModes.GamePlay,
            liveGame: true);
        rig.Run(3.0);
        return (rig, Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen), StandInSessions.Server(handler!));
    }

    private static void Describe(LoginRig rig, IInboundMessageHandler handler, uint options2)
    {
        handler.OnPlayerDescription(Context, new GameEventHeader(1, 1, 0x0013), new PlayerDescriptionMsg { Options1 = StandInPlayerStats.AceDefaultOptions1, Options2 = options2 });
        rig.Run(0.1);
    }

    private static GameWindowLocks Locks(GamePlayScreen screen) => Assert.IsType<GameWindowLocks>(screen.PanelControllers?.WindowLocks);

    private static void AssertLook(GamePlayScreen screen, bool locked)
    {
        var locks = Locks(screen);
        Assert.Equal(locked, locks.Locked);
        foreach (var (set, window) in locks.Found)
        {
            Assert.All(set.Bars, id => Assert.Equal(!locked, window.GetChildRecursive(id)!.Visible));
            Assert.All(set.LockedFields, id => Assert.Equal(locked, window.GetChildRecursive(id)!.Visible));
        }

        var radar = screen.RadarUi!;
        Assert.Equal(locked ? GameRadar.LockedState : GameRadar.UnlockedState, radar.LockButton!.State);
        Assert.Equal(!locked, radar.DragButton!.Visible);
        Assert.Equal(locked, radar.LockedLook);
    }

    private static void Click(LoginRig rig, UiElement element)
    {
        var box = element.ScreenBox;
        rig.Manager.Input.MouseMove((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        rig.Frame();
        rig.Manager.Input.MouseButton(UiMouseButton.Left, down: true);
        rig.Frame();
        rig.Manager.Input.MouseButton(UiMouseButton.Left, down: false);
        rig.Frame();
    }

    // ------------------------------------------------------------------ the table, pinned to the layout

    [RequiresLocalDatsFact]
    public void Every_lockable_window_of_the_table_is_in_the_layout_with_its_class_and_bars_and_locked_fields_that_share_their_boxes()
    {
        var (rig, screen, _) = EnterShell();
        using var _ = rig;
        var root = screen.Root!;
        Assert.Equal(11, WindowLockRules.Windows.Count);
        Assert.DoesNotContain(WindowLockRules.Windows, w => w.ClassId == 0x10000040); // the floating chats never lock
        foreach (var set in WindowLockRules.Windows)
        {
            var window = root.GetChildRecursive(set.WindowId);
            Assert.True(window is not null, $"{set.RetailClass} {set.WindowId:X8}");
            Assert.Equal(set.ClassId, window!.ClassId);
            Assert.Equal(8, set.Bars.Count);
            for (var i = 0; i < set.Bars.Count; i++)
            {
                var bar = window.GetChildRecursive(set.Bars[i]);
                Assert.True(bar is not null, $"{set.RetailClass} bar {set.Bars[i]:X8}");
                Assert.True(bar!.ClassId is 2 or 9, $"{set.RetailClass} bar {set.Bars[i]:X8} is class {bar.ClassId}"); // a drag bar or a resize bar
                Assert.True(bar.Visible, $"{set.RetailClass} bar {set.Bars[i]:X8} shown by default");
                if (set.LockedFields.Count == 0)
                {
                    continue;
                }

                var field = window.GetChildRecursive(set.LockedFields[i]);
                Assert.True(field is not null, $"{set.RetailClass} locked field {set.LockedFields[i]:X8}");
                Assert.Equal(3u, field!.ClassId);
                Assert.True(field.TryGetBoolProperty(UiPropertyIds.ElementHide, out var hidden) && hidden, $"{set.RetailClass} locked field {set.LockedFields[i]:X8} hidden by default");
                Assert.Equal(bar.Box, field.Box);
            }
        }

        Assert.Empty(WindowLockRules.Windows.Single(w => w.RetailClass == "gmSmartBoxUI").LockedFields);
        var exam = WindowLockRules.Windows.Single(w => w.ClassId == UiFloatyExamination.RetailClassId);
        Assert.Equal(UiFloatyExamination.BorderIds, exam.Bars);
        Assert.Equal(UiFloatyExamination.LockedBorderIds, exam.LockedFields);
        Assert.Equal((2, 0x01000000u, 0x33u), (WindowLockRules.LockUi.Word, WindowLockRules.LockUiMask, WindowLockRules.LockUiPlayerOption));
        Assert.DoesNotContain(PlayerOptionTable.All, o => o.Mask == WindowLockRules.LockUiMask && o.Word == 2); // not a Character tab option
    }

    // ------------------------------------------------------------------ the look from the description

    [RequiresLocalDatsFact]
    public void Before_the_description_nothing_is_applied_and_retails_default_word_two_unlocks_every_window()
    {
        var (rig, screen, handler) = EnterShell();
        using var _ = rig;
        var locks = Locks(screen);
        Assert.False(locks.Applied);
        Assert.Equal(11, locks.Found.Count);
        Assert.Null(screen.RadarUi!.LockedLook);
        Assert.False(screen.RadarUi.DragButton!.Visible);

        Describe(rig, handler, PlayerOptionTable.DefaultWord2);
        Assert.True(locks.Applied);
        AssertLook(screen, locked: false);
        Assert.True(screen.RadarUi.LockButton!.Visible);
        Assert.Equal(1, locks.Applies);
        rig.Run(0.5);
        Assert.Equal(1, locks.Applies); // nothing changed: no further apply
    }

    [RequiresLocalDatsFact]
    public void A_description_with_the_lock_bit_locks_every_window_and_the_smartbox_bars_hide()
    {
        var (rig, screen, handler) = EnterShell();
        using var _ = rig;
        Describe(rig, handler, PlayerOptionTable.DefaultWord2 | WindowLockRules.LockUiMask);
        AssertLook(screen, locked: true);
        var smartBox = WindowLockRules.Windows.Single(w => w.RetailClass == "gmSmartBoxUI");
        Assert.All(smartBox.Bars, id => Assert.False(screen.Root!.GetChildRecursive(id)!.Visible));
        Assert.True(Assert.IsType<UiFloatyPowerBar>(screen.Root!.GetChildRecursive(UiFloatyPowerBar.FloatyWindowId)).Locked); // its own UpdateLockedStatus (0x004D1B10)
        Assert.Contains(rig.Log.Entries, e => e.Message == "the UI is locked: 11 windows");
    }

    [RequiresLocalDatsFact]
    public void Toggling_before_the_description_asks_for_the_lock_alone_and_the_windows_follow_the_description()
    {
        // gmRadarUI::ListenToElementMessage (0x004D8210) sets the lock whenever a player system exists: GameAction 0x0005 {0x33, 1} goes before the description, and ACE stores it.
        var (rig, screen, handler) = EnterShell();
        using var _ = rig;
        Assert.IsAssignableFrom<IAcSessionSink>(handler).OnSessionEvent(SessionEvent.PhaseChanged(rig.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld)); // in the world, no description yet
        Assert.False(rig.Session.State.Self.Qualities.IsKnown);
        var locks = Locks(screen);

        // This rig has no server, so the send itself is refused; the toggle asked for it all the same (the description no longer stops it: ChatChannelTrackerTests sends it to a session).
        Assert.False(locks.ToggleLock());
        Assert.Equal(0, locks.Toggles);
        Assert.False(locks.Applied); // nothing to apply before the description
        var log = rig.Session.ActionLog;
        var asked = Assert.Single(Enumerable.Range(0, log.Count).Select(i => log[i]), e => e.Kind == ActionKind.SetCharacterOption);
        Assert.Contains("option=0x00000033 value=1", asked.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("description", asked.Outcome.Detail ?? string.Empty, StringComparison.Ordinal);

        // The description that follows replaces the words (retail's UpdateFromPlayerModule): here it carries the lock off, so every window shows unlocked.
        Describe(rig, handler, PlayerOptionTable.DefaultWord2);
        Assert.True(locks.Applied);
        AssertLook(screen, locked: false);
        Assert.DoesNotContain(rig.Log.Entries, e => e.Message.Contains("TODO(s18-lockui-single-option)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void The_lock_button_before_the_description_locks_every_window_at_once_and_the_server_keeps_the_bit()
    {
        // gmRadarUI::ListenToElementMessage (0x004D8210) sets the lock and broadcasts message 13, and each window's UpdateLockedStatus reads PlayerModule::LockUI with no test of the
        // description (gmRadarUI::UpdateLockedStatus 0x004D82E0): the look follows the toggle at once, so the button never rests in its pressed state, which has no image.
        var (rig, screen, server) = EnterVisit(Visit with { Stats = null });
        using var _ = rig;
        Assert.False(rig.Session.State.Self.Qualities.IsKnown);
        var locks = Locks(screen);
        Assert.False(locks.Applied);

        Click(rig, screen.RadarUi!.LockButton!);
        Assert.Equal(1, locks.Toggles);
        AssertLook(screen, locked: true);
        rig.Run(0.5);
        Assert.False(rig.Session.State.Self.Qualities.IsKnown);
        Assert.True(server.StoredOptions is { } stored && (stored.Two & WindowLockRules.LockUiMask) != 0, $"stored {server.StoredOptions}");
        AssertLook(screen, locked: true);
    }

    [RequiresLocalDatsFact]
    public void The_lockui_command_toggles_the_lock_the_button_toggles_prints_nothing_and_an_argument_is_the_usage_line()
    {
        // ClientCommunicationSystem::DoLockUI (11.6096 0x00571180): no argument flips the lock and prints nothing; any argument is "Please use @help lockui for proper usage." in type 0x1A.
        var (rig, screen, server) = EnterVisit();
        using var _ = rig;
        var locks = Locks(screen);
        var chat = screen.Chat!;
        Assert.Same(locks, chat.Commands.UiLock);
        AssertLook(screen, locked: false);
        var sends = screen.Options!.SingleSendCount;

        var result = chat.Commands.Run("/lockui");
        Assert.True(result.ClientHandled);
        Assert.Empty(result.Lines);
        AssertLook(screen, locked: true);
        Assert.Equal(sends + 1, screen.Options.SingleSendCount);
        rig.Run(0.5);
        Assert.True(server.StoredOptions is { } stored && (stored.Two & WindowLockRules.LockUiMask) != 0, $"stored {server.StoredOptions}");

        var usage = chat.Commands.Run("/lockui now");
        Assert.Equal(new ChatCommandLine(ChatTextTypes.SpewBox, "Please use @help lockui for proper usage."), Assert.Single(usage.Lines));
        AssertLook(screen, locked: true);
        Assert.Equal(1, locks.Toggles);

        Assert.Empty(chat.Commands.Run("@lockui").Lines);
        AssertLook(screen, locked: false);
        Assert.Equal(2, locks.Toggles);
        Assert.DoesNotContain(rig.Log.Entries, e => e.Message.Contains("TODO(s05-lockui-s18)", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ the lock button

    [RequiresLocalDatsFact]
    public void The_lock_button_locks_and_unlocks_every_window_at_once_and_the_server_keeps_the_bit()
    {
        var (rig, screen, server) = EnterVisit();
        using var _ = rig;
        var locks = Locks(screen);
        var options = screen.Options!;
        Assert.True(locks.Applied);
        AssertLook(screen, locked: false);
        var vitalsShown = screen.Root!.GetChildRecursive(0x100005FA)!.Visible;
        var sideShown = screen.Root.GetChildRecursive(0x100006D5)!.Visible;
        var sends = options.SingleSendCount;
        var blocks = options.SendCount;
        var button = screen.RadarUi!.LockButton!;

        Click(rig, button);
        AssertLook(screen, locked: true); // at once, before the server's answer
        Assert.Equal(sends + 1, options.SingleSendCount); // GameAction 0x0005 {0x33, 1} alone, as retail sends it (CPlayerModule::OnChanged 0x0059B8F0)
        Assert.Equal(blocks, options.SendCount);
        rig.Run(0.5);
        Assert.True(server.StoredOptions is { } stored && (stored.Two & WindowLockRules.LockUiMask) != 0, $"stored {server.StoredOptions}");
        Assert.Contains(Enumerable.Range(0, rig.Session.ActionLog.Count), i => rig.Session.ActionLog[i].Kind == ActionKind.SetCharacterOption);
        AssertLook(screen, locked: true);
        Assert.Equal(vitalsShown, screen.Root.GetChildRecursive(0x100005FA)!.Visible); // the vitals choice is untouched by the lock's change
        Assert.Equal(sideShown, screen.Root.GetChildRecursive(0x100006D5)!.Visible);

        Click(rig, button);
        AssertLook(screen, locked: false);
        Assert.Equal(sends + 2, options.SingleSendCount);
        rig.Run(0.5);
        Assert.True(server.StoredOptions is { } cleared && (cleared.Two & WindowLockRules.LockUiMask) == 0);
        Assert.Equal(2, locks.Toggles);
        Assert.DoesNotContain(rig.Log.Entries, e => e.Message.Contains("TODO(s18-lockui-single-option)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_locked_window_does_not_move_by_its_top_strip_and_an_unlocked_one_does()
    {
        foreach (var locked in new[] { true, false })
        {
            var (rig, screen, handler) = EnterShell();
            using var _ = rig;
            Describe(rig, handler, PlayerOptionTable.DefaultWord2 | (locked ? WindowLockRules.LockUiMask : 0));
            var window = screen.Root!.GetChildRecursive(0x100005FA)!; // the stacked vitals (side by side is off)
            Assert.True(window.IsShown);
            var strip = window.GetChildRecursive(0x1000063C)!.ScreenBox; // the top bar's box, which its locked field shares
            var before = window.Box;
            var (x, y) = ((strip.X0 + strip.X1) / 2, (strip.Y0 + strip.Y1) / 2);
            rig.Manager.Input.MouseMove(x, y);
            rig.Frame();
            rig.Manager.Input.MouseButton(UiMouseButton.Left, down: true);
            rig.Frame();
            rig.Manager.Input.MouseMove(x + 40, y + 30);
            rig.Frame();
            rig.Manager.Input.MouseButton(UiMouseButton.Left, down: false);
            rig.Frame();
            if (locked)
            {
                Assert.Equal(before, window.Box);
            }
            else
            {
                Assert.NotEqual(before, window.Box);
            }
        }
    }

    [RequiresLocalDatsFact]
    public void A_press_on_the_lock_button_released_off_it_gets_the_lock_look_back_and_the_retail_flag_leaves_it_pressed()
    {
        foreach (var retail in new[] { false, true })
        {
            var (rig, screen, handler) = EnterShell(retail ? UiRetailGlitches.RadarLockPress : UiRetailGlitches.None);
            using var _ = rig;
            Describe(rig, handler, PlayerOptionTable.DefaultWord2);
            var button = screen.RadarUi!.LockButton!;
            var box = button.ScreenBox;
            rig.Manager.Input.MouseMove((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
            rig.Frame();
            rig.Manager.Input.MouseButton(UiMouseButton.Left, down: true);
            rig.Frame();
            Assert.Equal(UiStateIds.NormalPressed, button.State); // the pressed state: a sound, no image
            rig.Manager.Input.MouseMove(box.X1 + 40, box.Y1 + 40);
            rig.Frame();
            rig.Manager.Input.MouseButton(UiMouseButton.Left, down: false);
            rig.Frame();
            Assert.Equal(retail ? UiStateIds.NormalPressed : GameRadar.UnlockedState, button.State);
            Assert.Equal(0, Locks(screen).Toggles); // no click
        }
    }
}
