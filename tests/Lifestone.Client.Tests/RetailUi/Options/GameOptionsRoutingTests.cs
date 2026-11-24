using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.RetailUi.Options;

/// <summary>
/// How an option change goes to the server (docs/retail-ui.md section 21.8; <c>PlayerOptionPage::SaveCurrentValues</c> 0x004F3370, <c>CPlayerModule::OnChanged</c> 0x0059B8F0): an auto-save
/// option as GameAction 0x0005, the rest set at once and carried by the next 0x01A1, the fellowship exclusion's implied change first, and the overlay held over several sends.
/// </summary>
public sealed class GameOptionsRoutingTests
{
    private const uint Word1 = PlayerOptionTable.DefaultWord1;
    private const uint Word2 = PlayerOptionTable.DefaultWord2;

    private static (WorldActionRig Rig, GameOptions Options) Rig(uint one = Word1, uint two = Word2)
    {
        var r = new WorldActionRig();
        r.H.Describe(new PlayerDescriptionMsg { Options1 = one, Options2 = two });
        return (r, new GameOptions(new View(r.H), r.H.Log));
    }

    private static PlayerOptionDef Option(string name) => PlayerOptionTable.ByName(name)!;

    [Fact]
    public void An_auto_save_option_goes_alone_as_0x0005_and_a_plain_one_in_the_block()
    {
        var (r, options) = Rig();
        Assert.True(options.TrySet(PlayerOptionTable.AutoRepeatAttack, false));
        r.Tick();
        Assert.Equal([(0x00u, false)], r.H.Net.SingleOptions);
        Assert.Empty(r.H.Net.OptionBlocks);
        Assert.Equal((1, 0), (options.SingleSendCount, options.SendCount));
        Assert.False(options.Get(PlayerOptionTable.AutoRepeatAttack));
        Assert.Equal(Word1 & ~PlayerOptionTable.AutoRepeatAttack.Mask, r.H.State.Self.Qualities.CharacterOptions1); // the model applied the one bit

        Assert.True(options.TrySet(PlayerOptionTable.ToggleRun, false));
        r.Tick();
        Assert.Single(r.H.Net.SingleOptions);
        Assert.Empty(r.H.Net.OptionBlocks); // set, and waiting for the block
        Assert.True(options.SaveToServer(force: false));
        r.Tick();
        var block = Assert.Single(r.H.Net.OptionBlocks);
        Assert.Equal(Word1 & ~PlayerOptionTable.AutoRepeatAttack.Mask & ~PlayerOptionTable.ToggleRun.Mask, block.Options1);
        Assert.Contains(r.H.Log.Lines, static l => l.Contains("AutoRepeatAttack is off; sent in GameAction 0x0005", StringComparison.Ordinal));
        Assert.Contains(r.H.Log.Lines, static l => l.Contains("ToggleRun is off; set, to go in the next GameAction 0x01A1", StringComparison.Ordinal));
    }

    [Fact]
    public void A_mixed_apply_sends_the_singles_and_the_next_apply_one_block_with_the_final_words()
    {
        var (r, options) = Rig();
        Assert.True(options.Apply([(PlayerOptionTable.ToggleRun, false), (PlayerOptionTable.ShowCloak, false), (PlayerOptionTable.ShowHelm, false), (PlayerOptionTable.PersistentAtDay, true)]));
        Assert.Empty(r.H.Net.SingleOptions); // nothing leaves before the tick
        r.Tick();
        Assert.Empty(r.H.Net.OptionBlocks);
        Assert.True(options.Apply([]));
        r.Tick();
        Assert.Equal(
            [FakeSendKind.SetSingleCharacterOption, FakeSendKind.SetSingleCharacterOption, FakeSendKind.SetCharacterOptions],
            r.H.Net.Kinds().Where(static k => k is FakeSendKind.SetSingleCharacterOption or FakeSendKind.SetCharacterOptions));
        Assert.Equal([(0x32u, false), (0x2Fu, false)], r.H.Net.SingleOptions);
        var block = Assert.Single(r.H.Net.OptionBlocks);
        Assert.Equal(Word1 & ~PlayerOptionTable.ToggleRun.Mask, block.Options1);
        Assert.Equal((Word2 & ~PlayerOptionTable.ShowCloak.Mask & ~PlayerOptionTable.ShowHelm.Mask) | PlayerOptionTable.PersistentAtDay.Mask, block.Options2);
        Assert.Equal((block.Options1, block.Options2), (r.H.State.Self.Qualities.CharacterOptions1, r.H.State.Self.Qualities.CharacterOptions2));
    }

    [Fact]
    public void Defaults_from_an_odd_state_send_one_single_per_changed_auto_save_row_and_one_block()
    {
        var (r, options) = Rig(one: 0, two: 0);
        var changes = PlayerOptionTable.All.Select(static o => (o, o.Default)).ToList();
        Assert.True(options.Apply(changes));
        r.Tick();
        Assert.Empty(r.H.Net.OptionBlocks);
        Assert.True(options.Apply([]));
        r.Tick();
        var autoOn = PlayerOptionTable.All.Where(static o => o.AutoSave && o.Default).Select(static o => o.Id).ToList();
        Assert.Equal(autoOn, r.H.Net.SingleOptions.Select(static s => s.Option));
        Assert.All(r.H.Net.SingleOptions, static s => Assert.True(s.Value));
        var block = Assert.Single(r.H.Net.OptionBlocks);
        Assert.Equal(Word1, block.Options1);
        var pageDefaults = PlayerOptionTable.All.Aggregate(0u, static (w, o) => o.Word == 2 && o.Default ? w | o.Mask : w);
        Assert.Equal(pageDefaults, block.Options2); // retail's defaults (GetDefaultOptionValue 0x005D3A30); the off-page options were not in the Apply
    }

