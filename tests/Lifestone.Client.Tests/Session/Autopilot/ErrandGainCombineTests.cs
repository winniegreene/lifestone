using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The autopilot's reads of a hunt-until count the hunted item's equivalents along the quest's no-roll chain, as the fight's until and the quest station do (<see cref="QuestCombineChain.HuntHeld"/>): the errand's
/// "a hunt that gained" (<c>AutopilotScenario.JobNeeds.HuntHeld</c>) and the errand's gain (<see cref="ErrandGainRule.GainOf"/>), which the hunt's stock keeps room for under the load line. The gain is the chain's combined end state
/// and the most objects on the way, not the loose count.
/// </summary>
public sealed class ErrandGainCombineTests
{
    private const uint Mote = 6353, Sliver = 6355, Nugget = 6354, Bar = 6329;

    private static int HeldBarAndNugget(uint wcid) => wcid switch { Bar => 1, Nugget => 1, _ => 0 };

    [Fact]
    public void A_held_bar_and_nugget_read_twelve_of_the_Atlan_wands_sixteen_motes()
    {
        var quest = QuestCatalog.Get("atlan-wand");
        var hunt = quest.Steps.Single(s => s.Kind == QuestStepKind.HuntUntil);

        Assert.Equal(12, QuestCombineChain.HuntHeld(quest, hunt, HeldBarAndNugget)); // 8 + 4: the read JobNeeds' "a hunt that gained" now makes; the loose count read 0
        Assert.Equal(0, QuestCombineChain.HuntHeld(quest, hunt, w => w == Sliver ? 0 : 0));
        Assert.Equal(16, QuestCombineChain.HuntHeld(quest, hunt, w => w == Mote ? 16 : 0)); // loose motes still count one each
    }

    [Fact]
    public void The_gain_for_the_four_still_wanted_is_the_combined_end_and_its_peak_not_sixteen_loose()
    {
        var quest = QuestCatalog.Get("atlan-wand");

        var gain = ErrandGainRule.GainOf(quest, HeldBarAndNugget, _ => 1);

        // 4 motes still wanted, combined as they come: 1 bar and 1 nugget now, 2 bars at the end; on the way at most 5 objects (a mote, a sliver, the nugget, the bar and the new mote before its combine), 3 over the end state;
        // the three no-roll combine steps add nothing (the hunt made their end), the ingot's roll takes the 2 bars and gives 1
        Assert.Equal(3, gain.Items);

        var (end, peak) = QuestCombineChain.Simulate(QuestCombineChain.Of(quest, Mote), HeldBarAndNugget, 16);
        Assert.Equal([0, 0, 0, 2], end);
        Assert.Equal(5, peak);

        var loose = ErrandGainRule.GainOf(quest, _ => 0, _ => 1);
        Assert.True(loose.Items < 16, $"from nothing the hunt holds at most one unpaired item a link and the new one, not 16 loose motes: {loose.Items}");
    }

    [Fact]
    public void The_Atlan_wands_own_steps_gain_the_combined_chain_at_the_peak_with_the_burden_of_the_copies_held()
    {
        // the world DB's burdens (weenie_properties_int type 5): mote 1, sliver 10, nugget 50, bar 100
        var atlan = QuestCatalog.Get("atlan-wand");
        var none = ErrandGainRule.GainOf(atlan, _ => 0, _ => null);
        Assert.Equal((5, 0), (none.Items, none.Burden)); // the no-roll combines after the hunt add nothing: the peak is the hunt's
        Assert.Contains("Pyreal Bar (6329)", none.Unknown, StringComparison.Ordinal); // the end state's item, of which she holds no copy

        int? Copy(uint w) => w switch { Mote => 1, 6355 => 10, 6354 => 50, 6329 => 100, _ => null };
        var some = ErrandGainRule.GainOf(atlan, w => w == Mote ? 10 : 0, Copy);
        Assert.Equal((1, 190, null), (some.Items, some.Burden, some.Unknown)); // 10 motes held become 2 bars: the burden rises (-10 + 200); one more object at the peak (the 11th mote before its combine)
    }
}
