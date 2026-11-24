using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.RetailUi.Options;

/// <summary>
/// The character options on the wire (docs/retail-ui.md section 21.8): a change is the player's at once and both words (GameAction 0x01A1) go at the next Apply, the log off or 480 s later
/// (<c>CPlayerModule::UseTime</c>, 11.6096 0x0059B720); an option with no client effect is named once as a TODO and not ghosted; with no description a change that waits for the block is refused.
/// </summary>
public sealed class GameOptionsTests
{
    private const uint Word1 = 0x50C4A54A;
    private const uint Word2 = 0x00948700;

    private static (WorldActionRig Rig, GameOptions Options) Rig(bool described = true)
    {
        var r = new WorldActionRig();
        if (described)
        {
            r.H.Describe(new PlayerDescriptionMsg { Options1 = Word1, Options2 = Word2 });
        }

        return (r, new GameOptions(new View(r.H), r.H.Log));
    }

    private static PlayerOptionDef Option(string name) => PlayerOptionTable.All.First(o => o.Name == name);

    [Fact]
    public void Apply_sets_the_changes_at_once_and_the_next_Apply_sends_both_words_in_one_block()
    {
        var (r, options) = Rig();
        var cloak = Option("ShowCloak"); // word 2, default on; auto-save
        var run = Option("ToggleRun"); // word 1; waits for the block
        var run1 = options.Get(run);

        Assert.True(options.Apply([(cloak, false), (run, !run1), (Option("ShowHelm"), options.Get(Option("ShowHelm")))])); // the last is no change
        r.Tick();
        Assert.Equal((false, !run1), (cloak.IsOn(r.H.State.Self.Qualities), run.IsOn(r.H.State.Self.Qualities))); // the model holds both: every reader follows
        Assert.Empty(r.H.Net.OptionBlocks); // PlayerOptionPage::SaveCurrentValues saves what waited before this Apply's own changes
        Assert.True(options.Unsaved);

        Assert.True(options.Apply([])); // the next Apply, of any option page
        r.Tick();
        var block = Assert.Single(r.H.Net.OptionBlocks);
        Assert.Equal(run1 ? Word1 & ~run.Mask : Word1 | run.Mask, block.Options1);
        Assert.Equal(Word2 & ~cloak.Mask, block.Options2);
        Assert.Equal((2, 1, false), (options.ChangeCount, options.SendCount, options.Unsaved));
        Assert.Equal((block.Options1, block.Options2), (r.H.State.Self.Qualities.CharacterOptions1, r.H.State.Self.Qualities.CharacterOptions2));
    }

    [Fact]
    public void A_waiting_change_goes_480_seconds_after_the_first_one_and_not_before()
    {
        var (r, options) = Rig();
        Assert.True(options.TrySet(PlayerOptionTable.SideBySideVitals, true));
        var due = Assert.IsType<double>(options.SaveDueAt);
        Assert.Equal(GameOptions.SaveDelaySeconds, due - r.H.R.Clock.Now, 6);
        r.Tick(300);
        Assert.True(options.TrySet(PlayerOptionTable.SpellDuration, !options.Get(PlayerOptionTable.SpellDuration))); // a second change keeps the first one's time (CPlayerModule::OnChanged)
        Assert.Equal(due, options.SaveDueAt);

        r.Tick(GameOptions.SaveDelaySeconds - 300 - 1);
        options.UseTime();
        r.Tick();
        Assert.Empty(r.H.Net.OptionBlocks);

        r.Tick(1);
        options.UseTime();
        r.Tick();
        var block = Assert.Single(r.H.Net.OptionBlocks);
        Assert.NotEqual(0u, block.Options1 & PlayerOptionTable.SideBySideVitals.Mask);
        Assert.Null(options.SaveDueAt);
        options.UseTime();
        r.Tick();
        Assert.Single(r.H.Net.OptionBlocks);
    }

