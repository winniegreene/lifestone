using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.CharacterCreation;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The specialize quests (<see cref="SpecializeSkills"/>), scripted from the Shield warden's one emote (weenie_properties_emote object_Id 45393: category 7 Use, one Give of 45383, no line and no quest) and ACE's
/// <c>SkillAlterationDevice</c>: the gem's question and its answer, the class and the credits after it, and each refusal by its name, once.
/// </summary>
public sealed class QuestSpecializeTests
{
    private const uint Warden = 0x7D599041, Gem = 0x80009201;
    private const uint Shield = FighterTemplate.Shield;

    private static readonly SkillTableFormula Formula = new(0, 1, 1, 2, MageTemplate.Strength, MageTemplate.Coordination);

    private static readonly Dictionary<uint, (string Name, int Trained, int Specialized)> Costs = new()
    {
        [Shield] = ("Shield", 2, 4), [FighterTemplate.MeleeDefense] = ("Melee Defense", 10, 20), [FighterTemplate.HeavyWeapons] = ("Heavy Weapons", 6, 12),
        [MageTemplate.WarMagic] = ("War Magic", 16, 28), [MageTemplate.LifeMagic] = ("Life Magic", 12, 20), [28] = ("Weapon Tinkering", 4, 60),
    };

    private sealed class Castle
    {
        private byte _sequence = 80;

        public Castle(uint shieldClass = 2, int credits = 2, params uint[] specialized)
        {
            Rig = new QuestRig(32)
            {
                SkillTable = SkillTableData.Of([.. Costs.Select(c => new SkillTableEntry(c.Key, c.Value.Name, string.Empty, 0, c.Value.Trained, c.Value.Specialized, 2, true, 2, Formula, 0, 0, 0))]),
            };
            var real = SpecializeSkills.Rows.Single(r => r.Skill == Shield);
            Row = real with { At = new QuestPlace(QuestRig.HomeCell, new Vector3(90, 12, 94), "beside the warden") };
            Rig.Npc(Warden, Row.Warden.Name, Row.Warden.Wcid!.Value, Row.At.Cell, Row.At.Point!.Value + new Vector3(1, 0, 0));
            Class(MageTemplate.WarMagic, 1, 0); // the rig's character is a mage: her specialized skill is none of these tests'
            foreach (var skill in specialized)
            {
                Class(skill, 3, 0);
            }

            Class(Shield, shieldClass, 5_000);
            Rig.R.PrivateInt(PlayerQualities.AvailableSkillCreditsProperty, credits);
            Rig.OnUse[Warden] = () => Rig.PackItem(Gem, Row.Gem.Wcid!.Value, Row.Gem.Name);
            Rig.OnUse[Gem] = () => Rig.Question(2, 77, "This action will specialize your Shield skill and cost 2 credits.");
            Rig.OnConfirm = (_, yes) =>
            {
                if (!yes)
                {
                    return;
                }

                Class(Shield, 3, 5_000);
                Rig.R.PrivateInt(PlayerQualities.AvailableSkillCreditsProperty, credits - 2);
                Rig.R.Server((p, s) => AceWireWriters.WeenieErrorWithString(p, s, 0x04D6u, "Shield"));
                Rig.QuestionDone(2, 77);
                Rig.Removed(Gem);
            };
        }

        public SpecializeRow Row { get; }

        public QuestRig Rig { get; }

        public (QuestRun Run, ScenarioStatus Status) Run(Quest? quest = null)
        {
            var (run, status) = Rig.Run(new QuestRun(Rig.Context(), quest ?? SpecializeSkills.Of(Row), JourneyPlans.FromHome, null));
            return ((QuestRun)run, status);
        }

        public string Said(QuestRun run) => ((IStationSays)run).Said?.Text ?? string.Empty;

        public int Uses(uint guid) => Rig.Events.Count(e => e == "use:" + guid.ToString("X8", CultureInfo.InvariantCulture));

        public uint ShieldClass => Rig.Session.State.Self.Qualities.TryGetSkill(Shield, out var s) ? s.AdvancementClass : 0;

        public string Dump => string.Join(" | ", Rig.Lines("specialize").Concat(Rig.Lines("quest_step")).Concat(Rig.Events));

        private void Class(uint skill, uint advancementClass, uint spent) => Rig.R.Raw(AceWireWriters.PrivateUpdateSkill(++_sequence, new AceSkill(skill, 12, advancementClass, spent, 0)));
    }

