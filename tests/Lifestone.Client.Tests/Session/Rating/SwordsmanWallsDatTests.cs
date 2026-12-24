using System.Collections.Immutable;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Data.Tests;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>The walls of his walks' plans as a run reads them (<see cref="UnbeatableWalls"/>), over his live state.</summary>
public sealed class SwordsmanWallsDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Tusker = 0x80000201, Bandit = 0x80000202, Wand = 0x80000099;
    private const uint GoldenbackTusker = 235, BanditClass = 11499;

    /// <summary>What he beats with the buff bot's round on him he may not beat when it has lapsed, and beats again after the next: a class is read again whenever his buffs change.</summary>
    [RequiresDatsFact]
    public void A_wall_is_read_again_when_his_buffs_change()
    {
        var his = new Walk(fixture);
        var round = his.Rig.State.Self.Qualities.Enchantments;
        Assert.False(his.Walled(Tusker));

        his.Rig.State.Self.Qualities.Enchantments = [];
        Assert.True(his.Walled(Tusker));
        Assert.Contains(his.Walls.WalledNow(), w => w.Guid == Tusker);

        his.Rig.State.Self.Qualities.Enchantments = round;
        Assert.False(his.Walled(Tusker));
        Assert.Empty(his.Walls.WalledNow());
        Assert.Single(his.Lines, l => l.StartsWith("aggro: wall: ", StringComparison.Ordinal));
    }

    /// <summary>With the wand of a buff pass in his hand he has no swing, and nothing he meets then is judged by it: what was read before stands, and a class he meets first is read when his sword is back.</summary>
    [RequiresDatsFact]
    public void Nothing_is_read_of_him_while_a_wand_is_in_his_hand()
    {
        var his = new Walk(fixture);
        var pack = his.Rig.State.Self.Inventory;
        var worn = pack.Equipped.ToArray();
        his.Rig.Has(Wand, "a wand", 50);
        pack.Replace([], [.. worn.Where(w => w.Guid is not (SwingRig.Sword or SwingRig.Shield)), new EquippedItem(Wand, (uint)EquipMask.Held, 0)], complete: true);

        Assert.False(his.Walled(Tusker));
        Assert.Empty(his.Lines);

        pack.Replace([], worn, complete: true);
        his.Rig.State.Self.Qualities.Enchantments = [];
        Assert.True(his.Walled(Tusker));
        pack.Replace([], [.. worn.Where(w => w.Guid is not (SwingRig.Sword or SwingRig.Shield)), new EquippedItem(Wand, (uint)EquipMask.Held, 0)], complete: true);
        Assert.True(his.Walled(Tusker));
    }

    /// <summary>A Bandit may hold armour or a shield, so no figure of his kill is known. What it does to him is less than he regains: it is no wall.</summary>
    [RequiresDatsFact]
    public void A_kind_that_never_wears_him_down_is_no_wall_for_want_of_a_kill_figure()
    {
        Assert.False(new Walk(fixture).Walled(Bandit));
    }

    private sealed class Walk
    {
        private readonly GameState _state;

        public Walk(DatSetFixture fixture)
        {
            Rig = new SwingRig(fixture.Dats);
            Rig.IsWhole(12);
            _state = Rig.State;
            _state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 12;
            Rig.Meets(Tusker, GoldenbackTusker, "Goldenback Tusker", 30);
            Rig.Meets(Bandit, BanditClass, "Bandit", 30);
            var desk = new RatingDesk(fixture.Dats, null, string.Empty, new RecordingLogSink(), (_, _) => throw new InvalidOperationException("no outfit search here"), TimeProvider.System, (_, work) => { work(); return Task.CompletedTask; });
            desk.MakeTables();
            OutfitScoreDesk.For(_state).Rating = desk;
            Walls = new JourneyFacts().Walls;
            Walls.Install(new View(_state), fixture.Dats, Lines.Add);
        }

        public SwingRig Rig { get; }

        public UnbeatableWalls Walls { get; }

        public List<string> Lines { get; } = [];

        /// <summary>The next plan's read of the creature.</summary>
        public bool Walled(uint guid) => _state.Objects.TryGet(guid, out var o) && _state.Objects.WalkAwareness.Reader!(o).Unbeatable;
    }

    private sealed class View(GameState state) : IGameSessionView
    {
        public GameState State => state;

        public SessionClock Clock { get; } = new(new ManualTimeProvider());

        public IEventBus Events => throw new NotSupportedException();

        public IActionApi Actions => throw new NotSupportedException();

        public PlayerTools Tools => throw new NotSupportedException();

        public ActionLog ActionLog => throw new NotSupportedException();

        public LinkStats Link => throw new NotSupportedException();
    }
}
