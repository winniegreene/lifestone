using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The gear the swordsman finds, from the corpse to the counter (docs/hazzard.md, "What he wears"): the loot, the trip's gear phase, its keep and its sale ask one judge, his own fight on the ground of his level.
/// </summary>
public sealed partial class ResupplyStationTests
{
    /// <summary>
    /// What becomes of a piece he finds at levels 10, 20, 30, 40 and 60. W: the loot and the gear phase call it better, the keep holds it to wear, no vendor is offered it, and he wears it when the trip is done. P: they call it better,
    /// but it covers less than his hauberk, so the keep holds it until another piece covers the rest. -: neither calls it better, and it is sold.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> HisVerdicts = new Dictionary<string, string>
    {
        [LootRows.Hauberk.Name] = "WWWWW",
        [LootRows.ShirtOfMail.Name] = "PPPPP",
        [LootRows.Bracers.Name] = "PPPPP",
        [LootRows.AncientGauntlets.Name] = "---WW",
        [LootRows.PlateGauntlets.Name] = "WWWWW",
        [LootRows.StuddedBoots.Name] = "-W---",
        [LootRows.LeatherBoots.Name] = "-----",
        [LootRows.Helm.Name] = "WWWWW",
        [LootRows.PoetsShirt.Name] = "WWWWW",
        [LootRows.ProwessRing.Name] = "WWWWW",
        [LootRows.ManaBangle.Name] = "-----",
        [LootRows.ManaNecklace.Name] = "-----",
        [LootRows.QuicknessRing.Name] = "-----",
    };

    [RequiresDatsTheory]
    [InlineData(10)]
    [InlineData(20)]
    [InlineData(30)]
    [InlineData(40)]
    [InlineData(60)]
    public void Each_caller_judges_a_found_piece_by_his_fight(int level)
    {
        using var dats = DatSet.Open();
        var world = new GearWorld(dats);
        var at = Array.IndexOf([10, 20, 30, 40, 60], level);
        var read = new Dictionary<string, string>();
        foreach (var piece in LootRows.All)
        {
            var trip = new GearTrip(world, level);
            var found = trip.Finds(piece);
            var better = trip.CallsBetter(piece);
            trip.Runs();
            read[piece.Name] = (found, better, trip.Kept(piece), trip.Sold(piece), trip.Wears(piece)) switch
            {
                (true, true, GearKeepReason.Worn, false, true) => "W",
                (true, true, GearKeepReason.Spare, false, false) => "P",
                (false, false, null, true, false) => "-",
                var other => other.ToString(),
            };
            Assert.Equal(0u, trip.Bare);
        }

        Assert.Equal(HisVerdicts.ToDictionary(v => v.Key, v => v.Value[at].ToString()), read);
    }

    /// <summary>
    /// The same pieces and a war mage in her robe, at levels 10, 30 and 60: what becomes of each, and the equipment points it gains her where the gear phase calls it better. Left: the loot does not take it for her.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> HerVerdicts = new Dictionary<string, string>
    {
        [LootRows.Hauberk.Name] = "left, kept; left, kept; left, kept",
        [LootRows.ShirtOfMail.Name] = "left, kept; left, kept; left, kept",
        [LootRows.Bracers.Name] = "left, kept; left, kept; kept 266.2",
        [LootRows.AncientGauntlets.Name] = "left, sold; left, sold; worn 13.6",
        [LootRows.PlateGauntlets.Name] = "worn 11.7; worn 11.7; worn 11.7",
        [LootRows.StuddedBoots.Name] = "worn 10.5; worn 10.5; worn 10.5",
        [LootRows.LeatherBoots.Name] = "worn 9.4; worn 9.4; worn 9.4",
        [LootRows.Helm.Name] = "kept 566.2; left, kept; kept 566.2",
        [LootRows.PoetsShirt.Name] = "sold 101.3; sold 101.3; sold 101.3",
        [LootRows.ProwessRing.Name] = "worn 603.6; worn 603.6; worn 603.6",
        [LootRows.ManaBangle.Name] = "worn 392.7; worn 392.7; worn 392.7",
        [LootRows.ManaNecklace.Name] = "left, sold; worn 0.8; worn 0.8",
        [LootRows.QuicknessRing.Name] = "left, sold; worn 0.8; worn 0.8",
    };

