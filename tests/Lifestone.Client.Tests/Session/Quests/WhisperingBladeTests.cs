using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;
using static Lifestone.Client.Session.Quests.WhisperingBlade;

namespace Lifestone.Client.Tests.Session.Quests;

public sealed class WhisperingBladeTests
{
    private sealed class Skills(uint primary = 34, uint secondary = 0, int bonus = 0) : IGearSkills
    {
        public int Level => 140;
        public int AdvancementClass(uint skill) => primary == skill ? 3 : secondary == skill ? 2 : 1;
        public int? Base(uint skill) => skill == primary ? 360 : 400;
        public int? Current(uint skill) => Base(skill) + bonus;
    }

    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly Quest Chain = QuestCatalog.Get(Key);
    private static readonly Skills Mage = new();

    private static void Mark(QuestTimers timers, string key, int? seconds = null, int offset = 0) =>
        timers.Complete(Chain with { Key = key, TimerSeconds = seconds }, Now.AddSeconds(offset), QuestTimers.HowServerStamp);

    private static QuestTimers Completed(int count)
    {
        var timers = new QuestTimers("Test");
        timers.BindTo(123);
        foreach (var entry in Stages.Take(count)) Mark(timers, Progress(entry.Stage));
        return QuestTimers.Parse(timers.ToJson(), "Test");
    }

    [Theory]
    [InlineData(4, 0, null)]
    [InlineData(5, 0, "Heart")]
    [InlineData(39, 1, null)]
    [InlineData(40, 1, "Karlun")]
    [InlineData(49, 2, null)]
    [InlineData(50, 2, "Marauder")]
    [InlineData(79, 3, null)]
    [InlineData(80, 3, "Shade")]
    [InlineData(93, 0, "Heart")]
    [InlineData(93, 2, "Marauder")]
    [InlineData(93, 4, null)]
    [InlineData(99, 4, null)]
    [InlineData(100, 4, "Chapterhouse")]
    [InlineData(119, 5, null)]
    [InlineData(120, 5, "Sanctum")]
    [InlineData(129, 6, null)]
    [InlineData(130, 6, "Gateway")]
    [InlineData(139, 7, null)]
    [InlineData(140, 7, "Grael")]
    [InlineData(275, 0, "Heart")]
    [InlineData(275, 8, "Reward")]
    public void The_character_catches_up_in_order_after_a_reload(int level, int done, string? next)
    {
        var timers = Completed(done);
        Assert.Equal(next, Next(level, timers, Mage, Now)?.ToString());
        var input = new TrophyQuestInput(null, [Chain], timers, Now, _ => 0, level, true,
            0xA9B40019, GroundCatalog.All, TravelRoutes.Default);
        var settings = AutopilotSettingsFile.Parse(AutopilotSettingsFile.SprintText(),
            null, AutopilotSettingsFile.QuestKeys()).Settings;
        Assert.Equal(AutopilotQuestUse.Command, settings.QuestUseAt(Key, level));
        Assert.Null(Schedule(input, settings, Mage).Quests[0].Ladder);
        settings.SetQuestWord(Key, AutopilotQuestUse.Auto);
        Assert.Null(Schedule(input, AutopilotSettingsFile.First(), Mage).Quests[0].Ladder);
        var calls = AutopilotQuestRule.LadderCalls(Schedule(input, settings, Mage), new Dictionary<string, string>(), beforeOut: true);
        Assert.Equal(next is not null, calls.Any(c => c.Runs));
    }

    [Fact]
    public void Failed_optional_route_never_blocks_island_or_finale()
    {
        var timers = Completed(5);
        Mark(timers, RetrySanctum, 3600);
        Assert.Null(Next(120, timers, Mage, Now));
        Assert.Equal(BladeStage.Gateway, Next(140, timers, Mage, Now.AddDays(1)));
        Mark(timers, Progress(BladeStage.Gateway));
        Assert.Equal(BladeStage.Grael, Next(140, timers, Mage, Now.AddDays(1)));
        Mark(timers, Progress(BladeStage.Grael));
        Assert.Equal(BladeStage.Reward, Next(140, timers, Mage, Now));
        Assert.Equal(BladeStage.Sanctum, Next(140, timers, Mage, Now.AddDays(1)));
    }

