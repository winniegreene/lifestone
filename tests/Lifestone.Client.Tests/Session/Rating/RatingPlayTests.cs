using System.Diagnostics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Options;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// The rating in play (docs/rating.md, "In play"): her sheet from a live state, the maps built from the dats and kept in a folder, the owner's pick rules, and the report-only pass that logs the pick and changes
/// nothing. No number here is a game fact typed in: the state is a synthetic character, and each expectation is another read of the same state.
/// </summary>
public sealed class RatingPlayTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const string Armory = "tusker-armory", Burrow = "tusker-burrow";

    /// <summary>I and III to VII of each bolt line and Heal Self I to VII: the level 81 fixture's book.</summary>
    private static readonly uint[] Book =
    [
        27, 82, 83, 84, 85, 2128, 28, 71, 72, 73, 74, 2136, 75, 77, 78, 79, 80, 2140, 58, 60, 61, 62, 63, 2122, 64, 66, 67, 68, 69, 2144, 92, 94, 95, 96, 97, 2146, 86, 88, 89, 90, 91, 2132,
        6, 1157, 1158, 1159, 1160, 1161, 2073,
    ];

    /// <summary>A synthetic mage in the live state: attributes, vitals, specialised magic skills, a book, and nothing worn or held.</summary>
    private static GameState Mage()
    {
        var state = new GameState();
        var q = state.Self.Qualities;
        state.Self.Name = "Synthetic Mage";
        q.IsKnown = true;
        q.Ints[25] = 60; // PropertyInt.Level
        foreach (var attribute in new[] { MageTemplate.Strength, MageTemplate.Endurance, MageTemplate.Coordination, MageTemplate.Quickness, MageTemplate.Focus, MageTemplate.Self })
        {
            q.Attributes[attribute] = new AttributeDesc(attribute, 90, 100, 0);
        }

        q.Vitals[MageTemplate.MaxHealth] = new VitalDesc(MageTemplate.MaxHealth, 120, 0, 0, 200);
        q.Vitals[MageTemplate.MaxStamina] = new VitalDesc(MageTemplate.MaxStamina, 120, 0, 0, 300);
        q.Vitals[MageTemplate.MaxMana] = new VitalDesc(MageTemplate.MaxMana, 120, 0, 0, 300);
        foreach (var skill in new[] { MageTemplate.WarMagic, MageTemplate.LifeMagic, MageTemplate.CreatureEnchantment, MageTemplate.ManaConversion, MageTemplate.MeleeDefense, MageTemplate.MagicDefense, MageTemplate.Run })
        {
            q.Skills[skill] = new SkillDesc(skill, 150, 1, 3u, 0, 10u, 0, 0);
        }

        state.Self.Spellbook.IsKnown = true;
        foreach (var spell in Book)
        {
            state.Self.Spellbook.Learn(spell);
        }

        return state;
    }

    [RequiresDatsFact]
    public void Her_sheet_from_a_live_state_holds_what_the_fight_s_own_reads_give_and_rates_a_kind()
    {
        var state = Mage();
        var q = state.Self.Qualities;
        var tables = HerTables.FromDats(fixture.Dats, string.Empty);
        var sheet = HerSheetLive.FromState(state, tables, now: 0);

        Assert.Equal("Synthetic Mage", sheet.Name);
        Assert.Equal(60, sheet.Level);
        Assert.True(GearCasts.TryCurrentSkill(q, MageTemplate.WarMagic, out var war, out _));
        Assert.True(GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var life, out _));
        Assert.Equal((war, life), (sheet.WarMagic, sheet.LifeMagic));
        Assert.True(war > 160, "a specialised skill counts its ranks, its start and its attributes' share");
        Assert.True(q.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var health));
        Assert.True(q.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var mana));
        Assert.Equal((health, mana), (sheet.HealthMax, sheet.ManaMax));
        Assert.Equal(DefenceRead.Of(q), sheet.Defence);
        Assert.Equal(q.TryGetAttributeLevels(MageTemplate.Strength, out _, out var strength) ? strength : 0, sheet.StrengthBase);

        // her book: every bolt line she knows a level of that her skill casts, and her Heal Self
        Assert.Equal(RatingElements.Count, sheet.Bolts.Select(b => b.Element).Distinct().Count());
        Assert.All(sheet.Bolts, b => Assert.Contains(b.SpellId, Book));
        Assert.All(sheet.Bolts, b => Assert.True(b.CastSeconds > 0 && b.Mana > 0 && b.CastChance is > 0 and <= 1));
        Assert.True(sheet.Heal.Heal > 0);
        Assert.Empty(sheet.Vulnerabilities); // none in her book

        // nothing in her hands or on her: a plain caster's factors, no armour, and no unread piece named
        Assert.All(sheet.Elemental, e => Assert.Equal(1.0, e));
        Assert.All(sheet.Armour, a => Assert.Equal(ArmorReport.FactorOf(0), a));
        Assert.DoesNotContain(HerSheetLive.ArmourUnreadTodo, sheet.Todos);
        Assert.DoesNotContain(HerSheetLive.CasterUnreadTodo, sheet.Todos);

        // the sheet rates a real kind, and a copy of it through the file rates the same
        var golem = Bestiary.Find(RatingFixtures.Golem)!;
        var rated = KindRating.Of(sheet, golem);
        Assert.True(rated.Rated, rated.Unrated);
        var read = HerSheetJson.Read(HerSheetJson.Write(sheet));
        Assert.Equal(HerSheetJson.Write(sheet), HerSheetJson.Write(read));
        Assert.Equal(rated.Best, KindRating.Of(read, golem).Best);
        Assert.Equal(sheet.RestManaPerSecond, read.RestManaPerSecond);

        var body = RatingPlay.BodyOf(state, sheet);
        Assert.Equal(160u, body.WarInitPlusRanks); // the skill row's start level plus its ranks, as FightScenario reads its cast range
        Assert.NotNull(body.RunSkill);
    }

    /// <summary>
    /// The live read and the saved-sheet read of one her rate a ground the same. The live state holds a trained Mana Conversion and an experience trinket's enchantment; the <c>sheet.json</c> is written from independent reads of
    /// that state in the simulator's shape with no save, so neither holds armour or a caster. Live on 2026-12-01 the game's sheet read Mana Conversion 0 where the save's sheet read 279, and the ground's figure was a twelfth.
    /// </summary>
    [RequiresDatsFact]
    public void A_live_state_and_a_saved_sheet_of_the_same_her_rate_a_ground_the_same()
    {
        var state = Mage();
        var q = state.Self.Qualities;

        // ACE's additive experience enchantment (SpellCategory.TrinketXPRaising 615; the type's bits are Additive, a float, one stat, beneficial)
        const float trinket = 0.04f;
        q.Enchantments = [new EnchantmentDesc(5154, 1, 615, 0, 2, 0, -1, 0, 0, 0, 0, 0x2009008, 163, trinket, 0, EnchantmentBucket.Additive)];
        var tables = RatingTables.FromDats(fixture.Dats, string.Empty);
        var live = HerSheetLive.FromState(state, tables.Tables, now: 0);

        // Mana Conversion by the SkillTable's own formula for it, (Focus + Self) / 6, not the magic schools' / 4
        Assert.True(SkillRules.TryCurrent(q, MageTemplate.ManaConversion, new Lifestone.Data.CharacterCreation.SkillTableFormula(0, 1, 1, 6, MageTemplate.Focus, MageTemplate.Self), SkillRules.TrainedClass, out var manaConversion));
        Assert.True(manaConversion > 0);
        Assert.Equal(manaConversion, live.ManaConversion);
        Assert.Equal(1.0f + trinket, live.XpModifier);
        Assert.Contains(HerSheetLive.ServerXpTodo, live.Todos);
        q.Ints[234] = 2; // PropertyInt.AugmentationBonusXp: 0.05 each (Player.GetXPAndLuminanceModifier)
        Assert.Equal(1.0f + trinket + 0.1f, HerSheetLive.XpModifier(q));
        Assert.Equal(1.0f + trinket, HerSheetLive.QuestXpModifier(q));
        q.Ints.Remove(234);

        var skills = new QualitiesSkills(q);
        var defence = DefenceRead.Of(q);
        uint Attribute(uint id) => q.TryGetAttributeLevels(id, out _, out var raw) ? raw : 0;
        uint Vital(uint id) => q.TryGetVitalLevels(id, out _, out var max) ? max : 0;
        var saved = System.Text.Json.JsonSerializer.Serialize(new
        {
            character = state.Self.Name,
            level = q.Level,
            xp_modifier = (double)(1.0f + trinket), // in ACE's float, as fight-sim writes it
            attributes = new[] { "Strength", "Endurance", "Quickness", "Coordination", "Focus", "Self" }.Select((name, i) => new { name, @base = Attribute((uint)i + 1), current = EnchantmentRules.EnchantAttribute(q.Enchantments, (uint)i + 1, Attribute((uint)i + 1)) }),
            vitals = new[] { new { name = "health", max = Vital(MageTemplate.MaxHealth) }, new { name = "stamina", max = Vital(MageTemplate.MaxStamina) }, new { name = "mana", max = Vital(MageTemplate.MaxMana) } },
            skills = new[]
            {
                new { name = "WarMagic", current = (double)skills.Current(MageTemplate.WarMagic)! },
                new { name = "LifeMagic", current = (double)skills.Current(MageTemplate.LifeMagic)! },
                new { name = "CreatureEnchantment", current = (double)skills.Current(MageTemplate.CreatureEnchantment)! },
                new { name = "ManaConversion", current = (double)manaConversion },
                new { name = "MeleeDefense", current = defence.Melee!.Value },
                new { name = "MissileDefense", current = defence.Missile!.Value },
                new { name = "MagicDefense", current = defence.Magic!.Value },
                new { name = "Run", current = (double)RatingPlay.BodyOf(state, live).RunSkill! },
            },
            spells = Book,
            enchantments = q.Enchantments.Select(e => new { spell = e.SpellId, category = e.SpellCategory, power = e.PowerLevel, stat_type = e.StatModType, stat_key = e.StatModKey, stat_value = e.StatModValue }),
        });
        var file = HerSheetFile.FromJson(saved, tables.Tables);
        Assert.Equal((live.WarMagic, live.LifeMagic, live.CreatureEnchantment, live.ManaConversion), (file.WarMagic, file.LifeMagic, file.CreatureEnchantment, file.ManaConversion));
        Assert.Equal(live.XpModifier, file.XpModifier);
        Assert.Equal(live.RestManaPerSecond, file.RestManaPerSecond);

        var ground = GroundCatalog.Get(Burrow);
        var map = new RatedGroundMaps(fixture.Dats, null).For(ground);
        Assert.NotNull(map.Map);
        var body = RatingPlay.BodyOf(state, live);
        (RatedGround Ground, SpotHer Her) Rate(HerSheet sheet)
        {
            var (_, rated, her) = RatingPlay.Compute(RatingPlayMode.Report, sheet, body, ground.Key, false, false, [(ground, map)], tables, GroundCatalog.EmbeddedKeys());
            return (Assert.Single(rated), her);
        }

        var (fromLive, liveHer) = Rate(live);
        var (fromFile, fileHer) = Rate(file);
        output.WriteLine(FormattableString.Invariant($"{ground.Key}: {fromLive.XpPerHour:0} XP an hour from the live state, {fromFile.XpPerHour:0} from the saved sheet ({fromLive.Why})"));
        Assert.True(fromLive.XpPerHour > 0, fromLive.Why);
        Assert.Equal(fromFile, fromLive);
        Assert.Equal(fileHer.Kills.Keys.Order(), liveHer.Kills.Keys.Order());
        foreach (var (wcid, kill) in liveHer.Kills)
        {
            var other = fileHer.Kills[wcid];
            Assert.Equal((other.Xp, other.SecondsPerKill, other.ManaPerKill, other.LossPerKill, other.ManaPerSecond, other.ManaPerHealth, other.RestSeconds()), (kill.Xp, kill.SecondsPerKill, kill.ManaPerKill, kill.LossPerKill, kill.ManaPerSecond, kill.ManaPerHealth, kill.RestSeconds()));
            Assert.Equal(other.Death, kill.Death);
        }
    }

    private sealed class PausedMapStore(TaskCompletionSource started, ManualResetEventSlim release) : IRatingStore
    {
        public string? Read(string name)
        {
            started.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(20));
            throw new OperationCanceledException();
        }

        public void Write(string name, string text) => throw new InvalidOperationException();
    }

    [RequiresDatsFact]
    public async Task A_cached_ground_can_be_read_while_another_ground_is_still_loading()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var maps = new RatedGroundMaps(fixture.Dats, new PausedMapStore(started, release));
        var outdoor = GroundCatalog.Get("holtburg-outskirts");
        var cached = maps.For(outdoor);
        var loading = Task.Run(() => Assert.Throws<OperationCanceledException>(() => maps.For(GroundCatalog.Get(Burrow))));
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(cached, await Task.Run(() => maps.For(outdoor)).WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            release.Set();
            await loading;
        }
    }

    [RequiresDatsFact]
    public void A_ground_s_map_is_built_from_the_dats_once_and_read_from_the_folder_after()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lifestone-rating-maps-" + Guid.NewGuid().ToString("N"));
        try
        {
            var ground = GroundCatalog.Get(Burrow);
            var first = new RatedGroundMaps(fixture.Dats, new Folder(folder), TimeProvider.System).For(ground);
            output.WriteLine(first.Line);
            Assert.True(first.Built);
            Assert.NotNull(first.Map);
            Assert.Equal(ground.Respawn.Slots.Count(s => first.Map!.Generators.Any(g => g.Guid == s.Generator)), first.Map!.Slots.Count);
            Assert.NotEmpty(first.Map.Candidates);
            Assert.Contains(RatedGroundMaps.SlotPointTodo, first.Map.Notes);
            var file = Assert.Single(Directory.GetFiles(folder));
            Assert.StartsWith(Burrow + "-", Path.GetFileName(file), StringComparison.Ordinal);

            var again = new RatedGroundMaps(fixture.Dats, new Folder(folder), TimeProvider.System).For(ground);
            output.WriteLine(again.Line);
            Assert.False(again.Built);
            Assert.Equal(first.Map.Candidates.Count, again.Map!.Candidates.Count);
            Assert.Contains("read from the user data", again.Line, StringComparison.Ordinal);

            // another respawn table is another file; an outdoor ground is a named gap, never a guess
            var changed = ground with { Respawn = ground.Respawn with { Slots = [.. ground.Respawn.Slots.Skip(1)] } };
            Assert.NotEqual(new RatedGroundMaps(fixture.Dats, null).FileOf(ground), new RatedGroundMaps(fixture.Dats, null).FileOf(changed));
            var outdoor = new RatedGroundMaps(fixture.Dats, new Folder(folder)).For(GroundCatalog.Get("holtburg-outskirts"));
            Assert.Null(outdoor.Map);
            Assert.Contains("outdoor circuit", outdoor.Line, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>The first build's time for every dungeon ground the game holds, for docs/rating.md, "In play". A measure, not a check: <c>Tier=Timing</c>.</summary>
    [RequiresDatsFact]
    [Trait("Tier", "Timing")]
    public void Every_hand_ground_s_map_is_built_from_the_dats_and_its_time_is_written_out()
    {
        var maps = new RatedGroundMaps(fixture.Dats, null, TimeProvider.System);
        var clock = Stopwatch.StartNew();
        var (built, none) = (0, 0);
        foreach (var ground in GroundCatalog.All)
        {
            var read = maps.For(ground);
            output.WriteLine(read.Line);
            (built, none) = read.Map is null ? (built, none + 1) : (built + 1, none);
        }

        output.WriteLine($"{built} maps built and {none} grounds with none, in {clock.Elapsed.TotalSeconds:0.0} s on one thread");
        Assert.True(built > 0);
    }

    [Theory]
    [InlineData("tusker-lodge", 10, "by-refuge")]
    [InlineData("tusker-cave", 12, "by-refuge")]
    [InlineData("tusker-cavern", 15, "by-facility-hub")]
    [InlineData("tusker-abode", 20, "by-facility-hub")]
    [InlineData("tusker-habitat", 25, "by-facility-hub")]
    [InlineData("tusker-quarters", 30, "by-facility-hub")]
    [InlineData("tusker-barracks", 40, "by-facility-hub")]
    [InlineData("tusker-armory", 50, "by-facility-hub-barracks")]
    public void The_whole_journey_must_admit_a_candidate(string key, int minimum, string route)
    {
        var ground = GroundCatalog.Get(key);
        Assert.Null(TravelRoutes.Default.ForHunt(ground, minimum - 1, false).Route);
        Assert.Equal(route, TravelRoutes.Default.ForHunt(ground, minimum, false).Route?.Key);
        var settings = AutopilotSettingsFile.Sprint();
        var allowed = settings.GroundUseAt(key, minimum) == AutopilotGroundUse.Auto;
        Assert.Equal(allowed, AutopilotGroundRules.Of("sprint.ini", settings).Refusal(key, GroundTaker.Rating, minimum) is null);
    }

    [Fact]
    public void The_file_allows_grounds_but_only_an_actual_hunt_gets_the_switching_margin()
    {
        GroundPick Pick(string current, string? held = null) => GroundPickRule.Decide(RatingPlayMode.On, "first",
            [Ground("first", 100), Ground("second", 110), Ground("third", 95)], settingOff: true, toldToSwitch: false,
            held: key => key == held ? "out of range" : null, incumbent: current);

        Assert.Equal("second", Pick(string.Empty).Best?.Key);
        Assert.True(Pick(string.Empty).Wants);
        Assert.Equal("first", Pick("first").Best?.Key);
        Assert.Equal("third", Pick("third").Best?.Key);
        Assert.Equal("second", Pick("first", "first").Best?.Key);
        Assert.True(Pick("first", "first").Wants);
        Assert.Equal("first", Pick("second", "second").Best?.Key);
    }

    [Fact]
    public void Net_experience_compares_run_speed_and_real_cycle_cost_without_overriding_survival()
    {
        var lodge = Ground("tusker-lodge", 12000);
        var route = TravelRoutes.Default.ForHunt(GroundCatalog.Get(lodge.Key), 10, false).Route;
        var slow = GroundPickRule.Net(lodge, 10, 3, route, null);
        var fast = GroundPickRule.Net(lodge, 10, 8, route, null);
        Assert.True(slow.XpPerHour < fast.XpPerHour && fast.XpPerHour < lodge.XpPerHour);
        var history = new GroundExperience();
        var trip = new AutopilotTally { Kills = 12, Xp = 900, Seconds = 1800 };
        history.Record(lodge.Key, 10, trip);
        var observed = history.Recent[lodge.Key];
        var low = GroundPickRule.Net(lodge, 10, 8, route, observed);
        var later = GroundPickRule.Net(lodge, 20, 8, route, observed);
        Assert.True(low.XpPerHour < later.XpPerHour && later.XpPerHour < fast.XpPerHour);
        Assert.Contains("observed=1800/h", low.Why, StringComparison.Ordinal);
        Assert.Equal(0, GroundPickRule.Net(lodge with { XpPerHour = 0 }, 10, 8, route, observed).XpPerHour);
        Assert.Null(GroundPickRule.Net(lodge with { XpPerHour = null }, 10, 8, route, observed).XpPerHour);
        trip.Reconnects = 1;
        history.Record(lodge.Key, 11, trip);
        Assert.Same(observed, history.Recent[lodge.Key]);
        GroundPick Choose(RatedGround current) => GroundPickRule.Decide(RatingPlayMode.On, lodge.Key,
            [current, Ground("tusker-cave", 11000)], true, false);
        Assert.False(Choose(fast).Wants);
        Assert.True(Choose(low).Wants);
    }

    private RatingPlay Play(RatingPlayMode mode, IRatingStore? maps, IRatingStore? steer, ILogSink log,
        Func<string, Action, Task> load, IReadOnlyList<HuntingGround> grounds)
    {
        var desk = new RatingDesk(fixture.Dats, maps, string.Empty, log,
            (name, _) => throw new InvalidOperationException($"Rating queued {name} on the movement thread"), TimeProvider.System, load);
        return new RatingPlay(mode, desk, steer, log, TimeProvider.System, () => grounds);
    }

    [RequiresDatsFact]
    public async Task A_walk_can_finish_while_the_dungeon_pick_is_still_running()
    {
        var log = new Sink([]);
        using var thinking = new ThinkingThread(log);
        var desk = new RatingDesk(fixture.Dats, null, string.Empty, log, thinking.Run, TimeProvider.System);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var pick = desk.RunPick(() =>
        {
            started.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(30)), "The walk never released the rating job");
            Assert.True(Thread.CurrentThread.IsBackground);
            Assert.Equal(ThreadPriority.BelowNormal, Thread.CurrentThread.Priority);
        });
        try
        {
            Assert.True(started.Wait(TimeSpan.FromSeconds(10)), "The rating job never started");
            var walk = thinking.Queue("ground-walk", () => 42);
            thinking.Start(waitMilliseconds: 10_000);
            thinking.Pump();
            Assert.True(walk.IsSettled);
            Assert.Equal(42, walk.Result);
            Assert.False(thinking.HoldsDecisions);
            Assert.False(pick.IsCompleted);
        }
        finally
        {
            release.Set();
            await pick.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    [RequiresDatsFact]
    public void An_open_hunt_reacts_to_levels_and_spending_without_waiting_for_a_buff_cycle()
    {
        var state = Mage();
        var q = state.Self.Qualities;
        q.Skills[MageTemplate.Jump] = new SkillDesc(MageTemplate.Jump, 100, 1, 3u, 0, 10u, 0, 0);
        var tables = RatingTables.FromDats(fixture.Dats, string.Empty);
        var body = RatingPlay.BodyOf(state, HerSheetLive.FromState(state, tables.Tables, 0), tables.Jump);
        Assert.True(body.JumpSkill > 0);
        static Task Now(string name, Action work) { work(); return Task.CompletedTask; }
        var play = Play(RatingPlayMode.On, null, null, new Sink([]), Now, [GroundCatalog.Get(Burrow)]);
        play.AskStart();
        void Advance(double now)
        {
            for (var i = 0; i < 6; ++i)
            {
                play.Tick(state, now, 0, Burrow, true, false);
            }
        }

        Advance(0);
        Assert.Equal(1, play.Last?.Pass);
        q.Ints[PlayerQualities.LevelProperty]++;
        Advance(1);
        Assert.Equal(61, play.Last?.Level);
        Assert.Equal(2, play.Last?.Pass);
        Advance(2);
        Assert.Equal(2, play.Last?.Pass);
        q.Int64s[PlayerQualities.AvailableExperienceProperty] = 500;
        Advance(3);
        Assert.Equal(3, play.Last?.Pass);
    }

    private static RatedGround Ground(string key, double? xp, bool open = true, bool generated = false) => new(key, key, xp, 0, open, generated, "a test's");

    /// <summary>The rule's table: the margin, survival, where she stands, a generated ground with and without a grounds folder, a held ground, and what each mode does with it.</summary>
    [Theory]
    [InlineData(100.0, 119.0, true, false, false, "under-the-bar:the-known-path-stays", "no")]
    [InlineData(100.0, 120.0, true, false, true, "over-the-bar", "switch")]
    [InlineData(100.0, 200.0, false, false, false, "not-setting-off-from-town-and-not-told-to-switch", "switch-at-town")]
    [InlineData(100.0, 200.0, false, true, true, "over-the-bar", "no")] // an order steers: the game switches nothing by itself
    [InlineData(null, 200.0, true, true, true, "current-ground-unavailable", "no")]
    [InlineData(100.0, 90.0, true, true, false, "today-is-the-best-rated", "no")]
    [InlineData(100.0, 0.0, true, false, false, "today-is-the-best-rated", "no")] // the ranking scores nothing she survives there: no candidate
    public void She_leaves_the_known_path_only_for_a_fifth_more_on_a_ground_she_survives_and_only_setting_off_or_told(double? today, double other, bool settingOff, bool told, bool leaves, string why, string acts)
    {
        var pick = GroundPickRule.Decide(RatingPlayMode.Report, "known", [Ground("known", today), Ground("other", other), Ground("shut", 1e9, open: false)], settingOff, told);
        Assert.Equal((leaves, why), (pick.Leaves, pick.Why));
        Assert.Equal("no", pick.Acts); // report only: nothing acts
        Assert.Contains("mode=report", pick.Line(3), StringComparison.Ordinal);
        Assert.Contains($"would={(leaves ? "leave" : "stay")} acts=no why={why}", pick.Line(3), StringComparison.Ordinal);

        var on = GroundPickRule.Decide(RatingPlayMode.On, "known", [Ground("known", today), Ground("other", other), Ground("shut", 1e9, open: false)], settingOff, told);
        Assert.Equal((leaves, why, acts), (on.Leaves, on.Why, on.Acts));
        Assert.Equal(acts != "no" || (leaves && told), on.Wants);
        Assert.Contains($"acts={acts} why={why}", on.Line(3), StringComparison.Ordinal);
    }

    [Fact]
    public void A_generated_ground_is_a_candidate_only_with_a_grounds_folder_a_held_ground_is_none_and_the_options_parse()
    {
        RatedGround[] rated = [Ground("known", 100), Ground("hand", 150), Ground("auto-made", 300, generated: true)];
        var given = GroundPickRule.Decide(RatingPlayMode.On, "known", rated, settingOff: true, toldToSwitch: false, generatedGiven: true);
        Assert.Equal(("auto-made", "over-the-bar", "switch"), (given.Best!.Key, given.Why, given.Acts));
        Assert.Equal(2.0, given.Gain!.Value, 9);
        Assert.Contains("survives=yes", given.Line(1), StringComparison.Ordinal);

        var none = GroundPickRule.Decide(RatingPlayMode.On, "known", rated, settingOff: true, toldToSwitch: false, generatedGiven: false);
        Assert.Equal(("hand", true), (none.Best!.Key, none.Wants));
        Assert.Equal("auto-made: generated, and the run was given no grounds folder", Assert.Single(none.PassedOver));

        // a ground set aside for a buff cycle, held at launch or named never to be picked is passed over, and the next best is weighed
        var held = GroundPickRule.Decide(RatingPlayMode.On, "known", rated, true, false, true, key => key == "auto-made" ? "a test's retreat" : key == "hand" ? "settings:command: a test's file" : null);
        Assert.Equal(("known", false, "today-is-the-best-rated", "no"), (held.Best!.Key, held.Wants, held.Why, held.Acts));
        Assert.Equal(["hand: held: settings:command: a test's file", "auto-made: held: a test's retreat"], held.PassedOver);
        Assert.Equal("no-ground-rated", GroundPickRule.Decide(RatingPlayMode.Report, "known", [Ground("known", null)], true, true).Why);

        RatingPlayOptions Parse(params string[] args) => RatingPlayOptions.FromArguments(CommandLineArgument.ParseAll(args));
        Assert.Equal(RatingPlayMode.Off, Parse().Mode);
        foreach (string[] legacy in new string[][] { [], ["--rating-in-play=off"], ["--rating-in-play=report"] })
        {
            Assert.Equal(RatingPlayMode.On, RatingPlayOptions.FromArguments(CommandLineArgument.ParseAll(legacy), automaticHunt: true).Mode);
        }
        Assert.Equal(RatingPlayMode.Report, Parse("--rating-in-play=report").Mode);
        Assert.Equal(RatingPlayMode.On, Parse("--rating-in-play=on").Mode);
        Assert.Single(Parse("--rating-in-play=yes").Errors);
        Assert.Contains(OptionCatalog.RatingPlay().Options, o => o.Name == RatingPlayOptions.Name);
    }

    /// <summary>Ruling 6 on synthetic kinds: with slack in the respawn cycle every kind she wins adds experience; once the kills fill the cycle, the kind with the poorest experience a second is dropped while that raises the hour.</summary>
    [Fact]
    public void A_kind_is_a_target_when_hunting_it_does_not_lower_her_experience_an_hour()
    {
        RatedTargetKind[] kinds =
        [
            new(1, 10, 1000, 10, 0.001), // 100 XP a second
            new(2, 10, 100, 10, 0.001), // 10 XP a second
            new(3, 10, 5000, 10, 0.5), // lost alone
            new(4, 10, 0, null, null), // no kill
        ];
        var slack = RatedTargets.Choose(kinds, cycleSeconds: 300, standSeconds: 0, deathBar: 0.01);
        Assert.True(slack[1].Target && slack[2].Target); // 200 s of kills in a 300 s cycle: both add
        Assert.False(slack[3].Target);
        Assert.Contains("one alone is lost", slack[3].Why, StringComparison.Ordinal);
        Assert.False(slack[4].Target);

        var busy = RatedTargets.Choose(kinds, cycleSeconds: 60, standSeconds: 0, deathBar: 0.01);
        Assert.True(busy[1].Target);
        Assert.False(busy[2].Target); // 200 s of kills against a 60 s cycle: the poorer kind lowers the hour
        Assert.Contains("would lower her experience an hour", busy[2].Why, StringComparison.Ordinal);
        Assert.True(RatedTargets.Choose([kinds[1]], 60, 0, 0.01)[2].Target); // the only thing left is hunted
    }

    /// <summary>Ruling 6's report-only step on a hand-written ground: the kinds of its slots carry her numbers, and each kind where the ground's own list and the rating's choice differ is one sentence.</summary>
    [Fact]
    public void A_hand_written_grounds_list_is_set_against_the_ratings_choice_kind_by_kind()
    {
        var her = new SpotHer("Synthetic Mage", 30, "test", 0.01, new Dictionary<uint, SpotKill>
        {
            [236] = new(236, "Female Tusker", 900, 12, null, null, [0.001]),
            [99] = new(99, "Synthetic Drudge", 50, 4, null, null, [0.0], Attackable: false),
        });
        var kinds = RatedTargets.KindsOf([236, 236, 99, 7], her);
        Assert.Equal(
            [new RatedTargetKind(236, 2, 900, 12, 0.001), new RatedTargetKind(99, 1, 50, null, 0.0), new RatedTargetKind(7, 1, 0, null, null)],
            kinds); // a kind ACE does not let be attacked has no kill; a kind she has no number on has none either

        var burrow = GroundCatalog.Get(Burrow); // its list fights Female Tusker 236 and 22589 and names nothing else
        var roles = new Dictionary<uint, (bool Target, string Why)> { [236] = (false, "why-236"), [22589] = (true, "why-22589"), [99] = (true, "why-99"), [7] = (false, "why-7") };
        var differ = RatedTargets.AgainstList(burrow, roles, wcid => "kind " + wcid);
        Assert.Equal(
            ["kind 99 (99): the list does not name it, the rating would hunt it: why-99", "kind 236 (236): the list fights it, the rating would skip it: why-236"],
            differ); // 22589 and 7 agree: hunted by both, skipped by both
    }

    [Fact]
    public void A_generated_hunt_cannot_lose_all_targets_to_inaccessible_high_xp_slots()
    {
        var her = new SpotHer("Mage", 71, "test", 0.01, new Dictionary<uint, SpotKill>
        {
            [1] = new(1, "Near", 100, 12, null, null, [0.0]),
            [2] = new(2, "Far", 10000, 1, null, null, [0.0]),
        });
        var world = new DraftWorld([], [new(1, 1, 10, 1), new(1, 2, 20, 2), new(1, 3, 30, 2)], [], [], null, []);
        var slots = AutoGround.ReachableSlots(world, new HashSet<uint> { 10, 20 }, new HashSet<uint> { 20 });
        var roles = AutoGround.RatedRoles(world, slots, her);
        Assert.True(Assert.Single(roles).Value.Target);
        Assert.True(roles.ContainsKey(1));
        Assert.Empty(AutoGround.RatedRoles(world, [], her));
    }

    [Fact]
    public void A_live_hunt_rates_reachable_spawns_only_and_replaces_the_plan_each_pass()
    {
        var ground = GroundCatalog.Get(Burrow);
        var here = ground.Arrival.Cell;
        Assert.True(ground.IsWalkable(here));
        MapSlot Slot(int i, uint wcid, uint cell) => new(i, 1, wcid, "creature", 1, cell, default, false);
        var slots = new[] { Slot(1, 236, here), Slot(2, 22589, here), Slot(3, 99, here), Slot(4, 22589, 0) };
        var her = new SpotHer("Mage", 30, "test", 0.01, new Dictionary<uint, SpotKill>
        {
            [236] = new(236, "Female Tusker", 900, 12, null, null, [0.001]),
            [22589] = new(22589, "Tusker", 950, 11, null, null, [0.3]),
            [99] = new(99, "Unattackable", 99999, 1, null, null, [0.0], Attackable: false),
        });
        ground = ground with { Targets = [] };
        var first = RatedTargets.ForHunt(ground, slots, her, 0);
        Assert.Equal(236u, Assert.Single(FightTargets.Discovered(ground, first!)).Wcid);
        Assert.Equal(236u, Assert.Single(first!));
        Assert.Empty(RatedTargets.ForHunt(ground, slots, her with { DeathBar = 0 }, 0)!);
        Assert.Null(RatedTargets.ForHunt(ground, [slots[2], slots[3]], her, 0));

        var gate = new FirstPickGate();
        var pick = GroundPickRule.Decide(RatingPlayMode.On, Burrow, [], settingOff: false, toldToSwitch: false) with
        {
            HuntKinds = new Dictionary<string, IReadOnlySet<uint>> { [Burrow] = first! },
        };
        gate.Picked(pick);
        Assert.Null(gate.HuntKinds(Burrow)); // unarmed job
        gate.Arm(new Sink([]), () => { });
        gate.Picked(pick);
        Assert.Same(first, gate.HuntKinds(Burrow));
        Assert.Null(gate.HuntKinds("another-ground"));
        Assert.Empty(gate.PlanFor("another-ground")!);
        gate.Invalidate();
        Assert.True(gate.Holding);
        Assert.Empty(gate.PlanFor(Burrow)!);
        var later = RatedTargets.ForHunt(ground, slots, her with { DeathBar = 0.5 }, 0);
        gate.Picked(pick with { HuntKinds = new Dictionary<string, IReadOnlySet<uint>> { [Burrow] = later! } });
        Assert.False(gate.Holding);
        Assert.Equal(22589u, Assert.Single(gate.HuntKinds(Burrow)!));
        Assert.Equal(236u, Assert.Single(first!)); // the current fight keeps its snapshot
        gate.Picked(pick with { Mode = RatingPlayMode.Report });
        Assert.Null(gate.HuntKinds(Burrow));
    }

    private sealed class Folder(string folder) : IRatingStore
    {
        public string? Read(string name) => Path.Combine(folder, name) is var path && File.Exists(path) ? File.ReadAllText(path) : null;

        public void Write(string name, string text)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name), text);
        }
    }

    private sealed class Sink(List<string> lines) : ILogSink
    {
        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields) => lines.Add(message);
    }

    [RequiresDatsFact]
    public void A_report_only_pass_logs_the_pick_beside_today_s_ground_at_the_run_s_start_and_once_a_buff_cycle()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lifestone-rating-play-" + Guid.NewGuid().ToString("N"));
        try
        {
            var lines = new List<string>();
            var jobs = new List<string>();
            var grounds = new[] { GroundCatalog.Get(Burrow), GroundCatalog.Get("holtburg-outskirts") };
            Task Now(string name, Action work)
            {
                jobs.Add(name);
                work(); // the test's threads: the job runs at once
                return Task.CompletedTask;
            }

            var play = Play(RatingPlayMode.Report, new Folder(Path.Combine(folder, "maps")), new Folder(Path.Combine(folder, "desk")), new Sink(lines), Now, grounds);
            var state = Mage();
            void Ticks(int cycle, int count)
            {
                for (var i = 0; i < count; i++)
                {
                    play.Tick(state, 0, cycle, Burrow, settingOff: true, toldToSwitch: false);
                }
            }

            Ticks(0, 10); // the run's start, before her first buff cycle: report rates at once and waits for nobody's ask
            Assert.Equal(["rating tables", "rating map " + Burrow, "rating map holtburg-outskirts", "rating pick"], jobs);
            var pick = Assert.Single(lines, l => l.StartsWith("rating-pick: mode=report buff_cycle=0 today=" + Burrow, StringComparison.Ordinal));
            output.WriteLine(pick);
            Assert.Contains(" acts=no ", pick, StringComparison.Ordinal);
            Assert.Contains(" at=run-start ", pick, StringComparison.Ordinal);
            Assert.Contains(lines, l => l.StartsWith("rating-pick: candidates: buff_cycle=0 at=run-start", StringComparison.Ordinal) && l.Contains("only hand-written grounds are candidates", StringComparison.Ordinal));
            Assert.Equal((0, 1, 60), (play.Last!.Cycle, play.Last.Pass, play.Last.Level));
            Assert.Contains(lines, l => l.StartsWith("rating-pick: waits: buff_cycle=0 at=run-start", StringComparison.Ordinal)); // the missing maps are a named wait
            Assert.DoesNotContain(lines, l => l.Contains("first-departure", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.StartsWith("rating-pick: ground=holtburg-outskirts xp_h=", StringComparison.Ordinal) && l.Contains("outdoor circuit estimate", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.StartsWith("rating-pick: ground=" + Burrow + " xp_h=", StringComparison.Ordinal));
            var targets = Assert.Single(lines, l => l.StartsWith("rating-targets: ground=" + Burrow + " report-only: kinds=", StringComparison.Ordinal)); // ruling 6's report-only step on the hand-written ground
            output.WriteLine(targets);
            Assert.Contains("(the ground's own list stands;", targets, StringComparison.Ordinal);
            Assert.Equal(Burrow, play.Last!.Today);
            Assert.False(play.Last.Leaves);

            // her sheet and the pick are written for the MCP's rate call, and the sheet reads back
            var sheet = HerSheetJson.Read(File.ReadAllText(Path.Combine(folder, "desk", RatingPlay.SheetFileName)));
            Assert.Equal("Synthetic Mage", sheet.Name);
            Assert.Contains("\"today\": \"" + Burrow + "\"", File.ReadAllText(Path.Combine(folder, "desk", RatingPlay.PickFileName)), StringComparison.Ordinal);

            Ticks(0, 10); // still no buff cycle: no second pass
            Assert.Equal(4, jobs.Count);
            Ticks(1, 10); // her first buff cycle: the maps are this run's, and the pick is made again
            Assert.Equal(7, jobs.Count);
            Assert.Single(lines, l => l.StartsWith("rating-pick: mode=report buff_cycle=1 ", StringComparison.Ordinal) && l.Contains(" at=buff-cycle ", StringComparison.Ordinal));
            Ticks(1, 10); // the same buff cycle: no second pass
            Assert.Equal(7, jobs.Count);
            Ticks(2, 10);
            Assert.Equal(3, lines.Count(l => l.StartsWith("rating-pick: mode=report", StringComparison.Ordinal)));
            Assert.Equal(1, play.Built.Maps);

            Ticks(0, 10); // the host built the next run, whose buff cycles count from 0: no pass for that, and one at its first buff cycle
            Assert.Equal(3, lines.Count(l => l.StartsWith("rating-pick: mode=report", StringComparison.Ordinal)));
            Assert.Single(lines, l => l.StartsWith("rating-pick: a new run counts her buff cycles from 0", StringComparison.Ordinal));
            Ticks(1, 10);
            Assert.Equal(4, lines.Count(l => l.StartsWith("rating-pick: mode=report", StringComparison.Ordinal)));

            var off = Play(RatingPlayMode.Off, null, null, new Sink(lines), (_, _) => throw new InvalidOperationException("off runs nothing"), grounds);
            off.Tick(state, 0, 5, Burrow, true, true);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [RequiresDatsFact]
    public void With_on_the_start_pick_is_asked_by_her_first_departure_which_waits_for_it_and_no_other_does()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lifestone-rating-first-" + Guid.NewGuid().ToString("N"));
        try
        {
            var lines = new List<string>();
            var jobs = new List<string>();
            var grounds = new[] { GroundCatalog.Get(Burrow), GroundCatalog.Get("holtburg-outskirts") };
            Task Now(string name, Action work)
            {
                jobs.Add(name);
                work();
                return Task.CompletedTask;
            }

            var play = Play(RatingPlayMode.On, new Folder(Path.Combine(folder, "maps")), null, new Sink(lines), Now, grounds);
            var gate = new FirstPickGate();
            gate.Arm(new Sink(lines), play.AskStart);
            var state = Mage();
            void Ticks(int cycle, int count)
            {
                for (var i = 0; i < count; i++)
                {
                    play.Tick(state, 0, cycle, Burrow, settingOff: true, toldToSwitch: false);
                    if (play.Last is { } last)
                    {
                        gate.Picked(last); // the host's order: after her switch read the pick
                    }
                }
            }

            Ticks(0, 10); // in town before her pass: the maps are made ahead, and no sums are made on a sheet her pass has yet to change
            Assert.Equal(["rating tables", "rating map " + Burrow, "rating map holtburg-outskirts"], jobs);
            Assert.Null(play.Last);
            Assert.Single(lines, l => l.StartsWith("rating-pick: maps: the maps of 2 grounds are read or built now, ahead of the start pick", StringComparison.Ordinal));
            Assert.True(gate.Holding);

            Assert.NotNull(gate.Hold(100, Burrow)); // her first departure: the start pick is asked, and she waits
            Assert.NotNull(gate.Hold(100.1, Burrow));
            var wait = Assert.Single(lines, l => l.StartsWith("rating-pick: first-departure: waits:", StringComparison.Ordinal));
            Assert.Contains("149.2 s at most (FirstPickGate.BoundSeconds", wait, StringComparison.Ordinal);
            Assert.Contains("a hunt on " + Burrow + " requires a safe plan", wait, StringComparison.Ordinal);

            Ticks(0, 10);
            Assert.Single(lines, l => l.StartsWith("rating-pick: mode=on buff_cycle=0 today=" + Burrow, StringComparison.Ordinal) && l.Contains(" at=run-start ", StringComparison.Ordinal));
            Assert.Equal(1, play.Built.Maps); // built ahead, and this run's for the pass
            Assert.Single(lines, l => l.StartsWith("rating-pick: first-departure: picked: buff_cycle=0 today=" + Burrow, StringComparison.Ordinal));
            Assert.Null(gate.Hold(101, Burrow)); // the pick is made: she sets off
            Assert.False(gate.Holding);

            Ticks(0, 10);
            Ticks(1, 10); // later buff cycles rate once each, and a later departure waits for nothing
            Ticks(1, 10);
            Assert.Equal(2, lines.Count(l => l.StartsWith("rating-pick: mode=on", StringComparison.Ordinal)));
            Assert.Null(gate.Hold(5000, Burrow));
            Assert.Single(lines, l => l.StartsWith("rating-pick: first-departure: waits:", StringComparison.Ordinal));
            Assert.DoesNotContain(lines, l => l.StartsWith("rating-pick: first-departure: bound:", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void An_empty_town_pick_is_rechecked_once_at_departure_before_waiting_at_home()
    {
        var gate = new FirstPickGate();
        var rechecks = 0;
        gate.Arm(new Sink([]), () => { }, () => rechecks++);
        // RatingPlay publishes a completed empty plan. A null plan means no assessment yet.
        var empty = GroundPickRule.Decide(RatingPlayMode.On, Burrow, [], settingOff: true, toldToSwitch: false) with
        {
            HuntKinds = new Dictionary<string, IReadOnlySet<uint>>(),
        };
        gate.Picked(empty);
        Assert.True(gate.WaitAtHome(10));
        Assert.Equal(1, rechecks);
        Assert.True(gate.Holding);
        Assert.True(gate.Unavailable(Burrow));
        Assert.NotNull(gate.Hold(10, Burrow));

        gate.Picked(empty);
        Assert.True(gate.WaitAtHome(12));
        Assert.True(gate.Unavailable(Burrow));
        Assert.True(gate.Holding);
        Assert.NotNull(gate.Hold(12 + FirstPickGate.BoundSeconds - 1, Burrow));
        Assert.Equal(1, rechecks);
        Assert.NotNull(gate.Hold(12 + FirstPickGate.BoundSeconds, Burrow));
        Assert.Equal(2, rechecks);

        gate.Picked(GroundPickRule.Decide(RatingPlayMode.On, Burrow, [Ground(Burrow, 100)], true, false) with
        {
            HuntKinds = new Dictionary<string, IReadOnlySet<uint>> { [Burrow] = new HashSet<uint> { 236 } },
        });
        Assert.False(gate.Holding);
        Assert.False(gate.Unavailable(Burrow));
        gate.Picked(empty);
        Assert.True(gate.WaitAtHome(300));
        Assert.Equal(3, rechecks);
    }

    [Fact]
    public void An_armed_gate_rejects_an_unrated_departure_at_the_bound_and_an_unarmed_gate_holds_nothing()
    {
        var lines = new List<string>();
        var asked = 0;
        var gate = new FirstPickGate();
        Assert.Null(gate.Hold(0, Burrow)); // off, report, another job: nothing is armed and nothing waits
        Assert.Empty(lines);

        gate.Arm(new Sink(lines), () => asked++);
        Assert.NotNull(gate.Hold(10, Burrow));
        Assert.NotNull(gate.Hold(10 + FirstPickGate.BoundSeconds - 0.1, Burrow));
        Assert.Equal(1, asked);
        Assert.Equal(FirstPickGate.MeasuredBuildSeconds + FirstPickGate.MeasuredSlowestMapSeconds, FirstPickGate.BoundSeconds);

        Assert.Null(gate.Hold(10 + FirstPickGate.BoundSeconds, Burrow)); // no pick in time: today's ground, said by name
        var bound = Assert.Single(lines, l => l.StartsWith("rating-pick: first-departure: bound:", StringComparison.Ordinal));
        Assert.Contains("no verified hunt on " + Burrow, bound, StringComparison.Ordinal);
        Assert.True(gate.Unavailable(Burrow));
        Assert.False(gate.Holding);
        Assert.Null(gate.Hold(11, Burrow));
        Assert.Equal(2, lines.Count);

        // a buff cycle's pick made before the first departure opens it with no wait and no line: the departure takes that pick, as every later one does
        var early = new FirstPickGate();
        early.Arm(new Sink(lines), () => asked++);
        early.Picked(GroundPickRule.Decide(RatingPlayMode.On, Burrow, [], settingOff: false, toldToSwitch: false));
        Assert.Null(early.Hold(0, Burrow));
        Assert.Equal((1, 2), (asked, lines.Count));
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.WeighsGrounds));
    }

    [RequiresDatsFact]
    public void A_pick_s_numbers_on_a_kind_are_the_group_member_s_with_what_the_kind_casts_on_itself()
    {
        var sheet = RatingFixtures.Synthetic();
        var tables = RatingTables.FromDats(fixture.Dats, string.Empty);
        bool Differs(uint wcid) => Bestiary.Find(wcid) is { } k && GroupMember.Of(sheet, k, tables.Times, tables.Paces) is { Rating.Rated: true } m && m.Rating.Best.SecondsPerKill != KindRating.Of(sheet, k).Best.SecondsPerKill;
        var ground = GroundCatalog.All.Where(g => g.Outdoor is null).OrderBy(g => g.Key, StringComparer.Ordinal).First(g => g.Respawn.Slots.Any(s => Differs(s.Wcid)));
        var read = new RatedGroundMaps(fixture.Dats, null).For(ground);
        Assert.NotNull(read.Map);
        var kind = Bestiary.Find(read.Map!.Slots.Select(s => s.Wcid).Where(Differs).Order().First())!;
        var member = GroupMember.Of(sheet, kind, tables.Times, tables.Paces);
        var bare = KindRating.Of(sheet, kind).Best;
        var (_, _, her) = RatingPlay.Compute(RatingPlayMode.Report, sheet, new RatedBody(sheet.Name, sheet.Level), ground.Key, false, false, [(ground, read)], tables, GroundCatalog.EmbeddedKeys());
        output.WriteLine(FormattableString.Invariant($"{kind.Identity.Name} ({kind.Wcid}, {ground.Key}) on the synthetic sheet: its heal {member.Magic.HealPerSecond:0.##}/s, its buff casts {member.Magic.BuffsPerSecond:0.###}/s, Magic Defense +{member.Magic.MagicDefenceAdd:0}; seconds a kill {bare.SecondsPerKill:0.##} without its own magic, {member.Rating.Best.SecondsPerKill:0.##} with it; the pick reads {her.Kills[kind.Wcid].SecondsPerKill:0.##}"));
        Assert.Equal(member.Rating.Best.SecondsPerKill - CastGesturePlanner.RecoilSeconds, her.Kills[kind.Wcid].SecondsPerKill);
        Assert.NotEqual(bare.SecondsPerKill - CastGesturePlanner.RecoilSeconds, her.Kills[kind.Wcid].SecondsPerKill);
    }
}
