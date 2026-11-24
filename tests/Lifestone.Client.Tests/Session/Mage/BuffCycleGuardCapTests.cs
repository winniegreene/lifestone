using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-armour-recast</c>, <c>docs/session.md</c> section 142): the one-line pass's cap. The fight's refresh starts a pass at the level its way out's guard priced; the pass picks its level in its first step, frames later,
/// so a skill raised in between must not lift it over that price. Over the scripted caster, whose mage reaches level VII of Impenetrability on its own skill.
/// </summary>
public sealed class BuffCycleGuardCapTests
{
    private static (WorldActionRig R, ScriptedCaster Caster, BuffCycle Cycle) Rig()
    {
        var r = new WorldActionRig();
        var caster = new ScriptedCaster(r, 426, 275);
        var ledger = new ArmourBuffLedger();
        ledger.MarkSeeded();
        var cycle = new BuffCycle(r.Api, r.H.State, caster.Table, new BuffOptions(), r.H.Log, ledger);
        r.CombatModeIs(CombatModes.Magic);
        r.Tick();
        return (r, caster, cycle);
    }

    private static BuffStatus Run(WorldActionRig r, ScriptedCaster caster, BuffCycle cycle, double seconds = 120)
    {
        var end = r.H.R.Clock.Now + seconds;
        var status = BuffStatus.Running;
        while (status == BuffStatus.Running && r.H.R.Clock.Now < end)
        {
            r.Tick(0.25);
            caster.Pump();
            r.Tick();
            status = cycle.Step(r.H.R.Clock.Now);
        }

        return status;
    }

    private static int LevelCast(ScriptedCaster caster, string line) =>
        ArenaProfile.LineNamed(line)!.Spells.First(s => caster.Answered.Any(a => !a.Fizzled && a.Spell == s.Id)).Position;

    [Fact]
    public void A_one_line_pass_capped_at_the_guards_level_casts_that_level_and_says_the_level_the_rule_gives()
    {
        var (r, caster, cycle) = Rig();
        var free = cycle.ReachLevel("Impenetrability");
        Assert.True(free > 3, $"the rule gives level {free}");
        Assert.Equal(3, cycle.ReachLevelUnder("Impenetrability", 3));

        Assert.True(cycle.StartRebuffLine(r.H.R.Clock.Now, "Impenetrability", maxLevel: 3));
        Assert.Equal(BuffStatus.Done, Run(r, caster, cycle));

        Assert.Equal(3, LevelCast(caster, "Impenetrability"));
        Assert.Contains(r.H.Log.Lines, l => l.Contains("Impenetrability: the fight's guard priced level III: Impenetrability III is cast, not " + ArenaProfile.LineNamed("Impenetrability")!.Spells[free - 1].Name + ", the level the rule gives now (m6-armour-recast)", StringComparison.Ordinal));
    }

    [Fact]
    public void An_uncapped_one_line_pass_casts_the_level_the_rule_gives_and_the_cap_is_not_kept_for_the_next_pass()
    {
        var (r, caster, cycle) = Rig();
        var free = cycle.ReachLevel("Impenetrability");
        Assert.True(cycle.StartRebuffLine(r.H.R.Clock.Now, "Impenetrability", maxLevel: 2));
        Assert.Equal(BuffStatus.Done, Run(r, caster, cycle));
        Assert.Equal(2, LevelCast(caster, "Impenetrability"));

        var (r2, caster2, cycle2) = Rig();
        Assert.True(cycle2.StartRebuffLine(r2.H.R.Clock.Now, "Impenetrability"));
        Assert.Equal(BuffStatus.Done, Run(r2, caster2, cycle2));
        Assert.Equal(free, LevelCast(caster2, "Impenetrability"));
        Assert.DoesNotContain(r2.H.Log.Lines, l => l.Contains("(m6-armour-recast)", StringComparison.Ordinal));

        // The same cycle, after a capped pass: the next pass, asked with no cap, casts the rule's level again.
        r.Tick(3000); // the capped level has run out on every piece
        var answered = caster.Answered.Count;
        Assert.True(cycle.StartRebuffLine(r.H.R.Clock.Now, "Impenetrability"));
        Assert.Equal(BuffStatus.Done, Run(r, caster, cycle));
        var next = caster.Answered.Skip(answered).Where(a => !a.Fizzled).Select(a => ArenaProfile.LineNamed("Impenetrability")!.Spells.FirstOrDefault(s => s.Id == a.Spell)).Where(s => s is not null).ToList();
        Assert.Equal(free, Assert.Single(next)!.Position);
    }
}
