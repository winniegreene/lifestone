using System.Text;
using Lifestone.Client.Play;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Hosting;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Repository;
using Lifestone.Net.Messages;
using Lifestone.ServerTools;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The start of a climber that a start keeps alive (docs/hazzard.md, "Starting him"), through both hosts: a wrong settings file and a living character are refused before anything is made or deleted, and only <see cref="ClimberStartKind.Recreate"/> deletes
/// one. The other climbers keep their start as it was (<see cref="ClimberCreatePurgeTests"/>, <see cref="ClimberOnScreenStartTests"/>).
/// </summary>
public sealed partial class SwordsmanStartTests
{
    private const string Swordsman = TestAccounts.HazzardCharacter;
    private const uint OldGuid = 0x50000020;

    private static MageTemplate.ClimberCreationPlan Plan => MageTemplate.PlanCreation(CharacterRole.Fighter, 52, _ => 6, _ => 12, buffBot: true);

    private sealed class Run : IDisposable
    {
        public Run(bool onScreen, bool lives, ClimberStartKind start = ClimberStartKind.Create, Action<ScriptedPurge>? purge = null)
        {
            var policy = Policies.Swordsman();
            Screens = new FakeClimberScreens(() => Runner!.Session, Plan, policy);
            Scenario = new ClimberCreateScenario(HeadlessCharacterTests.StandInClasses(), Plan, Log, Swordsman, policy, screens: onScreen ? Screens : null, start: start);
            Runner = HeadlessRunner.StartWith(
                new HeadlessRunOptions { Session = new SessionOptions { Account = TestAccounts.Hazzard }, QuitAfterSeconds = 600 },
                onScreen ? new HostLogin(Scenario) : Scenario,
                Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(SessionTestData.SecretsV2()).Replace("\"alice\"", $"\"{TestAccounts.Hazzard}\"", StringComparison.Ordinal)), // the stand-in's added account, under his key
                SessionTestData.PidsReady(),
                () => SessionTestData.EndOfRetail,
                () => HeadlessTestWorld.Assets,
                _ => World,
                Time,
                Log,
                Recording,
                Sockets.Open,
                (_, sink, tap) =>
                {
                    Server = new ScriptedAceSession(sink, tap, Time);
                    if (lives)
                    {
                        Server.Characters.Insert(0, new Lifestone.Tests.Shared.Net.AceCharacter(OldGuid, Swordsman));
                    }

                    Body = ScriptedMage.Fresh(ScriptedMage.SyntheticTable(), Server, Swordsman, MageBuild.Traditional, policy);
                    foreach (var pick in Plan.Paid)
                    {
                        Body.Untrain(pick.Skill);
                        Body.SetClass(pick.Skill, pick.Class);
                    }

                    Body.Attach();
                    Server.AnswerDeletes = true;
                    Purge = new ScriptedPurge(Server);
                    purge?.Invoke(Purge);
                    return Server;
                });
        }

        public FakeClimberScreens Screens { get; }

        public ClimberCreateScenario Scenario { get; }

        public ScriptedPurge Purge { get; private set; } = null!;

        public ScriptedAceSession Server { get; private set; } = null!;

        public ScriptedMage Body { get; private set; } = null!;

        public ManualTimeProvider Time { get; } = new();

        public RecordingLogSink Log { get; } = new();

        public MemoryStream Recording { get; } = new();

        public SocketFactorySpy Sockets { get; } = new();

        public HeadlessTestWorld World { get; } = new();

        public HeadlessRunner? Runner { get; }

        /// <summary>The session's action log: what the run asked for, in order.</summary>
        public IReadOnlyList<ActionKind> Asked { get; private set; } = [];

        /// <summary>The objects the server creates once the character is in the world.</summary>
        private List<Lifestone.Tests.Shared.Net.AceCreateObject> Contents { get; } = [];

