using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>The swordsman's own buff pass (docs/hazzard.md, "His own buffs"): his hands empty themselves for it and are filled again, and each armour line lands on what he wears and on the shield in his pack.</summary>
public sealed class SwordsmanOwnBuffsTests(ITestOutputHelper output)
{
    private static readonly string[] In = ["pack:Round Shield", "pack:Academy Dirk", "wield:Training Wand", "mode:8"];
    private static readonly string[] Out = ["mode:1", "pack:Training Wand", "wield:Academy Dirk", "wield:Round Shield"];

    private static IEnumerable<string> ArmourLines => CharacterRole.Fighter.Buffs.Lines.Where(l => l.Role == ProfileRole.ItemBuffArmor).Select(l => l.Name);

    [Fact]
    public void A_whole_pass_swaps_once_casts_every_line_and_each_armour_line_at_the_shield_too()
    {
        var t = new SwordsmanPassRig();
        var pass = t.Pass();

        var status = t.Run(pass);

        output.WriteLine($"{pass.Result!.Fields} in {t.Now:0} s: {string.Join(", ", t.Moves)}");
        output.WriteLine(string.Join(", ", t.CastLines));
        Assert.Equal((BuffStatus.Done, null), (status, pass.Result.Failure));
        Assert.Equal([.. In, .. Out], t.Moves);
        Assert.Equal(ArmourLines.Order(), t.ShieldLines.Order());
        Assert.Equal("Academy Dirk + Round Shield", t.Hands.Hands);
        Assert.Equal(CombatModes.NonCombat, t.State.Self.Qualities.CombatMode);
        Assert.Empty(pass.RebuffDue(t.Now, 300));
    }

    [Fact]
    public void A_second_pass_finds_nothing_due_and_moves_nothing()
    {
        var t = new SwordsmanPassRig();
        t.Run(t.Pass());
        var (moves, casts) = (t.Moves.Count, t.Caster.Answered.Count);

        var again = t.Pass();
        t.Run(again);

        Assert.Equal((moves, casts), (t.Moves.Count, t.Caster.Answered.Count));
        Assert.Equal(0, again.Result!.Cast);
    }
}
