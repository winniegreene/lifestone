using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The downgrade quests (<see cref="DowngradeSkills"/>) over the quest's stand-in ACE (<see cref="QuestRig"/>) and a scripted shop (<see cref="ScriptedShop"/>), with the server's recorded answers: the Guardian's lines, his give and his
/// teleport (his category 6, 7, 12, 13, 22 and 23 emotes, spell 2940's position), the Inner Sanctum's drop, the warden's Tell and gem (his category 7 and 12 emotes), the gem's question (<c>SkillAlterationDevice.ActOnUse</c>), and after
/// the Yes the skill's update, the credits, the experience refund and the success line (<c>AlterSkill</c>, <c>Player.UntrainSkill</c>, <c>Player.UnspecializeSkill</c>). The SkillTable is a stand-in with made-up costs (Alchemy's real
/// cost is pinned by the dat tests). The vendor and the Guardian stand at Holtburg so the walks are the rig's; the temple's cells, the Sanctum's and the warden's rows are the real ones, and the walk inside the temple is the
/// route check's (docs/session.md section 80). The real way to the Guardian is refused without its quest place.
/// </summary>
public sealed class QuestDowngradeTests
{
    private const uint Warden = 0x75D48401;
    private const uint Gem = 0x80009101;
    private const uint Guardian = 0x77FEE000;
    private const uint Sanctum = 0x75D483EC;
    private const uint Cindrue = 0x7A9B4033;
    private const uint BistortRow = 0x80006101, ComfreyRow = 0x80006102;
    private const int AlchemyTrained = 6, AlchemySpecialized = 12, WarTrained = 16, WarSpecialized = 28;

    private static readonly SkillTableFormula Formula = new(0, 1, 1, 3, MageTemplate.Coordination, MageTemplate.Focus);

    private static readonly Vector3 CindrueAt = new(90, 12, 94), GuardianAt = new(84, 9, 94);

    private sealed class Temple
    {
        private byte _sequence = 80;

