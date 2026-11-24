using System.Globalization;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S23 (option-effects): The Character tab's options taking effect in the client (docs/retail-ui.md section 21.8). This file is the slice's alone: its play checks on the stand-in, run by
// PlayChecks.Panels.cs after the built pages' checks. Each check puts back what it changed.
public sealed partial class PlayChecks
{
    /// <summary>
    /// The options' effects on the stand-in: an auto-save option goes alone as GameAction 0x0005 and another waits for the next save's 0x01A1 block; the fellowship options exclude each other, the implied change sent
    /// first; a toggle key flips its option; run by default follows ToggleRun live; the sky follows its three options (with two review frames); the combat window's driver reads AutoRepeatAttack;
    /// the world tooltip follows ShowTooltips when S01's hover object is wired. The live behaviours (AutoTarget after a kill, the tracked camera, one swing without AutoRepeatAttack, the helm's look,
    /// the General room) need a server and its creatures: they are the lead's live checks.
    /// </summary>
    private async Task PanelS23ChecksAsync(GamePlayScreen shell)
    {
        const string singleName = "s23-an-auto-save-option-goes-as-a-single-option";
        const string blockName = "s23-another-option-goes-in-the-options-block";
        const string exclusionName = "s23-the-fellowship-options-exclude-each-other";
        const string keyName = "s23-an-option-key-toggles-its-option";
        const string runName = "s23-run-by-default-follows-the-option-live";
        const string skyName = "s23-the-sky-follows-the-options";
        const string repeatName = "s23-auto-repeat-reads-the-option";
        var server = _host.StandIn;
        var controller = shell.PanelControllers?.ControllersOf(GameOptionsPanel.PanelId).OfType<OptionEffectsController>().FirstOrDefault();
        if (shell.Options is not { } options || server is null || controller is null)
        {
            foreach (var name in (ReadOnlySpan<string>)[singleName, blockName, exclusionName, keyName, runName, skyName, repeatName])
            {
                Check(name, false, $"options={shell.Options is not null} stand-in={server is not null} controller={controller is not null}");
            }

            return;
        }

        // 1. ShowCloak is auto-save (CPlayerModule::IsAutoSaveOption 0x0059B600): one 0x0005, no block.
        {
            var cloak = PlayerOptionTable.ShowCloak;
            var was = options.Get(cloak);
            var singles = server.SingleOptionSends.Count;
            var blocks = server.OptionBlocks;
            options.TrySet(cloak, !was);
            await Frames(3);
            var sent = server.SingleOptionSends.Count > singles ? server.SingleOptionSends[^1] : default;
            var word = (_host.Session!.State.Self.Qualities.CharacterOptions2 & cloak.Mask) != 0;
            Check(singleName, sent == (cloak.Id, !was) && server.OptionBlocks == blocks && word == !was, $"sent=0x{sent.Option:X2}:{sent.Value} blocks={server.OptionBlocks - blocks} word={word}");
            options.TrySet(cloak, was);
            await Frames(3);
        }

        // 2. DisableDistanceFog is not: set at once with no send, then one block at the next save (CPlayerModule::SaveToServer), no 0x0005.
        {
            var fog = PlayerOptionTable.DisableDistanceFog;
            var was = options.Get(fog);
            var singles = server.SingleOptionSends.Count;
            var blocks = server.OptionBlocks;
            options.TrySet(fog, !was);
            await Frames(3);
            var waited = server.OptionBlocks == blocks && options.Unsaved && options.Get(fog) == !was;
            options.SaveToServer(force: false);
            await Frames(3);
            Check(blockName, waited && server.OptionBlocks == blocks + 1 && server.SingleOptionSends.Count == singles, $"waited={waited} blocks={server.OptionBlocks - blocks} singles={server.SingleOptionSends.Count - singles}");
            options.TrySet(fog, was);
            options.SaveToServer(force: false);
            await Frames(3);
        }

        // 3. CPlayerModule::OnChanged (0x0059B8F0): IgnoreFellowshipRequests on, then FellowshipAutoAcceptRequests on turns Ignore off, sent first.
        {
            var ignore = PlayerOptionTable.IgnoreFellowshipRequests;
            var auto = PlayerOptionTable.FellowshipAutoAcceptRequests;
            var (ignoreWas, autoWas) = (options.Get(ignore), options.Get(auto));
            options.TrySet(ignore, true);
            await Frames(3);
            var singles = server.SingleOptionSends.Count;
            options.TrySet(auto, true);
            await Frames(3);
            var after = server.SingleOptionSends.Skip(singles).ToList();
            Check(
                exclusionName,
                after.SequenceEqual([(ignore.Id, false), (auto.Id, true)]) && !options.Get(ignore) && options.Get(auto),
                "sent=" + string.Join(",", after.Select(static s => string.Create(CultureInfo.InvariantCulture, $"0x{s.Option:X2}:{s.Value}"))));
            options.Apply([(auto, autoWas), (ignore, ignoreWas)]);
            await Frames(3);
        }

        // 4. The toggle key (CPlayerSystem::OnAction 0x00562600): the world keys own map 0x10000008 and hand the action to the options' resolver. No default key map binds the map's actions, so
        // the row binds ToggleRun's action to a key no registered map binds, as the keyboard window would (activation Click), and presses it: CInputManager_WIN32::FireInputEvent (0x00689890)
        // searches the registered maps from the highest priority down and picks the best binding, and CInputManager::SendActionToListeners (0x00431440) gives the action to that map's registrant
        // first. The row's bindings are put back after the press.
        {
            var run = PlayerOptionTable.ToggleRun;
            var was = options.Get(run);
            var keys = shell.PanelControllers?.WorldKeys;
            var toggles = controller.Toggles.Toggles;
            var wired = keys is not null && ReferenceEquals(keys.OptionToggles, controller.Toggles);
            var input = _ui?.Manager.Input;
            var top = input?.InputMaps.Where(static m => m.InputMapId == PlayerOptionTable.ToggleInputMap).OrderByDescending(static m => m.Priority).Cast<UiInputMapEntry?>().FirstOrDefault();
            var bindingsWere = input?.Bindings;
            var free = input is not null && bindingsWere is not null ? FreeKeyOf(input, bindingsWere) : 0;
            var pressed = false;
            if (free != 0)
            {
                try
                {
                    input!.Bindings = bindingsWere!.With([new Lifestone.Data.Ui.RetailBinding(PlayerOptionTable.ToggleInputMap, run.ToggleAction, RetailKeyBindings.Keyboard(free), 0, Lifestone.Data.Ui.RetailQualifiedControl.Click)]);
                    pressed = input.KeyDown(free);
                    input.KeyUp(free);
                    await Frames(3);
                }
                finally
                {
                    input!.Bindings = bindingsWere;
                }
            }

            var box = shell.OptionsPanel?.BoxOf(run);
            var flipped = options.Get(run) == !was && (box is null || box.Current == !was);
            Check(
                keyName,
                wired && pressed && flipped && controller.Toggles.Toggles == toggles + 1,
                $"wired={wired} key=0x{free:X2} toggle={bindingsWere?.ToggleOf(PlayerOptionTable.ToggleInputMap, run.ToggleAction).ToString() ?? "none"} pressed={pressed} top={(top is { } t ? $"{t.Callback.GetType().Name}@{t.Priority}" : "none")} (registered at {PlayerOptionTable.ToggleMapPriority}) resolver_toggles={controller.Toggles.Toggles - toggles} now={options.Get(run)} box={box?.Current} bindings_restored={ReferenceEquals(input?.Bindings, bindingsWere)}");
            options.TrySet(run, was);
            await Frames(3);
        }

        // 5. ACCmdInterp::RecvNotice_PlayerOptionChanged (0x0058C100): the rig's controller and the scripted movement's binding take the option at once.
        {
            var run = PlayerOptionTable.ToggleRun;
            var was = options.Get(run);
            options.TrySet(run, !was);
            await Frames(2);
            var controllerRun = _mode.Rig?.Controller.Walker.Controller.Options.RunByDefault;
            var bindingRun = _host.Session!.Actions.Move.RunByDefault;
            Check(runName, controllerRun == !was && bindingRun == !was, $"option={!was} controller={controllerRun} binding={bindingRun}");
            options.TrySet(run, was);
            await Frames(2);
        }

        // 6. The sky (LScape::SetDay 0x00505D40, LScape::UseTime 0x005062E0, SmartBox::EnableWeather 0x00451E10), with the review frames at the darkest keyframe of the day group.
        await SkyOptionChecksAsync(options, skyName);

        // 7. The combat window's driver reads AutoRepeatAttack (the run behaviour needs a creature: the unit tests' and the lead's live check).
        {
            var repeat = PlayerOptionTable.AutoRepeatAttack;
            var attacks = (shell.Root?.GetChildRecursive(GameCombatPanel.WindowId) as GameCombatPanel)?.Attacks;
            var was = options.Get(repeat);
            options.TrySet(repeat, false);
            await Frames(3);
            var reads = attacks?.AutoRepeat;
            Check(repeatName, attacks is not null && reads == false && !attacks.RepeatAttackInProgress, $"driver={(attacks is null ? "none" : "present")} auto_repeat={reads} repeat_in_progress={attacks?.RepeatAttackInProgress}");
            options.TrySet(repeat, was);
            await Frames(3);
        }

        // 8. The world tooltip over the cursor's hover object (UiCursorState.FoundObject); a shell with no world viewport has none.
        if (controller.FoundObject is null)
        {
            Lifestone.Game.Core.Log.Info("playchecks", "s23-the-world-tooltip-follows-the-option: n/a: the shell has no world viewport, so no world tooltip");
        }
        else
        {
            await WorldTooltipCheckAsync(shell, options, controller);
        }
    }

