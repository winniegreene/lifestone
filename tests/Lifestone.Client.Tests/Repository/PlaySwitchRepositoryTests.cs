using System.Text.RegularExpressions;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// The lock of the settings file (docs/session.md section 220): every switch of the option catalog is in the file, is no rule of play, or is a rule of play listed as not yet in the file. A new switch is in none of the
/// three and fails here until it is a row of the file or is listed. The rules not yet in the file only get fewer.
/// </summary>
/// <remarks>
/// A switch is an option whose value is a choice of fixed words (<c>off|report|on</c>, <c>cost|wall</c>) or offers <c>on</c> or <c>off</c> among others, or a flag of a feature that decides her play. An option with a free
/// value (a number, a name, a list) is no switch and is not held here.
/// </remarks>
public sealed partial class PlaySwitchRepositoryTests
{
    private const string Rendering = "rendering";
    private const string Ui = "the player's interface";
    private const string Diagnostics = "diagnostics";
    private const string Launch = "what one run is for, chosen at its launch";
    private const string Desk = "a control surface: who may ask what of the run";
    private const string TestTooling = "test tooling";
    private const string HuntLoop = "test tooling: the gate fighters' hunt loop, not the autopilot's play";
    private const string WorldWalk = "the world walk's tool, not a character's play";
    private const string Engineering = "engineering: how an action is carried out, not what she does";

    /// <summary>The catalog's features whose flags are switches of her play; a flag elsewhere is a run's mode or a retail fidelity choice.</summary>
    private static readonly string[] PlayFeatures = ["Autopilot", "Buff cycle", "Mana order", "Death loop", "Fight loop", "Rating", "Rating in play", "Vitals keeper"];

    /// <summary>Switches whose home is the file, though no row hands the file's value to them.</summary>
    private static readonly Dictionary<string, string> InTheFileOtherwise = new(StringComparer.Ordinal)
    {
        ["--koji-portals"] = "the koji_portals key, which is read in play; the option overrides it for one run",
        ["--autopilot-ladder-quests"] = "the [Quests] section; the option overrides it for one run",
    };

    private static readonly Dictionary<string, string> NotARuleOfPlay = new(StringComparer.Ordinal)
    {
        ["--autopilot-job"] = Launch,
        ["--autopilot-start"] = Launch,
        ["--autopilot-den-run"] = Launch,
        ["--climber-recreate"] = Launch,
        ["--climber-resume"] = Launch,
        ["--autopilot-steer-orders"] = Desk,
        ["--autopilot-steer-observe"] = Desk,
        ["--mcp-role"] = Desk,
        ["--autopilot-villa-account-age"] = "the server's own house rule, as that server was started",
        ["--autopilot-test-death"] = TestTooling,
        ["--autopilot-den-run-rehearse"] = TestTooling,
        ["--villa-walk-only"] = TestTooling,
        ["--death-fight"] = "test tooling: the death gate's scripted fight, which the autopilot's death station runs without",
        ["--scenario"] = TestTooling,
        ["--journey"] = TestTooling,
        ["--fighter"] = TestTooling,
        ["--fighter-recreate"] = TestTooling,
        ["--fresh-character"] = TestTooling,
        ["--wayfind-back"] = TestTooling,
        ["--hunt-weapon"] = HuntLoop,
        ["--hunt-ground"] = HuntLoop,
        ["--hunt-open-corpse"] = HuntLoop,
        ["--loot"] = HuntLoop,
        ["--heal"] = HuntLoop,
        ["--sell"] = HuntLoop,
        ["--appraise-loot"] = HuntLoop,
        ["--pilot"] = Engineering,
        ["--pilot-doors"] = Engineering,
        ["--fight-loot-open-queue"] = Engineering,
        ["--pack-reach"] = WorldWalk,
        ["--ignore-climb"] = WorldWalk,
        ["--predictive"] = WorldWalk,
        ["--log-level"] = Diagnostics,
        ["--log-copies"] = Diagnostics,
        ["--play-look-view"] = Diagnostics,
        ["--retail-ui"] = Ui,
        ["--wheel-zoom"] = Ui,
        ["--bindings-store"] = Ui,
        ["--layout-store"] = Ui,
        ["--examine-icon"] = Ui,
        ["--examine-set-details"] = Ui,
        ["--ui"] = Ui,
        ["--player-camera"] = Ui,
        ["--server-object-transitions"] = "diagnostics: a switch for measuring what server objects' collision costs a frame",
        ["--vsync"] = Rendering,
        ["--dxt"] = Rendering,
        ["--cutouts"] = Rendering,
        ["--objects"] = Rendering,
        ["--static-effects"] = Rendering,
        ["--blend-space"] = Rendering,
        ["--detail"] = Rendering,
        ["--sky"] = Rendering,
        ["--sky-anchor"] = Rendering,
        ["--weather"] = Rendering,
        ["--interiors"] = Rendering,
        ["--focus"] = Rendering,
        ["--viewer-light"] = Rendering,
        ["--portal-transition"] = Rendering,
    };