        /// <summary>The living character holds one of each weenie class in its main pack, or wears it: the description names them, and their objects come after it.</summary>
        public void Holds(IReadOnlyList<uint> pack, IReadOnlyList<uint>? worn = null, bool objectsCome = true)
        {
            var of = Server.Description;
            var inPack = pack.Select((wcid, i) => (Guid: 0x80000400u + (uint)i, Wcid: wcid)).ToList();
            var onHim = (worn ?? []).Select((wcid, i) => (Guid: 0x80000480u + (uint)i, Wcid: wcid)).ToList();
            Server.Description = name => of(name) with { Inventory = [.. inPack.Select(p => (p.Guid, 0u))], Equipped = [.. onHim.Select(p => (p.Guid, 0x200u, 0u))] };
            if (objectsCome)
            {
                Contents.AddRange(inPack.Select(p => new Lifestone.Tests.Shared.Net.AceCreateObject { Guid = p.Guid, WeenieClassId = p.Wcid, Name = "Item " + p.Wcid, Container = OldGuid }));
                Contents.AddRange(onHim.Select(p => new Lifestone.Tests.Shared.Net.AceCreateObject { Guid = p.Guid, WeenieClassId = p.Wcid, Name = "Item " + p.Wcid, Wielder = OldGuid, CurrentlyWieldedLocation = 0x200 }));
            }
        }

        public HeadlessRunResult Finish(double maxSeconds = 600, Action<GameState>? each = null)
        {
            for (var t = 0.0; t < maxSeconds && !Runner!.IsDone; t += 0.05)
            {
                Time.Advance(TimeSpan.FromMilliseconds(50));
                each?.Invoke(Runner.Session.State);
                Runner.Step(Runner.Session.Clock.Now);
                if (Server.PlayerGuid is not null)
                {
                    Contents.ForEach(o => Server.Inject(Lifestone.Tests.Shared.Net.AceWireWriters.ObjectCreate(o)));
                    Contents.Clear();
                    Body.Pump();
                }
            }

            Assert.True(Runner!.IsDone, $"the run did not end within {maxSeconds} s (stage {Scenario.Stage})");
            var log = Runner.Session.ActionLog;
            Asked = [.. Enumerable.Range(0, log.Count).Select(i => log[i].Kind)];
            return Runner.Result;
        }

