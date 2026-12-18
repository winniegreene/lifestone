using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Xunit;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The school order's checks that read no world (docs/commands.md, <c>/learn school</c>): the refusals by name with their numbers (<see cref="AutopilotScenario.SchoolRefusalOf"/>), the registry's line and the instruction row's
/// binding, each through the one reader the chat and the MCP share. The trip's own buying is proved against a scripted ACE in <c>ResupplyStationTests</c>.
/// </summary>
public sealed class SchoolOrderTests
{
    private static readonly HashSet<uint> Holtburg = [.. ScrivenerCatalog.Default.Scriveners.Where(s => s.Places.Any(p => p.Town == "Holtburg")).Select(s => s.Wcid)];

    private static ScrivenerCatalog Catalog { get; } = ScrivenerCatalog.Default.WithStock(ScrivenerStock.Of(ScrivenerStock.Default.Spells.Where(s => s.Line == "Frost Bolt")));

    private static readonly Func<ScrivenerStockSpell, SchoolFarChoice> NoTown = _ => new SchoolFarChoice(null, "no trip", "town-network:no-town");

    private static SchoolLearnResult Result(long purse, uint? skill = 300, Func<ScrivenerStockSpell, SchoolFarChoice>? far = null) => SchoolLearnPlan.Plan(
        new EverySpellInput
        {
            Knows = _ => false,
            Fact = id => Catalog.Stock.Spell(id) is { } spell ? new EverySpellFact(spell.Name, MagicSchool.WarMagic, new uint[] { 1, 50, 100, 150, 200, 250 }[spell.Level - 1], false, false) : null,
            Skill = _ => skill,
            Catalog = Catalog,
            AtHome = Holtburg.Contains,
            Purse = purse,
        },
        MagicSchool.WarMagic,
        _ => null,
        far ?? NoTown);

    [Fact]
    public void A_purse_short_of_the_whole_price_is_refused_purse_short_with_the_numbers_and_one_that_pays_it_is_not()
    {
        const long cost = 50 + 250 + 1_000 + 5_000; // Frost Bolt I to IV at a Holtburg scrivener (stock Values 1, 5, 20, 100 at SellPrice 50)

        Assert.Null(AutopilotScenario.SchoolRefusalOf(Result(cost)));
        var refused = AutopilotScenario.SchoolRefusalOf(Result(cost - 1));

        Assert.Equal(AutopilotScenario.SchoolPurseShort, refused!.Value.Token);
        Assert.Contains($"the purse {cost - 1}", refused.Value.Detail, StringComparison.Ordinal);
        Assert.Contains($"does not pay the {cost}", refused.Value.Detail, StringComparison.Ordinal);
        Assert.Contains("4 unknown War Magic scroll(s)", refused.Value.Detail, StringComparison.Ordinal);
        Assert.Contains("all or nothing", refused.Value.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_purse_that_pays_the_home_scrolls_but_not_the_towns_is_refused_purse_short_with_the_whole_price()
    {
        var network = TownScrollChoice.SchoolFar(Catalog, new TownTripInput("holtburg", 45, KnowsLifestoneRecall: true, HomeIsTravelStart: true), TravelRoutes.Default, LeverDoors.Default);
        const long home = 50 + 250 + 1_000 + 5_000;
        const long whole = home + 10_000 + 50_000; // Frost Bolt V at Dryreach (Value 200) and VI at Stonehold (Value 1,000), SellPrice 50

        Assert.Null(AutopilotScenario.SchoolRefusalOf(Result(whole, far: network)));
        var refused = AutopilotScenario.SchoolRefusalOf(Result(home, far: network));

        Assert.Equal(AutopilotScenario.SchoolPurseShort, refused!.Value.Token);
        Assert.Contains($"does not pay the {whole} that 6 unknown War Magic scroll(s) cost at the scriveners of her home and of the towns", refused.Value.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_school_she_has_not_trained_is_refused_untrained_before_the_purse_is_asked()
    {
        var refused = AutopilotScenario.SchoolRefusalOf(Result(purse: 0, skill: null));

        Assert.Equal(AutopilotScenario.SchoolUntrained, refused!.Value.Token);
        Assert.Contains("War Magic is not trained", refused.Value.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void An_order_with_nothing_left_to_learn_is_no_refusal_whatever_the_purse()
    {
        var result = SchoolLearnPlan.Plan(
            new EverySpellInput { Knows = _ => true, Fact = _ => null, Skill = _ => 300, Catalog = Catalog, AtHome = Holtburg.Contains, Purse = 0 },
            MagicSchool.WarMagic,
            _ => null,
            NoTown);

        Assert.Equal(0, result.ToLearn);
        Assert.Null(AutopilotScenario.SchoolRefusalOf(result));
    }

    [Theory]
    [InlineData("learn school war")]
    [InlineData("learn school War")]
    [InlineData("learn school war-magic")]
    [InlineData("learn school life")]
    [InlineData("learn school item")]
    [InlineData("learn school creature")]
    public void The_registry_takes_a_school_line_as_the_learn_command_with_two_arguments(string line)
    {
        Assert.True(CommandLine.TryParse(line, out var request, out _));
        var spec = CommandRegistry.Default.Find(request!.Name)!;

        Assert.True(spec.Built);
        Assert.Equal(CommandAction.Trip, spec.Action); // a school order is a trip order that carries an ask
        Assert.InRange(request.Args.Count, spec.MinArgs, spec.MaxArgs);
        Assert.Contains("school <school>", spec.Usage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"do":"learn","school":"war"}""", "learn school war")]
    [InlineData("""{"do":"learn","school":"life"}""", "learn school life")]
    [InlineData("""{"do":"learn","school":"item"}""", "learn school item")]
    [InlineData("""{"do":"learn","school":"creature"}""", "learn school creature")]
    public void The_instruction_row_binds_a_school_to_the_chat_line_the_runner_reads(string item, string line)
    {
        var element = System.Text.Json.JsonDocument.Parse(item).RootElement.Clone();
        var bound = InstructionKinds.Find("learn")!.Bind(element);

        Assert.Null(bound.Refusal);
        Assert.Equal(line, bound.Line);
        var school = InstructionKinds.Find("learn")!.Args.Single(a => a.Name == "school");
        Assert.Equal(SchoolLearnPlan.Words, school.Choices); // the MCP's catalog lists exactly the schools the chat takes
        Assert.Contains("untrained", InstructionKinds.Find("learn")!.Refusals);
        Assert.Contains("purse-short", InstructionKinds.Find("learn")!.Refusals);
    }

    [Theory]
    [InlineData("""{"do":"learn","school":"void"}""", "war, life, item, creature")]
    [InlineData("""{"do":"learn","school":"War"}""", "war, life, item, creature")]
    [InlineData("""{"do":"learn","school":3}""", "one of war, life, item, creature")]
    [InlineData("""{"do":"learn","school":"war","what":"plan"}""", "school or what, not both")]
    public void The_instruction_row_refuses_a_school_it_does_not_know_and_the_two_ways_at_once(string item, string detail)
    {
        var element = System.Text.Json.JsonDocument.Parse(item).RootElement.Clone();
        var bound = InstructionKinds.Find("learn")!.Bind(element);

        Assert.Null(bound.Line);
        Assert.Equal("bad-args", bound.Refusal);
        Assert.Contains(detail, bound.Detail, StringComparison.Ordinal);
    }
}
