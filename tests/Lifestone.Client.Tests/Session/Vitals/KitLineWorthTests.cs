using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Vitals;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// What the line he heals at is worth over a minute of a steady loss. The chance of every health is followed from tenth to tenth of a second, so nothing is drawn. The kits are ACE's (<c>Healer.cs</c> <c>DoSkillCheck</c>,
/// <c>GetHealAmount</c>), the hits come at random. docs/hazzard.md, "How he stays alive", holds the table.
/// </summary>
public sealed class KitLineWorthTests(ITestOutputHelper output)
{
    private const int Minute = 600, Kit = 23; // tenths; a kit's motion in a combat stance is RemedyTimes.KitInCombat

    /// <summary>His health, his Healing, and the boost and the share of his kit: at level 12 the Handy, at 20 the Gifted, at 40 the Peerless and the Gifted.</summary>
    private static readonly (int Health, int Healing, int Boost, double Share)[] Sheets = [(61, 77, 50, 1), (85, 100, 100, 1), (140, 160, 20, 1.75), (140, 160, 100, 1)];

    [Theory] // the loss as a share of what his kit gives; deaths in 100 minutes and the time he swings of 100, at the 60 % line alone and with the hits' luck over it
    [InlineData(0.08, 0.3, 91, 0.2, 92)]
    [InlineData(0.15, 2.8, 71, 0.5, 78)]
    [InlineData(0.25, 13.0, 42, 2.8, 57)]
    [InlineData(0.35, 29.9, 23, 8.7, 36)]
    public void The_line_over_the_hits_luck_saves_more_than_its_kits_cost(double loss, double diesAt60, double worthAt60, double dies, double worth)
    {
        var fights = Fights(loss);

        Assert.Equal((diesAt60, worthAt60), Mean(fights, f => Rule().LineFor(f.Loss, (uint)f.Health)));
        Assert.Equal((dies, worth), Mean(fights, f => Rule().LineFor(f.Loss, (uint)f.Health, f.Largest)));
    }

    [Fact]
    public void Fewer_spreads_of_luck_cost_more_in_deaths_and_more_of_them_more_in_kits()
    {
        var fights = new[] { 0.08, 0.15, 0.25, 0.35 }.SelectMany(Fights).ToList();
        var worth = new[] { 2.0, 3, 4, 5, 6 }.ToDictionary(s => s, s => fights.AsParallel().Average(f => Play(f, With(f, s)).Worth));
        output.WriteLine(string.Join(", ", worth.Select(w => $"{w.Key}: {w.Value:0.0}")));

        Assert.All(fights, f => Assert.Equal(Rule().LineFor(f.Loss, (uint)f.Health, f.Largest), With(f, FightEmergency.LuckSpreads), 9));
        Assert.Equal(FightEmergency.LuckSpreads, worth.MaxBy(w => w.Value).Key);

        static double With(Fight f, double spreads)
        {
            var expected = f.Loss * Kit / 10 * FightEmergency.SurvivedCasts;
            return Math.Max(Rule().LineFor(f.Loss, (uint)f.Health), Math.Min(f.Health * 0.85, expected + (spreads * Math.Sqrt(expected * f.Largest))));
        }
    }

    /// <summary>One sheet under one loss. The rows are by the health: where a tenth without a kit leaves him, where a kit does, and the tenths of the first so many he lives through.</summary>
    private sealed record Fight(int Health, double Loss, int Largest, double[][] Tenth, double[][] AfterKit, double[][] Lives);

    private static FightEmergency Rule()
    {
        var rule = new FightEmergency(60, 85, 10);
        rule.HealTakes(Kit / 10.0);
        return rule;
    }

    private static (double Deaths, double Worth) Mean(List<Fight> fights, Func<Fight, double> line)
    {
        var all = fights.AsParallel().Select(f => Play(f, line(f))).ToList();
        return (Math.Round(100 * all.Average(a => a.Dies), 1), Math.Round(all.Average(a => a.Worth)));
    }

