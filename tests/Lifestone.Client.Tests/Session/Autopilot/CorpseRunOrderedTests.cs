using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A corpse on the ordered hunt's ground (<see cref="RungOwner.CorpseRun"/>): the ground's gate (<see cref="OrderGate.Of"/>) decides the walk back, read whole on the buffs that stand after the rebuff, as the trial's branch does. The
/// death ends the lease, so this is her own rule and a shut gate holds the walk; a ground no gate holds, and a corpse anywhere else, are answered as before. The ground and the level are test arguments; the gate is the ladder's.
/// </summary>
public sealed class CorpseRunOrderedTests
{
    private const string Holding = "tusker-holding"; // an alternate of a rung, which the corpse run's own rung read does not match
    private const int Level = 65;

    private static Ladder L => LadderLoader.WarMage;

    private static PlayerQualities Trained()
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
        return q;
    }

    private static RungAsk Ask(string? ordered, Func<string, int>? active = null) =>
        new(Level, null, Trained(), static (_, _) => true, new RungBuffRead(active ?? (static _ => 8), static _ => 4)) { Ordered = ordered is null ? null : new OrderedHunt("g7.1", ordered) };

    [Fact]
    public void A_corpse_on_the_ordered_ground_is_walked_to_by_its_gate_and_held_by_it_shut()
    {
        var gate = OrderGate.Of(L, Holding, out _)!;
        var before = RungOwner.CorpseRun(L, Ask(null), Holding);
        Assert.Equal((true, "no-rung", (string?)null), (before.Open, before.Reason, before.Rung)); // no lease: an alternate is no rung's matter, as before

        var open = RungOwner.CorpseRun(L, Ask(Holding), Holding);
        Assert.Equal((true, "order-hunt:" + Holding, gate.Rung), (open.Open, open.Reason, open.Rung));

        var line = gate.Lines[0].Line;
        var shut = RungOwner.CorpseRun(L, Ask(Holding, name => name == line ? 0 : 8), Holding);
        Assert.Equal((false, "order-gate-held:" + Holding, gate.Rung), (shut.Open, shut.Reason, shut.Rung));
    }

    [Fact]
    public void A_corpse_elsewhere_and_a_ground_no_gate_holds_are_answered_as_before()
    {
        var elsewhere = RungOwner.CorpseRun(L, Ask(Holding), "tusker-armory");
        Assert.Equal(RungOwner.CorpseRun(L, Ask(null), "tusker-armory"), elsewhere);

        var ungated = GroundCatalog.All.Select(g => g.Key).First(k => OrderGate.Of(L, k, out _) is null);
        Assert.Equal(RungOwner.CorpseRun(L, Ask(null), ungated), RungOwner.CorpseRun(L, Ask(ungated), ungated));
    }
}
