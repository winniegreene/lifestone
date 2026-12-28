using System.Collections.Immutable;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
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

    /// <summary>One Goldenback Tusker is his under the round and twenty together are not, and a pack is read again as a class is.</summary>
    [RequiresDatsFact]
    public void A_pack_is_read_together_and_again_when_his_buffs_change()
    {
        var his = new Walk(fixture);
        IReadOnlyList<(uint Wcid, int Count)> one = [(GoldenbackTusker, 1)], many = [(GoldenbackTusker, 20)];

        Assert.Null(his.Walls.WhyNotTogether(his.View, one));
        Assert.StartsWith("together on her from the pull lines her death chance with her heals is ", his.Walls.WhyNotTogether(his.View, many), StringComparison.Ordinal);

        his.Rig.State.Self.Qualities.Enchantments = [];
        Assert.Equal(his.Walls.WhyNotAlone(his.View, GoldenbackTusker)?.Replace("alone", "together", StringComparison.Ordinal), his.Walls.WhyNotTogether(his.View, one));
        Assert.NotNull(his.Walls.WhyNotTogether(his.View, one));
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

    /// <summary>
    /// A kind that may hold a shield is judged holding the most it may, by every caller of the measure: the walls read it alone and a pack of them together. The longest fight his stamina lasts, which the measure took before, made the Lich
    /// Lord a wall to him (0.0139 against the bar of 0.01) and shut the Halls of the Lost Light; ACE's own fight has him alive in every one of 2,000 against five of them (tools/fight-sim.ps1 matchup 1630).
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(1630u)] // the Lich Lord
    [InlineData(1404u)] // the Guardian of the Lost Light
    public void What_may_hold_a_shield_is_judged_holding_the_most_it_may(uint wcid)
    {
        var him = SwordsmanSheet.At(40, fixture.Dats);
        var tables = RatingTables.FromDats(fixture.Dats, string.Empty);
        GroupMember[] alone = [GroupMember.Of(him, Bestiary.Find(wcid)!, tables.Times, tables.Paces)];
        Assert.StartsWith(SwingLine.GearTodo, alone[0].Rating.Unrated, StringComparison.Ordinal);

        var fight = RatedSpotHer.Unbeatable(him, alone, tables.Times, tables.Paces);

        Assert.InRange(fight.DeathTailHealed, 0, GroundPickRule.DeathBar);
        Assert.True(double.IsFinite(fight.Seconds));
        Assert.StartsWith(SwingLine.GearTodo, KindRating.Of(him, Bestiary.Find(wcid)!).Unrated, StringComparison.Ordinal); // and no ground is picked by the least he does to it
    }

    /// <summary>
    /// With the buff bot's round on him nothing he goes to a ground of his ladder for is a wall, at the first level of that ground: a way in with one beside it has a plan. A Tusker Guard of the Barracks (1629) is one.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(20)]
    [InlineData(40)]
    public void What_he_hunts_on_his_ladder_is_no_wall_to_him(int level)
    {
        var him = SwordsmanSheet.Plain(level, fixture.Dats);
        var tables = RatingTables.FromDats(fixture.Dats, string.Empty);
        var targets = GroundCatalog.Get(LadderLoader.For(CharacterRole.Fighter).RungFor(level).GroundKey!).Targets;

        Assert.NotEmpty(targets);
        Assert.Equal(level == 40, targets.Any(t => t.Wcid == 1629));
        Assert.All(targets, t =>
        {
            Span<GroupMember> alone = [GroupMember.Of(him, Bestiary.Find(t.Wcid)!, tables.Times, tables.Paces)];
            Assert.InRange(RatedSpotHer.Unbeatable(him, alone, tables.Times, tables.Paces).DeathTailHealed, 0, GroundPickRule.DeathBar);
        });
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
            View = new View(_state);
            Walls.Install(View, fixture.Dats, Lines.Add);
        }

        public IGameSessionView View { get; }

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