    /// <summary>The chance that he dies within a minute from full health, and the time he swings of 100, where a death costs twelve minutes.</summary>
    private static (double Dies, double Worth) Play(Fight f, double line)
    {
        var goesOn = Math.Max(line, f.Health * 0.85);
        var (swings, kits) = (Rows(Minute + 1, f.Health), Rows(Minute + 1, f.Health));
        var (busy, free, alive) = (0.0, 0.0, 0.0);
        swings[0][f.Health] = 1;
        for (var t = 0; t < Minute; t++)
        {
            var (length, after) = (Math.Min(Kit, Minute - t), new double[f.Health + 1]);
            for (var h = 1; h <= f.Health; h++)
            {
                var heals = kits[t][h] + (h < line ? swings[t][h] : 0);
                if (heals > 0)
                {
                    busy += heals * f.Lives[length][h];
                    alive += length < Kit ? heals * (f.Lives[length][h] - f.Lives[length - 1][h]) : 0; // the minute ends before the kit does
                    Add(after, f.AfterKit[h], heals);
                }

                if (h >= line && swings[t][h] > 0)
                {
                    free += swings[t][h] * f.Lives[1][h];
                    Add(swings[t + 1], f.Tenth[h], swings[t][h]);
                }
            }

            for (var h = 1; h <= f.Health && length == Kit; h++)
            {
                (h < goesOn ? kits : swings)[t + Kit][h] += after[h];
            }
        }

        var dies = 1 - alive - swings[Minute].Sum() - kits[Minute].Sum();
        return (dies, 100 * free / (free + busy) / (1 + (12 * dies)));
    }

    private static List<Fight> Fights(double share) => [.. from s in Sheets from hit in new[] { 0.05, 0.15, 0.25 } select Make(s, share, (int)Math.Round(s.Health * hit))];

    private static Fight Make((int Health, int Healing, int Boost, double Share) his, double share, int largest)
    {
        var (missing, least) = (his.Health * 0.4, (int)Math.Round(largest / 3.0));
        double Chance(double lacks) => HealChance.Estimate(his.Healing, his.Boost, specialised: false, (int)Math.Round(lacks), inCombatMode: true);
        var loss = share * Math.Min(0.385 * his.Healing * his.Share, missing) * Chance(missing) / (Kit / 10.0); // of what a kit gives on the 60 % line: 20 to 50 %, twice that one time in ten
        var lost = Enumerable.Range(0, Kit + 1).Select(k => Lost(loss / ((least + largest) / 2.0) * k / 10, least, largest, his.Health)).ToArray();
        var healed = Rows(his.Health + 1, his.Health);
        for (var h = 1; h <= his.Health; h++)
        {
            var chance = Chance(his.Health - h);
            healed[h][h] += 1 - chance;
            for (var i = 0; i < 100; i++)
            {
                var gift = his.Healing * his.Share * (0.2 + (0.3 * (i + 0.5) / 100));
                healed[h][Math.Min(his.Health, h + (int)Math.Round(gift))] += chance * 0.009;
                healed[h][Math.Min(his.Health, h + (int)Math.Round(2 * gift))] += chance * 0.001;
            }
        }

        var (tenth, after, lives) = (Rows(his.Health + 1, his.Health), Rows(his.Health + 1, his.Health), Rows(Kit + 1, his.Health));
        for (var h = 1; h <= his.Health; h++)
        {
            for (var n = 0; n < h; n++)
            {
                tenth[h][h - n] = lost[1][n];
                Add(after[h], healed[h - n], lost[Kit][n]);
            }

            for (var k = 1; k <= Kit; k++)
            {
                lives[k][h] = lives[k - 1][h] + lost[k].Take(h).Sum();
            }
        }

        return new Fight(his.Health, loss, largest, tenth, after, lives);
    }

    /// <summary>The chance of each loss under his health from so many hits on average, every whole hit between the least and the largest as likely (Panjer's recursion for hits that come at random).</summary>
    private static double[] Lost(double hits, int least, int largest, int health)
    {
        var lost = new double[health];
        lost[0] = Math.Exp(-hits);
        for (var n = 1; n < health; n++)
        {
            for (var hit = least; hit <= Math.Min(n, largest); hit++)
            {
                lost[n] += hits * hit / n / (largest - least + 1) * lost[n - hit];
            }
        }

        return lost;
    }

    private static double[][] Rows(int count, int health) => [.. Enumerable.Range(0, count).Select(_ => new double[health + 1])];

    private static void Add(double[] to, double[] row, double times)
    {
        for (var i = 1; i < to.Length; i++)
        {
            to[i] += row[i] * times;
        }
    }
}