    /// <summary>A mage's gear is judged by her points and her hour. No rule of the swordsman's moves a verdict or a point of hers.</summary>
    [RequiresDatsFact]
    public void A_mages_gear_is_judged_by_her_own_points()
    {
        using var dats = DatSet.Open();
        var world = new GearWorld(dats);
        string Verdict(int level, HandItem piece)
        {
            var trip = new GearTrip(world, level, mage: true);
            var found = trip.Finds(piece);
            var gain = trip.Says(piece).UpgradeGain;
            trip.Runs();
            return string.Create(CultureInfo.InvariantCulture, $"{(found ? string.Empty : "left, ")}{(trip.Wears(piece) ? "worn" : trip.Sold(piece) ? "sold" : "kept")}{(gain is null ? string.Empty : " ")}{gain:0.0}");
        }

        Assert.Equal(HerVerdicts, LootRows.All.ToDictionary(p => p.Name, p => string.Join("; ", new[] { 10, 30, 60 }.Select(level => Verdict(level, p)))));
    }

    /// <summary>A shirt of mail and a pair of bracers cover together what his plate hauberk covers. The hauberk then comes off, and since no vendor pays for it and ACE lets nobody drop it, it goes back to the man who gave it.</summary>
    [RequiresDatsTheory]
    [InlineData(10)]
    [InlineData(40)]
    public void A_better_set_takes_the_place_of_his_plate_once_no_part_is_left_bare(int level)
    {
        using var dats = DatSet.Open();
        var trip = new GearTrip(new GearWorld(dats), level);
        trip.Gives(LootRows.ShirtOfMail);
        trip.Gives(LootRows.Bracers);
        trip.Runs();

        Assert.True(trip.Wears(LootRows.ShirtOfMail) && trip.Wears(LootRows.Bracers), trip.Told);
        Assert.Equal(0u, trip.Bare);
        Assert.Equal([SwordsmanSheet.Plate[0].Name], trip.GivenBack);
        Assert.All(SwordsmanSheet.Plate.Skip(1), p => Assert.True(trip.Wears(p), p.Name));
    }

    /// <summary>
    /// Three looted shields, each with a Major of no use to him. The one that lets the least of a blow through is on his arm after the first trip, and the others are sold with the shield he had.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(10)]
    [InlineData(40)]
    public void A_shield_his_arm_does_not_need_is_sold_whatever_it_casts(int level)
    {
        using var dats = DatSet.Open();
        var trip = new GearTrip(new GearWorld(dats), level);
        HandItem[] shields = [LootRows.Buckler, LootRows.MajorRoundShield, LootRows.KiteShield];
        foreach (var shield in shields)
        {
            trip.Gives(shield);
        }

        trip.Runs();

        var on = Assert.Single(shields, trip.Wears);
        Assert.All(shields, s => Assert.Equal(s != on, trip.Sold(s)));
        Assert.Equal(["Academy Dirk", on.Name], trip.Hands);
    }

    /// <summary>
    /// What becomes of a weapon or a shield he finds at levels 10, 20, 30, 40 and 60, with his dirk and his round shield on. W: the loot takes it and the trip puts it in his hand. -: left on the corpse, and the trip would sell it. The
    /// mace hits as hard as the sword and casts more, but he is a swordsman.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> HisHandsVerdicts = new Dictionary<string, string>
    {
        [LootRows.FlamingTakuba.Name] = "WWWWW",
        [LootRows.Mace.Name] = "-----",
        [LootRows.KiteShield.Name] = "WWWWW",
        [LootRows.MajorRoundShield.Name] = "WWWWW",
        [LootRows.Buckler.Name] = "WWWWW",
        [LootRows.PlainKiteShield.Name] = "-----",
    };

