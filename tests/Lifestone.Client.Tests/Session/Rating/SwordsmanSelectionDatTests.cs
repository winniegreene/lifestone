using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Net.Diagnostics;
using Lifestone.Tests.Shared;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>What the host's hunt selection makes of him from the first frame, with his hands as the server has shown them so far.</summary>
public sealed class SwordsmanSelectionDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const string Lodge = "tusker-lodge";
    private const uint Wand = 0x80000099, Mine = 0x80000098;

    private static readonly Kept s_maps = new(); // the Lodge's map takes seconds to build: once for the class

    /// <summary>A run that starts while he stands in his ground: his sword is not appraised yet, or a wand is in his hand. A sheet taken then has no swing, and its pick would be no hunt at all, which sends him home.</summary>
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_start_in_his_ground_rates_him_once_his_sword_is_in_his_hand_and_shown(bool wand)
    {
        var his = new Selection(fixture.Dats, output);
        var pack = his.State.Self.Inventory;
        var worn = pack.Equipped.ToArray();
        if (wand)
        {
            his.Rig.Has(Wand, "a wand", 50);
            pack.Replace([], [.. worn.Where(w => w.Guid is not (SwingRig.Sword or SwingRig.Shield)), new EquippedItem(Wand, (uint)EquipMask.Held, 0)], complete: true);
        }
        else
        {
            his.Rig.Has(Mine, "his sword", 50);
            pack.Replace([], [.. worn.Where(w => w.Guid != SwingRig.Sword), new EquippedItem(Mine, (uint)EquipMask.MeleeWeapon, 0)], complete: true);
        }

        his.Ticks(RatingPlay.HandsWaitSeconds / 2);
        Assert.Equal((0, null), (his.Passes, his.Hunt)); // nothing is said of him yet

        if (wand)
        {
            pack.Replace([], worn, complete: true);
        }
        else
        {
            var (top, offence, time) = SwingSimulatorTests.WeaponOf(12, "bot");
            his.Rig.Shows(Mine, SwingRig.Profile(top, time, offence), string.Empty, (47, 0x6));
        }

        his.Ticks(5);
        Assert.NotEmpty(his.Hunt!);
        Assert.Single(his.Lines, l => l.Contains("rating-pick: waits: ", StringComparison.Ordinal) && l.Contains("his sheet is read once that is over", StringComparison.Ordinal));
        Assert.DoesNotContain(his.Lines, l => l.Contains(RatingPlay.HandsTodo, StringComparison.Ordinal));
    }

    /// <summary>A line of his own pass lands while the wand is still in his hand: he is rated when the pass has given him his sword back, not with the wand.</summary>
    [RequiresDatsFact]
    public void A_line_that_lands_with_the_wand_in_his_hand_leaves_his_hunt_as_it_was()
    {
        var his = new Selection(fixture.Dats, output);
        var pack = his.State.Self.Inventory;
        var worn = pack.Equipped.ToArray();
        his.Ticks(5);
        var before = his.Hunt!;
        Assert.NotEmpty(before);

        his.Rig.Has(Wand, "a wand", 50);
        pack.Replace([], [.. worn.Where(w => w.Guid is not (SwingRig.Sword or SwingRig.Shield)), new EquippedItem(Wand, (uint)EquipMask.Held, 0)], complete: true);
        var q = his.State.Self.Qualities;
        q.Enchantments = q.Enchantments.Add(q.Enchantments[0] with { SpellId = 211, SpellCategory = 9999 });
        his.Ticks(5);
        Assert.Equal(before, his.Hunt);

        pack.Replace([], worn, complete: true);
        his.Ticks(5);
        Assert.Equal(before, his.Hunt);
        Assert.Equal(2, his.Passes); // the start's and the one after his sword was back
    }

    /// <summary>
    /// The bot's round near its end. In town a hunt outlasts what is under the re-buff margin, so he is rated without it, and on nothing the Lodge is no hunt for him at this level. In the Lodge it serves him to the margin at which a
    /// fight recasts without a lull. One line by his own hand counts past its end, since his mana renews it. A whole round by his own hand does not, however long it lasts: every line of it ends within the hunt, and his pool pays for one.
    /// Nobody renews another's round for one who <paramref name="asks"/> no bot, so in town it has to last until he is home again.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(true, 60, "the bot's", false)]
    [InlineData(true, 400, "the bot's", true)]
    [InlineData(true, 60, "one his", true)]
    [InlineData(true, 400, "his", false)]
    [InlineData(false, 60, "the bot's", true)]
    [InlineData(false, 20, "the bot's", false)]
    [InlineData(false, 60, "his", true)]
    [InlineData(false, 20, "his", false)]
    [InlineData(true, 400, "the bot's", false, false)]
    [InlineData(true, 2800, "the bot's", true, false)]
    [InlineData(false, 400, "the bot's", true, false)]
    public void A_round_about_to_end_is_no_part_of_his_pick(bool atHome, double left, string whose, bool hunts, bool asks = true)
    {
        var his = new Selection(fixture.Dats, output, atHome, asks);
        his.Ticks(5);
        var before = his.Hunt!;
        Assert.NotEmpty(before);

        his.Round(left, whose);
        his.Ticks(5);
        Assert.Equal(2, his.Passes);
        Assert.Equal(hunts ? before : null, his.Hunt);
        Assert.Equal(hunts ? 0 : 1, his.Lines.Count(l => l.Contains(string.Create(CultureInfo.InvariantCulture, $"are another's and end within {(!atHome ? 30 : asks ? 300 : 2700)} s: this pick counts none of them"), StringComparison.Ordinal)));
    }

    /// <summary>Nothing on him changes but the time the round has left: he is rated again when it comes under the margin, and leaves while it still stands.</summary>
    [RequiresDatsFact]
    public void A_round_that_runs_down_in_his_ground_ends_the_hunt_before_it_is_gone()
    {
        var his = new Selection(fixture.Dats, output);
        his.Ticks(5);
        his.Round(35, "the bot's");
        his.Ticks(3);
        Assert.NotEmpty(his.Hunt!);
        var passes = his.Passes;

        his.Ticks(6);
        Assert.Equal((passes + 1, null), (his.Passes, his.Hunt));
    }

    /// <summary>His hunt is told, with the kinds, the largest pull he survives there. <c>fight_rated_pulls = off</c> takes the rule from both: his ground is rated with every pull of it, and his hunt has no limit.</summary>
    [RequiresDatsFact]
    public void The_hunt_is_told_the_largest_pull_its_ground_was_rated_with()
    {
        var his = new Selection(fixture.Dats, output);
        his.Ticks(5);
        Assert.NotEmpty(his.Hunt!);
        Assert.Equal((7, 7), (his.Rated!.LargestPull, his.Pull));

        var any = new Selection(fixture.Dats, output, setting: $"{AutopilotSettingsFile.FightRatedPullsKey} = off");
        any.Ticks(5);
        Assert.NotEmpty(any.Hunt!);
        Assert.Equal((null, null), (any.Rated!.LargestPull, any.Pull));
    }

    /// <summary>His sword is never shown: the wait ends by name, he is rated as he stands, and the answer that comes after all rates him again.</summary>
    [RequiresDatsFact]
    public void A_sword_that_is_never_shown_ends_the_wait_by_name()
    {
        var his = new Selection(fixture.Dats, output);
        var pack = his.State.Self.Inventory;
        his.Rig.Has(Mine, "his sword", 50);
        pack.Replace([], [.. pack.Equipped.Where(w => w.Guid != SwingRig.Sword), new EquippedItem(Mine, (uint)EquipMask.MeleeWeapon, 0)], complete: true);

        his.Ticks(RatingPlay.HandsWaitSeconds + 5);
        Assert.Equal((1, null), (his.Passes, his.Hunt)); // rated, and no hunt for him
        Assert.Single(his.Lines, l => l.Contains(RatingPlay.HandsTodo, StringComparison.Ordinal));

        var (top, offence, time) = SwingSimulatorTests.WeaponOf(12, "bot");
        his.Rig.Shows(Mine, SwingRig.Profile(top, time, offence), string.Empty, (47, 0x6));
        his.Ticks(5);
        Assert.NotEmpty(his.Hunt!);
    }

    /// <summary>The selection over a run on the Lodge, the one ground his settings leave open, with him standing in it at level 12.</summary>
    private sealed class Selection : ILogSink
    {
        private readonly ITestOutputHelper _output;
        private readonly AutopilotOptions _options;
        private readonly LiveHuntSelection _selection;
        private readonly View _view;

        public Selection(DatSet dats, ITestOutputHelper output, bool atHome = false, bool asks = true, string setting = "")
        {
            _output = output;
            var world = new AutopilotRig.ApWorld(Lodge, output, atHome: atHome);
            var settings = AutopilotSettingsFile.Parse($"[Settings]\nplays_as = fighter\n{setting}\n[Grounds]\n{string.Join('\n', GroundCatalog.All.Select(g => $"{g.Key} = {(g.Key == Lodge ? "auto" : "never")}"))}\n").Settings;
            var rules = AutopilotGroundRules.Of("Autopilot-Test.ini", settings);
            _options = new AutopilotOptions { CharacterPolicy = rules.Policy, Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, GroundRules = rules, BuffBot = asks };
            var logic = new AutopilotHostLogic(carry => new AutopilotScenario(carry.Remaining(_options), world.Factory, world.Context(), null, null, carry.Seed), this, _options, world.Ground);
            logic.Toggle(world.Trip.View);
            logic.Tick(world.Trip.View, world.Now);

            Rig = new SwingRig(dats, world.Trip.View.State.Self.Position!.Value.CellId);
            Rig.Magic = Rig.Magic with { Mana = 88 }; // what he has at level 32
            Rig.IsWhole(12);
            State.Policy = rules.Policy;
            State.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 12;
            _view = new View(State);
            var desk = new RatingDesk(dats, s_maps, string.Empty, this, (_, _) => throw new InvalidOperationException("no outfit search here"), TimeProvider.System, (_, work) => { work(); return Task.CompletedTask; });
            _selection = new LiveHuntSelection(_options, logic, desk, this, TimeProvider.System);
            if (atHome)
            {
                _options.FirstPick.Hold(Now, Lodge); // the first departure from town asks the first pick
            }
        }

        public SwingRig Rig { get; }

        public GameState State => Rig.State;

        public double Now => _view.Clock.Now;

        public List<string> Lines { get; } = [];

        /// <summary>What his fight may hunt in the Lodge, or null when no pass gave him a hunt there.</summary>
        public IReadOnlySet<uint>? Hunt => _options.FirstPick.HuntKinds(Lodge);

        /// <summary>The largest pull his fight goes to there.</summary>
        public int? Pull => _options.FirstPick.PullFor(Lodge);

        public RatedGround? Rated => _options.FirstPick.LastSaid(Lodge)?.Row;

        /// <summary>How many passes were made to their end.</summary>
        public int Passes => Lines.Count(l => l.StartsWith("rating-pick: candidates: ", StringComparison.Ordinal));

        /// <summary>Every line on him has this long left, and is the bot's or his own; with "one his" only the first has, by his own hand.</summary>
        public void Round(double left, string whose)
        {
            var q = State.Self.Qualities;
            q.SetActiveEnchantments([.. q.ActiveEnchantments.Select((a, i) => whose == "one his" && i > 0 ? a : new ActiveEnchantment(whose != "the bot's" ? a.Enchantment with { Caster = State.Self.Guid } : a.Enchantment, Now + left - a.Enchantment.Duration))]);
        }

        public void Ticks(double seconds)
        {
            const double Frame = 0.25;
            for (var at = 0.0; at < seconds; at += Frame)
            {
                _view.Time.Advance(TimeSpan.FromSeconds(Frame));
                _selection.Tick(_view);
            }
        }

        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields)
        {
            Lines.Add(message);
            _output.WriteLine(message);
        }
    }

    private sealed class Kept : IRatingStore
    {
        private readonly Dictionary<string, string> _texts = [];

        public string? Read(string name) => _texts.GetValueOrDefault(name);

        public void Write(string name, string text) => _texts[name] = text;
    }

    private sealed class View : IGameSessionView
    {
        public View(GameState state) => (State, Clock) = (state, new SessionClock(Time));

        public ManualTimeProvider Time { get; } = new();

        public GameState State { get; }

        public SessionClock Clock { get; }

        public IEventBus Events => throw new NotSupportedException();

        public IActionApi Actions => throw new NotSupportedException();

        public PlayerTools Tools => throw new NotSupportedException();

        public ActionLog ActionLog => throw new NotSupportedException();

        public LinkStats Link => throw new NotSupportedException();
    }
}