        public Temple(uint skill, uint advancementClass, int credits = 3, long unassigned = 1_000, uint spent = 5_000, int level = 80, int coins = 1_000)
        {
            Skill = skill;
            Rig = new QuestRig(level)
            {
                SkillTable = SkillTableData.Of([
                    new SkillTableEntry(MageTemplate.Alchemy, "Alchemy", string.Empty, 0, AlchemyTrained, AlchemySpecialized, 2, true, 2, Formula, 0, 0, 0),
                    new SkillTableEntry(MageTemplate.WarMagic, "War Magic", string.Empty, 0, WarTrained, WarSpecialized, 3, true, 2, Formula, 0, 0, 0),
                    new SkillTableEntry(MageTemplate.Run, "Run", string.Empty, 0, 4, 8, 2, true, 1, Formula, 0, 0, 0),
                ]),
            };
            Row = DowngradeSkills.Rows.Single(r => r.Skill == skill);
            var real = DowngradeSkills.Way;
            Way = real with
            {
                VendorStop = new QuestPlace(QuestRig.HomeCell, CindrueAt - new Vector3(1, 0, 0), "at the counter"),
                GuardianAt = new QuestPlace(QuestRig.HomeCell, GuardianAt, "beside the Guardian"),
                Herbs = [.. real.Herbs.Take(2)], // Bistort (the essence of Yanoi) and Comfrey (Shurov)
            };

            Vendor = new VendorRig(Rig.R, coins);
            Shops = new ScriptedShop(Vendor);
            Vendor.PlaceAt(Cindrue, real.Vendor.Name, QuestRig.HomeCell, CindrueAt, 3f, real.Vendor.Wcid!.Value);
            var shop = Shops.Add(Cindrue, VendorRig.MiscType);
            shop.Rows.Add((-1, BistortRow, "Bistort", 766, VendorRig.MiscType, real.HerbPrice)); // the scripted shop sells at 1.0: the row's Value is the price
            shop.Rows.Add((-1, ComfreyRow, "Comfrey", 767, VendorRig.MiscType, real.HerbPrice));
            Rig.OnOpen[Cindrue] = () => { };

            Rig.Npc(Guardian, real.Guardian.Name, real.Guardian.Wcid!.Value, QuestRig.HomeCell, GuardianAt + new Vector3(1, 0, 0));
            Rig.OnUse[Guardian] = () => Rig.Tell(Guardian, real.Guardian.Name, GuardianSays);
            Rig.OnGive[Guardian] = item =>
            {
                var herb = Rig.R.H.State.Objects.TryGet(item, out var o) ? o.Weenie.Name : "herb";
                Rig.Taken(item, Guardian, real.Guardian.Name, herb);
                if (GuardianWants != herb)
                {
                    Rig.Tell(Guardian, real.Guardian.Name, "That is not what I asked for! Try again!");
                    return;
                }

                Rig.Tell(Guardian, real.Guardian.Name, "Remember -- once you have chosen your path, follow it with conviction.");
                Rig.After(0.5, () => Rig.Teleport(real.Drop.Cell, real.Drop.Point!.Value)); // spell 2940 Entering the Temple
            };

            Rig.Npc(Sanctum, real.Sanctum.Name, real.Sanctum.Wcid!.Value, real.SanctumAt.Cell, real.SanctumAt.Point!.Value);
            Rig.OnUse[Sanctum] = () => Rig.Teleport(real.SanctumDrop.Cell, real.SanctumDrop.Point!.Value);

            Rig.Npc(Warden, Row.Warden.Name, Row.Warden.Wcid!.Value, Row.At.Cell, Row.At.Point!.Value + new Vector3(1, 0, 0));
            if (advancementClass > 0)
            {
                Rig.R.Raw(AceWireWriters.PrivateUpdateSkill(++_sequence, new AceSkill(skill, 12, advancementClass, spent, 0)));
            }

            Rig.R.PrivateInt(PlayerQualities.AvailableSkillCreditsProperty, credits);
            Rig.R.Raw(AceWireWriters.PrivateUpdatePropertyInt64(++_sequence, PlayerQualities.AvailableExperienceProperty, unassigned));
            Rig.OnUse[Warden] = () =>
            {
                Rig.Tell(Warden, Row.Warden.Name, "You may receive up to four total Gems of Forgetfulness before you must then wait a week.");
                Rig.PackItem(Gem, Row.Gem.Wcid!.Value, Row.Gem.Name);
            };
            Rig.OnUse[Gem] = () => Rig.Question(2, 77, $"This action will lower your {DowngradeSkills.SkillName(skill)} skill from {(advancementClass == 3 ? "specialized to trained" : "trained to untrained")} and refund the skill credits and experience invested in this skill.");
            Rig.OnConfirm = (_, yes) =>
            {
                if (!yes)
                {
                    return;
                }

                var cost = skill == MageTemplate.WarMagic ? (advancementClass == 3 ? WarSpecialized - WarTrained : WarTrained) : advancementClass == 3 ? AlchemySpecialized - AlchemyTrained : AlchemyTrained;
                Rig.R.Raw(AceWireWriters.PrivateUpdateSkill(++_sequence, new AceSkill(skill, 0, advancementClass - 1, 0, 0)));
                Rig.R.PrivateInt(PlayerQualities.AvailableSkillCreditsProperty, credits + cost);
                Rig.R.Raw(AceWireWriters.PrivateUpdatePropertyInt64(++_sequence, PlayerQualities.AvailableExperienceProperty, unassigned + spent));
                Rig.R.Server((p, s) => AceWireWriters.WeenieErrorWithString(p, s, advancementClass == 3 ? 0x04D6u : 0x04D8u, DowngradeSkills.SkillName(skill)));
                Rig.QuestionDone(2, 77);
                Rig.Removed(Gem);
            };
        }

        public uint Skill { get; }

        public DowngradeRow Row { get; }

        public DowngradeWay Way { get; }

        public QuestRig Rig { get; }

        public VendorRig Vendor { get; }

        public ScriptedShop Shops { get; }

        /// <summary>The Guardian's category 23 line (his Use).</summary>
        public string GuardianSays { get; set; } = "Bring me the essence of Yanoi and I will let you pass.";

        /// <summary>The herb the Guardian's stamp asks for.</summary>
        public string GuardianWants { get; set; } = "Bistort";

        public void Holds(uint guid, uint wcid, string name) => Rig.PackItem(guid, wcid, name);

        public bool HerbsReserved { get; private set; }

