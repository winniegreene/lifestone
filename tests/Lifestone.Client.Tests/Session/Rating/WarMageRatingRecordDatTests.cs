using System.Security.Cryptography;
using System.Text;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// What the rating says to a war mage of every kind of the bestiary, recorded before it priced a swing: her sheet's file text, each bolt line, what each kind does to her, the fights with one to six on her, the spot ranking's kill
/// and the wall's verdict. Each subject is one SHA-256 over the bits of its numbers, so a change of the last bit moves it. A change meant for a role that swings leaves every row as it is. The synthetic sheet loses most fights,
/// which takes the longest sum, so its fights are those of one kind in 61.
/// </summary>
public sealed class WarMageRatingRecordDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresDatsTheory]
    [InlineData("level 81", "sheet", 1, "a049ae242f5c006ac67151289da27a738eb22ba692b1727efa30efe12461a5ac")]
    [InlineData("level 81", "lines", 1, "51f98464125d9b49ac71536e064b6476b3eaf49e71729d53e3329f3b3556b0e0")]
    [InlineData("level 81", "incoming", 1, "cf40024c9cb2187f85c3aa96002eb574561c9ad5313f138f2bc425dfefd51f8b")]
    [InlineData("level 81", "fights", 1, "28b000fa1cdb9cd7cfe3d88708fa4adc9b951690157ff806beec235c5553f405")]
    [InlineData("level 81", "kills", 1, "1694c03a5636074e70b991b57743a337d14252ce9d52ce751cabbfe09a7febe4")]
    [InlineData("level 81", "walls", 1, "c4bf2016b66fd363b726ecaba9909869dbbbe5cbc50dec62f13fc4a410d81a18")]
    [InlineData("synthetic", "sheet", 1, "fd19f4709394e264b96b678a62e5415bf5d7f9e344de3ca92f32005c6d0eb886")]
    [InlineData("synthetic", "lines", 1, "165ff8498a8bda55e3f51d75750fdf7e74465ac9d7e48a88e659c9e9b27b18a9")]
    [InlineData("synthetic", "incoming", 1, "a332077e31b5f00ae54ff12e34654dd4b53b618bcbb0d87da6a566dd60b26e86")]
    [InlineData("synthetic", "fights", 61, "6f5f9dc2ff241da1bee04e806c4d8431ce0f03b216726a621158d2137eb351af")]
    [InlineData("synthetic", "kills", 61, "1fd12ac338add543f1a591fafb72e0279ef8f17b43ca1705cafdcd9edf64718c")]
    [InlineData("synthetic", "walls", 61, "2b791914d8ba584dfd43edd503284143cfbcdf0bb3d5380e1bf9c6d18c682a4b")]
    public void Every_kind_is_rated_for_a_war_mage_as_it_was_recorded(string sheet, string subject, int every, string sha256)
    {
        var (her, body) = sheet == "synthetic"
            ? (RatingFixtures.Synthetic() with
            {
                Presses = [new FillLevel(0, 6, 60, 250, 3.0, BuffStatMods.StaminaToMana[5])],
                Revitalizes = [new BoostLevel(0, 6, 70, 250, 3.0, BuffStatMods.Revitalize[5])],
            }, new RatedBody("synthetic", 50) { RunSkill = 200, JumpSkill = 150, WarInitPlusRanks = 150 })
            : (RatingFixtures.Level81(fixture.Dats), new RatedBody("level 81", 81) { RunSkill = 339, JumpSkill = 150, WarInitPlusRanks = 236 });
        var read = RatingRecord.Of(her, body, subject, every, CreatureAttackTimes.For(fixture.Dats), CreaturePaces.For(fixture.Dats), HerTables.FromDats(fixture.Dats, string.Empty));
        Assert.True(read == sha256, $"the {sheet} sheet's {subject} moved: {read} (recorded {sha256})");
    }
}

/// <summary>A subject of the rating over the whole bestiary as one SHA-256 of the bits of its numbers, each number written by its name here: a field added to a record later moves nothing.</summary>
internal static class RatingRecord
{
    public static string Of(HerSheet her, RatedBody body, string subject, int every, CreatureAttackTimes times, CreaturePaces paces, HerTables tables)
    {
        using var bits = new MemoryStream();
        using var to = new BinaryWriter(bits, Encoding.UTF8);
        if (subject == "sheet")
        {
            to.Write(Encoding.UTF8.GetBytes(HerSheetJson.Write(her)));
        }
        else
        {
            foreach (var kind in Bestiary.All.OrderBy(k => k.Wcid).Where((_, i) => i % every == 0))
            {
                to.Write(kind.Wcid);
                Write(to, her, body, subject, kind, times, paces, tables);
            }
        }

        to.Flush();
        return Convert.ToHexStringLower(SHA256.HashData(bits.ToArray()));
    }