    private async Task SkyOptionChecksAsync(GameOptions options, string name)
    {
        if (_mode.Sky is not { Director: { } director } sky)
        {
            Check(name, false, "play mode has no sky");
            return;
        }

        var day = PlayerOptionTable.PersistentAtDay;
        var fog = PlayerOptionTable.DisableDistanceFog;
        var weather = PlayerOptionTable.DisableMostWeatherEffects;
        var (dayWas, fogWas, weatherWas) = (options.Get(day), options.Get(fog), options.Get(weather));
        var timeWas = sky.Time.GameTime;
        var group = director.Sky.Sky.DayGroups[director.DayGroupAt(timeWas)];
        var darkest = group.Keyframes.OrderBy(static k => k.DirBright).First().Begin; // the day group's darkest keyframe, read from the Region
        sky.SetGameTime(director.Sky.Calendar.WithDayFraction(timeWas, darkest));
        options.Apply([(day, true), (fog, true), (weather, true)]);
        await Frames(2);
        var followed = director.AlwaysDaylight && director.FogUserDisabled && !director.Objects.WeatherEnabled;
        var hudHidden = _framesDirectory is not null;
        if (hudHidden)
        {
            HideLightsHud(); // the developer HUD would cover the sky; the shell's own windows stay
        }

        try
        {
            await Frames(60); // a fog tick (the Region's tick_size) and the light's refresh
            SaveExtraFrame(PanelFramesPlan.AlwaysDaylightFrame);
            options.Apply([(day, false)]);
            await Frames(60);
            SaveExtraFrame(PanelFramesPlan.FogOffFrame);
        }
        finally
        {
            if (hudHidden)
            {
                RestoreLightsHud();
            }
        }

        options.Apply([(day, dayWas), (fog, fogWas), (weather, weatherWas)]);
        // The restore waits for the next save (PlayerOptionPage::SaveCurrentValues 0x004F3370 saves before it sets), and the reconnect's description reads the stand-in's words, so the
        // row saves and waits for the stand-in to hold the player's words.
        var saved = options.SaveToServer(force: false);
        var self = _host.Session!.State.Self.Qualities;
        var held = (self.CharacterOptions1, self.CharacterOptions2);
        var storedRestore = await WaitFor(() => _host.StandIn?.StoredOptions == held, 5.0); // the stand-in stores the restoring 0x01A1 block's words
        var restored = director.AlwaysDaylight == dayWas && director.FogUserDisabled == fogWas;
        sky.SetGameTime(timeWas);
        var stored = _host.StandIn?.StoredOptions;
        Check(
            name,
            followed && restored && saved && storedRestore && !options.Unsaved,
            string.Create(
                CultureInfo.InvariantCulture,
                $"followed={followed} restored={restored} saved={saved} stand_in={(stored is { } w ? $"{w.One:X8}/{w.Two:X8}" : "none")} held={held.Item1:X8}/{held.Item2:X8} waiting={options.Unsaved} night_fraction={darkest:F3} now={Lifestone.Client.Sky.WorldOptionEffects.Describe(director)}"));
    }