    /// <summary>Lowered by the change that moves a rule into the file; never raised.</summary>
    private const int PinnedRulesNotYetInTheFile = 1;

    private static readonly string[] RulesNotYetInTheFile =
    [
        "--buff-auto",
    ];

    [GeneratedRegex("^[a-z][a-z0-9-]*$")]
    private static partial Regex Word();

    private static bool IsSwitch(string feature, OptionSpec option)
    {
        if (option.Value is null)
        {
            return PlayFeatures.Contains(feature, StringComparer.Ordinal);
        }

        var words = option.Value.Trim('[', ']').Split('|');
        return words.Length > 1 && (words.Contains("on") || words.Contains("off") || words.All(w => Word().IsMatch(w)));
    }

    [Fact]
    public void Every_switch_is_in_the_settings_file_is_no_rule_of_play_or_is_a_rule_not_yet_in_it()
    {
        var switches = OptionCatalog.Registry.Groups.SelectMany(g => g.Options.Where(o => IsSwitch(g.Feature, o)).Select(o => o.Name)).ToHashSet(StringComparer.Ordinal);
        var rows = AutopilotSettingsFile.SettingRows.Where(r => r.Run is not null).Select(r => r.Run!.Option).ToList();
        var listed = NotARuleOfPlay.Keys.Concat(RulesNotYetInTheFile).Concat(InTheFileOtherwise.Keys).ToList();

        // The scan sees a word choice, a bracketed one, a choice with a free list beside on and off, and a flag of play; a number is no switch.
        Assert.All(new[] { "--walk-group", "--walk-losing-group", "--autopilot-villa", "--autopilot-ladder-quests", "--fight-ignore-line" }, n => Assert.Contains(n, switches));
        Assert.DoesNotContain("--autopilot-level", switches);

        var problems = new List<string>();
        problems.AddRange(switches.Where(n => !rows.Contains(n) && !listed.Contains(n)).Select(n =>
            $"{n}: a new switch. Give it a row in AutopilotSettingsFile.Table.cs with Run, or list it here as no rule of play with why"));
        problems.AddRange(listed.GroupBy(n => n, StringComparer.Ordinal).Where(g => g.Count() > 1 || rows.Contains(g.Key)).Select(g => $"{g.Key}: in more than one of the file's rows and the lists here"));
        problems.AddRange(listed.Where(n => !switches.Contains(n)).Select(n => $"{n}: listed here, but no switch of the catalog: take it off"));
        problems.AddRange(rows.Where(n => !OptionCatalog.Registry.IsKnown(n)).Select(n => $"{n}: a row of the file hands its value to an option the catalog does not register"));
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_rules_of_play_not_yet_in_the_file_only_get_fewer() => Assert.True(RulesNotYetInTheFile.Length == PinnedRulesNotYetInTheFile, $"{RulesNotYetInTheFile.Length} rule(s) are listed as not yet in the file and the pin says {PinnedRulesNotYetInTheFile}: lower the pin with the list");
}
