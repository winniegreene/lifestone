using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Diagnostics;
using Lifestone.Tests.Shared;
using Lifestone.Tests.Shared.Net;
using Lifestone.Client.Tests.Session;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The journey's keeper takes its options from the host's command line alone (<see cref="JourneyStations.CreateKeeper"/>): the in-fight potion is the option's own default, on, for the mage and for the fighters, and a given
/// <c>on</c> or <c>off</c> wins. The line the keeper logs at its making states the option it was built with.
/// </summary>
public sealed class JourneyKeeperOptionsTests
{
    private static readonly IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo> NoSpells = new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>();

    [Theory]
    [InlineData("mage", new string[0], "on")]
    [InlineData("melee", new string[0], "on")]
    [InlineData("archer", new string[0], "on")]
    [InlineData("mage", new[] { "--vitals-infight-potion=off" }, "off")]
    [InlineData("melee", new[] { "--vitals-infight-potion=off" }, "off")]
    [InlineData("mage", new[] { "--vitals-infight-potion=on" }, "on")]
    public void The_in_fight_potion_is_the_options_default_and_a_given_switch_wins(string plan, string[] arguments, string expected)
    {
        var journey = plan switch { "mage" => JourneyPlans.Mage, "melee" => JourneyPlans.Melee, _ => JourneyPlans.Archer };
        var log = new RecordingLogSink();

        Assert.NotNull(JourneyStations.CreateKeeper(journey, new RigView(new WorldActionRig()), NoSpells, arguments, log));

        Assert.Contains(log.Entries, e => e.Message.StartsWith("journey keeper:", StringComparison.Ordinal) && e.Message.Contains($"infight_potion={expected},", StringComparison.Ordinal));
    }

    /// <summary>The settings file's key is handed to the option as the run's switch, and the keeper the journey makes from those arguments is built with it, for the mage and for a fighter.</summary>
    [Theory]
    [InlineData("mage", "off", null, "off")]
    [InlineData("melee", "off", null, "off")]
    [InlineData("mage", "on", null, "on")]
    [InlineData("melee", "off", "on", "on")]
    public void The_files_key_reaches_the_keeper_through_the_run_s_arguments_and_a_given_switch_wins(string plan, string fileWord, string? given, string expected)
    {
        var journey = plan switch { "mage" => JourneyPlans.Mage, _ => JourneyPlans.Melee };
        string[] launch = given is null ? [] : [$"--vitals-infight-potion={given}"];
        var (arguments, notes) = AutopilotDisplay.Switches(launch, AutopilotSettingsFile.Parse($"[Settings]\nvitals_infight_potion = {fileWord}\n").Settings, "f");
        var log = new RecordingLogSink();

        Assert.NotNull(JourneyStations.CreateKeeper(journey, new RigView(new WorldActionRig()), NoSpells, arguments, log));

        Assert.Contains(log.Entries, e => e.Message.StartsWith("journey keeper:", StringComparison.Ordinal) && e.Message.Contains($"infight_potion={expected},", StringComparison.Ordinal));
        Assert.Equal(given is not null, notes.Count == 1);
    }

    private sealed class RigView(WorldActionRig rig) : IGameSessionView
    {
        public GameState State => rig.H.State;

        public IEventBus Events => rig.H.R.Bus;

        public IActionApi Actions => rig.Api;

        public PlayerTools Tools => rig.Api.Tools;

        public SessionClock Clock => rig.H.R.Clock;

        public ActionLog ActionLog => rig.H.ActionLog;

        public LinkStats Link => default;
    }
}
