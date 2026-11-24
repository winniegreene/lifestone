using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;
using Lifestone.Game.Core;
using Lifestone.Game.Diagnostics;

namespace Lifestone.Game.Sessions;

/// <summary>
/// Retail-gap slice S22 (power-bar): the floaty power bar 0x10000613 on the stand-in (docs/retail-ui.md section 23.8.1). The jump key charges it in its height state and the release hides it, with CommenceJump's CancelAttack as the
/// option word says; the AdvancedCombatUI option hides the combat window at once and the medium attack key charges the floaty in melee. The option is server-saved, so these checks are for the stand-in only, and they put the option
/// and the mode back. Both are new judges, so they are report-only in their first gate: each verdict is a log line (<see cref="ReportS22"/>) and fails no gate.
/// </summary>
public sealed partial class PlayChecks
{
    private async Task PanelS22ChecksAsync(GamePlayScreen shell)
    {
        await JumpBarCheckAsync(shell);
        await AdvancedPowerBarCheckAsync(shell);
    }

    // The jump key (map 4 action 0x31: MovementBindings, the controller's CommenceJump and DoJump) shows the floaty in state 0x10000042 filling at the controller's level, and the release hides it.
    private async Task JumpBarCheckAsync(GamePlayScreen shell)
    {
        const string name = "the-jump-key-shows-the-floaty-power-bar-in-its-height-state-filling-and-the-release-hides-it";
        var session = _host.Session;
        var root = shell.Root;
        var floaty = root?.GetChildRecursive(UiFloatyPowerBar.FloatyWindowId) as UiFloatyPowerBar;
        var strip = root?.GetChildRecursive(GamePowerBar.WindowId) as GamePowerBar;
        if (session is null || _ui?.Manager is not { } manager || floaty is null || strip is null)
        {
            ReportS22(name, false, $"session={session is not null} ui_manager={_ui?.Manager is not null} floaty={floaty is not null} strip={strip is not null}");
            return;
        }

        var input = manager.Input;
        var move = session.Actions.Move;
        if (!move.IsBound || move.InTheAir || input.KeyboardCaptured || floaty.Visible)
        {
            ReportS22(name, false, $"precondition: bound={move.IsBound} in_air={move.InTheAir} keyboard_captured={input.KeyboardCaptured} floaty_visible={floaty.Visible}");
            return;
        }

        var cancelWanted = (session.State.Self.Qualities.CharacterOptions1 & PlayerOptionTable.AutoRepeatAttack.Mask) != 0 ? 1 : 0;
        var logBefore = session.ActionLog.Total; // the log is a ring of ActionLog.Capacity entries: count by its running total, not by index
        var stripSeen = false;
        input.KeyDown(DikScanCodes.Space);
        var shown = await WaitFor(() => floaty.Visible && floaty.CurrentMode == PowerBarMode.Jump, 1.0);
        var state = floaty.State;
        var caption = floaty.Caption;
        var wantCaption = StateCaptionOf(floaty, GamePowerBar.JumpState);
        var first = floaty.Level;
        var filled = false;
        for (var i = 0; i < 240 && !filled; i++)
        {
            await Frames(1);
            stripSeen |= strip.Visible;
            filled = floaty.Level >= 0.4f;
        }

        var level = floaty.Level;
        var sourceLevel = move.JumpBarLevel;
        if (filled && _framesDirectory is not null)
        {
            HideLightsHud();
            await Frames(2);
            SaveExtraFrame(PanelFramesPlan.PowerBarJumpFrame);
            RestoreLightsHud();
        }

        input.KeyUp(DikScanCodes.Space);
        var hidden = await WaitFor(() => !floaty.Visible, 1.0);
        stripSeen |= strip.Visible;
        var cancels = 0;
        var added = (int)Math.Min(session.ActionLog.Total - logBefore, session.ActionLog.Count);
        for (var i = session.ActionLog.Count - added; i < session.ActionLog.Count; i++)
        {
            if (session.ActionLog[i] is { Kind: ActionKind.CancelAttack, Source: ActionSource.Ui })
            {
                cancels++;
            }
        }

        var landed = await WaitFor(() => !move.InTheAir, 3.0);
        ReportS22(
            name,
            shown && state == GamePowerBar.JumpState && caption.Length > 0 && caption == wantCaption && filled && level > first && Math.Abs(level - sourceLevel) <= 0.05f && hidden && floaty.CurrentMode == PowerBarMode.Undefined
                && floaty.Level == 0f && !stripSeen && cancels == cancelWanted && landed,
            $"shown={shown} state=0x{state:X8} caption='{caption}' want_caption='{wantCaption}' first={first:0.000} level={level:0.000} source_level={sourceLevel:0.000} filled={filled} hidden={hidden} mode={floaty.CurrentMode} "
            + $"meter={floaty.Level:0.000} strip_seen={stripSeen} cancels={cancels} cancel_wanted={cancelWanted} landed={landed}");
    }