    private async Task WorldTooltipCheckAsync(GamePlayScreen shell, GameOptions options, OptionEffectsController controller)
    {
        const string name = "s23-the-world-tooltip-follows-the-option";
        var tips = PlayerOptionTable.ShowTooltips;
        var was = options.Get(tips);
        var state = _host.Session!.State;
        var target = _mode.Selection.Selected != 0 ? _mode.Selection.Selected : state.Objects.All.FirstOrDefault(o => o.Guid != state.Self.Guid && o.Position is not null)?.Guid ?? 0;
        var provider = controller.FoundObject;
        controller.FoundObject = () => target;
        options.TrySet(tips, true);
        await Frames(3);
        var want = target != 0 && state.Objects.TryGet(target, out var o) ? o.Name : null;
        var shown = controller.TooltipShown;
        options.TrySet(tips, false);
        await Frames(3);
        var cleared = controller.TooltipShown is null;
        controller.FoundObject = provider;
        options.TrySet(tips, was);
        await Frames(3);
        Check(name, want is not null && shown == want && cleared, $"target=0x{target:X8} want='{want}' shown='{shown}' cleared={cleared}");
        _ = shell;
    }

    /// <summary>The first keyboard key that is no meta key and that no registered map binds, pressed or released, with no meta key held; 0 when every key is bound.</summary>
    private static int FreeKeyOf(UiInputRouter input, RetailKeyBindings bindings)
    {
        const uint pressOrRelease = 0x80000003; // retail's event flag with Down (1) and Up (2)
        for (var dik = 0x02; dik <= 0xDF; dik++)
        {
            var control = RetailKeyBindings.Keyboard(dik);
            if (DikScanCodes.Canonical(dik) != dik || bindings.MetaModeOf(control) != 0)
            {
                continue;
            }

            if (input.InputMaps.All(m => !bindings.TryFindBestMatch(m.InputMapId, control, 0, pressOrRelease, out _)))
            {
                return dik;
            }
        }

        return 0;
    }
}