    [Fact]
    public void A_change_set_while_the_block_is_on_its_way_stays_the_player_s_when_the_block_lands()
    {
        var (r, options) = Rig();
        var run = Option("ToggleRun");
        var durations = PlayerOptionTable.SpellDuration;
        var (run1, durations1) = (options.Get(run), options.Get(durations));
        Assert.True(options.TrySet(run, !run1));
        Assert.True(options.SaveToServer(force: false)); // asked with ToggleRun's change; it leaves with the tick
        Assert.True(options.TrySet(durations, !durations1)); // set after the block was asked for
        r.Tick();

        var block = Assert.Single(r.H.Net.OptionBlocks);
        Assert.Equal(durations1, (block.Options1 & durations.Mask) != 0); // the block does not carry the later change
        Assert.Equal((!run1, !durations1), (run.IsOn(r.H.State.Self.Qualities), durations.IsOn(r.H.State.Self.Qualities))); // the model keeps it on top of the server's words
        Assert.True(options.Unsaved); // and it waits for the next block
    }

    [Fact]
    public void The_retail_UI_s_log_off_sends_the_waiting_block_first()
    {
        var r = new WorldActionRig();
        r.H.Describe(new PlayerDescriptionMsg { Options1 = Word1, Options2 = Word2 });
        var session = new View(r.H); // the log-off paths and the shell share the session view, which the end step keys its state by
        using var options = new GameOptions(session, r.H.Log);
        Assert.True(options.TrySet(PlayerOptionTable.SideBySideVitals, true));
        Assert.NotNull(Lifestone.Client.RetailUi.Panels.EndSessionRules.EndSession(session, null, r.H.Log, ActionSource.Client, "the test", out var refused));
        Assert.False(refused);
        r.Tick();

        Assert.Equal(
            [FakeSendKind.SetCharacterOptions, FakeSendKind.LogOff],
            r.H.Net.Kinds().Where(static k => k is FakeSendKind.SetCharacterOptions or FakeSendKind.LogOff)); // CPlayerSystem::LogOffCharacter: SaveToServer, then the log off
        Assert.Contains(r.H.Log.Lines, l => l.Contains($"goes at the log off (CPlayerSystem::LogOffCharacter 0x005642C0): 0x{Word1 | PlayerOptionTable.SideBySideVitals.Mask:X8}", StringComparison.Ordinal));
        Assert.False(options.Unsaved);
    }

    [Fact]
    public void A_quit_sends_the_waiting_block_first_and_still_cancels_everything_else()
    {
        // gmEpilogueUI calls CPlayerSystem::LogOffCharacter(1) (11.6096 0x005642C0): SaveToServer, then the immediate log off.
        var (r, options) = Rig();
        Assert.True(options.TrySet(PlayerOptionTable.SideBySideVitals, true));
        var talk = r.H.Api.Talk("bye", ActionSource.Ui);
        var quit = r.H.Api.Quit(ActionSource.Host);
        r.Tick();

        Assert.Equal(ActionOutcomeKind.Sent, quit.Outcome!.Value.Kind);
        Assert.Equal(
            [FakeSendKind.SetCharacterOptions, FakeSendKind.Quit],
            r.H.Net.Kinds().Where(static k => k is FakeSendKind.SetCharacterOptions or FakeSendKind.Quit));
        Assert.NotEqual(0u, Assert.Single(r.H.Net.OptionBlocks).Options1 & PlayerOptionTable.SideBySideVitals.Mask);
        Assert.False(options.Unsaved);
        Assert.Equal(ActionOutcomeKind.Cancelled, talk.Outcome!.Value.Kind);
        Assert.DoesNotContain(r.H.Net.Of(FakeSendKind.Talk), s => s.Text == "bye");

        var (idle, nothing) = Rig(); // nothing waits: a quit sends no block
        idle.H.Api.Quit(ActionSource.Host);
        idle.Tick();
        Assert.Empty(idle.H.Net.OptionBlocks);
        Assert.False(nothing.Unsaved);
    }