    [RequiresDatsFact]
    public void Each_caller_judges_a_found_weapon_or_shield_by_what_his_hands_need()
    {
        using var dats = DatSet.Open();
        var world = new GearWorld(dats);
        string Verdict(int level, HandItem piece)
        {
            var trip = new GearTrip(world, level);
            var found = trip.Finds(piece);
            trip.Runs();
            return (found, trip.Wears(piece), trip.StillHeld.Any(), trip.Sold(piece)) switch
            {
                (true, true, true, false) => "W",
                (false, false, false, true) => "-",
                var other => other.ToString(),
            };
        }

        HandItem[] pieces = [LootRows.FlamingTakuba, LootRows.Mace, LootRows.KiteShield, LootRows.MajorRoundShield, LootRows.Buckler, LootRows.PlainKiteShield];
        Assert.Equal(HisHandsVerdicts, pieces.ToDictionary(p => p.Name, p => string.Concat(new[] { 10, 20, 30, 40, 60 }.Select(level => Verdict(level, p)))));
    }

    /// <summary>
    /// The first trip after a start, before any fight. The sword in his hand casts 8 damage on him and does 14 by itself. A plain one that does more than 14 and less than the two together is no better, so his stays and the plain
    /// one is sold.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(15u)]
    [InlineData(21u)]
    public void The_first_trip_leaves_him_the_sword_that_is_better_with_what_it_casts(uint damage)
    {
        using var dats = DatSet.Open();
        var trip = new GearTrip(new GearWorld(dats), 40, weapon: LootRows.FlamingTakuba);
        var plain = LootRows.FlamingTakuba with { Name = "Plain Takuba", Damage = damage, Spells = [], Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 } };
        trip.Gives(plain);

        trip.Runs();