    [Fact]
    public void Turning_ignore_fellowship_on_turns_auto_accept_off_and_sends_that_first()
    {
        var auto = PlayerOptionTable.FellowshipAutoAcceptRequests;
        var ignore = PlayerOptionTable.IgnoreFellowshipRequests;
        var (r, options) = Rig(one: (Word1 | auto.Mask) & ~ignore.Mask);
        var seen = new List<string>();
        options.Changed += o => seen.Add(o.Name + "=" + options.Get(o));

        Assert.True(options.TrySet(ignore, true));
        Assert.Equal(["FellowshipAutoAcceptRequests=False", "IgnoreFellowshipRequests=True"], seen);
        r.Tick();
        Assert.Equal([(0x12u, false), (0x02u, true)], r.H.Net.SingleOptions);
        Assert.Empty(r.H.Net.OptionBlocks);

        seen.Clear();
        Assert.True(options.TrySet(auto, true));
        r.Tick();
        Assert.Equal([(0x12u, false), (0x02u, true), (0x02u, false), (0x12u, true)], r.H.Net.SingleOptions);
        Assert.False(options.Get(ignore));
        Assert.True(options.Get(auto));
    }

    [Fact]
    public void With_two_sends_in_one_apply_readers_never_see_the_half_applied_words_and_are_told_once()
    {
        var auto = PlayerOptionTable.FellowshipAutoAcceptRequests;
        var ignore = PlayerOptionTable.IgnoreFellowshipRequests;
        var (r, options) = Rig(one: (Word1 | auto.Mask) & ~ignore.Mask);
        var seen = new List<string>();
        var reads = new List<(bool Auto, bool Ignore)>();
        options.Changed += o => seen.Add(o.Name);
        r.H.R.Bus.Subscribe<QualitiesChanged>((in QualitiesChanged _) => reads.Add((options.Get(auto), options.Get(ignore))));

        Assert.True(options.TrySet(ignore, true));
        seen.Clear();
        r.Tick();
        Assert.Equal(2, reads.Count); // one publish per send
        Assert.All(reads, static x => Assert.Equal((false, true), x)); // never the interim (false, false)
        Assert.Equal(["FellowshipAutoAcceptRequests", "IgnoreFellowshipRequests"], seen.Order()); // told once each (in table order), when the model held both
    }

    [Fact]
    public void A_refused_send_changes_nothing_and_an_off_page_option_is_told()
    {
        var r0 = new WorldActionRig(present: false);
        var refused = new GameOptions(new View(r0.H), r0.H.Log);
        Assert.True(refused.TrySet(PlayerOptionTable.AutoRepeatAttack, true)); // an auto-save option goes to the Action API: not in the world, refused with the tick
        r0.Tick();
        Assert.Empty(r0.H.Net.SingleOptions);
        Assert.False(refused.Get(PlayerOptionTable.AutoRepeatAttack));

        // In the world before the description the single option goes (retail's player module sends it whenever it exists; the message carries no word).
        var early = new WorldActionRig();
        var before = new GameOptions(new View(early.H), early.H.Log);
        Assert.True(before.TrySet(PlayerOptionTable.LockUI, true));
        early.Tick();
        Assert.Equal([(0x33u, true)], early.H.Net.SingleOptions);
        Assert.True(before.Get(PlayerOptionTable.LockUI));

        // A change that waits for the 0x01A1 needs both words: before the description it is refused at once, and nothing is set.
        var vitals = before.Get(PlayerOptionTable.SideBySideVitals);
        var changes = before.ChangeCount;
        Assert.False(before.TrySet(PlayerOptionTable.SideBySideVitals, !vitals));
        Assert.Equal((vitals, false, changes), (before.Get(PlayerOptionTable.SideBySideVitals), before.Unsaved, before.ChangeCount));
        Assert.Contains(early.H.Log.Lines, static l => l.Contains("the options were not set: the player description has not arrived", StringComparison.Ordinal));
        early.Tick();
        Assert.Empty(early.H.Net.OptionBlocks);

        var (r, options) = Rig();
        var seen = new List<string>();
        options.Changed += o => seen.Add(o.Name);
        Assert.True(options.TrySet(PlayerOptionTable.UseMouseTurning, true));
        r.Tick();
        Assert.Equal([(0x31u, true)], r.H.Net.SingleOptions);
        Assert.Equal(["UseMouseTurning", "UseMouseTurning"], seen); // at the Apply, and again once the model holds it
        Assert.DoesNotContain(r.H.Log.Lines, static l => l.Contains("TODO(g6-option-effects)", StringComparison.Ordinal)); // retail's client only stores and sends it
    }

    [Fact]
    public void The_single_option_action_is_refused_for_an_unknown_id()
    {
        var (r, _) = Rig();
        var handle = r.H.Api.SetCharacterOption(0x34, true, ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, handle.Outcome!.Value.Kind);
        Assert.Contains("unknown option id", handle.Outcome!.Value.Detail, StringComparison.Ordinal);
        Assert.Empty(r.H.Net.SingleOptions);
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
