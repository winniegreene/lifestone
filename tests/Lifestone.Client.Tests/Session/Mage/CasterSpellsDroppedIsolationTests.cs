using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>The run's caster memory is matched by name as well as guid, so a test that marks one must not show it to tests running in parallel.</summary>
public sealed class CasterSpellsDroppedIsolationTests
{
    [Fact]
    public void A_mark_made_in_an_isolated_scope_is_gone_when_the_scope_ends_and_never_reaches_the_runs_memory()
    {
        var run = CasterSpellsDropped.Shared;
        using (CasterSpellsDropped.Isolate())
        {
            Assert.NotSame(run, CasterSpellsDropped.Shared);
            CasterSpellsDropped.Shared.Mark("Isolation Wand", [0x7FFF0001]);
            Assert.True(CasterSpellsDropped.Shared.IsDropped(0x7FFF0001, "Isolation Wand"));
            Assert.False(run.IsDropped(0x7FFF0001, "Isolation Wand"));
        }

        Assert.Same(run, CasterSpellsDropped.Shared);
        Assert.False(CasterSpellsDropped.Shared.IsDropped(0x7FFF0001, "Isolation Wand"));
    }

    [Fact]
    public async Task A_scope_on_one_flow_is_not_seen_by_a_flow_that_began_outside_it()
    {
        var outside = Task.Run(async () =>
        {
            await Task.Delay(50);
            return CasterSpellsDropped.Shared.IsDropped(0x7FFF0002, "Flow Wand");
        });
        using (CasterSpellsDropped.Isolate())
        {
            CasterSpellsDropped.Shared.Mark("Flow Wand", [0x7FFF0002]);
            Assert.False(await outside);
        }
    }
}
