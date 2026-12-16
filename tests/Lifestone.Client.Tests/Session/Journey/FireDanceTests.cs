using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The fire dance (the owner, 2026-11-15: at her level the stamina dance replaces the potions, and dancing under fire is ordinary retail play), at her level-68 shape (<see cref="StaminaDanceTests.Her"/>): with the mana under the
/// bolt's (Ilservian's Flame, 35) she dances under fire (Revitalize Self VI first, then the press) instead of leaving; losing, she leaves; with no round that covers her she presses from the stamina held, and leaves when no press nets; two barren
/// rounds, or the stamina and the mana both spent, she leaves, each by name. No mana reserve: the target is the bolt's cost.
/// </summary>
public sealed class FireDanceTests(ITestOutputHelper output)
{
    private const uint Bolt = 35; // Ilservian's Flame

    private static GameState At(Dictionary<uint, Lifestone.Data.Magic.SpellInfo> table, uint mana, uint stamina, int[]? revitalize = null)
    {
        var state = StaminaDanceTests.Her(table, revitalize: revitalize);
        var q = state.Self.Qualities;
        q.Vitals[MageTemplate.MaxMana] = new VitalDesc(MageTemplate.MaxMana, 0, 291, 0, mana); // her maximum 391 (+ Self 100)
        q.Vitals[MageTemplate.MaxStamina] = new VitalDesc(MageTemplate.MaxStamina, 0, 287, 0, stamina);
        return state;
    }

