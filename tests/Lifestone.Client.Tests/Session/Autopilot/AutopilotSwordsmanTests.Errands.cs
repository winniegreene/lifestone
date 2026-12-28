using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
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
    /// <summary>Two errands alike but for the quest they are. The stone's only fetches what the wand's quest takes, which he is not given: he leaves it alone, and the line says why once.</summary>
    [Theory]
    [InlineData("nen-ai-pet-drudge", true)]
    [InlineData("minor-smoldering-stone", false)]
    public void He_starts_an_errand_of_its_band_but_none_that_only_fetches_for_a_quest_he_is_not_given(string key, bool runs)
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

        Assert.Equal(runs ? [key] : [], w.Factory.Made.Where(m => m.Kind == StationKinds.Quest).Select(m => m.Arguments[JourneyPlans.QuestArgument]));
        Assert.Equal(runs ? 0 : 1, w.Lines.Count(l => l.StartsWith($"autopilot quest: key={key}: skipped: {QuestCatalog.NoUseToken}: ", StringComparison.Ordinal)));
    }

    /// <summary>
    /// The golem that carries the sword's motes takes nothing from fire and all of lightning (weenie_properties_float 67 and 70 of 23082 are 0 and 1). With a sword of fire alone he stays out of its caves, and the story says why once;
    /// with a sword of lightning in his pack he goes.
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

        var timers = w.Quests = new QuestTimers("Hazzard");
        var station = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind != StationKinds.Quest ? station(spec) : LadderErrandTests.Completes(spec, errand, timers);
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = false });
        autopilot.TrophyQuests = [errand];
        var told = new List<string>();
        autopilot.Story.Changed += () => told.Add(autopilot.Story.Back(0).Text);

        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000, _ => hands.Pump());

        Assert.Equal(lightning ? 1 : 0, w.Factory.Made.Count(m => m.Kind == StationKinds.Quest));
        Assert.Equal(lightning ? [] : [AutopilotPlain.WaitsForWeapon("the quest A test errand", "Nubilous Golem")], told.Where(t => t.StartsWith("Putting off", StringComparison.Ordinal)));

        static HandItem Sword(string name, uint type) =>
            new(name, 31115, 0x1, EquipMask.MeleeWeapon, 100, 20, 50, 44) { DamageType = type, Value = 10, Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 } };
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
