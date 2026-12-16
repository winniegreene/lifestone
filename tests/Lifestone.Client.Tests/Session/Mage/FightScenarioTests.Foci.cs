using DatReaderWriter.Enums;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Magic;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The climber's war pick reads her pack's foci: ACE casts a school whose focus the pack lacks on the account's full formula (<c>Player.HasFoci</c>, Player_Spells.cs:458-488 @95ef426d; <c>SpellFormula.GetPlayerFormula</c>), so with
/// her Foci of Strife gone a war option is offered only while the pack holds that formula's components, and with the focus back it is judged on the foci formula again.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const string FociAccount = "test";

    [Theory]
    [InlineData(true, false, true)] // the focus held: the foci formula, the Gold Scarab's stock line
    [InlineData(false, true, true)] // the focus gone, the account formula's components in the pack
    [InlineData(false, false, false)] // the focus gone and the pack short of them: left out, the bolt goes on
    public void With_her_war_focus_gone_a_war_option_is_offered_only_while_the_pack_holds_the_account_formulas_components(bool strife, bool components, bool offered)
    {
        const uint ring = 1785;
        var bolts = ArenaProfile.Lines.Where(l => l.Role == ProfileRole.WarBolt).SelectMany(l => l.Spells).Select(s => s.Id);
        var r = new Rig(known: [.. bolts, ring], characterLevel: 80, buff: new BuffOptions { AccountName = FociAccount });
        r.R.H.State.Self.Name = MageTemplate.ClimberName;
        r.R.H.State.Policy = Policies.Climber();
        var info = WorldActionRig.Spell(ring, SpellType.Projectile, SpellFlags.Projectile) with { Name = "Cassius' Ring of Fire", School = MagicSchool.WarMagic, Power = 200, BaseMana = 40, BaseRangeConstant = 4.5f, Formula = [5, 7, 25, 37, 49, 0, 0, 0] };
        r.Table[ring] = info;
        var ground = r.Fight.GroundProfile;
        var account = AccountFormula.Counts(info, holdsFocus: false, FociAccount);
        var outside = account.Where(c => ComponentWeenies.TryGetByComponent(c.Key, out var w) && ground.Supplies.StockOf(w.Wcid) is null).ToList();
        Assert.NotEmpty(outside); // the account formula burns what the ground, planned on the foci, does not stock
        HoldStack(r, 0x80007687, 687, 9); // the Gold Scarab, over its line's floor
        if (strife)
        {
            HoldStack(r, 0x80007271, 15271, 1);
        }

        if (components)
        {
            var guid = 0x80007400u;
            foreach (var (component, n) in outside)
            {
                Assert.True(ComponentWeenies.TryGetByComponent(component, out var weenie));
                HoldStack(r, guid++, weenie.Wcid, n);
            }
        }

        r.Add(TuskerGuid, TuskerSlave, FloorCell, 40, hitsToKill: 1000);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));
        for (var i = 0; i < 40; i++)
        {
            r.Frame(scenario);
        }

        Assert.NotEmpty(r.CastTargets); // the bolt goes on whatever the option
        Assert.Equal(offered, scenario.WarOptionNames.Contains("Cassius' Ring of Fire"));
        var changed = Assert.Single(r.Log.Entries, e => e.Message.Contains("war pick: the pack's foci changed (not held: ", StringComparison.Ordinal)).Message; // the den's kit lists all four foci; her pack is read once
        Assert.Equal(!strife, changed.Contains("the Foci of Strife (War Magic)", StringComparison.Ordinal));
        Assert.Contains("): a school without its focus casts the account's full formula", changed, StringComparison.Ordinal);
        Assert.Equal(offered ? 0 : 1, LinesWith(r, "a cast on the account's full formula (no WarMagic focus is held) is no stock line of "));
    }
}
