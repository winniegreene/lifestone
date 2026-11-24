using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Data.World;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// M6 live packs: the two rules of the packs as they really reach her, lifted out of the maps so the live fight calls the same functions (one owner, D139). The tick's numbers are the maps' own pins (docs/dungeon-maps.md, Checks:
/// ten that alert each other come back three at a time at 30 s a kill on a 60 s tick, six at 12 s) and the live logs' (cache/m7/maps/live-vs-sim.md: her 13 to 14 s a kill on the tusker grounds' one 60 s generator give 5).
/// </summary>
public sealed class PackRulesTests
{
    [Theory]
    [InlineData(30.0, 60.0, 10, 3)]
    [InlineData(12.0, 60.0, 10, 6)]
    [InlineData(13.0, 60.0, 10, 5)]
    [InlineData(14.0, 60.0, 10, 5)]
    [InlineData(61.0, 60.0, 10, 1)]
    [InlineData(10.0, 60.0, 2, 3)]
    public void The_tick_brings_back_her_kills_in_one_tick_and_one_more(double secondsPerKill, double tick, int pack, int most)
    {
        Assert.Equal(most, PackTick.Most(secondsPerKill, tick, pack));
        Assert.Equal(Math.Min(most, pack + 1), PackTick.Most([.. Enumerable.Repeat(secondsPerKill, pack)], tick));
    }

    [Fact]
    public void A_kill_of_no_known_seconds_never_fits()
    {
        Assert.Equal(2, PackTick.Most([20.0, double.PositiveInfinity, 20.0], 60.0));
    }

    [Fact]
    public void A_larger_burst_is_every_mix_of_that_many_with_the_target()
    {
        // Six at 20 s a kill on a 60 s tick: 3 fit, so 4 come back at once. The target (5, kind 'b') stays; the other three are every mix by kind of the rest (kind a: 1, 2; kind b: 3, 4; kind c: 6), each kind's members in id order.
        IReadOnlyCollection<int> pack = [1, 2, 3, 4, 5, 6];
        var kind = new Dictionary<int, char> { [1] = 'a', [2] = 'a', [3] = 'b', [4] = 'b', [5] = 'b', [6] = 'c' };
        // The kinds' figures here make 'a' the hardest at every count: with this few mixes that does not matter, every one is listed.
        var groups = PackTick.Bursts(pack, 5, 60.0, _ => 20.0, s => kind[s], k => k == 'a' ? [0.5, 0.9] : [0.0, 0.1], (a, b) => a.CompareTo(b), out var how);
        Assert.Equal(BurstMixes.Every, how);
        int[][] expected = [[5, 1, 2, 3], [5, 1, 2, 6], [5, 1, 3, 4], [5, 1, 3, 6], [5, 3, 4, 6]]; // aab, aac, abb, abc, bbc beside the target; one group a mix ([5, 1, 4, 6] is [5, 1, 3, 6]'s)
        Assert.Equal(expected, groups.Select(g => g.ToArray()).ToArray());
    }

    [Fact]
    public void A_burst_no_larger_than_the_tick_allows_is_the_whole_pack()
    {
        IReadOnlyCollection<int> pack = [1, 2, 3];
        Assert.Same(pack, Assert.Single(PackTick.Bursts(pack, 1, 60.0, _ => 13.0, s => s, _ => [], (a, b) => a.CompareTo(b), out var how)));
        Assert.Equal(BurstMixes.Whole, how);
    }

    [Fact]
    public void Past_the_most_mixes_only_those_no_swap_makes_harder_are_listed_and_past_that_none()
    {
        // The target (0) and ten others of ten kinds, 10 s a kill on a 55 s tick: five fit, so six come back at once, and the five beside the target are any of the ten: 252 mixes, more than PackTick.MostMixes.
        IReadOnlyCollection<int> pack = [.. Enumerable.Range(0, 11)];

        // Kind k's figures rise with k at every count, so each is at least as hard as every kind below it: the one mix no swap makes harder is the five hardest.
        var chain = PackTick.Bursts(pack, 0, 55.0, _ => 10.0, s => s, k => [k / 100.0, k / 50.0], (a, b) => a.CompareTo(b), out var how);
        Assert.Equal(BurstMixes.NoHarderSwap, how);
        Assert.Equal([0, 10, 9, 8, 7, 6], Assert.Single(chain));

        // Figures that cross for every pair (kind k is harder at one count and easier at the other than any kind above it): no swap is known to make a mix harder, so all 252 would stand, and the burst is cut.
        PackTick.Bursts(pack, 0, 55.0, _ => 10.0, s => s, k => [k / 100.0, (10 - k) / 100.0], (a, b) => a.CompareTo(b), out how);
        Assert.Equal(BurstMixes.Cut, how);
    }

    [Fact]
    public void A_creature_reaches_her_by_its_chase_or_by_a_clear_line_when_it_attacks_from_range()
    {
        var at = new CellFrame(0x57480142, default);
        var her = new CellFrame(0x57480143, default);
        Assert.True(PackReach.Reaches(new World(chases: true, clear: false), in at, in her, 1, ranged: false));
        Assert.True(PackReach.Reaches(new World(chases: false, clear: true), in at, in her, 1, ranged: true));
        Assert.False(PackReach.Reaches(new World(chases: false, clear: true), in at, in her, 1, ranged: false));

        var melee = new World(chases: false, clear: true);
        Assert.False(PackReach.Reaches(melee, in at, in her, 1, ranged: false));
        Assert.Equal(0, melee.ClearAsked); // a kind that does not attack from range pays no line sweep
    }

    private sealed class World(bool chases, bool clear) : IReachWorld
    {
        public int ClearAsked { get; private set; }

        public ShotBody Player => new(1.8f, 0.3f, 0.4f);

        public bool Clear(in CellFrame caster, in CellFrame target, uint wcid)
        {
            ClearAsked++;
            return clear;
        }

        public bool Chases(in CellFrame from, in CellFrame to, uint wcid) => chases;
    }
}