    [Fact]
    public void Only_faction_proof_credits_the_previous_steps()
    {
        var flags = new HashSet<string> { "VissFlagComplete" };
        Assert.Equal([BladeStage.Gateway], Credited(flags.Contains, false));
        flags.Add("ShadeIronComplete");
        Assert.Equal([BladeStage.Heart, BladeStage.Karlun, BladeStage.Marauder, BladeStage.Shade, BladeStage.Gateway],
            Credited(flags.Contains, false));
        Assert.False(Rival(flags.Contains));
        Assert.True(Rival(name => name == "SanamarFlagged"));
        Assert.True(Rival(name => name == "AccessRossuMortaChapterhouse"));
    }

    [Theory]
    [InlineData("CanPickupSilveranToken")]
    [InlineData("PlayerReceivedWhisperingBladeToken")]
    [InlineData("TrackingGrael_Wait")]
    [InlineData("orb")]
    public void A_lost_connection_after_handing_in_never_reopens_Altar_Nest(string proof)
    {
        var timers = Completed(0);
        foreach (var stage in Credited(name => name == proof, proof == "orb")) Mark(timers, Progress(stage));
        Assert.Null(timers.Get(Progress(BladeStage.Sanctum)));
        Mark(timers, Progress(BladeStage.Sanctum));
        Assert.Equal(BladeStage.Reward, Next(140, timers, Mage, Now.AddDays(10)));
        timers.BindTo(321);
        Assert.Equal(BladeStage.Heart, Next(140, timers, Mage, Now));
    }

    [Fact]
    public void A_permanent_retrain_schedules_one_exchange_and_a_buff_does_not()
    {
        var timers = Completed(8);
        Mark(timers, Build(Mage));
        Assert.Null(Next(140, timers, new Skills(bonus: 100), Now.AddDays(2)));
        var fighter = new Skills(44, 34);
        Assert.Equal(BladeStage.Exchange, Next(140, timers, fighter, Now.AddDays(2)));
        Mark(timers, Build(fighter), offset: 10);
        Assert.Null(Next(140, timers, fighter, Now.AddDays(3)));
        Assert.Equal(BladeStage.Exchange, Next(140, timers, Mage, Now.AddDays(3)));
        Assert.Null(Choose(new Skills(0)));
    }

    [Theory]
    [InlineData(34, 33102)]
    [InlineData(41, 41083)]
    [InlineData(44, 33064)]
    [InlineData(45, 33053)]
    [InlineData(46, 33058)]
    [InlineData(47, 33116)]
    public void Specialization_beats_a_higher_trained_skill(int id, int weapon)
    {
        var picked = Choose(new Skills((uint)id, id == 34 ? 44u : 34u));
        Assert.Equal((uint)weapon, picked?.Weapon);
    }

    [Fact]
    public void The_quartermaster_must_offer_the_right_ingot_at_one_token()
    {
        static VendorStock Stock(uint currency = Currency, int stack = -1, uint price = 1)
        {
            var row = new WeenieDesc
            {
                Header = WeenieHeaderFlags.Value, Name = "Casting Staff Stamped Silveran Ingot",
                WeenieClassId = 41721, IconId = 1, ItemType = 1, ObjectDescriptionFlags = 0, Value = price
            };
            return new VendorStock(new VendorApproachMsg(17, 1, 0, 1000, true, 1, 1,
                currency, 1, "Tokens", [new VendorEntry(stack, 20, row)]), 1, 0);
        }

        Assert.True(VendorCounter.OffersForToken(Stock(), 17, 41721, Currency, out var entry));
        Assert.Equal(20u, entry?.Guid);
        Assert.False(VendorCounter.OffersForToken(Stock(), 17, 41722, Currency, out _));
        Assert.False(VendorCounter.OffersForToken(Stock(), 18, 41721, Currency, out _));
        Assert.False(VendorCounter.OffersForToken(Stock(0), 17, 41721, Currency, out _));
        Assert.False(VendorCounter.OffersForToken(Stock(stack: 0), 17, 41721, Currency, out _));
        Assert.False(VendorCounter.OffersForToken(Stock(price: 2), 17, 41721, Currency, out _));
    }

    [Fact]
    public void Rewards_and_intermediates_survive_the_trip_home()
    {
        var keep = QuestMaterials.Of([Chain]);
        Assert.All(Protected, w => Assert.Equal(Key, keep.QuestOf(w)));
        Assert.Contains(33484u, keep.Wcids);
        Assert.Contains(31871u, keep.Wcids);
        Assert.True(VendorCounter.TokenReceipt(0, 1, 2, 1));
        Assert.False(VendorCounter.TokenReceipt(0, 1, 1, 1));
        Assert.False(VendorCounter.TokenReceipt(0, 0, 1, 0));
        Assert.False(VendorCounter.TokenReceipt(0, 1, 2, 0));
    }
}