        Assert.Equal(["Flaming Takuba", "Round Shield"], trip.Hands);
        Assert.True(trip.Sold(plain), trip.Told);
    }

    /// <summary>
    /// His plate casts on him while he wears it. Under the bot's round its lines are the weaker ones, so what a better piece takes away with them is nothing. With no round they count at level 10, where he has no Creature Enchantment and
    /// the helm's Self is half the mana he casts his own lines from; at level 40 his own lines are the stronger ones.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData("gauntlets", 10, true)]
    [InlineData("gauntlets", 40, false)]
    [InlineData("helm", 10, true)]
    [InlineData("helm", 40, false)]
    public void What_his_plate_casts_counts_where_nothing_stronger_stands(string place, int level, bool counts)
    {
        using var dats = DatSet.Open();
        var world = new GearWorld(dats);
        var (piece, own) = place == "helm" ? (LootRows.Helm with { Spells = [] }, SwordsmanSheet.Worn[2]) : (LootRows.PlateGauntlets with { Spells = [] }, SwordsmanSheet.Worn[3]);
        double Gain(bool round, bool castsOwn)
        {
            var trip = new GearTrip(world, level, round, castsOwn ? null : own.Name);
            trip.Gives(piece);
            return trip.GainOf(piece, own);
        }

        var (covered, silent) = (Gain(round: true, castsOwn: true), Gain(round: true, castsOwn: false));
        Assert.Equal(silent, covered, 9);
        var (his, without) = (Gain(round: false, castsOwn: true), Gain(round: false, castsOwn: false));
        Assert.True(counts ? his < without - 0.01 : Math.Abs(his - without) < 1e-9, string.Create(CultureInfo.InvariantCulture, $"{his} against {without}"));
    }

    /// <summary>
    /// A bag of looted pieces, each read on its corpse, is gone after the first trip but for the two he wears of it, with slots left in his pack or with none. When his fights cannot be rated he keeps what he wears: the bag goes all the
    /// same, and the two, which have great cantrips of use to him, wait for a visit that can weigh them.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(40, true)]
    [InlineData(40, false)]
    [InlineData(int.MaxValue, true)]
    public void A_bag_of_looted_pieces_is_sold_at_the_first_trip(int pieces, bool rated)
    {
        using var dats = DatSet.Open();
        var trip = new GearTrip(new GearWorld(dats), 20, rated: rated);
        HandItem[] plain = [LootRows.LeatherBoots, LootRows.ManaNecklace, LootRows.QuicknessRing, LootRows.ManaBangle, LootRows.AncientGauntlets];
        trip.Gives(LootRows.Hauberk);
        trip.Gives(LootRows.ProwessRing);
        var given = 2;
        for (; given < pieces && trip.FreeSlots > 0; given++)
        {
            trip.Gives(plain[given % plain.Length]);
        }

        Assert.True(pieces == int.MaxValue ? given > 90 : given == pieces, $"{given} pieces");
        trip.Runs();

        HandItem[] best = [LootRows.Hauberk, LootRows.ProwessRing];
        Assert.Equal(best.Select(p => p.Name).Order(), trip.StillHeld.Order());
        Assert.All(best, p => Assert.Equal(rated, trip.Wears(p)));
        Assert.Equal(given - best.Length, trip.SoldCount);
        Assert.Equal(0u, trip.Bare);
    }

    /// <summary>
    /// The same callers on the maps of his grounds: Tusker Abode at level 20, the Barracks at 40 and 60, each without and with the health key (<c>outfit_armour</c>). W: the loot takes the piece and the trip puts it on. N: taken, and
    /// carried for the ground ahead. S: taken and sold. -: left on the corpse, and the trip would sell it.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> HisVerdictsOnTheMaps = new Dictionary<string, string>
    {
        [LootRows.Hauberk.Name] = "NW WW SW",
        [LootRows.PlateGauntlets.Name] = "SS WW SS",
        [LootRows.StuddedBoots.Name] = "SS -- --",
        [LootRows.Helm.Name] = "NW WW SW",
        [LootRows.PoetsShirt.Name] = "NN WW SS",
        [LootRows.ProwessRing.Name] = "WW WW WW",
        [LootRows.LeatherBoots.Name] = "-- -- --",
    };

    /// <summary>
    /// The loot and the gear phase score a piece against the pack of the ground's best spot, the visit's search and keep over the whole hour on its map. Where the creatures that come back bound the hour, a shorter fight adds nothing to
    /// it, and a piece he took is worn for the health it saves or not at all.
    /// </summary>
    [RequiresDatsFact]
    public void Found_gear_on_a_grounds_own_map_is_worn_or_carried_or_sold()
    {
        using var dats = DatSet.Open();
        var world = new GearWorld(dats);
        foreach (var piece in LootRows.All.Where(p => HisVerdictsOnTheMaps.ContainsKey(p.Name)))
        {
            string Verdict(int level, string ground, GearJudgeMode health)
            {
                var trip = new GearTrip(world, level, map: ground, health: health);
                var found = trip.Finds(piece);
                Assert.Equal(found, trip.CallsBetter(piece));
                trip.Runs();
                Assert.Equal(0u, trip.Bare);
                return (found, trip.Kept(piece), trip.Sold(piece), trip.Wears(piece)) switch
                {
                    (true, GearKeepReason.Worn, false, true) => "W",
                    (true, GearKeepReason.NextGround, false, false) => "N",
                    (true, null, true, false) => "S",
                    (false, null, true, false) => "-",
                    var other => other.ToString(),
                };
            }

            var read = new[] { (20, "tusker-abode"), (40, "tusker-barracks"), (60, "tusker-barracks") }.Select(g => Verdict(g.Item1, g.Item2, GearJudgeMode.Off) + Verdict(g.Item1, g.Item2, GearJudgeMode.On));
            Assert.Equal((piece.Name, HisVerdictsOnTheMaps[piece.Name]), (piece.Name, string.Join(" ", read)));
        }
    }

    /// <summary>
    /// While there is no score to judge by he keeps what he wears, and each line says it: the judges of before are a mage's. Outdoors he is judged by the grounds ahead, where a free place takes only a piece that gains, as
    /// on any ground.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(false, "he keeps what he wears")]
    [InlineData(true, "the wear judges of before decide")]
    public void With_no_score_yet_the_gears_lines_say_who_decides(bool mage, string who)
    {
        using var dats = DatSet.Open();
        var world = new GearWorld(dats);
        var trip = new GearTrip(world, 20, rated: false, mage: mage);
        var desk = OutfitScoreDesk.For(trip.State);
        var abode = GroundCatalog.Get("tusker-abode");
        desk.Arm(GearJudgeMode.On, trip.Log, () => 0, outdoor: GearJudgeMode.On);
        desk.NextGrounds = _ => [abode];
        var absent = new List<string?>();
        void Asks()
        {
            Assert.Null(desk.Terms(abode, out var why));
            absent.Add(why);
        }

        Asks();
        desk.Rating = new RatingDesk(dats, null, string.Empty, NullLogSink.Instance, (_, _) => Task.CompletedTask, TimeProvider.System, (_, _) => Task.CompletedTask); // its tables are never made
        Asks();
        Action<OutfitPack?>? done = null;
        desk.Use(world.Tables, (_, _, _, then) => done = then);
        Asks();

        Assert.All(absent, a => Assert.EndsWith("; " + who, a, StringComparison.Ordinal));
        var told = trip.Told.Split('\n').Where(l => l.Contains("outfit score", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, told.Count);
        Assert.All(told, l => Assert.Contains(who, l, StringComparison.Ordinal));
        done!(new OutfitPack(abode.Key, [(Bestiary.Find(abode.TargetWcids().First())!, 1)], "the test's"));
        Assert.Equal(!mage, desk.Terms(GroundCatalog.Get("holtburg-outskirts"))!.FillsOnGain);
    }

    /// <summary>
    /// A bag of 39 pieces that he could all wear, on the maps of his ground and the next: the search, its exact scores and the keep end within the wait the visit gives them. The maps are built before, as the game makes them ahead of a
    /// visit.
    /// </summary>
    [RequiresDatsFact]
    [Trait("Tier", "Timing")] // a wall-clock bound
    public void The_search_and_the_keep_of_his_gear_end_within_the_visits_wait()
    {
        using var dats = DatSet.Open();
        var world = new GearWorld(dats);
        new GearTrip(world, 20, map: "tusker-abode").Runs();
        var trip = new GearTrip(world, 20, map: "tusker-abode");
        for (var i = 0; i < 39; i++)
        {
            var piece = LootRows.All[i % LootRows.All.Count];
            trip.Gives(piece with { Name = $"{piece.Name} {i}", ArmorLevel = piece.ArmorLevel is { } level ? level + i : null });
        }

        var from = world.Worked;
        trip.Runs();

        Assert.Contains("46 piece(s) owned", trip.Told, StringComparison.Ordinal);
        Assert.InRange((world.Worked - from).TotalSeconds, 0, OutfitScoreDesk.WaitSeconds);
    }

    [GeneratedRegex("^(Flame|Frost|Acid|Force|Lightning|Shock|Whirling) (Bolt|Stream|Wave|Blade) (I|II|III|IV|V|VI)$")]
    private static partial Regex MageBolt();

    /// <summary>The robe of the starting chest, a mage's first armour (weenie 40439; the SELECTs of <see cref="SwordsmanSheet.Worn"/>).</summary>
    private static readonly HandItem Robe = new("Pathwarden Robe", 40439, 0x4, (EquipMask)98048, 200, ArmorLevel: 50)
    {
        Coverage = 32513,
        Protections = [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f],
        Spells = [1328, 1350, 1422, 1446, 1482],
        Ints = new Dictionary<uint, int> { [33] = 1, [107] = 1000, [108] = 1000, [114] = 1 },
    };

    /// <summary>A war mage at a level. Her figures are this test's own, for what it holds is that the verdicts on them stay.</summary>
    private static PlayerDescriptionMsg MageAt(int level)
    {
        SkillDesc Skill(uint id, int ranks, bool specialised = false) => new(id, (ushort)ranks, 1, specialised ? SkillRules.SpecializedClass : SkillRules.TrainedClass, 0, specialised ? 10u : 5u, 0, 0);
        uint[] attributes = [40, 40, 40, 40, 100, 100];
        var (body, mind) = (40u + (uint)level, 100u + (uint)level);
        return new PlayerDescriptionMsg
        {
            IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, level),
            Attributes = [.. attributes.Select((start, i) => new AttributeDesc((uint)i + 1, 0, start + (uint)level, 0))],
            Vitals = [new(1, 100u + (3u * (uint)level), 0, 0, 100u + (3u * (uint)level) + (body / 2)), new(3, (uint)level, 0, 0, (uint)level + body), new(5, (uint)level, 0, 0, (uint)level + mind)],
            Skills =
            [
                Skill(MageTemplate.WarMagic, 20 + (3 * level), specialised: true), Skill(MageTemplate.LifeMagic, 3 * level), Skill(MageTemplate.ItemEnchantment, 3 * level), Skill(MageTemplate.CreatureEnchantment, 3 * level),
                Skill(MageTemplate.ManaConversion, 2 * level), Skill(MageTemplate.ArcaneLore, 2 * level), Skill(MageTemplate.MagicDefense, 2 * level),
            ],
        };
    }

    private sealed class GearWorld(DatSet dats)
    {
        public RatingTables Tables { get; } = RatingTables.FromDats(dats, string.Empty);

        public IReadOnlyDictionary<uint, SpellInfo> Spells { get; } = SpellTableData.Load(dats).Spells;

        public SkillTableData Skills { get; } = SkillTableData.Load(dats);

        /// <summary>Every spell of a mage's buff lines and of the seven bolts.</summary>
        public IReadOnlyList<uint> MageBook => field ??= [.. CharacterRole.WarMage.Buffs.BuffOrder.SelectMany(l => l.Spells).Select(s => s.Id), .. Spells.Where(s => MageBolt().IsMatch(s.Value.Name)).Select(s => s.Key).Order()];

        public DatSet Dats => dats;

        /// <summary>The rating's desk, so a ground's map is built once a test. Its work is done where it is asked for, and nothing waits on the machine.</summary>
        public RatingDesk Rating => field ??= new RatingDesk(dats, null, string.Empty, NullLogSink.Instance, Inline, TimeProvider.System, Inline);

        /// <summary>The time of that work: the maps, the packs, the search's exact scores and the keep.</summary>
        public TimeSpan Worked { get; private set; }

        private Task Inline(string name, Action work)
        {
            var began = Stopwatch.GetTimestamp();
            work();
            Worked += Stopwatch.GetElapsedTime(began);
            return Task.CompletedTask;
        }
    }

    /// <summary>One town trip at a level: the swordsman's in his plate with his dirk and shield, or a mage's in her robe. The rating's work is done where it is asked for, so nothing waits on the machine.</summary>
    private sealed class GearTrip
    {
        private const uint Corpse = 0x80000201;
        private readonly GearWorld _world;
        private readonly Home _home;
        private readonly HandsServer _hands;
        private readonly OutfitScoreDesk _desk;
        private readonly Dictionary<uint, HandItem> _loot = [];
        private int _seen;

        /// <param name="round">The buff bot's round stands on him; without it he has his own lines, and knows every spell of them.</param>
        /// <param name="silent">A piece of his plate that casts nothing on him, by name: only its Impenetrability II, which goes on the piece.</param>
        /// <param name="rated">The wearer's fights can be rated.</param>
        /// <param name="mage">The trip is a mage's, and she fights one of the ground's first kind at a time.</param>
        /// <param name="weapon">What he holds in place of his dirk.</param>
        /// <param name="map">A ground whose own map gives the fights and the hour, as in the game, and the ones of his ladder after it for the keep. Null: the ground of his level, one creature at a time.</param>
        /// <param name="health">The health key among outfits of the same hour, <c>outfit_armour</c>.</param>
        public GearTrip(GearWorld world, int level, bool round = true, string? silent = null, bool rated = true, bool mage = false, HandItem? weapon = null, string? map = null, GearJudgeMode health = GearJudgeMode.Off)
        {
            _world = world;
            _home = new Home(map ?? level switch { 10 => "tusker-lodge", 20 or 30 => "tusker-abode", _ => "tusker-barracks" }, 1000);
            State.Policy = mage ? Policies.Climber() : Policies.Swordsman();
            _home.Vendor.H.Describe(mage ? MageAt(level) : SwordsmanSheet.At(level));
            BuffBotCover.For(State).Set(round, "test", State.Policy.Role.BuffBotRound);
            State.Self.Spellbook.IsKnown = true;
            foreach (var spell in mage ? world.MageBook : round ? [] : State.Policy.Role.Buffs.BuffOrder.SelectMany(l => l.Spells).Select(s => s.Id))
            {
                State.Self.Spellbook.Learn(spell);
            }

            _home.PlaceNpc(ThorolfGuid, "Pathwarden Thorolf", Thorolf, 2f);
            (_home.Stations.View.Dats, _home.Stations.View.SkillTable) = (world.Dats, world.Skills);
            _hands = new HandsServer(_home.Vendor.R) { SpellTable = world.Spells };
            foreach (var piece in mage ? [Robe, .. SwordsmanSheet.Worn.Skip(SwordsmanSheet.Plate.Count)] : SwordsmanSheet.Worn.Append(weapon ?? SwordsmanSheet.Dirk).Append(SwordsmanSheet.Shield))
            {
                Read(_hands.Wear(piece.Name == silent ? piece with { Spells = [1482] } : piece));
            }

            Read(_hands.Give(HandItem.AcademyWand));
            WeaponWorth.For(State).Expect(_home.Ground, world.Dats, world.Skills); // as the autopilot's each step does
            _desk = OutfitScoreDesk.For(State);
            if (!rated)
            {
                return;
            }

            _desk.Arm(GearJudgeMode.On, NullLogSink.Instance, () => _home.Stations.View.Clock.Now, search: GearJudgeMode.On, keep: GearJudgeMode.On, spares: GearJudgeMode.Report, armour: health);
            _desk.Rating = world.Rating;
            _desk.Rating.MakeTables();
            if (map is not null)
            {
                _desk.NextGrounds = g => [.. AutopilotScenario.AroundGroundsOf(LadderLoader.For(State.Policy.Role), null, g).Where(n => n.Key != g.Key)];
                return;
            }

            _desk.Use(world.Tables, (ground, sheet, _, done) => done(mage
                ? new OutfitPack(ground.Key, [(Bestiary.Find(ground.TargetWcids().First())!, 1)], "the test's")
                : OutfitScore.Lone(sheet, ground, world.Tables.Times, world.Tables.Paces)));
        }

        public GameState State => _home.Vendor.State;

        public ILogSink Log => _home.Vendor.H.Log;

        public string Told => string.Join("\n", _home.Lines);

        public int FreeSlots => PackView.ReceiveRoom(State);

        /// <summary>The names of what the man who gave him his plate got back.</summary>
        public List<string> GivenBack { get; } = [];

        /// <summary>The looted pieces he still has, by name.</summary>
        public IEnumerable<string> StillHeld => _loot.Where(l => State.Self.Inventory.Contains(l.Key)).Select(l => l.Value.Name);

        public int SoldCount => SoldGuids.Count(_loot.ContainsKey);

        /// <summary>What he holds: the weapon, then the shield.</summary>
        public IEnumerable<string> Hands => _hands.Hands.Split(" + ");

        /// <summary>The parts of the body his plate covers and nothing he wears covers now.</summary>
        public uint Bare => SwordsmanSheet.Plate.Aggregate(0u, (m, p) => m | p.Coverage) & ~SelfEquipJudge.Worn(State).Where(w => (w.ItemType & 0x2) != 0).Aggregate(0u, (m, w) => m | w.Coverage);

        private IEnumerable<uint> SoldGuids => _home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item);

        /// <summary>The piece lies on a corpse, he reads it there and it goes into his pack. True when the loot takes it for him, whatever it sells for.</summary>
        public bool Finds(HandItem item)
        {
            var r = _home.Vendor.R;
            r.H.R.Reducer.OnCreateObject(r.H.R.Context, ReducerHarness.Create(Corpse, ReducerHarness.Stamps(), null, name: "Corpse of Tusker"), isUpdate: false);
            var find = _hands.Next;
            r.Server((p, s) => AceM3Writers.ViewContents(p, s, Corpse, [(find, 0u)]));
            Assert.Equal(find, _hands.Give(item, Corpse));
            Read(find);
            var rules = new MageLootRules(new MageLootThresholds { MinPayout = int.MaxValue, MinPayoutPerBurden = 10, LoadLinePercent = 100 });
            var taken = rules.Plan("Corpse of Tusker", "Hazzard", rules.ReadCorpse(State, State.Containers.Viewed!, Judge), burden: 0, capacity: 20000, freeSlots: 10).Kept.Contains(find);
            r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, find, p, 0, 0));
            _hands.Takes(find, item);
            _loot[find] = item;
            return taken;
        }

        /// <summary>The piece is in his pack, read.</summary>
        public void Gives(HandItem item) => _loot[Read(_hands.Give(item))] = item;

        /// <summary>The piece is out of his pack again.</summary>
        public void Forgets(HandItem item)
        {
            _hands.Lose(GuidOf(item));
            _loot.Remove(GuidOf(item));
        }

        public bool CallsBetter(HandItem item) => Says(item).IsUpgrade;

        public SelfEquipChoice Says(HandItem item) => Judge().Judge(SelfEquipJudge.CandidateOf(State, Of(item)), SelfEquipJudge.Worn(State), new QualitiesSkills(State.Self.Qualities));

        /// <summary>What the piece adds to the experience an hour in place of <paramref name="worn"/>, in percent.</summary>
        public double GainOf(HandItem item, HandItem worn)
        {
            var terms = _desk.SearchTerms(_home.Ground)!;
            var on = SelfEquipJudge.Worn(State);
            var piece = new WornPiece(GuidOf(item), item.Name, item.ItemType, (uint)item.Valid, item.Coverage, State.Appraisals.TryGet(GuidOf(item), out var read) ? read : null);
            return OutfitScore.Gain(terms.Fast(terms.SheetOf(on, null)), terms.Fast(terms.SheetOf([.. on.Where(w => w.Name != worn.Name), piece], null)));
        }

        public void Runs()
        {
            var status = _home.Stations.Run(_home.Start(new ResupplyOptions(true, () => [], Memory: _home.Memory, Gear: true), _world.Spells), 900, pump: () =>
            {
                _home.Shops.Pump();
                _hands.Pump();
                var sends = _home.Vendor.H.Net.Sends;
                for (; _seen < sends.Count; _seen++)
                {
                    if (sends[_seen].Kind == FakeSendKind.GiveObject && State.Objects.TryGet(sends[_seen].Guid, out var given))
                    {
                        GivenBack.Add(given!.Name);
                        _hands.Lose(given.Guid);
                        _home.Own("Sturdy Iron Key", 6876, 0x4000, 25); // his Give emote 53558
                    }
                }
            });
            Assert.True(status == ScenarioStatus.Succeeded, Told);
        }

        /// <summary>Why the keep holds the piece, or null when it lets it go.</summary>
        public GearKeepReason? Kept(HandItem item) => GearKeepMemory.For(State).Plan?.Of(GuidOf(item))?.Reason;

        public bool Sold(HandItem item) => SoldGuids.Contains(GuidOf(item));

        public bool Wears(HandItem item) => State.Self.Inventory.Equipped.Any(e => State.Objects.TryGet(e.Guid, out var o) && o!.Name == item.Name);

        private uint GuidOf(HandItem item) => _loot.Single(l => l.Value.Name == item.Name).Key;

        private WorldObject Of(HandItem item) => State.Objects.TryGet(GuidOf(item), out var o) ? o! : throw new InvalidOperationException(item.Name);

        private SelfEquipJudge Judge() => Wardrobe.For(State).JudgeWithTerms(_home.Ground, _world.Spells, out _);

        private uint Read(uint guid)
        {
            _home.Vendor.R.Api.Identify(guid, ActionSource.Automation);
            for (var n = 0; n < 200 && !State.Appraisals.TryGet(guid, out _); n++)
            {
                _home.Vendor.R.Tick(0.25);
                _hands.Pump();
                _home.Vendor.R.Tick();
            }

            Assert.True(State.Appraisals.TryGet(guid, out _), string.Create(CultureInfo.InvariantCulture, $"0x{guid:X8} is not read"));
            return guid;
        }
    }
}
