using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Grounds;
using static Lifestone.Client.Tests.Session.Autopilot.Instructions.InstructionKindsTests;
using Kinds = Lifestone.Client.Session.Autopilot.Instructions.Kinds;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>
/// The hunt row's catalog half (docs/instructions.md section 3, the hunt row): the binder writes the chat line <c>hunt &lt;ground&gt; &lt;kind&gt; &lt;n&gt; [wcid] [tries &lt;n&gt;]</c>, and the line's check answers <c>until-required</c>, <c>bad-args</c>,
/// <c>unknown</c> and <c>unfightable</c> by name, in that order. Every ground is read from the profile catalog; the counts and the weenie are placeholders.
/// </summary>
public sealed class HuntKindTests
{
    /// <summary>A ground the fight can hunt: the catalog's first with no fight refusal.</summary>
    private static string Fightable => GroundCatalog.All.First(g => AutopilotScenario.GroundRefusal(g.Key) is null).Key;

    [Fact]
    public void The_binder_writes_the_chat_line_for_each_until_kind()
    {
        var g = Fightable;
        foreach (var (item, line) in new[]
        {
            ($$"""{"do":"hunt","ground":"{{g}}","until":"kills","n":200}""", $"hunt {g} kills 200"),
            ($$"""{"do":"hunt","ground":"{{g}}","until":"minutes","n":45}""", $"hunt {g} minutes 45"),
            ($$"""{"do":"hunt","ground":"{{g}}","until":"level","n":30}""", $"hunt {g} level 30"),
            ($$"""{"do":"hunt","ground":"{{g}}","until":"item","n":1,"wcid":1234}""", $"hunt {g} item 1 1234"),
            ($$"""{"do":"hunt","ground":"{{g}}","until":"tapers"}""", $"hunt {g} tapers"),
            ($$"""{"do":"hunt","ground":"{{g}}","until":"kills","n":200,"tries":3}""", $"hunt {g} kills 200 tries 3"),
            ($$"""{"do":"hunt","ground":"{{g}}","until":"item","n":1,"wcid":1234,"tries":10}""", $"hunt {g} item 1 1234 tries 10"),
            ($$"""{"do":"hunt","ground":"{{g}}","until":"tapers","tries":2}""", $"hunt {g} tapers tries 2"),
            ($$"""{"do":"hunt","ground":"{{g}}","until":"kills","n":200,"tries":1}""", $"hunt {g} kills 200 tries 1"), // one is the default, and still a value the check reads
        })
        {
            var bound = Kinds.Hunt.Bind(Json(item));
            Assert.Null(bound.Refusal);
            Assert.Equal(line, bound.Line);
        }
    }

    [Theory]
    [InlineData("""{"do":"hunt","ground":"G","until":"kills","n":0}""", "bad-args")] // n from 1
    [InlineData("""{"do":"hunt","ground":"G","until":"kills","n":-3}""", "bad-args")]
    [InlineData("""{"do":"hunt","ground":"G","until":"kills","n":5,"wcid":1234}""", "bad-args")] // a wcid with a kind that is not item
    [InlineData("""{"do":"hunt","ground":"G","until":"item","n":5}""", "bad-args")] // item with no wcid
    [InlineData("""{"do":"hunt","ground":"no-such-ground","until":"kills","n":5}""", "unknown")]
    [InlineData("""{"do":"hunt","ground":"G","until":"kills"}""", "bad-args")] // every end but tapers needs n
    [InlineData("""{"do":"hunt","ground":"G","until":"tapers","n":5}""", "bad-args")] // tapers takes none
    [InlineData("""{"do":"hunt","ground":"G","until":"tapers","wcid":1234}""", "bad-args")]
    [InlineData("""{"do":"hunt","ground":"G","until":"kills","n":5,"tries":0}""", "bad-args")] // tries from 1 to 10
    [InlineData("""{"do":"hunt","ground":"G","until":"kills","n":5,"tries":11}""", "bad-args")]
    [InlineData("""{"do":"hunt","ground":"G","until":"kills","n":5,"tries":-1}""", "bad-args")]
    [InlineData("""{"do":"hunt","ground":"G","until":"kills","n":5,"tries":"three"}""", "bad-args")] // not a number
    [InlineData("""{"do":"hunt","ground":"G","until":"kills","n":5,"tries":2.5}""", "bad-args")] // not a whole number
    [InlineData("""{"do":"hunt","ground":"G","until":"tapers","tries":0}""", "bad-args")]
    public void The_binder_refuses_by_name(string item, string refusal)
    {
        var bound = Kinds.Hunt.Bind(Json(item.Replace("\"G\"", "\"" + Fightable + "\"", StringComparison.Ordinal)));
        RefusedAs(bound, refusal);
    }

    [Fact]
    public void The_line_check_takes_until_required_then_bad_args_then_the_ground()
    {
        var g = Fightable;
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([])!.Refusal);
        Assert.Equal("until-required", Kinds.Hunt.LineRefusal([g])!.Refusal); // a ground alone names no end
        Assert.Equal("until-required", Kinds.Hunt.LineRefusal(["no-such-ground"])!.Refusal); // the end before the ground: the first check that fails is named
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([g, "forever", "5"])!.Refusal);
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([g, "kills", "5", "1234"])!.Refusal);
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([g, "item", "5"])!.Refusal);
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([g, "kills", "five"])!.Refusal);
        var unknown = Kinds.Hunt.LineRefusal(["no-such-ground", "kills", "5"])!;
        Assert.Equal(("unknown", "no-such-ground has no ground profile (catalog kind=grounds lists them)"), (unknown.Refusal, unknown.Detail));
        Assert.Null(Kinds.Hunt.LineRefusal([g, "level", "30"]));
        Assert.Null(Kinds.Hunt.LineRefusal([g, "item", "1", "1234"]));
        Assert.Null(Kinds.Hunt.LineRefusal([g, "tapers"]));
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([g, "tapers", "5"])!.Refusal);
        Assert.Null(Kinds.Hunt.LineRefusal([g, "kills", "5", "tries", "3"]));
        Assert.Null(Kinds.Hunt.LineRefusal([g, "tapers", "tries", "10"]));
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([g, "kills", "5", "tries", "0"])!.Refusal); // the same rule as the end's: by name
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([g, "kills", "5", "tries", "11"])!.Refusal);
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([g, "kills", "5", "tries", "x"])!.Refusal);
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([g, "kills", "5", "tries"])!.Refusal);
        Assert.Equal("bad-args", Kinds.Hunt.LineRefusal([g, "kills", "tries", "3", "5"])!.Refusal); // tries goes last
        Assert.Equal("until-required", Kinds.Hunt.LineRefusal([g, "tries", "3"])!.Refusal); // tries is no end
    }

    [Fact]
    public void Every_profile_is_refused_unfightable_exactly_when_the_fight_refuses_its_ground()
    {
        foreach (var ground in GroundCatalog.All)
        {
            var fight = AutopilotScenario.GroundRefusal(ground.Key);
            var bound = Kinds.Hunt.LineRefusal([ground.Key, "kills", "5"]);
            Assert.Equal(fight is null ? null : "unfightable", bound?.Refusal);
            Assert.Equal(fight, bound?.Detail);
        }
    }
}
