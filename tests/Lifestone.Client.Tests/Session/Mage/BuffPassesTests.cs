using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>The one owner of a buff pass (<see cref="BuffPasses"/>): every cycle a session makes is over its one armour memory, and the reads that cast nothing share one cycle.</summary>
public sealed class BuffPassesTests
{
    private static readonly Dictionary<uint, SpellInfo> NoSpells = [];

    [Fact]
    public void A_the_outer_loops_and_the_death_handlers_reads_are_one_cycle_and_every_pass_is_on_the_sessions_ledger()
    {
        using var session = GameSession.Offline(_ => { }, new SimulatedTime(), NullLogSink.Instance);
        var options = new BuffOptions();

        // The outer loop's reads (AutopilotScenario.BuffReads) and the death handler's (DeathHandler.LiveBuffs) ask one cycle a session.
        var ladder = BuffPasses.Reading(session, NoSpells, options, NullLogSink.Instance);
        var death = BuffPasses.Reading(session, NoSpells, options with { RebuffMarginSeconds = 1 }, NullLogSink.Instance);
        Assert.Same(ladder, death);

        // Two passes (the fight's top-up and its refresh) are their own cycles over the session's one armour memory.
        var topUp = BuffPasses.Pass(session, NoSpells, options, NullLogSink.Instance);
        var refresh = BuffPasses.Pass(session, NoSpells, options with { RebuffMarginSeconds = 60 }, NullLogSink.Instance);
        Assert.NotSame(topUp, refresh);
        Assert.Same(ArmourBuffLedger.For(session.State), topUp.Ledger);
        Assert.Same(topUp.Ledger, refresh.Ledger);
        Assert.Same(topUp.Ledger, ladder.Ledger);

        // A new login is a new state: a new reading cycle and a new ledger.
        using var next = GameSession.Offline(_ => { }, new SimulatedTime(), NullLogSink.Instance);
        Assert.NotSame(ladder, BuffPasses.Reading(next, NoSpells, options, NullLogSink.Instance));
        Assert.NotSame(topUp.Ledger, BuffPasses.Pass(next, NoSpells, options, NullLogSink.Instance).Ledger);
    }
}
