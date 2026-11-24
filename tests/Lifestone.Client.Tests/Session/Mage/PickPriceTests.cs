using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Tests.Shared;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-pick-priced</c>, <c>docs/session.md</c> section 163): the move the picker chose is priced by the way out at its own ceiling, not at the bolt in hand's. The numbers are runs 8 and 9's (section 152.1's table, from
/// <c>cache/m6/sprint/run8/step3-levelup.log</c> and <c>run9/step3-levelup.log</c>, UTC): the bolt in hand Flame Bolt VI "up to 30"; Flame Streak VI and Drain Health Other VI as an attack each "up to 60"; run 8's line 84 (Lifestone
/// Recall 74 + Drain Health Other I 10), run 9's second 86 (76 + 10). The picker is the real one, on the snapshot of <see cref="FightPickerTests"/>' level-80 mage.
/// </summary>
public sealed class PickPriceTests
{
    private static readonly WayOutLine Line84 = ManaWayOut.LineOf(74, 10);
    private static readonly WayOutLine Line86 = ManaWayOut.LineOf(76, 10);

    private const uint Bolt = 30, Dear = 60;

    private static FightSnapshot Slave(uint health, uint mana, uint manaMax) => new()
    {
        Health = health,
        HealthMax = 300,
        Stamina = 300,
        StaminaMax = 300,
        Mana = mana,
        ManaMax = manaMax,
        WarSkill = 361,
        LifeSkill = 351,
        CreatureSkill = 351,
        ManaConversion = 258,
        MeleeDefense = 100,
        DebuffLevel = 6,
        DrainVI = true,
        TargetGuid = 0x80001234,
        TargetName = "Tusker Slave",
        TargetHealthFraction = 1.0,
        TargetMaxHealth = 400,
        TargetMagicDefense = 219,
        Distance = 10,
        LineClear = true,
        BoltName = "Flame Bolt VI",
        BoltLevel = 6,
        BoltMeanDamage = 146.5,
        BoltCastSeconds = 2.3 + 0.4 + (10 / 15.0),
        BoltBaseMana = 30,
        BoltPower = 250,
        DebuffCastSeconds = 2.7,
    };

    private static FightPicker Picker()
    {
        var p = new FightPicker(new RecordingLogSink(), "fight");
        p.Rates.NoteIncoming(0, 0);
        p.Rates.NoteIncoming(1000, 25_000);
        p.Rates.SeedHeal(0.04);
        return p;
    }

    [Fact]
    public void Run_8_the_streak_up_to_60_at_mana_126_is_turned_back_and_the_picker_decides_the_bolt_whose_30_the_line_admits()
    {
        // Run 8, 2026-11-20 19:11:23.697: Flame Streak VI at mana 126 of 367, a Tusker Slave on her, the line 84 (74 + 10). 126 - 30 = 96 is over the line (84); 126 - 60 = 66 is under the recall's 74.
        Assert.True(PickPrice.Answer(126, Bolt, in Line84, attackers: true, killOfLast: false).Yes);
        var streak = PickPrice.Answer(126, Dear, in Line84, attackers: true, killOfLast: false);
        Assert.False(streak.Yes);
        Assert.Equal("bolt-refused", streak.Why);

        var s = Slave(health: 300, mana: 126, manaMax: 367);
        (s.WarName, s.WarLevel, s.WarSeconds, s.WarBoltSeconds, s.WarMana) = ("Flame Streak VI", 6, 7.0, 10.1, 40);
        var picker = Picker();
        var pick = picker.Decide(in s, clock: 1);
        Assert.Equal(FightMoveKind.War, pick.Kind); // the picker's choice, as at 19:11:23.697

        Assert.True(PickPrice.TakeOut(ref s, in pick));
        Assert.Null(s.WarName);
        var again = picker.Decide(in s, clock: 2);
        Assert.Equal(FightMoveKind.Bolt, again.Kind);
        Assert.Equal("Flame Bolt VI", again.Spell);
    }

    [Fact]
    public void Run_9_the_drain_as_an_attack_up_to_60_at_mana_131_is_turned_back_and_the_picker_decides_the_bolt()
    {
        // Before the refusal at 2026-11-21 06:22:21.898: Drain Health Other VI as an attack at mana 131 of 379, the line 86 (76 + 10). 131 - 30 = 101 is over it; 131 - 60 = 71 is under the recall's 76.
        Assert.True(PickPrice.Answer(131, Bolt, in Line86, attackers: true, killOfLast: false).Yes);
        Assert.False(PickPrice.Answer(131, Dear, in Line86, attackers: true, killOfLast: false).Yes);

        var s = Slave(health: 180, mana: 131, manaMax: 379); // hurt (60%, over D88's 50% floor): FightPickerTests' drain-as-an-attack case
        var picker = Picker();
        var pick = picker.Decide(in s, clock: 1);
        Assert.Equal(FightMoveKind.DrainHealth, pick.Kind);
        Assert.Equal(6, pick.Level);

        Assert.True(PickPrice.TakeOut(ref s, in pick));
        Assert.False(s.DrainVI);
        Assert.Equal(FightMoveKind.Bolt, picker.Decide(in s, clock: 2).Kind);
    }

    [Fact]
    public void Run_9_at_mana_118_the_streak_would_leave_58_under_the_recall_and_is_turned_back()
    {
        // Before the refusal at 2026-11-20 21:03:30.235: Flame Streak VI at mana 118 of 369, the line 84. 118 - 30 = 88 is over the line; 118 - 60 = 58 is under the recall's 74.
        Assert.True(PickPrice.Answer(118, Bolt, in Line84, attackers: true, killOfLast: false).Yes);
        Assert.False(PickPrice.Answer(118, Dear, in Line84, attackers: true, killOfLast: false).Yes);
    }

    [Fact]
    public void A_dear_pick_goes_over_the_line_with_no_attacker_or_as_the_kill_of_the_last_attacker_as_the_bolt_does()
    {
        Assert.Equal("over-the-line", PickPrice.Answer(144, Dear, in Line84, attackers: true, killOfLast: false).Why); // 144 - 60 = 84: the line itself is kept
        Assert.False(PickPrice.Answer(143, Dear, in Line84, attackers: true, killOfLast: false).Yes);
        Assert.True(PickPrice.Answer(126, Dear, in Line84, attackers: false, killOfLast: false).Yes); // no attacker on her: the way out does not hold a cast
        Assert.Equal("kill-of-last-attacker", PickPrice.Answer(126, Dear, in Line84, attackers: true, killOfLast: true).Why); // the exemption is unchanged (an owner's question, section 152.5)
        Assert.True(PickPrice.Answer(126, Dear, in Line84, attackers: false, killOfLast: true).Yes);
    }

    [Fact]
    public void Take_out_removes_the_drain_level_picked_then_the_other_and_never_the_bolt_or_a_debuff()
    {
        var s = Slave(health: 180, mana: 131, manaMax: 379);
        (s.DebuffLevel, s.DrainVII) = (7, true);
        var vii = new FightPick(FightMoveKind.DrainHealth, DebuffKind.DrainHealthOther, 7, "Drain Health Other VII", 1, 2, 0.9, 40, "test");
        var vi = vii with { Level = 6, Spell = "Drain Health Other VI" };

        Assert.True(PickPrice.TakeOut(ref s, in vii));
        Assert.False(s.DrainVII);
        Assert.True(s.DrainVI); // the cheaper level stays offered: the picker may choose it next
        Assert.False(PickPrice.TakeOut(ref s, in vii)); // out already: the caller stops deciding again
        Assert.True(PickPrice.TakeOut(ref s, in vi));
        Assert.False(s.DrainVI);

        var bolt = vii with { Kind = FightMoveKind.Bolt, Spell = "Flame Bolt VI", Level = 6 };
        var debuff = vii with { Kind = FightMoveKind.Debuff, Debuff = DebuffKind.FireVulnerability, Spell = "Fire Vulnerability Other VI", Level = 6 };
        Assert.False(PickPrice.TakeOut(ref s, in bolt));
        Assert.False(PickPrice.TakeOut(ref s, in debuff));
    }
}