    // The AdvancedCombatUI option set in melee hides the combat window at once (under --retail-power-bar at the next mode change), and the medium attack key (melee map 0x10000003, action 0x1000005E) charges the floaty.
    private async Task AdvancedPowerBarCheckAsync(GamePlayScreen shell)
    {
        const string name = "the-advanced-option-hides-the-combat-window-at-once-and-an-attack-key-charges-the-floaty";
        var session = _host.Session;
        var root = shell.Root;
        var floaty = root?.GetChildRecursive(UiFloatyPowerBar.FloatyWindowId) as UiFloatyPowerBar;
        var combat = root?.GetChildRecursive(GameCombatPanel.WindowId) as GameCombatPanel;
        var options = shell.Options;
        if (session is null || _ui?.Manager is not { } manager || floaty is null || combat?.Attacks is null || options is null)
        {
            ReportS22(name, false, $"session={session is not null} ui_manager={_ui?.Manager is not null} floaty={floaty is not null} combat={combat is not null} options={options is not null}");
            return;
        }

        var input = manager.Input;
        var q = session.State.Self.Qualities;
        var retail = (manager.Services.RetailGlitches & UiRetailGlitches.PowerBar) != 0;
        var option = PlayerOptionTable.AdvancedCombatUI;
        var was = options.Get(option);
        bool WordHas(bool on) => ((q.CharacterOptions1 & option.Mask) != 0) == on;

        var cleared = options.TrySet(option, false) && await WaitFor(() => WordHas(false), 5.0);
        var melee = session.Actions.SetCombatMode(CombatMode.Melee, ActionSource.Host);
        var inMelee = await WaitFor(() => melee.IsCompleted && q.CombatMode == CombatModes.Melee, 10.0);
        await Frames(3);
        var shownBefore = combat.Visible;

        var set = options.TrySet(option, true);
        var echoed = set && await WaitFor(() => WordHas(true), 5.0);
        await Frames(2);
        var hiddenAtOnce = !combat.Visible;
        var relatched = true;
        if (retail)
        {
            // Retail's latch: the window stays until the mode really changes.
            var stayed = combat.Visible;
            var peace = session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Host);
            await WaitFor(() => peace.IsCompleted && q.CombatMode == CombatModes.NonCombat, 10.0);
            var again = session.Actions.SetCombatMode(CombatMode.Melee, ActionSource.Host);
            relatched = stayed && await WaitFor(() => again.IsCompleted && q.CombatMode == CombatModes.Melee, 10.0);
            await Frames(3);
            hiddenAtOnce = !combat.Visible;
        }