        public (QuestRun Run, ScenarioStatus Status) Run(Quest? quest = null, bool jobsDone = true, Lifestone.Client.Session.Travel.TravelRoutes? routes = null)
        {
            var context = Rig.Context(routes: routes);
            if (jobsDone)
            {
                foreach (var job in QuestCatalog.All.Where(q => q.Downgrades is null && (q.Steps.Any(s => s.RecipeSkill == Skill) || q.NeedsSkill?.Skill == Skill)))
                {
                    context.QuestTimersInUse.Complete(job, DateTimeOffset.UnixEpoch, QuestTimers.HowReply); // the job is done for good
                }
            }

            var (run, status) = Rig.Run(new QuestRun(context, quest ?? DowngradeSkills.Of(Row, Way), JourneyPlans.FromHome, null), pump: Shops.Pump);
            HerbsReserved = context.QuestTimersInUse.TempleHerbsPending;
            return ((QuestRun)run, status);
        }

        public string Said(QuestRun run) => ((IStationSays)run).Said?.Text ?? string.Empty;

        public bool GemUsed => Rig.Events.Contains("use:" + Gem.ToString("X8", System.Globalization.CultureInfo.InvariantCulture));

        public bool Walked => Rig.Travel.Requests.Count > 0;

        public string Dump => string.Join(" | ", Rig.Lines("downgrade").Concat(Rig.Lines("quest_step")).Concat(Rig.Lines("give:")).Concat(Rig.Lines("buy:")));
    }