    [Fact]
    public void Every_log_off_sends_the_waiting_block_first_and_disposed_options_add_nothing()
    {
        var (r, options) = Rig();
        Assert.True(options.TrySet(PlayerOptionTable.SideBySideVitals, true));
        r.H.Api.LogOff(ActionSource.Host); // the autopilot's and the scenarios' log off: no retail UI step in between
        r.Tick();
        Assert.Equal(
            [FakeSendKind.SetCharacterOptions, FakeSendKind.LogOff],
            r.H.Net.Kinds().Where(static k => k is FakeSendKind.SetCharacterOptions or FakeSendKind.LogOff)); // CPlayerSystem::LogOffCharacter 0x005642C0: SaveToServer, then the log off
        Assert.NotEqual(0u, Assert.Single(r.H.Net.OptionBlocks).Options1 & PlayerOptionTable.SideBySideVitals.Mask);
        Assert.False(options.Unsaved);

        var (r2, gone) = Rig();
        Assert.True(gone.TrySet(PlayerOptionTable.SideBySideVitals, true));
        gone.Dispose();
        r2.H.Api.LogOff(ActionSource.Host);
        r2.Tick();
        Assert.Empty(r2.H.Net.OptionBlocks); // the shell's options are gone: their save is no longer run
        Assert.Single(r2.H.Net.Kinds(), static k => k == FakeSendKind.LogOff);
    }

    [Fact]
    public void An_option_at_its_value_sends_nothing_and_a_change_reads_back_at_once_to_every_reader()
    {
        var (r, options) = Rig();
        var seen = new List<string>();
        options.Changed += o => seen.Add(o.Name + "=" + options.Get(o));

        Assert.True(options.TrySet(PlayerOptionTable.SideBySideVitals, false)); // it is off already
        Assert.Empty(seen);
        Assert.Equal(0, options.SendCount);

        Assert.True(options.TrySet(PlayerOptionTable.SideBySideVitals, true));
        Assert.True(options.SideBySideVitals);
        Assert.True(r.H.State.Self.Qualities.SideBySideVitals); // the model's readers too, before any send
        Assert.Equal(["SideBySideVitals=True"], seen);
        r.Tick();
        Assert.True(options.SideBySideVitals);
        Assert.Empty(r.H.Net.OptionBlocks); // it waits for the next save
    }

    [Fact]
    public void An_option_with_no_client_effect_is_not_ghosted_and_is_named_once_per_option()
    {
        var (r, options) = Rig();
        var house = Option("DisableHouseRestrictionEffects"); // not built anywhere
        var allegiance = Option("HearAllegianceChat"); // its effect is the allegiance line's send
        Assert.False(house.Honoured);
        Assert.True(allegiance.Honoured);

        options.TrySet(house, !options.Get(house));
        options.TrySet(house, !options.Get(house));
        options.TrySet(allegiance, !options.Get(allegiance));
        options.TrySet(PlayerOptionTable.SideBySideVitals, true); // has an effect: no TODO
        r.Tick();

        var todos = r.H.Log.Lines.Where(static l => l.Contains("TODO(g6-option-effects)", StringComparison.Ordinal)).ToList();
        Assert.Contains(todos, static l => l.Contains("DisableHouseRestrictionEffects", StringComparison.Ordinal) && l.Contains("none's", StringComparison.Ordinal));
        Assert.Single(todos);
        Assert.DoesNotContain(r.H.Log.Lines, static l => l.Contains("ghosted", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_a_description_a_change_is_refused_at_once_and_claims_nothing()
    {
        var (r, options) = Rig(described: false); // retail's PlayerModule holds the words from the description on
        var run = Option("ToggleRun");
        var seen = new List<bool>();
        options.Changed += _ => seen.Add(options.Get(run));

        Assert.False(options.TrySet(run, true));
        r.Tick();

        Assert.False(options.Get(run));
        Assert.Empty(seen);
        Assert.Equal((0, false), (options.ChangeCount, options.Unsaved));
        Assert.Empty(r.H.Net.OptionBlocks);
        Assert.Contains(r.H.Log.Lines, static l => l.Contains("the options were not set: the player description has not arrived", StringComparison.Ordinal));
    }

    private sealed class View(ActionHarness h) : IGameSessionView
    {
        public GameState State => h.State;

        public IEventBus Events => h.R.Bus;

        public IActionApi Actions => h.Api;

        public PlayerTools Tools => null!;

        public SessionClock Clock => h.R.Clock;

        public ActionLog ActionLog => h.ActionLog;

        public LinkStats Link => default;
    }
}
