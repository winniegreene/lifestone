using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The errand for the gem that the credit plan asks for (<c>AutopilotScenario.SkillGem.cs</c>; docs/session.md section 80, "Specializing a skill"), over the level up job's scripted ACE: called when the credits are there, its result
/// told to the plan, a refusal never repeated and a warden out of reach given up after the settings' trips. The quest itself is <c>QuestSpecializeTests</c>'.
/// </summary>
public sealed class SkillGemErrandTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint Shield = FighterTemplate.Shield;
    private static readonly string Key = SpecializeSkills.KeyOf(Shield);

    private static TrophyQuestInput Input(int level) =>
        new(null, QuestCatalog.For(CharacterRole.Fighter), new QuestTimers("Hers"), DateTimeOffset.UnixEpoch, static _ => 0, level, false, TravelRoutes.Default.StartLifestone.Cell, GroundCatalog.All, TravelRoutes.Default);

    /// <summary>Only the plan's own step puts the quest in the ladder: the skill it names, at any level from hers, from home, with nothing recorded to stand in its way.</summary>
    [Fact]
    public void Only_a_step_that_specializes_puts_its_skills_quest_in_the_ladder()
    {
        LadderErrandCall? Called(CreditStep? step, int level) => AutopilotQuestRule.LadderCalls(AutopilotScenario.ScheduleSkillGem(Input(level), step), new Dictionary<string, string>()).SingleOrDefault(c => c.Quest.Key == Key);

        var due = new CreditStep(CreditStepKind.Specialize, Shield, 2, 2, 0) { ByGem = true };
        foreach (var level in new[] { 32, 33, 126 })
        {
            var call = Called(due, level);
            Assert.True(call is { Runs: true, From: JourneyPlans.FromHome }, call?.Line);
        }

        Assert.Null(Called(null, 32));
        Assert.Null(Called(new CreditStep(CreditStepKind.Wait, Shield, 2, 1, 1) { ByGem = true }, 31));
        Assert.Null(Called(new CreditStep(CreditStepKind.Train, FighterTemplate.CreatureEnchantment, 8, 8, 0), 32));
        Assert.Null(Called(new CreditStep(CreditStepKind.Done, null, 0, 0, 0), 32));
        Assert.Null(QuestCatalog.Get(Key).Ladder); // no level calls it: it is the plan's to ask
    }

    /// <summary>The quest station's answer to a call in which the session drops on the way: no end of its own.</summary>
    private static readonly (bool Done, string Fail) SessionDrops = (false, "dropped");

    /// <summary>The login after a drop: the character is back where it stood, and its sheet is told again.</summary>
    private sealed class Host(ApWorld w, Action sheet) : IAutopilotSession
    {
        public string? LoginFailure => null;

        public void Reconnect() => w.LeaveWorld();

        public ScenarioStatus StepLogin(double now)
        {
            w.Trip.Vendor.H.Phase(SessionPhase.Idle, SessionPhase.InWorld);
            w.Relogin();
            sheet();
            return ScenarioStatus.Succeeded;
        }
    }

    /// <summary>His last cycles at one level: the quest station's answer to each call, the calls made and the log.</summary>
    private (ApWorld World, List<string> Told, int Calls) Climb(
        int level, int credits, Func<int, (bool Done, string Fail)> answer, Func<ApWorld, int, bool> until, Action<ApWorld>? made = null, AutopilotSeed? seed = null, Func<AutopilotOptions, AutopilotOptions>? options = null, Quest[]? errands = null, params string[] settings)
    {
        var policy = Policies.Swordsman();
        var world = new ApWorld(LadderLoader.For(policy.Role).RungFor(level).GroundKey!, output, atHome: false);
        made?.Invoke(world);
        var h = world.Trip.Vendor.H;
        void Tell(PrivateUpdateKind kind, uint key, long value, SkillDesc skill = default) => h.R.Reducer.OnPrivateUpdate(h.R.Context, new PrivateUpdateMsg(kind, 1, key, value, default, default, skill));
        void Class(uint skill, uint held) => Tell(PrivateUpdateKind.Skill, skill, 0, new SkillDesc(skill, 0, 1, held, 0, 0, 0, 0.0));
        void Sheet()
        {
            world.Level(level);
            Tell(PrivateUpdateKind.PropertyInt64, PlayerQualities.AvailableExperienceProperty, 0); // nothing to raise: the scripted ACE answers a mage's raises only
            Tell(PrivateUpdateKind.PropertyInt, PlayerQualities.AvailableSkillCreditsProperty, credits);
            foreach (var skill in policy.Role.TrainedAtCreation.Concat(policy.Role.CreditOrder))
            {
                Class(skill, SkillRules.TrainedClass);
            }
        }

        Sheet();
        world.Trip.Vendor.State.OwnerFigures = OwnerFigures.Of(AutopilotSettingsFile.Parse(string.Join('\n', ["[Settings]", .. settings, string.Empty])).Settings);
        var calls = 0;
        world.Factory.Script = spec =>
        {
            if (spec.Kind == StationKinds.Logistics)
            {
                return new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "sold=0 bought=0");
            }

            if (spec.Kind is StationKinds.RungChange or StationKinds.DenTravel)
            {
                return new ScriptedRun(
                    spec.Name,
                    _ =>
                    {
                        var goesHome = spec.Arguments.TryGetValue(RungChangeStation.DirectionArgument, out var direction) && direction == "home";
                        var arrival = world.Ground.ArrivalDestination().Location.Position;
                        world.Trip.Vendor.StandAt(goesHome ? world.Ground.Home.LifestoneCell : arrival.CellId, goesHome ? world.Ground.Home.LifestonePoint : arrival.Local);
                        return ScenarioStatus.Succeeded;
                    },
                    () => $"ground={world.Ground.Key} ok=yes fail=none route=recall");
            }

            if (spec.Kind != StationKinds.Quest)
            {
                return null;
            }

            Assert.Equal(Key, spec.Arguments[JourneyPlans.QuestArgument]);
            var (done, fail) = answer(++calls);
            var drops = (done, fail) == SessionDrops;
            return new ScriptedRun(
                spec.Name,
                step =>
                {
                    if (drops)
                    {
                        if (step == 0)
                        {
                            world.Drop();
                        }

                        return null;
                    }

                    if (done)
                    {
                        Class(Shield, SkillRules.SpecializedClass);
                        Tell(PrivateUpdateKind.PropertyInt, PlayerQualities.AvailableSkillCreditsProperty, credits - 2);
                    }

                    return done ? ScenarioStatus.Succeeded : ScenarioStatus.Failed;
                },
                () => $"key={Key} from={spec.Arguments[JourneyPlans.FromArgument]} steps={(done ? 4 : 1)}/4 done={(done ? "yes" : "no")} xp=+0 reward_line=0 timer=none ok={(done ? "yes" : "no")} fail={fail}") { Failure = done ? null : fail };
        };

        var c = world.Context();
        var given = new AutopilotOptions { Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, RungHoldsReportOnly = true, TripAfterKills = 1, CharacterPolicy = policy };
        var job = new AutopilotScenario(
            options?.Invoke(given) ?? given,
            world.Factory,
            new JourneyContext { Character = c.Character, Account = c.Account, Log = c.Log, Travel = c.Travel, Spells = c.Spells, Dungeon = c.Dungeon, Dats = fixture.Dats },
            host: new Host(world, Sheet),
            seed: seed)
        {
            TrophyQuests = errands ?? [], // the plan's own errand is not among them
        };
        var told = new List<string>();
        job.Story.Changed += () => told.Add(job.Story.Back(0).Text);
        world.Run(job, _ => until(world, calls), 200000);
        Assert.Null(job.StopName);
        return (world, told, calls);
    }

    private static int Trips(ApWorld w) => Kinds(w).Count(k => k == StationKinds.Logistics);

    [RequiresDatsFact]
    public void With_the_credits_there_he_is_sent_once_and_the_plan_reads_the_skill_specialized()
    {
        var (w, _, calls) = Climb(32, 2, _ => (true, "none"), (w, calls) => calls >= 1 && Trips(w) >= 4);

        Assert.Equal(1, calls);
        Assert.Contains(w.Lines, l => l.EndsWith("Life Magic 12, Creature Enchantment 8, Shield specialized 2", StringComparison.Ordinal) && l.StartsWith("ladder: credits: the creation left ", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("specialize Shield by its warden's gem for 2 of 2 credits", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("ladder: level-up spend: ", StringComparison.Ordinal) && l.Contains("Shield is specialized", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("is passed over in this run", StringComparison.Ordinal));
        Assert.Empty(w.Trip.Vendor.H.Net.Of(FakeSendKind.TrainSkill));
    }

    /// <summary>The credits train no Alchemy while the gem's errand is open, so an errand of his level that rolls Alchemy, and that is asked before the gem's, holds the gem's back no longer.</summary>
    [RequiresDatsFact]
    public void An_errand_whose_roll_waits_for_the_gem_lets_the_gems_errand_go_first()
    {
        var roll = QuestCatalog.Get("atlan-sword").Steps.First(s => s.RecipeSkill is not null && s.RecipeDifficulty is not null);
        var errand = LadderErrandTests.Errand(from: 30, before: 40, key: "atlan-sword") with { Steps = [roll] };

        var (_, _, calls) = Climb(32, 2, _ => (true, "none"), (w, calls) => calls >= 1 || Trips(w) >= 6, errands: [errand]);

        Assert.Equal(1, calls);
    }

    /// <summary>The spend that the gem owes and the server refuses is the level-up's own: it is owed again after a buff cycle, and no weapon's start is told of it.</summary>
    [RequiresDatsFact]
    public void A_spend_refused_after_the_gem_is_set_aside_as_a_level_ups()
    {
        ApWorld? world = null;
        var (w, _, calls) = Climb(32, 2, _ =>
        {
            var h = world!.Trip.Vendor.H;
            h.R.Reducer.OnPrivateUpdate(h.R.Context, new PrivateUpdateMsg(PrivateUpdateKind.PropertyInt64, 1, PlayerQualities.AvailableExperienceProperty, 20_000, default, default, default)); // experience to spend, and a server that takes no raise
            world.Trip.Xp.Deaf = true;
            return (true, "none");
        }, (w, _) => w.Lines.Any(l => l.Contains("spend", StringComparison.Ordinal) && l.Contains("refused (failed:rung-", StringComparison.Ordinal)) || Trips(w) >= 6, w => world = w);

        Assert.Equal(1, calls);
        Assert.Single(w.Lines, l => l.StartsWith("ladder: level-up spend: refused (failed:rung-", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("the spend the hold owed", StringComparison.Ordinal));
    }

    /// <summary>A re-seat at a level whose spend is made begins with no spend of its own, and the plan still asks for the gem.</summary>
    [RequiresDatsFact]
    public void After_a_re_seat_at_a_level_already_spent_he_is_still_sent()
    {
        var seat = new AutopilotSeed(1, 0) { Seat = new AutopilotSeatCarry(LadderChecked: true, LadderSpentLevel: 32, LadderSpendOwed: false, PassBook: null, PassHomeWalked: false, WatchdogRecoveries: 0, TripLoop: (0, 0, 0), SetAside: null, BuyTripTried: false) };
        var (w, _, calls) = Climb(32, 2, _ => (true, "none"), (w, _) => Trips(w) >= 6, seed: seat);

        Assert.Equal(1, calls);
        Assert.Contains(w.Lines, l => l.Contains("Shield is specialized", StringComparison.Ordinal));
    }

    /// <summary>One credit short he waits for it, and with the settings' trips at 0 the plan leaves the line out before any trip.</summary>
    [RequiresDatsTheory]
    [InlineData(31, 1, "wait for 1 credits: Shield specialized costs 2, the character has 1")]
    [InlineData(32, 2, "Shield specialized is passed over in this run: specialize_trips = 0 in the settings", "specialize_trips = 0")]
    public void A_credit_short_or_with_no_trip_allowed_nobody_is_sent(int level, int credits, string line, params string[] settings)
    {
        var (w, _, calls) = Climb(level, credits, _ => (true, "none"), (w, _) => Trips(w) >= 3, settings: settings);

        Assert.Equal(0, calls);
        Assert.Contains(w.Lines, l => l.Contains(line, StringComparison.Ordinal));
    }

    /// <summary>
    /// No way to the warden: the trips the settings allow (2 with no line), each a buff cycle after the last although it was the walk that failed, and then the plan leaves the line out, says so once and the climb goes on. The quest is
    /// not called again when its set-aside has passed.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(2)]
    [InlineData(1, "specialize_trips = 1")]
    public void A_warden_out_of_reach_is_given_up_after_the_settings_trips_and_the_climb_goes_on(int trips, params string[] settings)
    {
        var at = new List<double>();
        ApWorld? world = null;
        var (w, told, calls) = Climb(33, 2, _ =>
        {
            at.Add(world!.Now);
            return (false, "go:hop:retreat:hop:recall");
        }, (w, _) => at.Count >= trips && w.Now - at[trips - 1] > (trips == 1 ? SetAsides.CycleSeconds + 600 : 600), w => world = w, settings: settings);

        Assert.Equal(trips, calls);
        Assert.True(trips == 1 || at[1] - at[0] >= SetAsides.CycleSeconds, "the second trip came inside the buff cycle");
        Assert.Single(w.Lines, l => l.StartsWith("ladder: credits: Shield specialized is passed over in this run: ", StringComparison.Ordinal) && l.Contains($"{trips} of {trips} trips (specialize_trips) ended without it, the last by failed:quest:{Key}:go:hop:retreat:hop:recall", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("ladder: credits: the order now: Life Magic 12, Creature Enchantment 8 (", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("every skill of the order is trained (2 credits stay unspent)", StringComparison.Ordinal));
        Assert.Single(told, trips == 1 ? "Could not specialize Shield: going on without it." : "Could not specialize Shield in 2 trips: going on without it.");
        Assert.Equal(trips - 1, told.Count(l => l == "Trying the quest Specialize Shield again.")); // said for a trip that comes, not for one given up
    }

    /// <summary>A trip that the session's drop cuts is a trip made: the drops count to the settings' trips as its failures do, each a buff cycle after the last.</summary>
    [RequiresDatsFact]
    public void A_trip_cut_by_a_drop_of_the_session_counts_and_the_second_ends_the_tries()
    {
        var at = new List<double>();
        ApWorld? world = null;
        var (w, told, calls) = Climb(32, 2, _ =>
        {
            at.Add(world!.Now);
            return SessionDrops;
        }, (w, _) => at.Count >= 2 && w.Now - at[^1] > SetAsides.CycleSeconds + 600, w => world = w);

        Assert.Equal(2, calls);
        Assert.True(at[1] - at[0] >= SetAsides.CycleSeconds, "the second trip came inside the buff cycle");
        Assert.Equal(2, w.Lines.Count(l => l.StartsWith($"autopilot quest: the errand {Key} was cut: ", StringComparison.Ordinal) && l.Contains("the session dropped with its station in flight", StringComparison.Ordinal)));
        Assert.Single(w.Lines, l => l.StartsWith("ladder: credits: Shield specialized is passed over in this run: ", StringComparison.Ordinal) && l.Contains($"2 of 2 trips (specialize_trips) ended without it, the last by failed:quest:{Key}:cut", StringComparison.Ordinal));
        Assert.Single(told, "Could not specialize Shield in 2 trips: going on without it.");
    }

    /// <summary>With no quest errand, or with a selection of others, the plan leaves the line out by the selection's own reason.</summary>
    [RequiresDatsTheory]
    [InlineData("off", "--autopilot-ladder-quests=off (")]
    [InlineData("tusks", "--autopilot-ladder-quests=tusks does not name it")]
    public void With_quest_errands_off_or_others_selected_the_plan_says_which(string word, string why)
    {
        var selection = LadderQuestSelection.Parse(word, QuestCatalog.All, out var error)!;
        Assert.Null(error);
        var (w, _, calls) = Climb(32, 2, _ => (true, "none"), (w, _) => Trips(w) >= 3, options: o => o with { LadderQuests = !selection.IsOff, QuestSelection = selection.IsOff ? null : selection });

        Assert.Equal(0, calls);
        Assert.Single(w.Lines, l => l.StartsWith("ladder: credits: Shield specialized is passed over in this run: " + why, StringComparison.Ordinal));
    }

    /// <summary>What the gem's rules refused is not asked twice, whatever trips are left; a trip that failed for another reason is not a refusal.</summary>
    [RequiresDatsFact]
    public void A_refusal_is_named_once_and_never_walked_to_again()
    {
        var at = double.NaN;
        ApWorld? world = null;
        var (w, told, calls) = Climb(32, 2, _ =>
        {
            at = world!.Now;
            return (false, "specialize:too-many");
        }, (w, _) => w.Now - at > SetAsides.CycleSeconds + 600, w => world = w);

        Assert.Equal(1, calls);
        Assert.Single(w.Lines, l => l.StartsWith("ladder: credits: Shield specialized is passed over in this run: ", StringComparison.Ordinal) && l.Contains($"failed:quest:{Key}:specialize:too-many: another trip would be answered the same", StringComparison.Ordinal));
        Assert.Single(w.Lines, l => l.StartsWith($"autopilot set-aside: key={Key}: not weighed again in this run: ", StringComparison.Ordinal));
        Assert.Single(told, "Could not specialize Shield: going on without it.");
    }
}
