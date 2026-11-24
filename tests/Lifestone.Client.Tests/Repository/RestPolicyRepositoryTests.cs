using System.Text.RegularExpressions;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// Her rest to recharge has one owner (<c>Vitals/RestPolicy.cs</c>, docs/session.md section 108): the keeper's stamina line is read in one method, <c>VitalsKeeper.StaminaLine</c>, and its rest posture in one
/// property, <c>VitalsKeeper.RestPostureNow</c>; no caller picks a lying or sitting rest of its own. A second copy is how the travel wait of 2026-11-24 held her standing for stamina to 80% with nothing to fill it
/// (run-fresh/one-window.log 20:49:18 to 20:50:31 UTC).
/// </summary>
public sealed class RestPolicyRepositoryTests
{
    private const string Vitals = "src/Lifestone.Client/Session/Vitals/";
    private const string Keeper = Vitals + "VitalsKeeper.cs";

    private static IEnumerable<(string Path, int Index, string Code)> CodeLines(Regex pattern)
    {
        foreach (var path in CheckoutFiles.CSharpUnder("src/"))
        {
            var lines = CheckoutFiles.Lines(CheckoutFiles.ReadText(path));
            for (var i = 0; i < lines.Length; i++)
            {
                var code = lines[i].TrimStart();
                if (!code.StartsWith("//", StringComparison.Ordinal) && pattern.IsMatch(code))
                {
                    yield return (path, i, code);
                }
            }
        }
    }

    /// <summary>The 0-based lines of the keeper member that starts with <paramref name="signature"/>, to its closing brace.</summary>
    private static (int First, int Last) Member(string signature)
    {
        var lines = CheckoutFiles.Lines(CheckoutFiles.ReadText(Keeper));
        var first = Array.FindIndex(lines, l => l.Contains(signature, StringComparison.Ordinal));
        Assert.True(first >= 0, $"{Keeper} holds no '{signature}'");
        var last = Array.FindIndex(lines, first, l => l == "    }" || (l.StartsWith("    private ", StringComparison.Ordinal) && l.Contains("=>", StringComparison.Ordinal)));
        return (first, last);
    }

    [Fact]
    public void The_keepers_stamina_lines_are_read_only_where_the_stamina_line_is_decided()
    {
        var (first, last) = Member("private StaminaLineNow StaminaLine(");
        var options = CodeLines(new Regex(@"\.Stamina(Below|Until)Percent\b", RegexOptions.CultureInvariant)).Where(r => !r.Path.EndsWith("/VitalsOptions.cs", StringComparison.Ordinal)).ToArray();
        var needs = CodeLines(new Regex(@"\bNeeds\.MinStaminaPercent\b", RegexOptions.CultureInvariant)).Where(r => r.Path == Keeper).ToArray();

        Assert.NotEmpty(options);
        Assert.All(options.Concat(needs), r => Assert.True(r.Path == Keeper && r.Index >= first && r.Index <= last, $"{r.Path}:{r.Index + 1}: the keeper's stamina line is read outside StaminaLine: {r.Code}"));
    }

    [Fact]
    public void A_lying_or_sitting_rest_is_chosen_only_by_the_rest_policy()
    {
        var choices = CodeLines(new Regex(@"(?<![=!<>])[?:=](?!=)\s*RestPosture\.(Lie|Sit)\b", RegexOptions.CultureInvariant)).Select(r => r.Path).Distinct().ToArray();
        Assert.Equal([Vitals + "RestPolicy.cs"], choices);

        var (first, last) = Member("private RestPosture RestPostureNow");
        var named = CodeLines(new Regex(@"_options\.Posture\b", RegexOptions.CultureInvariant)).ToArray();
        Assert.All(named, r => Assert.True(r.Path == Keeper && r.Index >= first && r.Index <= last, $"{r.Path}:{r.Index + 1}: the named posture is read outside RestPostureNow: {r.Code}"));
        Assert.Single(named);
    }

    [Fact]
    public void Only_the_keeper_and_the_rest_pose_send_a_posture_key_and_every_rest_outside_the_keeper_uses_the_pose()
    {
        var senders = CodeLines(new Regex(@"\b(LieCommand|SitCommand)\b", RegexOptions.CultureInvariant)).Select(r => r.Path).Distinct().Order(StringComparer.Ordinal).ToArray();
        Assert.Equal([Vitals + "RestPose.cs", Keeper], senders);

        foreach (var path in new[] { "src/Lifestone.Client/Session/Scenarios/FightScenario.PullRest.cs", "src/Lifestone.Client/Session/Mage/BuffCycle.cs", "src/Lifestone.Client/Session/Scenarios/Journey/RungChangeStation.Recharge.cs" })
        {
            var text = CheckoutFiles.ReadCSharpCode(path);
            Assert.True(text.Contains("new RestPose(", StringComparison.Ordinal) || text.Contains("new Vitals.RestPose(", StringComparison.Ordinal), $"{path}: its rest takes no posture through RestPose");
            Assert.Contains("StandFirst(", text, StringComparison.Ordinal);
        }
    }
}
