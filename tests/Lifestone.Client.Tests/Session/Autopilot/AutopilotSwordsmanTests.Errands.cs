using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The quests he starts by himself, through the job itself: which errand of its band he picks, and how the line of a turn-in names his way home.</summary>
public sealed partial class AutopilotSwordsmanTests
{
    /// <summary>Two errands alike but for the quest they are. The stone's only fetches what other quests take, and he is given the sword's: he starts it as any other.</summary>
    [Theory]
    [InlineData("nen-ai-pet-drudge")]
    [InlineData("minor-smoldering-stone")]
    public void He_starts_an_errand_of_its_band(string key)
    {
        var errand = LadderErrandTests.Errand(from: 5, before: 30, key: key);
        var (w, hands) = AfterHisFirstJourney();
        var timers = w.Quests = new QuestTimers("Hazzard");
        var station = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind != StationKinds.Quest ? station(spec) : new ScriptedRun(
            spec.Name,
            _ =>
            {
                timers.Complete(errand, DateTimeOffset.UnixEpoch, QuestTimers.HowReply);
                return ScenarioStatus.Succeeded;
            },
            () => "done");
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = false });
        autopilot.TrophyQuests = [errand];

        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000, _ => hands.Pump());

        Assert.Equal([key], w.Factory.Made.Where(m => m.Kind == StationKinds.Quest).Select(m => m.Arguments[JourneyPlans.QuestArgument]));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith($"autopilot quest: key={key}: skipped: ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The golem that carries the sword's motes takes nothing from fire and all of lightning (weenie_properties_float 67 and 70 of 23082 are 0 and 1). With a sword of fire alone he stays out of its caves, the story says why once
    /// and the next due errand is taken; with a sword of lightning in his pack he goes.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_swords_errand_waits_for_a_weapon_that_hurts_what_carries_its_motes(bool lightning)
    {
        const string Key = "atlan-sword";
        using var dats = DatSet.Open();
        var hunt = QuestCatalog.Get(Key).Steps.Single(s => s.Kind == QuestStepKind.HuntUntil);
        var errand = LadderErrandTests.Errand(from: 5, before: 30, key: Key) with { Steps = [hunt] };
        var (w, hands) = AfterHisFirstJourney();
        (w.Trip.View.Dats, w.Trip.View.SkillTable) = (dats, SkillTableData.Load(dats));
        hands.Lose(w.Trip.Vendor.State.Objects.All.Single(o => o.Weenie.WeenieClassId == HandItem.AcademyDirk.Wcid).Guid);
        hands.Wear(Sword("Flaming Broad Sword", 0x10));
        if (lightning)
        {
            hands.Give(Sword("Lightning Broad Sword", 0x40));
        }

        var (started, putOff) = ErrandsOnTheWayOut(w, hands, errand);

        Assert.Equal(lightning ? [Key, AnotherErrand] : [AnotherErrand], started);
        Assert.Equal(lightning ? [] : [AutopilotPlain.WaitsForWeapon("the quest A test errand", "Nubilous Golem")], putOff);

        static HandItem Sword(string name, uint type) =>
            new(name, 31115, 0x1, EquipMask.MeleeWeapon, 100, 20, 50, 44) { DamageType = type, Value = 10, Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 } };
    }

    /// <summary>
    /// The golem of the motes kills him on his own lines, whatever he holds. On a run without the buff bot the errand waits for the golem he can beat; with the bot, every visit renews the round he beats it under. The weapon judged is
    /// the one his hands take there, not the fire sword in his hand, which cannot hurt it.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void The_swords_errand_waits_without_the_bot_while_its_golem_is_too_much_for_him(bool bot, bool tooMuch)
    {
        const string Key = "atlan-sword";
        const uint NubilousGolem = 23082;
        using var dats = DatSet.Open();
        var hunt = QuestCatalog.Get(Key).Steps.Single(s => s.Kind == QuestStepKind.HuntUntil);
        var errand = LadderErrandTests.Errand(from: 5, before: 30, key: Key) with { Steps = [hunt] };
        var (w, hands) = AfterHisFirstJourney();
        (w.Trip.View.Dats, w.Trip.View.SkillTable) = (dats, SkillTableData.Load(dats));
        hands.Lose(w.Trip.Vendor.State.Objects.All.Single(o => o.Weenie.WeenieClassId == HandItem.AcademyDirk.Wcid).Guid);
        hands.Wear(Blade("Flaming Broad Sword", 0x10));
        hands.Give(Blade("Lightning Broad Sword", 0x40));
        var judged = new HashSet<string>();
        w.Prime = c => c.Facts.WallDeath = (session, wcid) =>
        {
            if (wcid != NubilousGolem)
            {
                return 0;
            }

            judged.Add(SwingHunt.Priced(session, GroundCatalog.TryGet(hunt.Ground!)!, hunt) is { } p ? $"{p.Carrier.Name}: {p.Weapon.Name}" : "none");
            return tooMuch ? 1 : 0;
        };

        var (started, putOff) = ErrandsOnTheWayOut(w, hands, errand, bot);

        var waits = !bot && tooMuch;
        Assert.Equal(waits ? [AnotherErrand] : [Key, AnotherErrand], started);
        Assert.Equal(waits ? [AutopilotPlain.WaitsForCave("the quest A test errand", "Nubilous Golem")] : [], putOff);
        Assert.Equal(bot ? [] : ["Nubilous Golem: Lightning Broad Sword"], judged);

        static HandItem Blade(string name, uint type) =>
            new(name, 31115, 0x1, EquipMask.MeleeWeapon, 100, 20, 50, 44) { DamageType = type, Value = 10, Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 } };
    }

    /// <summary>The errand to a stone's cave goes by the villa's own rule: one he cannot beat alone stands there, so he leaves it, the story says so once, and the next due errand is taken.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_stones_errand_waits_while_a_guard_of_its_cave_is_too_much_for_him(bool beats)
    {
        const string Key = "minor-smoldering-stone";
        var errand = LadderErrandTests.Errand(from: 5, before: 30, key: Key);
        var (w, hands) = AfterHisFirstJourney();
        w.Prime = c => c.Facts.WallDeath = (_, wcid) => wcid == Gout && !beats ? 1 : 0;

        var (started, putOff) = ErrandsOnTheWayOut(w, hands, errand);

        Assert.Equal(beats ? [Key, AnotherErrand] : [AnotherErrand], started);
        Assert.Equal(beats ? [] : [AutopilotPlain.WaitsForCave("the quest A test errand", "Gout")], putOff);
    }

    /// <summary>
    /// The sword's own errand ends with the walk to its stone, so it asks the same of that cave. A Gout takes nothing from fire (weenie_properties_float 67 of 21164 is 0): with a sword of fire alone he stays away. With his dirk in the
    /// pack he goes, for the walk takes that one in hand first, and the five that come together are asked about with it too.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_swords_errand_waits_for_the_cave_of_its_stone_unless_a_weapon_of_his_packs_hurts_the_guard(bool dirk)
    {
        const string Key = "atlan-sword";
        using var dats = DatSet.Open();
        var errand = LadderErrandTests.Errand(from: 5, before: 30, key: Key) with { Steps = [QuestCatalog.Get("minor-smoldering-stone").Steps.Single(s => s.Kind == QuestStepKind.PickUp)] };
        var (w, hands) = AfterHisFirstJourney();
        (w.Trip.View.Dats, w.Trip.View.SkillTable) = (dats, SkillTableData.Load(dats));
        w.Prime = c => (c.Facts.WallDeath, c.Facts.PackDeath) = ((_, wcid) => wcid == Gout ? 1 : 0, (_, _, weapon) => weapon?.Name == HandItem.AcademyDirk.Name ? 0 : 1);
        w.Trip.Vendor.H.Describe(SwordsmanSheet.At(20)); // at level 5 no swing of his outpaces a Gout's regeneration
        hands.Lose(w.Trip.Vendor.State.Objects.All.Single(o => o.Weenie.WeenieClassId == HandItem.AcademyDirk.Wcid).Guid);
        if (dirk)
        {
            hands.Give(SwordsmanSheet.Dirk); // with what a swing reads of it
        }

        hands.Wear(new HandItem("Flaming Broad Sword", 31115, 0x1, EquipMask.MeleeWeapon, 100, 20, 50, 44) { DamageType = 0x10, Value = 10, Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 } });

        var (started, putOff) = ErrandsOnTheWayOut(w, hands, errand);

        Assert.Equal(dirk ? [Key, AnotherErrand] : [AnotherErrand], started);
        Assert.Equal(dirk ? [] : [AutopilotPlain.WaitsForCave("the quest A test errand", "Gout")], putOff);
    }

    /// <summary>A weapon is kept for the hunt of an errand still ahead of him too: what he finds before the errand's first level is what he hunts with then. One whose last level is behind him keeps none.</summary>
    [Theory]
    [InlineData(5, 10, true)]
    [InlineData(-3, 0, false)]
    public void A_hunt_ahead_of_him_counts_for_what_he_keeps(int from, int before, bool counts)
    {
        var (w, hands) = AfterHisFirstJourney();
        var state = w.Trip.Vendor.State;
        var level = state.Self.Qualities.Level;
        var hunt = QuestCatalog.Get("atlan-sword").Steps.Single(s => s.Kind == QuestStepKind.HuntUntil);
        var errand = LadderErrandTests.Errand(from: level + from, before: level + before, key: "atlan-sword") with { Steps = [hunt] };

        _ = ErrandsOnTheWayOut(w, hands, errand);

        Assert.Equal(level, state.Self.Qualities.Level);
        Assert.Equal(counts, Lifestone.Client.Session.Fighter.WeaponWorth.For(state).Quarry.Any(q => q.Name == "Nubilous Golem"));
    }

    /// <summary>An errand whose roll his skill is too low for is put off, and the story names the skill once.</summary>
    [Fact]
    public void An_errand_that_waits_for_its_roll_says_which_skill_is_too_low()
    {
        const string Key = "atlan-sword";
        var roll = QuestCatalog.Get(Key).Steps.First(s => s.RecipeSkill is not null && s.RecipeDifficulty is not null);
        var (w, hands) = AfterHisFirstJourney();

        var (started, putOff) = ErrandsOnTheWayOut(w, hands, LadderErrandTests.Errand(from: 5, before: 30, key: Key) with { Steps = [roll] });

        Assert.DoesNotContain(Key, started);
        Assert.Equal([AutopilotPlain.WaitsForRoll("the quest A test errand", "Alchemy")], putOff);
    }

    /// <summary>One Gout is his and the five that come together are not: the errand to their cave waits as it does for one that is too much for him.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_stones_errand_waits_while_the_creatures_of_its_cave_are_too_many_for_him_together(bool beats)
    {
        const string Key = "minor-smoldering-stone";
        var errand = LadderErrandTests.Errand(from: 5, before: 30, key: Key);
        var (w, hands) = AfterHisFirstJourney();
        w.Prime = c => (c.Facts.WallDeath, c.Facts.PackDeath) = ((_, _) => 0, (_, pack, _) => pack.Single() == (Gout, 5) && !beats ? 1 : 0);

        var (started, putOff) = ErrandsOnTheWayOut(w, hands, errand);

        Assert.Equal(beats ? [Key, AnotherErrand] : [AnotherErrand], started);
        Assert.Equal(beats ? [] : [AutopilotPlain.WaitsForCavePack("the quest A test errand", 5)], putOff);
    }

    /// <summary>The forged sword wants the stone of the same cave. With the sword in his pack the stone is the next thing to get, so the errand waits as the stone's own does. Before that, and with the stone in his pack too, he goes.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void The_swords_errand_waits_for_the_stones_cave_once_the_stone_is_next(bool forged, bool stone)
    {
        const string Key = "atlan-sword";
        const uint AtlanSword = 46088;
        var errand = LadderErrandTests.Errand(from: 5, before: 30, key: Key) with { Steps = [.. QuestCatalog.Get(Key).Steps.SkipWhile(s => s.Kind != QuestStepKind.Give)] };
        Assert.Equal(AtlanSword, QuestResume.ProductOf(errand.Steps[0])!.Value.Wcid);
        var (w, hands) = AfterHisFirstJourney();
        w.Prime = c => (c.Facts.WallDeath, c.Facts.PackDeath) = ((_, _) => 0, (_, pack, _) => pack[0].Wcid == Gout ? 1 : 0);
        if (forged)
        {
            hands.Give(new HandItem("Atlan Sword", AtlanSword, 0x1, EquipMask.MeleeWeapon, 100, 20, 50, 44));
        }

        if (stone)
        {
            hands.Give(new HandItem("Minor Smoldering Stone", 6320, 0x800, 0, 10));
        }

        var (started, putOff) = ErrandsOnTheWayOut(w, hands, errand);

        var waits = forged && !stone;
        Assert.Equal(waits ? [AnotherErrand] : [Key, AnotherErrand], started);
        Assert.Equal(waits ? [AutopilotPlain.WaitsForCavePack("the quest A test errand", 5)] : [], putOff);
    }

    /// <summary>The villa's fetches go by the same rule: he takes a stone from each cave but the two whose creatures are too many for him together.</summary>
    [Fact]
    public void The_villa_fetches_no_stone_from_a_cave_whose_creatures_are_too_many_for_him_together()
    {
        var (w, hands) = AfterHisFirstJourney();
        w.Prime = c => (c.Facts.WallDeath, c.Facts.PackDeath) = ((_, _) => 0, (_, pack, _) => pack[0].Wcid is Gout or Zefir ? 1 : 0);
        VillaRig.NoHouse(w);
        var now = new DateTimeOffset(2026, 11, 16, 18, 0, 0, TimeSpan.Zero);
        var timers = w.Quests = new QuestTimers("Hazzard");
        var station = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.Logistics => new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "sold=0 bought=0"),
            StationKinds.Villa => new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "ok=yes reason=bought"),
            StationKinds.Quest => new ScriptedRun(
                spec.Name,
                _ =>
                {
                    timers.Complete(QuestCatalog.Get(KeyOf(spec)), now, QuestTimers.HowItem);
                    return ScenarioStatus.Succeeded;
                },
                () => $"key={KeyOf(spec)} from=home steps=2/2 done=yes xp=+0 reward_line=0 timer=saved ok=yes fail=none"),
            _ => station(spec),
        };
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = true, TripAfterKills = 1 });
        (autopilot.TrophyQuests, autopilot.VillaNowForTest, autopilot.VillaMinLevelForTest) = ([], now, 6);

        w.Run(autopilot, a => a.VillaFetches >= 2 && a.State == AutopilotState.KnownState, 20000, _ => hands.Pump());

        Assert.Equal(["minor-shivering-stone", "minor-stinging-stone"], w.Factory.Made.Where(m => m.Kind == StationKinds.Quest).Select(KeyOf));
        string[] passedBy = [.. w.Lines.Where(l => l.StartsWith("villa: the cave of the ", StringComparison.Ordinal))];
        Assert.Collection(
            passedBy,
            l => Assert.StartsWith("villa: the cave of the Minor Smoldering Stone is passed by: 5 of 'Gout' (class 21164) come together, and those she cannot beat at level ", l, StringComparison.Ordinal),
            l => Assert.StartsWith("villa: the cave of the Minor Sparking Stone is passed by: 8 of 'Sufut Zefir' (class 7128) come together", l, StringComparison.Ordinal));
    }

    private const uint Gout = 21164, Zefir = 7128;

    private static string KeyOf(StationSpec spec) => spec.Arguments[JourneyPlans.QuestArgument];

    private const string AnotherErrand = "nen-ai-pet-drudge";

    // the errands he starts from home before his next fight, and what the story says of the ones he puts off: the one given, and one with no fight in it that is due after it
    private static (string[] Started, string[] PutOff) ErrandsOnTheWayOut(ApWorld w, HandsServer hands, Quest errand, bool bot = true)
    {
        Quest[] quests = [errand, LadderErrandTests.Errand(from: 5, before: 40, key: AnotherErrand)];
        var timers = w.Quests = new QuestTimers("Hazzard");
        var station = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind != StationKinds.Quest ? station(spec) : LadderErrandTests.Completes(spec, quests.Single(q => q.Key == KeyOf(spec)), timers);
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = false, BuffBot = bot });
        autopilot.TrophyQuests = quests;
        var told = new List<string>();
        autopilot.Story.Changed += () => told.Add(autopilot.Story.Back(0).Text);

        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000, _ => hands.Pump());

        return ([.. w.Factory.Made.Where(m => m.Kind == StationKinds.Quest).Select(KeyOf)], [.. told.Where(t => t.StartsWith("Putting off", StringComparison.Ordinal))]);
    }

    /// <summary>
    /// The forge asks the ladder what a lost roll costs, and his file's word answers for him. In a run that has measured nothing the cost is looked for, and the log says once why it is not known; with the word off it is not looked for.
    /// </summary>
    [Theory]
    [InlineData("fighter", null, true)]
    [InlineData("fighter", "on", true)]
    [InlineData("fighter", "off", false)]
    [InlineData("climber", "on", false)]
    public void His_file_says_whether_a_roll_is_raised_to_its_worth(string role, string? word, bool raises)
    {
        var text = $"[Settings]\nplays_as = {role}\n{(word is null ? string.Empty : $"rolls_to_worth = {word}\n")}";
        var file = AutopilotSettingsFile.Parse(text);
        Assert.Empty(file.Problems);
        Assert.Equal(word is not null, AutopilotSettingsFile.Write(text, file.Settings).Contains($"\nrolls_to_worth = {word}\n", StringComparison.Ordinal));
        var (w, _) = AfterHisFirstJourney();
        JourneyContext? context = null;
        w.Prime = c => context = c;
        _ = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = false });
        w.Trip.Vendor.State.Policy = CharacterPolicy.Of(file.Settings);

        Assert.Null(context!.Facts.LostRoll!(w.Trip.View, "atlan-sword"));
        Assert.Null(context.Facts.LostRoll(w.Trip.View, "atlan-sword"));

        Assert.Equal(raises ? 1 : 0, w.Lines.Count(l => l.StartsWith("xp: atlan-sword's roll: what a lost one costs is not known yet", StringComparison.Ordinal)));
    }

    /// <summary>The sword's roll is lost in the first run of its errand: nothing is set aside, and he starts it again by himself at his next way home.</summary>
    [Fact]
    public void The_swords_errand_whose_roll_was_lost_starts_again()
    {
        const string Key = "atlan-sword", Fail = "combine:" + RecipeOutcomes.FailedRoll;
        var errand = LadderErrandTests.Errand(from: 5, before: 30, key: Key);
        var (w, hands) = AfterHisFirstJourney();
        var timers = w.Quests = new QuestTimers("Hazzard");
        var station = w.Factory.Script!;
        var calls = 0;
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.Quest)
            {
                return station(spec);
            }

            return ++calls > 1
                ? LadderErrandTests.Completes(spec, errand, timers)
                : new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => LadderErrandTests.Fields(spec, done: false, Fail)) { Failure = Fail + ": both bars are gone" };
        };
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = false });
        autopilot.TrophyQuests = [errand];

        w.Run(autopilot, _ => timers.Get(Key) is not null, 40000, _ => hands.Pump());

        Assert.Equal(2, calls);
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: ", StringComparison.Ordinal) && l.Contains("the roll was lost", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("set aside for one bu", StringComparison.Ordinal));
    }

    /// <summary>On his ground with a trophy due: the trip is the one a recall makes possible, and the line names the command that takes him home.</summary>
    [Fact]
    public void A_trophy_due_on_his_ground_goes_in_from_home_and_the_line_names_the_lifestone_command()
    {
        var tusk = TrophyQuestTests.TuskFemale(ground: Redoubt);
        var (w, hands) = AfterHisFirstJourney();
        w.Quests = new QuestTimers("Hazzard");
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = false });
        autopilot.TrophyQuests = [tusk];
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000, _ => hands.Pump());
        w.Trip.Own("Female Tusker Tusk", 22423, 1, 0);

        bool Called(string line) => line.StartsWith("autopilot quest: key=tusk-female due=yes held=1 from=", StringComparison.Ordinal);
        w.Run(autopilot, _ => w.Lines.Any(Called), 20000, _ => hands.Pump());

        Assert.StartsWith($"autopilot quest: key=tusk-female due=yes held=1 from=home why=she goes home by /lifestone, so the way home from {Redoubt} does not pass ", w.Lines.First(Called), StringComparison.Ordinal);
    }
}