    [Fact]
    public void The_wardens_gem_is_used_its_question_answered_yes_and_the_skill_reads_specialized_with_its_credits_gone()
    {
        var t = new Castle();
        var (run, status) = t.Run();

        Assert.True(status == ScenarioStatus.Succeeded, t.Dump);
        Assert.True(run.QuestDone);
        Assert.Equal((1, 1, 3u, 0), (t.Uses(Warden), t.Uses(Gem), t.ShieldClass, t.Rig.Session.State.Self.Qualities.AvailableSkillCredits));
        Assert.Single(t.Rig.Events, e => e.StartsWith("confirm:", StringComparison.Ordinal));
        Assert.Single(t.Rig.Lines("specialize: check before: Shield trained"), l => l.Contains("credits 2, the gem takes 2; specialized skills hold 0 of 70", StringComparison.Ordinal));
        Assert.Single(t.Rig.Lines("specialize: check after: Shield is specialized"), l => l.Contains("credits 2 -> 0 (want -2): done=yes", StringComparison.Ordinal));
        Assert.StartsWith("Shield is specialized now: ", t.Said(run), StringComparison.Ordinal);
        Assert.Equal("none", run.VerdictFields().Split(' ').Single(f => f.StartsWith("timer=", StringComparison.Ordinal))["timer=".Length..]); // the sheet is the record: nothing is saved
    }

    /// <summary>A level gained on the way, or while the question waits, gives credits of its own: the skill reads specialized, so the trip is done, and the check after is told from the credits held at the gem's use.</summary>
    [Theory]
    [InlineData(1, 0, "credits 3 -> 1 (want -2): done=yes")]
    [InlineData(0, 1, "credits 2 -> 1 (want -2): done=yes")]
    public void A_credit_gained_on_the_trip_does_not_hide_the_skill_it_specialized(int onTheWay, int beforeTheAnswer, string check)
    {
        var t = new Castle();
        var (gives, answers) = (t.Rig.OnUse[Warden], t.Rig.OnConfirm!);
        t.Rig.OnUse[Warden] = () =>
        {
            t.Rig.R.PrivateInt(PlayerQualities.AvailableSkillCreditsProperty, 2 + onTheWay);
            gives();
        };
        t.Rig.OnConfirm = (type, yes) =>
        {
            answers(type, yes);
            t.Rig.R.PrivateInt(PlayerQualities.AvailableSkillCreditsProperty, onTheWay + beforeTheAnswer);
        };
        var (run, status) = t.Run();

        Assert.True((status, run.QuestDone) == (ScenarioStatus.Succeeded, true), $"{run.FailName}: {t.Dump}");
        Assert.Equal(3u, t.ShieldClass);
        Assert.Single(t.Rig.Lines("specialize: check after: Shield is specialized"), l => l.Contains(check, StringComparison.Ordinal));
    }

    [Fact]
    public void With_the_gem_in_the_pack_from_a_run_that_was_cut_the_run_starts_at_its_use()
    {
        var t = new Castle();
        t.Rig.PackItem(Gem, t.Row.Gem.Wcid!.Value, t.Row.Gem.Name);
        var (run, status) = t.Run();

        Assert.True(status == ScenarioStatus.Succeeded, t.Dump);
        Assert.Equal((0, 1, 3u), (t.Uses(Warden), t.Uses(Gem), t.ShieldClass));
        Assert.Empty(t.Rig.Travel.Requests);
        Assert.True(run.QuestDone);
    }