        public void Dispose() => Runner?.Dispose();
    }

    public static TheoryData<string> FilesOfAnotherRole() => ["no file", "the game's own first file", "Winnie's", "Qwinnie's", "Dora's"];

    private static CharacterPolicy PolicyOf(string file) => file switch
    {
        "no file" => CharacterPolicy.Other,
        "the game's own first file" => CharacterPolicy.Of(AutopilotSettingsFile.First()),
        "Winnie's" => Policies.Climber(),
        "Qwinnie's" => Policies.ModelClimber(),
        "Dora's" => Policies.TestClimber(),
        _ => Policies.Swordsman(),
    };

    [Theory]
    [MemberData(nameof(FilesOfAnotherRole))]
    public void Under_a_file_that_does_not_make_him_a_swordsman_he_is_refused_before_there_is_a_session_to_send_anything(string file)
    {
        var policy = PolicyOf(file);
        foreach (var start in Enum.GetValues<ClimberStartKind>())
        {
            var why = ClimberStartRule.Refusal(JourneyPlans.Swordsman, policy, start);
            Assert.Contains("does not say plays_as = fighter", why, StringComparison.Ordinal);
            foreach (var screens in new[] { null, new FakeClimberScreens(() => throw new InvalidOperationException("the screens were used"), Plan, policy) })
            {
                var refused = Assert.Throws<ArgumentException>(() => new ClimberCreateScenario(HeadlessCharacterTests.StandInClasses(), Plan, new RecordingLogSink(), Swordsman, policy, screens: screens, start: start));
                Assert.StartsWith(why!, refused.Message, StringComparison.Ordinal);
                Assert.Empty(screens?.Calls ?? []);
            }
        }

        // The rule is one for every climber: each of these files makes a war mage, so hers start under it as they did.
        Assert.Null(ClimberStartRule.Refusal(JourneyPlans.Climber, policy, ClimberStartKind.Create));
        Assert.Null(ClimberStartRule.Refusal(JourneyPlans.ModelClimber, policy, ClimberStartKind.Create));
    }

    /// <summary>
    /// A sign-in alone throws another session of the account off the server, so the window reads the settings file and refuses a start that cannot be made before it has a session. With no file the game would write its own first one, which names no role.
    /// </summary>
    [Fact]
    public void The_window_refuses_a_wrong_settings_file_before_it_signs_in()
    {
        foreach (var file in new[] { null, "[Settings]\nloot = on\n", "[Settings]\nplays_as = climber\n", AutopilotSettingsFile.FirstClimberText() })
        {
            Assert.All(Enum.GetValues<ClimberStartKind>(), start => Assert.Contains("does not say plays_as = fighter", ClimberStartRule.RefusalBeforeSignIn(JourneyPlans.Swordsman, file, start), StringComparison.Ordinal));
            Assert.Null(ClimberStartRule.RefusalBeforeSignIn(JourneyPlans.ModelClimber, file, ClimberStartKind.Create));
        }

        Assert.All(Enum.GetValues<ClimberStartKind>(), start => Assert.Null(ClimberStartRule.RefusalBeforeSignIn(JourneyPlans.Swordsman, AutopilotSettingsFile.FirstSwordsmanText(), start)));
        Assert.NotNull(ClimberStartRule.RefusalBeforeSignIn(JourneyPlans.ModelClimber, AutopilotSettingsFile.FirstSwordsmanText(), ClimberStartKind.Create));
        Assert.StartsWith("-Resume is not for Qwinnie", ClimberStartRule.RefusalBeforeSignIn(JourneyPlans.ModelClimber, AutopilotSettingsFile.FirstClimberText(), ClimberStartKind.Resume), StringComparison.Ordinal);

        // The Godot nodes cannot be built here: the order is pinned in the source. The one other sign-in, a reconnection, needs the session this makes.
        var source = CheckoutFiles.ReadCSharpCode("src/Lifestone.Game/scripts/Session/SessionHost.cs");
        var host = source[source.IndexOf("private void Start(GameServices services)", StringComparison.Ordinal)..];
        var asked = host.IndexOf("LoginCheck == LoginCheckKind.ClimberStart && ClimberStartRunner.RefusalBeforeSignIn(services, sessionOptions.Account) is { } startRefusal", StringComparison.Ordinal);
        Assert.InRange(asked, 1, host.IndexOf("SessionBootstrap.CreateLive(", StringComparison.Ordinal));
        Assert.InRange(asked, 1, host.IndexOf(".Actions.Login()", StringComparison.Ordinal));
        Assert.Contains("ClimberStartRule.RefusalBeforeSignIn(plan, RetailUiSetup.LayoutStoreBeforeUi(services).Read(file), services.Options.Play.ClimberStart)", CheckoutFiles.ReadCSharpCode(WindowFile), StringComparison.Ordinal);
    }

    /// <summary>In the window his first journey is played under his own file, its cheat-free guard with it, whatever the file says of the buff bot's bank. Hers is played under none, so nothing of hers is banked before the level up job.</summary>
    [Theory]
    [InlineData("on")]
    [InlineData("off")]
    public void The_window_plays_his_first_journey_under_his_file_and_hers_under_none(string bank)
    {
        var his = Policies.Of("plays_as = fighter", "banks_with_buff_bot = " + bank);
        Assert.Same(his, ClimberStartRule.FirstJourneyPolicy(JourneyPlans.Swordsman, his));
        Assert.Same(his, ClimberStartRule.FirstJourneyPolicy(JourneyPlans.Swordsman with { Stations = [] }, his)); // what a resume has left
        var hers = Policies.Of("plays_as = climber", "banks_with_buff_bot = " + bank);
        Assert.All(new[] { JourneyPlans.Climber, JourneyPlans.ModelClimber }, plan => Assert.Same(new GameState().Policy, ClimberStartRule.FirstJourneyPolicy(plan, hers)));

        var window = CheckoutFiles.ReadCSharpCode(WindowFile);
        Assert.Equal(2, window.Split("session.State.Policy = ").Length);
        Assert.Contains("session.State.Policy = ClimberStartRule.FirstJourneyPolicy(_plan, _policy);", window, StringComparison.Ordinal);
    }

    /// <summary>Whose creation waits for Wren's oath is said by the climber's row, never by a name in the scenario.</summary>
    [Fact]
    public void Only_a_climber_whose_row_has_Wren_waits_for_her_oath()
    {
        Assert.Equal([JourneyPlans.ModelClimber], JourneyPlans.Climbers.Where(p => p.Wren));
        var scenario = CheckoutFiles.ReadCSharpCode("src/Lifestone.Client/Session/Scenarios/ClimberCreateScenario.cs");
        Assert.Contains("if (_row.Wren && WrenOffice.Enabled && Stage != ", scenario, StringComparison.Ordinal);
        Assert.DoesNotContain("_name == ", scenario, StringComparison.Ordinal);
    }

    private const string WindowFile = "src/Lifestone.Game/scripts/Session/ClimberStartRunner.cs";

    [Fact]
    public void His_file_starts_him_and_makes_none_of_the_others()
    {
        Assert.All(Enum.GetValues<ClimberStartKind>(), start => Assert.Null(ClimberStartRule.Refusal(JourneyPlans.Swordsman, Policies.Swordsman(), start)));
        foreach (var plan in JourneyPlans.Climbers.Where(p => p.Character != Swordsman))
        {
            Assert.Contains($"read for {plan.Character} does not say plays_as = climber", ClimberStartRule.Refusal(plan, Policies.Swordsman(), ClimberStartKind.Create), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(ClimberStartKind.Recreate, "-Recreate is not needed for ")]
    [InlineData(ClimberStartKind.Resume, "-Resume is not for ")]
    public void A_climber_made_anew_at_each_start_is_neither_recreated_nor_resumed_by_a_switch(ClimberStartKind start, string why)
    {
        foreach (var plan in JourneyPlans.Climbers.Where(p => !p.KeepsLiving))
        {
            var refused = Assert.Throws<ArgumentException>(() => new ClimberCreateScenario(HeadlessCharacterTests.StandInClasses(), MageTemplate.PlanClimberCreation(52, _ => 8, _ => 20), new RecordingLogSink(), plan.Character, Policies.Climber(), start: start));
            Assert.StartsWith(why + plan.Character, refused.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("Mary")]
    [InlineData("Dora")] // her build scenario makes her, never a climber's start
    public void A_name_with_no_row_is_made_by_no_start(string name)
    {
        var refused = Assert.Throws<ArgumentException>(() => new ClimberCreateScenario(HeadlessCharacterTests.StandInClasses(), Plan, new RecordingLogSink(), name, Policies.Swordsman()));
        Assert.StartsWith($"{name} is no climber a start makes (Winnie, Qwinnie, Hazzard): nothing is made or deleted", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void While_he_lives_a_start_is_refused_with_the_ways_on_and_nothing_is_asked_after_the_login(bool onScreen)
    {
        using var run = new Run(onScreen, lives: true);
        var result = run.Finish();

        Assert.False(result.Ok);
        Assert.Contains("Hazzard lives", run.Scenario.Failure, StringComparison.Ordinal);
        Assert.All(new[] { "-SkipCreate", "-OneWindow -Resume", "-Recreate" }, way => Assert.Contains(way, run.Scenario.Failure, StringComparison.Ordinal));
        Assert.Equal([ActionKind.Login], run.Asked); // the list comes only with a login: the headless run's own, or the game's before the start begins
        Assert.Empty(run.Screens.Calls);
        Assert.Empty(run.Purge.Asked);
        Assert.Equal((OldGuid, 0u), run.Server.Characters.Where(c => c.Name == Swordsman).Select(c => (c.Guid, c.DeleteField)).Single());
        Assert.StartsWith("fresh=none purged=0 granted=0 ", run.Scenario.VerdictFields(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_a_full_account_a_re_creation_is_refused_before_the_delete(bool onScreen)
    {
        using var run = new Run(onScreen, lives: true, ClimberStartKind.Recreate);
        while (run.Server.Characters.Count < 11) // the slots the scripted server's list names
        {
            run.Server.Characters.Add(new Lifestone.Tests.Shared.Net.AceCharacter(OldGuid + 0x100 + (uint)run.Server.Characters.Count, Swordsman, 1));
        }

        var result = run.Finish();

        Assert.False(result.Ok);
        Assert.Contains("no free character slot (11 of 11 used)", run.Scenario.Failure, StringComparison.Ordinal);
        Assert.Contains("the living Hazzard is not deleted", run.Scenario.Failure, StringComparison.Ordinal);
        Assert.Equal([ActionKind.Login], run.Asked);
        Assert.Empty(run.Screens.Calls);
        Assert.Contains(run.Server.Characters, c => c.Guid == OldGuid && c.DeleteField == 0);
    }

    [Theory]
    [InlineData(false, ClimberStartKind.Create)]
    [InlineData(true, ClimberStartKind.Create)]
    [InlineData(false, ClimberStartKind.Recreate)] // asked for with nobody to delete: the same first creation
    [InlineData(true, ClimberStartKind.Recreate)]
    public void With_nobody_living_a_start_makes_him(bool onScreen, ClimberStartKind start)
    {
        using var run = new Run(onScreen, lives: false, start, p => p.Refuse(ToolErrors.OwnCharacter, "you are playing Hazzard; log in as another character to purge it"));
        var result = run.Finish();

        Assert.True(result.Ok, result.Failure);
        Assert.Equal("fresh=created purged=0 granted=0 template=ok level=1", run.Scenario.VerdictFields());
        Assert.DoesNotContain(run.Server.Sent, o => o.Opcode == MessageOpcodes.CharacterDelete);
        Assert.True(run.Log.AnyLineContains("this run deleted nothing, so there is nothing to purge"));
        Assert.False(run.Log.AnyLineContains("will need the mod updated"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Recreate_deletes_him_and_makes_him_again_and_goes_past_a_mod_that_does_not_list_him(bool onScreen)
    {
        using var run = new Run(onScreen, lives: true, ClimberStartKind.Recreate, p => p.Refuse(ToolErrors.OwnCharacter, "you are playing Hazzard; log in as another character to purge it"));
        var result = run.Finish();

        Assert.True(result.Ok, result.Failure);
        Assert.Equal("fresh=recreated purged=0 granted=0 template=ok level=1", run.Scenario.VerdictFields());
        Assert.Equal([Swordsman], run.Purge.Asked);
        Assert.True(run.Log.AnyLineContains("the old copy stays pending deletion and holds a character slot until the server drops it by itself"));
        Assert.Equal([1u, 0u], run.Server.Characters.Where(c => c.Name == Swordsman).Select(c => c.DeleteField));
        Assert.Equal(!onScreen, run.Server.Sent.Any(o => o.Opcode == MessageOpcodes.CharacterLogOff));
    }

    [Fact]
    public void Recreate_on_a_mod_that_lists_him_purges_the_old_copy()
    {
        using var run = new Run(onScreen: false, lives: true, ClimberStartKind.Recreate);
        var result = run.Finish();

        Assert.True(result.Ok, result.Failure);
        Assert.Equal("fresh=recreated purged=1 granted=0 template=ok level=1", run.Scenario.VerdictFields());
    }

    [Fact]
    public void The_window_reads_the_two_switches_on_a_climbers_start_alone_and_never_both()
    {
        Assert.Equal(ClimberStartKind.Create, PlayOptions.Parse(["--login-check=climber-start", "--account=hazzard"]).ClimberStart);
        foreach (var (option, start) in new[] { ("--climber-recreate", ClimberStartKind.Recreate), ("--climber-resume", ClimberStartKind.Resume) })
        {
            var asked = PlayOptions.Parse(["--login-check=climber-start", "--account=hazzard", option]);
            Assert.Empty(asked.Errors);
            Assert.Equal(start, asked.ClimberStart);
            Assert.Contains(option + ": only --login-check=climber-start reads it", PlayOptions.Parse(["--play", option]).Errors);
        }

        Assert.Contains(PlayOptions.Parse(["--login-check=climber-start", "--account=hazzard", "--climber-recreate", "--climber-resume"]).Errors, e => e.Contains("give one of them", StringComparison.Ordinal));
    }

    [Fact]
    public void The_window_asks_the_same_rule_before_its_first_frame_and_stands_no_climber_in_for_another()
    {
        var window = File.ReadAllText(RepositoryFiles.PathOf("src", "Lifestone.Game", "scripts", "Session", "ClimberStartRunner.cs"));
        Assert.Contains("if (ClimberStartRule.Refusal(plan, policy, start) is { } refusal)\n        {\n            errors.Add(refusal);", window, StringComparison.Ordinal);
        Assert.DoesNotContain("JourneyPlans.Climber;", window, StringComparison.Ordinal);
        Assert.DoesNotContain("JourneyPlans.Climber,", window, StringComparison.Ordinal);
    }
}
