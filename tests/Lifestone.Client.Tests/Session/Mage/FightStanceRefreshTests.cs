using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-stance-every-cast</c>, <c>docs/session.md</c> section 152): the refresh's pass out of the magic stance. Run 6 (<c>cache/m6/sprint/run6/one-window.log</c>, 2026-11-19 UTC): a looted scroll read at 23:43:55.888 put
/// her in peace (ACE's <c>Scroll.ActOnUse</c> sets NonCombat before the read); at 23:43:57.637 the refresh asked Spirit Drinker's pass with 28 s left, the buff cycle did not start ("the player is not in the magic combat mode"), the
/// line was blocked 30 s as a try (<see cref="FightScenario.RefreshRetrySeconds"/>), the fight's own path asked the stance at 23:43:58.558 after the learn, and the line ran out at 23:44:24 (an ERROR; 182 s of forced trip after it).
/// The rule now: the pass's start asks the stance first, holds the line for it by name and counts no try. Over the scripted caster.
/// </summary>
public sealed class FightStanceRefreshTests(ITestOutputHelper output)
{
    private const string Line = "Spirit Drinker";

    private static string? LineOf(uint spell) => ArenaProfile.Lines.FirstOrDefault(l => l.IsBuff && l.Spells.Any(s => s.Id == spell))?.Name;

    private static bool Recast(FightManaTests.Rig r) => r.Caster.Answered.Any(a => !a.Fizzled && LineOf(a.Spell) == Line);

    [Fact]
    public void A_line_due_while_she_is_out_of_the_magic_stance_asks_the_stance_and_is_recast_before_it_runs_out()
    {
        var r = new FightManaTests.Rig(mana: 400, stamina: 200, knowsDrain: true) { HitsToKill = 400, Fight = new FightOptions { Kills = 200, MaxLevel = 1, Seconds = 3600 } };
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        r.AddTusker(FightManaTests.PlayerY + 10);
        FightF24Tests.Prime(r, l => l.Name == Line ? 60 : 1500);
        var scenario = r.Scenario();
        r.Run(scenario, 20, 0.1, () => r.BoltAnswers.Any()); // the fight under way, the line not yet due

        // 23:43:55: the read's peace, and Spirit Drinker under the 30 s hard floor (run 6: 28 s left).
        FightF24Tests.Prime(r, l => l.Name == Line ? 28 : 1500);
        r.R.CombatModeIs(1);
        r.R.Tick();
        scenario.RequestBuffRefresh(300, 20, "a line under the 300 s margin");
        var modes = r.Caster.ModesSent.Count;

        r.Run(scenario, 40, 0.1, () => Recast(r));
        foreach (var l in r.Log.Lines.Where(l => l.Contains("buff refresh", StringComparison.Ordinal) || l.Contains("stance", StringComparison.Ordinal)).TakeLast(40))
        {
            output.WriteLine(l);
        }

        Assert.True(Recast(r), "Spirit Drinker was recast");
        Assert.Contains(8, r.Caster.ModesSent.Skip(modes)); // the magic stance asked
        Assert.Contains(r.Log.Lines, l => l.Contains("buff refresh: " + Line + " waits for the magic stance: check before its pass: the mode is 1, not magic", StringComparison.Ordinal) && l.Contains("(m6-stance-every-cast)", StringComparison.Ordinal));
        Assert.Contains(r.Log.Lines, l => l.Contains("the refresh of " + Line + " needs it", StringComparison.Ordinal) && l.Contains("act: the magic stance is asked", StringComparison.Ordinal));
        Assert.Contains(r.Log.Lines, l => l.Contains("buff refresh: check after the stance: the mode is 8; the pass of " + Line + " starts", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("the buff cycle did not start", StringComparison.Ordinal)); // run 6's line
        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("EXPIRED under fire", StringComparison.Ordinal));
        Assert.Equal(0, scenario.BuffsExpired);
    }
}