    private static FireDanceStep Decide(GameState state, Dictionary<uint, Lifestone.Data.Magic.SpellInfo> table, uint health, double incoming, bool afterRevitalize = false, int barren = 0, uint bolt = Bolt)
    {
        var round = StaminaDance.Round(state, table, out var why);
        var q = state.Self.Qualities;
        q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax);
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax);
        ManaOrder.TryManaConversion(q, out var conversion);
        var presses = StaminaPress.Levels(state, table);
        var input = new FireDanceInput(bolt, mana, manaMax, stamina, staminaMax, health, incoming, afterRevitalize, barren) { Line = StaminaDance.PressLine(bolt, presses, conversion, stamina, manaMax), Conversion = conversion };
        return FireDance.Decide(in input, round, why, presses);
    }

    /// <summary>Mana 20 under the bolt's 35, stamina 29, health 185, the Ravagers' 6.9 a second measured: Revitalize Self VI's most 70 is not paid by the 20 held, so the press from the stamina held goes toward the bolt's cost.</summary>
    [Fact]
    public void With_the_mana_under_the_bolt_and_under_a_revitalize_she_presses_from_the_stamina_held()
    {
        var table = StaminaDanceTests.Table();

        var first = Decide(At(table, 20, 29), table, 185, 6.9);
        output.WriteLine(first.Why);
        Assert.Equal((FireDanceMove.Press, FireDance.GoPress), (first.Move, first.Token));
        Assert.Contains($"toward {Bolt} (the bolt's {Bolt})", first.Why, StringComparison.Ordinal);
        Assert.Contains("the mana does not pay it", first.Why, StringComparison.Ordinal);
        Assert.True(StaminaPress.Levels(At(table, 20, 29), table)[first.Index].BaseMana <= 20);
    }

    /// <summary>A dear bolt (120) and mana 75, which pays Revitalize Self VI's most 70: the round opens with the Revitalize, and after it the press, at a level the mana pays.</summary>
    [Fact]
    public void With_the_mana_paying_a_revitalize_the_round_opens_with_it_and_then_presses()
    {
        var table = StaminaDanceTests.Table();

        var first = Decide(At(table, 75, 29), table, 185, 6.9, bolt: 120);
        output.WriteLine(first.Why);
        Assert.Equal((FireDanceMove.Revitalize, FireDance.GoRevitalize, 5), (first.Move, first.Token, first.Index)); // Revitalize Self VI
        Assert.Contains("are paid by the 75 held", first.Why, StringComparison.Ordinal);

        var press = Decide(At(table, 30, 149), table, 181, 6.9, afterRevitalize: true, bolt: 120);
        output.WriteLine(press.Why);
        Assert.Equal((FireDanceMove.Press, FireDance.GoPress), (press.Move, press.Token));
        Assert.True(StaminaPress.Levels(At(table, 30, 149), table)[press.Index].BaseMana <= 30);
    }

    /// <summary>Losing (the last seconds' hits kill her within 5 s at her health), she leaves: the dance holds no leaving then.</summary>
    [Fact]
    public void In_a_fight_she_is_losing_she_leaves_by_name()
    {
        var table = StaminaDanceTests.Table();
        var losing = Decide(At(table, 20, 29), table, 30, 7);
        Assert.Equal((FireDanceMove.Leave, FireDance.Losing), (losing.Move, losing.Token));
        Assert.Contains("the hits win: 7 a second over 5 s is 35 against her health 30", losing.Why, StringComparison.Ordinal);
    }

    /// <summary>No Revitalize Self in the book and no stamina to press from: the dance does not cover her, and she leaves, the dance's why named.</summary>
    [Fact]
    public void With_no_round_and_no_stamina_she_leaves_by_name()
    {
        var table = StaminaDanceTests.Table();
        var none = Decide(At(table, 20, 0, revitalize: []), table, 185, 6.9);
        Assert.Equal((FireDanceMove.Leave, FireDance.Uncovered), (none.Move, none.Token));
        Assert.StartsWith("the stamina dance does not cover her: no Revitalize Self level the book holds and the pack pays: the potions stay; no press nets from stamina 0", none.Why, StringComparison.Ordinal);
    }

    /// <summary>
    /// The level 8 climber of sprint m6r17 (2026-12-16T12:54:11 UTC): Mana Conversion untrained, Stamina to Mana Self II (20 mana) alone in her book, 155 mana and 150 stamina at most, Flame Bolt III (15). The press nets 75 - 20 = 55. It is
    /// asked for under 35, while the mana still pays it; at 14 it pays neither the bolt nor the press, and with her stamina spent the bolt's own cost is the line.
    /// </summary>
    [Theory]
    [InlineData(34u, 150u, 35u, true)]
    [InlineData(20u, 150u, 35u, true)]
    [InlineData(14u, 150u, 35u, false)]
    [InlineData(35u, 150u, 35u, false)]
    [InlineData(20u, 40u, 15u, false)]
    public void With_Mana_Conversion_untrained_she_presses_from_the_stamina_held_while_the_mana_pays_it(uint mana, uint stamina, uint line, bool presses)
    {
        var level = new DanceLevel(VitalsMeans.StaminaToManaSelf[1], BuffStatMods.StaminaToManaBaseMana[1], 50, BuffStatMods.TransferOf(VitalsMeans.StaminaToManaSelf[1])!.Value);
        Assert.Equal(line, StaminaDance.PressLine(15, [level], 0, stamina, 155));
        var input = new FireDanceInput(15, mana, 155, stamina, 150, 79, 0, false, 0) { Line = line };
        var step = FireDance.Decide(in input, null, "Mana Conversion is not trained", [level]);
        output.WriteLine(step.Why);
        Assert.Equal(presses ? FireDanceMove.Press : FireDanceMove.Leave, step.Move);
        if (presses)
        {
            Assert.Equal(55, step.Gives, 3);
        }
    }

    /// <summary>Two barren rounds in a row, or the stamina and the mana both run out (no stamina to press, and the mana held under the Revitalize's expected cost), she leaves, each by name.</summary>
    [Fact]
    public void Two_barren_rounds_or_the_stamina_and_mana_spent_she_leaves_by_name()
    {
        var table = StaminaDanceTests.Table();
        var barren = Decide(At(table, 20, 29), table, 185, 2, barren: FireDance.BarrenRounds);
        Assert.Equal((FireDanceMove.Leave, FireDance.Barren), (barren.Move, barren.Token));
        Assert.StartsWith("2 rounds in a row landed nothing or netted no mana", barren.Why, StringComparison.Ordinal);

        var spent = Decide(At(table, 3, 0), table, 185, 2);
        output.WriteLine(spent.Why);
        Assert.Equal((FireDanceMove.Leave, FireDance.Spent), (spent.Move, spent.Token));
        Assert.Contains("the mana does not pay it", spent.Why, StringComparison.Ordinal);
        Assert.EndsWith("the stamina and the mana have run out", spent.Why, StringComparison.Ordinal);

        // the mana under the Revitalize's cost but over a press level's, with stamina held: the press from the stamina held instead of the Revitalize the mana does not pay
        var held = Decide(At(table, 25, 200), table, 185, 2);
        Assert.Equal(FireDanceMove.Press, held.Move);
    }

    /// <summary>
    /// M6 14 top-off (the owner, 2026-11-15: a top-off before the run resumes): the mana first, a round at a time, to her maximum; at her maximum the stamina last, a Revitalize when a whole one fits (its round for the stamina);
    /// done when the stamina is within one Revitalize of her maximum and no press nets.
    /// </summary>
    [Fact]
    public void The_top_off_fills_the_mana_then_the_stamina_and_ends_near_full()
    {
        var table = StaminaDanceTests.Table();
        var state = At(table, 391, 287);
        var round = StaminaDance.Round(state, table, out _)!.Value;
        var presses = StaminaPress.Levels(state, table);
        var low = StaminaDance.TopOff(in round, presses, 250, 391, 40, 287, afterRevitalize: false);
        Assert.Equal((WalkDanceMove.Revitalize, false), (low.Move, low.ForStamina)); // a mana round
        Assert.Equal(WalkDanceMove.Press, StaminaDance.TopOff(in round, presses, 236, 391, 160, 287, afterRevitalize: true).Move);
        var last = StaminaDance.TopOff(in round, presses, 391, 391, 100, 287, afterRevitalize: false);
        Assert.Equal((WalkDanceMove.Revitalize, true), (last.Move, last.ForStamina)); // the stamina last
        Assert.StartsWith("the stamina last: Revitalize Self VI", last.Why, StringComparison.Ordinal);
        var full = StaminaDance.TopOff(in round, presses, 391, 391, 250, 287, afterRevitalize: false);
        Assert.Equal(WalkDanceMove.Done, full.Move); // 37 missing: a whole Revitalize of 120 would overflow
        Assert.StartsWith("topped off: mana 391 of 391", full.Why, StringComparison.Ordinal);
    }

    /// <summary>
    /// M6 14 walk drains (the owner, 2026-11-15: the server's database holds every creature): a creature in no ground profile resolves from the world database's table, its maximum health by the profiles' formula and
    /// its health-drain resistance; an Armored Tusker's resistance is 0.
    /// </summary>
    [Fact]
    public void A_creature_in_no_profile_resolves_from_the_world_databases_table()
    {
        Assert.True(CreatureTable.Count > 7000, CreatureTable.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Null(CreatureFacts.All.Recorded(8052)); // Scrawed Grievver: in no profile
        Assert.StartsWith("the world database's creature table", CreatureFacts.All.Find(8052)!.Where, StringComparison.Ordinal); // M6 14 the losing race: its attack from the table, never unknown
        Assert.Equal(80 + 0 + 70, CreatureFacts.All.MaxHealthOf(8052, out var source)); // health 80 + 0 ranks + Endurance 140 / 2
        Assert.Equal("the world database's creature table", source);
        Assert.Equal(0.15, DrainResist.Of(8052), 6);
        var row = CreatureTable.Find(22746)!;
        Assert.Equal(("Reedshark Ravager", 100, 375, 1.0), (row.Name, row.Level, row.MaxHealth, row.ResistHealthDrain));
        Assert.Equal(0.0, DrainResist.Of(11540)); // Armored Tusker: never drained
        Assert.Null(CreatureFacts.All.MaxHealthOf(0xFFFFFF, out var none));
        Assert.StartsWith("TODO(m6-creature-health)", none, StringComparison.Ordinal);
    }
}