    public static TheoryData<uint, int, uint[], string, string> Refused => new()
    {
        { 1u, 2, [], "specialize:untrained", "Shield is not trained." },
        { 3u, 2, [], "specialize:already", "Shield is specialized already." },
        { 2u, 1, [], "specialize:credits", "Specializing Shield costs 2 skill credits, and she has 1." },
        { 2u, 2, [MageTemplate.WarMagic, MageTemplate.LifeMagic, FighterTemplate.MeleeDefense], "specialize:too-many", "Shield can't be specialized: she has as many specialized skills as the game allows." }, // 68 and 4 of 70
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void What_the_gem_asks_is_read_from_her_sheet_before_any_walk(uint shieldClass, int credits, uint[] specialized, string stop, string says)
    {
        var t = new Castle(shieldClass, credits, specialized);
        var (run, status) = t.Run();

        Assert.Equal((ScenarioStatus.Failed, stop, says), (status, run.FailName, t.Said(run)));
        Assert.Empty(t.Rig.Travel.Requests);
        Assert.Equal((0, 0), (t.Uses(Warden), t.Uses(Gem)));
    }

    [Fact]
    public void Skills_an_augmentation_specializes_are_not_counted_and_the_swordsmans_own_leave_room()
    {
        var t = new Castle(2, 2, FighterTemplate.MeleeDefense, FighterTemplate.HeavyWeapons, 28); // Weapon Tinkering, the augmentation's
        var (_, status) = t.Run();

        Assert.True(status == ScenarioStatus.Succeeded, t.Dump);
        Assert.Single(t.Rig.Lines("specialized skills hold 32 of 70"));
    }

    /// <summary>The server's own refusals at the gem's use (WeenieErrorWithString.cs, WeenieError.cs): each ends the quest by its name after one use, with nothing answered and the gem kept.</summary>
    [Theory]
    [InlineData(0x04D1u, "specialize:untrained")]
    [InlineData(0x04D2u, "specialize:credits")]
    [InlineData(0x04DAu, "specialize:too-many")]
    public void A_refusal_at_the_gems_use_ends_the_quest_by_name_after_one_use(uint code, string stop)
    {
        var t = new Castle();
        t.Rig.OnUse[Gem] = () => t.Rig.R.Server((p, s) => AceWireWriters.WeenieErrorWithString(p, s, code, "Shield"));
        var (run, status) = t.Run();

        Assert.True((status, run.FailName) == (ScenarioStatus.Failed, stop), t.Dump);
        Assert.Equal((1, 2u), (t.Uses(Gem), t.ShieldClass));
        Assert.DoesNotContain(t.Rig.Events, e => e.StartsWith("confirm:", StringComparison.Ordinal));
        Assert.True(SpecializeSkills.IsRefusal(run.FailName));
    }

    [Fact]
    public void A_warden_that_gives_nothing_and_an_answer_that_changes_nothing_fail_by_name_and_are_no_refusal()
    {
        var bare = new Castle();
        bare.Rig.OnUse[Warden] = () => { };
        var (without, _) = bare.Run();
        Assert.True(without.FailName == "talk:no-gift", bare.Dump);
        Assert.False(SpecializeSkills.IsRefusal(without.FailName));

        var deaf = new Castle();
        deaf.Rig.OnConfirm = (_, _) => deaf.Rig.QuestionDone(2, 77);
        var (unseen, _) = deaf.Run();
        Assert.True(unseen.FailName == "specialize:not-seen", deaf.Dump);
        Assert.False(SpecializeSkills.IsRefusal(unseen.FailName));
    }

    /// <summary>From home the way is four portals, none of which asks for a quest or a level, and back it is the lifestone's; with no lifestone to go back to, the trip is refused before a step is walked.</summary>
    [Fact]
    public void The_way_to_the_warden_is_four_portals_from_home_and_the_lifestone_is_the_way_back()
    {
        var routes = TravelRoutes.Default;
        Assert.All(SpecializeSkills.Quests, quest =>
        {
            var candidate = QuestRun.TripCandidate(quest, quest.Steps[0], quest.Start, routes);
            var trip = TownNetworkTrip.Judge(candidate, new TownTripInput("holtburg", 1, KnowsLifestoneRecall: true, HomeIsTravelStart: true), routes, LeverDoors.Default);
            Assert.True(trip.Plan is not null, trip.Why);
            Assert.Equal(["holtburg-to-network", "network-to-eastham", "eastham-to-asherons-island", "asherons-island-to-castle"], trip.Plan!.Hops.Select(h => h.Key));
            Assert.Equal(TownNetworkTrip.HomeByRecall, trip.Plan.Home);
            Assert.Equal("no-way-back", TownNetworkTrip.Judge(candidate, new TownTripInput("holtburg", 1, KnowsLifestoneRecall: false, HomeIsTravelStart: true), routes, LeverDoors.Default).Refusal);
        });
    }

    [Fact]
    public void The_table_holds_every_warden_and_no_list_of_quests_holds_their_errands()
    {
        Assert.Equal(37, SpecializeSkills.Rows.Count);
        Assert.Equal(DowngradeSkills.Rows.Select(r => r.Skill).Where(s => s != MageTemplate.Salvaging), SpecializeSkills.Rows.Select(r => r.Skill)); // no warden specializes Salvaging
        Assert.All(SpecializeSkills.Rows, r => Assert.True(r.At.Cell >> 16 is 0xD599 or 0xD699 && r.Warden.Name == DowngradeSkills.SkillName(r.Skill) + " Warden of Enlightenment" && r.Gem.Name == DowngradeSkills.SkillName(r.Skill) + " Gem of Enlightenment", r.ToString()));

        var quest = QuestCatalog.Get("specialize-shield");
        Assert.Equal(("specialize-shield", "Specialize Shield", 45393u, 45383u, 0xD5990037u), (quest.Key, quest.Name, quest.Giver!.Wcid, quest.SkillGem!.Gem.Wcid, quest.Start.Cell));
        Assert.Equal([QuestStepKind.Go, QuestStepKind.Talk, QuestStepKind.Use, QuestStepKind.Confirm], quest.Steps.Select(s => s.Kind));
        Assert.DoesNotContain(QuestCatalog.All, q => q.Specializes is not null); // the credit plan alone asks for one: no settings file has a word for it, and no order names it
        Assert.Equal(SpecializeSkills.Rows.Select(r => (r.Skill, SpecializeSkills.KeyOf(r.Skill))), SpecializeSkills.Quests.Select(q => (q.Specializes!.Skill, q.Key)));
        Assert.All(CharacterRole.All.SelectMany(r => r.SpecializedByGem), s => Assert.NotNull(SpecializeSkills.Find(SpecializeSkills.KeyOf(s))));
        Assert.Contains(quest.SkillGem!.Gem.Wcid!.Value, ResupplyRun.QuestItemWcids); // a gem in the pack is never sold
    }
}