        var attacks = combat.Attacks;
        var sendsBefore = attacks.Sends;
        var selected = shell.SelectionUi?.Selected ?? 0u;
        var precondition = cleared && inMelee && shownBefore && echoed && relatched && !input.KeyboardCaptured && !floaty.Visible;
        var charged = false;
        var state = 0u;
        var caption = string.Empty;
        var wantCaption = string.Empty;
        var reckless = false;
        var level = 0f;
        var endedRight = false;
        var noTargetLines = 0;
        var notice = combat.ChatNotice;
        if (precondition)
        {
            // Count the combat system's "must select" line between End down and End up (ExecuteAttack 0x0056C8C0 says it once for the advanced UI's release with nothing selected), passing every line on to the chat.
            combat.ChatNotice = line =>
            {
                if (line == AttackPowerDriver.NoTargetText)
                {
                    noTargetLines++;
                }

                notice?.Invoke(line);
            };
            input.KeyDown(DikScanCodes.End);
            charged = await WaitFor(() => floaty.Visible && floaty.CurrentMode == PowerBarMode.Advanced, 1.0) && await WaitFor(() => floaty.Level >= 0.3f, 2.0);
            state = floaty.State;
            caption = floaty.Caption;
            wantCaption = StateCaptionOf(floaty, GamePowerBar.MeleeState);
            reckless = floaty.RecklessnessField?.Visible == (SkillRules.ClassOf(q, GameCombatPanel.RecklessnessSkill) >= 2);
            level = floaty.Level;
            if (charged && _framesDirectory is not null)
            {
                HideLightsHud();
                await Frames(2);
                SaveExtraFrame(PanelFramesPlan.PowerBarAdvancedFrame);
                RestoreLightsHud();
            }

            input.KeyUp(DikScanCodes.End);
            endedRight = selected == 0
                ? await WaitFor(() => !floaty.Visible && attacks.Mode == PowerBarMode.Undefined, 1.0) && attacks.Sends == sendsBefore && noTargetLines == 1 // the advanced UI's release with nothing selected: retail's line once, nothing sent
                : attacks.Sends == sendsBefore + 1 && noTargetLines == 0 && await WaitFor(() => !floaty.Visible, 10.0); // sent; the stand-in's 01A7 ends the run
            combat.ChatNotice = notice;
        }

        // Put back the option and the mode, checked.
        var optionBack = options.TrySet(option, was) && await WaitFor(() => WordHas(was), 5.0);
        var toPeace = session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Host);
        var peaceBack = await WaitFor(() => toPeace.IsCompleted && q.CombatMode == CombatModes.NonCombat, 10.0);
        ReportS22(
            name,
            precondition && hiddenAtOnce && charged && state == GamePowerBar.MeleeState && caption.Length > 0 && caption == wantCaption && reckless && endedRight && optionBack && peaceBack,
            $"retail_flag={retail} cleared={cleared} in_melee={inMelee} shown_before={shownBefore} echoed={echoed} relatched={relatched} hidden_at_once={hiddenAtOnce} charged={charged} state=0x{state:X8} caption='{caption}' "
            + $"want_caption='{wantCaption}' recklessness_right={reckless} level={level:0.000} selected=0x{selected:X8} sends={attacks.Sends - sendsBefore} no_target_lines={noTargetLines} ended_right={endedRight} restore=option:{optionBack},peace:{peaceBack}");
    }

    // A new judge's verdict in its first gate: a log line, never a gate failure (PlayChecks.Menu.cs's report-only rows).
    private static void ReportS22(string name, bool pass, string detail)
    {
        if (pass)
        {
            Log.Info(LogCategory, $"{name} (report-only): pass: {detail}");
        }
        else
        {
            Log.Warn(LogCategory, $"{name} (report-only): FAIL: {detail}");
        }
    }

    // The floaty text element's caption for a state, rendered from the dats' string table (never typed here).
    private string StateCaptionOf(UiFloatyPowerBar floaty, uint state)
    {
        if (floaty.GetChildRecursive(GamePowerBar.TextId) is { } text && text.Desc.States.TryGetValue(state, out var desc)
            && desc.Properties.TryGetValue(UiPropertyIds.TextEntry, out var property) && property is UiStringInfoProperty info
            && _ui?.Manager?.Services.Strings is { } strings && strings.TryGetString(info.Value, out var caption))
        {
            return caption;
        }

        Log.Warn(LogCategory, "the floaty power bar's text has no rendered caption for the state", ("state", state));
        return string.Empty;
    }
}