    [Fact]
    public void Trained_Alchemy_goes_to_untrained_by_the_herb_the_Guardian_names_his_teleport_and_the_Inner_Sanctum()
    {
        var t = new Temple(MageTemplate.Alchemy, 2);
        t.Holds(0x80007001, 767, "Comfrey"); // one herb held, one to buy

        var (run, status) = t.Run();

        Assert.True(status == ScenarioStatus.Succeeded, t.Dump);
        Assert.True(run.QuestDone);
        Assert.False(t.HerbsReserved);
        Assert.Single(t.Rig.Lines("downgrade: the way in: 1 of 2 herbs held, 1 to buy from Archmage Cindrue at 14 each (14; coin 1000, notes 0)"));
        Assert.Equal(1, t.Shops.Buys); // Bistort bought; Comfrey held, not bought
        Assert.Single(t.Rig.Lines("buy: Comfrey (767) is held (1): not bought"));
        Assert.Contains(t.Rig.Lines("give: Bistort"), l => l.Contains("taken=yes accepted=yes wrong=no inside=yes at 0x5D48017F", StringComparison.Ordinal));
        Assert.Contains(t.Rig.Events, e => e == "use:" + Sanctum.ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains(t.Rig.Lines("quest_step: n=7 kind=use"), l => l.Contains(" ok=yes ", StringComparison.Ordinal) && l.Contains("at=0x5D480183", StringComparison.Ordinal)); // the Sanctum's drop, read by its cell
        Assert.Contains(t.Rig.Travel.Requests, r => r.ObjectGuid == Warden); // the walk to the warden is past the Sanctum
        Assert.Single(t.Rig.Lines("downgrade: check after: Alchemy trained -> untrained"), l => l.Contains("credits 3 -> 9 (want +6)", StringComparison.Ordinal) && l.Contains("unassigned 1,000 -> 6,000 (want +5,000)", StringComparison.Ordinal));
        Assert.Contains(t.Rig.Events, e => e == "confirm:2:yes");
        Assert.Equal("Alchemy is untrained now: 6 skill credits and 5,000 experience back.", t.Said(run));
        Assert.Single(t.Rig.Lines("downgrade: Alchemy is a skill her own climb trains or raises")); // the owner's ruling: her climb may train it again
    }

    [Fact]
    public void Every_herb_held_skips_the_vendor_and_the_buys()
    {
        var t = new Temple(MageTemplate.WarMagic, 3);
        t.Holds(0x80007001, 767, "Comfrey");
        t.Holds(0x80007002, 766, "Bistort");

        var (run, status) = t.Run();

        Assert.True(status == ScenarioStatus.Succeeded, t.Dump);
        Assert.Single(t.Rig.Lines("go: to Archmage Cindrue for the herbs: every herb the Guardian may ask for is held: no walk"));
        Assert.Equal(0, t.Shops.Buys);
        Assert.Single(t.Rig.Lines("downgrade: check after: War Magic specialized -> trained"), l => l.Contains("credits 3 -> 15 (want +12)", StringComparison.Ordinal));
        Assert.True(run.QuestDone);
    }

    [Fact]
    public void The_Guardians_refusals_stop_by_name_too_young_and_the_wrong_herb()
    {
        var young = new Temple(MageTemplate.Alchemy, 2, level: 24);
        var (early, _) = young.Run();
        Assert.Equal("downgrade:too-young", early.FailName); // before any walk: his category 7 test turns away 1 to 24
        Assert.Equal("The Guardian of the Temple of Forgetfulness turned her away: \"You are too young, child.\"", young.Said(early));
        Assert.False(young.Walked);

        var told = new Temple(MageTemplate.Alchemy, 2) { GuardianSays = "You are too young, child. Bother me some other day." };
        var (refused, _) = told.Run();
        Assert.True(refused.FailName == "downgrade:too-young", told.Dump);
        Assert.Equal("The Guardian of the Temple of Forgetfulness turned her away: \"You are too young, child. Bother me some other day.\"", told.Said(refused));

        var wrong = new Temple(MageTemplate.Alchemy, 2) { GuardianWants = "Comfrey" }; // he names Yanoi (Bistort) but his stamp asks for another
        var (given, _) = wrong.Run();
        Assert.True(given.FailName == "downgrade:wrong-herb", wrong.Dump);
        Assert.True(wrong.HerbsReserved);
        Assert.Equal("The Guardian of the Temple of Forgetfulness turned her away: \"That is not what I asked for! Try again!\"", wrong.Said(given));
        Assert.False(wrong.GemUsed);
    }

    [Fact]
    public void A_purse_short_of_the_herbs_and_no_way_to_their_vendor_are_refused_by_name_before_any_walk()
    {
        var poor = new Temple(MageTemplate.Alchemy, 2, coins: 20); // two herbs at 14
        var (run, _) = poor.Run();
        Assert.Equal("downgrade:purse-short", run.FailName);
        Assert.Equal("Not enough money for the Guardian's herbs: 2 cost 28 pyreals, and she has 20.", poor.Said(run));
        Assert.False(poor.Walked);

        var far = new Temple(MageTemplate.Alchemy, 2);
        var (refused, _) = far.Run(DowngradeSkills.Of(far.Row, far.Way with { VendorStop = new QuestPlace(0x12340020, new Vector3(10, 10, 0), "nowhere known") }));
        Assert.Equal("downgrade:no-herb-seller", refused.FailName);
        Assert.Equal("No known way to Archmage Cindrue, who sells the Guardian's herbs.", far.Said(refused));
        Assert.False(far.Walked);
    }

    [Fact]
    public void An_untrained_skill_and_one_the_game_keeps_trained_are_refused_by_name_with_nothing_sent()
    {
        var bare = new Temple(MageTemplate.Alchemy, 0);
        var (run, _) = bare.Run();
        Assert.Equal("downgrade:untrained", run.FailName);
        Assert.Equal("Alchemy is not trained.", bare.Said(run));
        Assert.DoesNotContain(bare.Rig.Events, e => e.StartsWith("use:", StringComparison.Ordinal));

        var run2 = new Temple(MageTemplate.Run, 2);
        var (refused, _) = run2.Run();
        Assert.Equal("downgrade:always-trained", refused.FailName);
        Assert.Equal("Run can't be untrained.", run2.Said(refused));
    }

    [Fact]
    public void A_skill_a_quest_she_may_still_run_needs_is_refused_by_name()
    {
        var t = new Temple(MageTemplate.Alchemy, 2);

        var (run, _) = t.Run(jobsDone: false);

        Assert.Equal("downgrade:still-needed", run.FailName);
        Assert.StartsWith("Alchemy is still needed for ", t.Said(run), StringComparison.Ordinal);
        Assert.DoesNotContain(t.Rig.Events, e => e.StartsWith("use:", StringComparison.Ordinal));
    }

    [Fact]
    public void The_gems_refusals_stop_by_name_untrained_already_and_a_wielded_item()
    {
        foreach (var (code, name) in new[] { (0x04D4u, "downgrade:untrained"), (0x04D5u, "downgrade:wielding") })
        {
            var t = new Temple(MageTemplate.Alchemy, 2);
            t.Rig.OnUse[Gem] = () => t.Rig.R.Server((p, s) => AceWireWriters.WeenieErrorWithString(p, s, code, "Alchemy"));

            var (run, status) = t.Run();

            Assert.Equal(ScenarioStatus.Failed, status);
            Assert.True(run.FailName == name, t.Dump);
            Assert.DoesNotContain(t.Rig.Events, e => e.StartsWith("confirm:", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_wardens_weekly_limit_stops_the_quest_with_his_line()
    {
        var t = new Temple(MageTemplate.Alchemy, 2);
        t.Rig.OnUse[Warden] = () => t.Rig.Tell(Warden, t.Row.Warden.Name, "It has not yet been a week.");

        var (run, _) = t.Run();

        Assert.True(run.FailName == "talk:on-timer", t.Dump);
        Assert.Equal("The Alchemy Warden of Forgetfulness has no gem for her yet: \"It has not yet been a week.\"", t.Said(run));
        Assert.False(t.GemUsed);
    }

    [Fact]
    public void The_real_way_is_refused_without_the_Guardians_place_and_taken_with_it()
    {
        var t = new Temple(MageTemplate.Alchemy, 2);
        var (run, _) = t.Run(QuestCatalog.Get("downgrade-alchemy"), routes: Lifestone.Client.Tests.Session.Grounds.AutoPlaceTests.WithoutGuardian());
        Assert.Equal("downgrade:no-route", run.FailName);
        Assert.Contains("TODO(temple-route)", run.Failure, StringComparison.Ordinal);
        Assert.Equal("No known way to the Temple of Forgetfulness.", t.Said(run));
        Assert.Empty(t.Rig.Travel.Requests);

        // The standard route includes the Guardian even without a generated places folder.
        var placed = new Temple(MageTemplate.Alchemy, 2);
        var (taken, _) = placed.Run(QuestCatalog.Get("downgrade-alchemy"));
        Assert.NotEqual("downgrade:no-route", taken.FailName);
        Assert.Contains(placed.Rig.Lines("downgrade"), l => l.Contains("downgrade: check before: Alchemy", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Sanctum_taken_on_contact_or_before_a_resume_never_sends_her_back_to_the_portal(bool resume)
    {
        var t = new Temple(MageTemplate.Alchemy, 2);
        var drop = t.Way.SanctumDrop;
        var start = resume ? drop : t.Way.Drop;
        t.Rig.Put(start.Cell, start.Point!.Value);
        t.Rig.Travel.TakenOnContact = request =>
        {
            if (request.ObjectGuid != Sanctum) return false;
            t.Rig.Teleport(drop.Cell, drop.Point!.Value);
            return true;
        };

        var (run, status) = t.Run();

        Assert.True(status == ScenarioStatus.Succeeded, t.Dump);
        Assert.True(run.QuestDone);
        Assert.Equal(resume ? 0 : 1, t.Rig.Travel.Requests.Count(r => r.ObjectGuid == Sanctum));
        Assert.DoesNotContain("use:75D483EC", t.Rig.Events);
        Assert.Contains(t.Rig.Travel.Requests, r => r.ObjectGuid == Warden);
        Assert.Single(t.Rig.Lines("use: already at the drop of Inner Sanctum"));
    }

    [Fact]
    public void Begun_inside_the_temple_the_run_starts_at_the_walk_to_the_Inner_Sanctum()
    {
        var t = new Temple(MageTemplate.Alchemy, 2);
        t.Rig.Put(t.Way.Drop.Cell, t.Way.Drop.Point!.Value);

        var (run, status) = t.Run();

        Assert.True(status == ScenarioStatus.Succeeded, t.Dump);
        Assert.Single(t.Rig.Lines("quest: resume: she stands in the temple's landblock 0x5D48: the run starts at step 6 (to the Inner Sanctum)"));
        Assert.Equal(0, t.Shops.Buys);
        Assert.DoesNotContain(t.Rig.Events, e => e.StartsWith("give:", StringComparison.Ordinal));
        Assert.True(run.QuestDone);
    }

    [Fact]
    public void The_catalog_holds_one_downgrade_quest_per_skill_and_the_sentences_read_plain()
    {
        Assert.Equal(38, DowngradeSkills.Rows.Count);
        Assert.Equal(DowngradeSkills.Rows.Count, QuestCatalog.All.Count(q => q.Key.StartsWith(DowngradeSkills.KeyPrefix, StringComparison.Ordinal)));
        Assert.Equal("Downgrade War Magic", QuestCatalog.Get("downgrade-war-magic").Name);
        Assert.Equal(22329u, QuestCatalog.Get("downgrade-item-enchantment").Downgrades!.Gem.Wcid);
        Assert.Equal(0x5D480192u, QuestCatalog.Get("downgrade-alchemy").Start.Cell); // the warden's landblock_instance row
        Assert.All(DowngradeSkills.Rows, r => Assert.Equal(0x5D48u, r.At.Cell >> 16));

        // The way's table: 15 herbs by essence (the Guardian's category 23 lines), each a distinct wcid; the Guardian's line names its herb.
        var way = DowngradeSkills.Way;
        Assert.Equal(15, way.Herbs.Select(h => h.Herb.Wcid).Distinct().Count());
        Assert.Equal("Bistort", way.Named("Bring me the essence of Yanoi and I will let you pass.")!.Herb.Name);
        Assert.Equal(625u, way.Named("Bring me the essence of Cruath and I will let you pass.")!.Herb.Wcid);
        Assert.Null(way.Named("Bring me the essence of Nothing and I will let you pass."));
        Assert.Equal((0x7FEE0000u, 0x5D48017Fu, 0x5D480100u, 0x5D480183u, 25, 14), (way.GuardianAt.Cell, way.Drop.Cell, way.SanctumAt.Cell, way.SanctumDrop.Cell, way.MinLevel, way.HerbPrice));
        var steps = QuestCatalog.Get("downgrade-alchemy").Steps;
        Assert.Equal(
            ["go", .. Enumerable.Repeat("buy", 15), "go", "talk", "give", "go", "use", "go", "talk", "use", "confirm"],
            steps.Select(s => QuestStepKinds.Word(s.Kind)));

        string[] lines =
        [
            AutopilotPlain.DowngradesSkill("War Magic", "specialized", "trained", DowngradeSkills.Temple, 12, 1_234_567),
            AutopilotPlain.SkillDowngraded("Alchemy", "untrained", 6, 5_000),
            AutopilotPlain.SkillNotTrained("Alchemy"), AutopilotPlain.CannotUntrain("Run"), AutopilotPlain.SpecialisedByAugmentation("Salvaging"),
            AutopilotPlain.SkillStillNeeded("Alchemy", "The Atlan Wand"), AutopilotPlain.WieldsItemNeeding("Atlan Wand", "Alchemy"), AutopilotPlain.WieldsSomethingNeeding("Alchemy"),
            AutopilotPlain.NoWayTo(DowngradeSkills.Temple), AutopilotPlain.WardenWaits("Alchemy Warden of Forgetfulness", "It has not yet been a week."),
            AutopilotPlain.BuysHerbs(15, way.Vendor.Name, 210, way.Guardian.Name), AutopilotPlain.HerbsCostMore(2, 28, 20), AutopilotPlain.NoWayToHerbs(way.Vendor.Name),
            AutopilotPlain.GuardianRefuses(way.Guardian.Name, way.TooYoung), AutopilotPlain.GuardianAsks(way.Guardian.Name, "Bistort"), AutopilotPlain.InsideTemple(DowngradeSkills.Temple, way.Sanctum.Name),
        ];
        Assert.All(lines, l => Assert.True(AutopilotPlain.Jargon(l) is null, $"jargon '{AutopilotPlain.Jargon(l)}' in: {l}"));
        Assert.Equal("Downgrading War Magic from specialized to trained at the Temple of Forgetfulness (frees 12 skill credits; 1,234,567 experience back).", lines[0]);
        Assert.Equal("Buying 15 herbs from Archmage Cindrue for 210 pyreals: the Guardian of the Temple of Forgetfulness asks for one of them.", lines[10]);
    }
}