    private static void Write(BinaryWriter to, HerSheet her, RatedBody body, string subject, CreatureCapabilities kind, CreatureAttackTimes times, CreaturePaces paces, HerTables tables)
    {
        switch (subject)
        {
            case "lines":
                var lines = new BoltRating[KindRating.MostLines];
                var count = KindRating.AllLines(her, kind, lines);
                to.Write(count);
                foreach (var line in lines.Take(count))
                {
                    Write(to, line);
                }

                Write(to, KindRating.Of(her, kind));
                break;
            case "incoming":
                Write(to, Incoming.Of(her, kind, times, paces));
                Write(to, Incoming.Of(her, kind, times, paces, new FightExposure(20, 3)));
                break;
            case "fights":
                for (var n = 1; n <= RatedSpotHer.MostOfOneKind; n++)
                {
                    GroupMember[] pack = [GroupMember.Of(her, kind, times, paces, n)];
                    Write(to, GroupRating.Of(her, pack, FightStart.Full(her, RatedSpotHer.RetreatShare), 0.01));
                    RatedSpotHer.ForFight(her, pack, times, paces);
                    Write(to, pack[0].Rating);
                    Write(to, pack[0].Incoming);
                    Write(to, GroupRating.Of(her, pack, SessionStart.AtPullLines(her, pack, RatedSpotHer.RetreatShare), 0.01, 0.05));
                }

                break;
            case "kills":
                Write(to, RatedSpotHer.Of(her, body, [kind.Wcid], times, paces, tables, 0.01).Kills.GetValueOrDefault(kind.Wcid));
                break;
            case "walls":
                GroupMember[] alone = [GroupMember.Of(her, kind, times, paces)];
                var wall = RatedSpotHer.Unbeatable(her, alone, times, paces);
                Write(to, wall);
                to.Write(RatedSpotHer.Walls(in wall));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(subject), subject, "not a recorded subject");
        }
    }

    private static void Write(BinaryWriter to, in BoltRating r)
    {
        to.Write(r.Bolt.SpellId);
        to.Write(r.Vulnerable);
        Write(to, r.Resist, r.LandChance, r.MeanHit, r.HitVariance, r.CastsToKill, r.SecondsPerKill, r.ManaPerKill, r.XpPerKill, r.SecondsVariance, r.SecondsThird, r.XpPerSecond, r.DamagePerSecond(0.3));
    }

    private static void Write(BinaryWriter to, in KindRating r)
    {
        to.Write(r.Health);
        to.Write(r.Lines);
        to.Write(r.Unrated ?? "rated");
        Write(to, r.Best);
    }

    private static void Write(BinaryWriter to, in HitSide side) => Write(to, side.PerSecond, side.HitsPerSecond, side.MeanHit, side.SecondMoment, side.LargestHit, side.ThirdMoment);

    private static void Write(BinaryWriter to, in Incoming i)
    {
        Write(to, i.Melee);
        Write(to, i.Spells);
        to.Write(i.DamageType);
        to.Write(i.Derived);
        to.Write(i.Todo ?? "none");
        Write(to, i.P95Hit, i.PaceMetresPerSecond ?? -1, i.WakeMetres, i.VariancePerSecond, i.ThirdPerSecond);
    }

    private static void Write(BinaryWriter to, in GroupRating g)
    {
        to.Write((int)g.Verdict);
        to.Write(g.Trivial.IsTrivial);
        to.Write(g.Trivial.Reason ?? "not asked");
        to.Write(g.RaceLost);
        to.Write(g.Reason);
        Write(to, g.Seconds, g.HealthLost, g.HealthLostVariance, g.DeathTail, g.DeathTailHealed, g.HealCasts, g.ManaForKills, g.ManaLeft, g.Trivial.Damage, g.Trivial.Share);
    }

    private static void Write(BinaryWriter to, SpotKill? k)
    {
        if (k is null)
        {
            to.Write("no kill");
            return;
        }

        to.Write(k.Name);
        to.Write(k.Attackable);
        to.Write(k.FightsUnharmed);
        to.Write(k.RatedSpell ?? "none");
        Write(to, [.. k.Death]);
        Write(
            to,
            k.Xp,
            k.SecondsPerKill ?? -1,
            k.ReachMetres ?? -1,
            k.BoltMetresPerSecond ?? -1,
            k.RatedLandChance ?? -1,
            k.ManaPerKill ?? -1,
            k.LossPerKill ?? -1,
            k.HealthPerSecond ?? -1,
            k.ManaPerHealth ?? -1,
            k.ManaPerSecond ?? -1,
            k.PassiveHealth,
            k.PassiveMana,
            k.LevelMana,
            k.LevelHealth,
            k.RestSeconds() ?? -1,
            k.RestSeconds(3) ?? -1);
    }

    private static void Write(BinaryWriter to, params ReadOnlySpan<double> values)
    {
        foreach (var value in values)
        {
            to.Write(BitConverter.DoubleToInt64Bits(value));
        }
    }
}
