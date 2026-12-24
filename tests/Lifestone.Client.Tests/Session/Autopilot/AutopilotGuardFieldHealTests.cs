using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Recording;
using Lifestone.Client.Session.State;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The vitals guard of the swordsman: in a state that is no fight of the hunt it heals him with what his pack holds.</summary>
public sealed class AutopilotGuardFieldHealTests
{
    private static (FieldHealRig Rig, AutopilotVitalsGuard Guard) Make(FieldHealRig rig)
    {
        rig.Enter();
        rig.R.H.R.Reducer.ApplyLocal(new RecordingNotice(SessionNotices.LoginCompleteSent, 0, null));
        rig.R.H.Unhide(5000);
        rig.R.Tick();
        var ground = GroundCatalog.Get("holtburg-redoubt");
        return (rig, new AutopilotVitalsGuard(new Dictionary<uint, SpellInfo>(), ground, new AutopilotOptions(), 0.9, new HostileWatch(rig.Session, ground, 20), rig.R.H.Log));
    }

    /// <summary>He holds the state for the kit and lets it go at the safe line, in the stance he was in and with no spell.</summary>
    [Theory]
    [InlineData(true, "Handy Healing Kit")]
    [InlineData(false, "Potion of Healing")]
    public void It_heals_him_with_the_kit_or_the_drink_he_holds(bool kit, string used)
    {
        var rig = new FieldHealRig(15, 60) { Heals = 25 };
        var (_, guard) = Make(kit ? rig.Holds(FieldHealRig.Kit, used, true, 50, 20) : rig.Holds(FieldHealRig.Drink, used, false, 25, 5));
        var held = 0;
        rig.Run(30, () => held += guard.Step(rig.Session, rig.Now, "travel") ? 1 : 0);
        Assert.All(rig.Used, x => Assert.Equal(used, x));
        Assert.True(rig.Health * 100 >= 60 * 85, $"healed to {rig.Health} of 60 by {rig.Used.Count}");
        Assert.True(held > 0 && !guard.Holding);
        Assert.Equal((0, CombatModes.Melee), (guard.Casts, rig.Session.State.Self.Qualities.CombatMode));
        Assert.DoesNotContain(rig.R.H.Net.Sends, s => s.Kind is FakeSendKind.ChangeCombatMode or FakeSendKind.CastTargetedSpell or FakeSendKind.CastUntargetedSpell);
    }

    /// <summary>
    /// With nothing to heal him the race is read with no heal: two health a second from 60 is lost while his health still lasts the 15.06 seconds of /lifestone, and the leave is asked. With the leave shut the guard says that nothing is
    /// paid. A scratch from the same creature asks neither: an empty pack alone sends him nowhere.
    /// </summary>
    [Theory]
    [InlineData(2u, true, true, false)]
    [InlineData(2u, false, false, true)]
    [InlineData(0u, true, false, false)]
    public void An_empty_pack_under_attack_asks_for_the_leave_only_when_the_race_is_lost(uint aHit, bool open, bool raceLost, bool nothingPaid)
    {
        var (rig, guard) = Make(new FieldHealRig(aHit > 0 ? 60u : 30u, 60));
        guard.LeaveRoad = () => (open, "the road of the test");
        var next = rig.Now;
        var (lost, paid, health) = (false, false, 0u);
        rig.Run(40, () =>
        {
            if (lost || paid)
            {
                return;
            }

            if (rig.Now >= next)
            {
                next = rig.Now + 1;
                rig.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Drudge Skulker", 4, 0.03, Math.Max(aHit, 1), 4, false, 0));
                rig.SetHealth(rig.Health - aHit);
            }

            guard.Step(rig.Session, rig.Now, "travel");
            (lost, paid, health) = (guard.RaceLost, guard.NothingPaid, rig.Health);
        });
        Assert.Equal((raceLost, nothingPaid), (lost, paid));
        Assert.True(aHit == 0 || health > 2 * RemedyTimes.Lifestone || nothingPaid, $"asked at {health} health");
        Assert.Equal((0, false), (rig.Used.Count, guard.Holding));
        Assert.DoesNotContain(rig.Lines(AutopilotScenario.LogCategory), x => x.Contains("her mana pays no heal", StringComparison.Ordinal) || x.Contains("Lifestone Recall's cast", StringComparison.Ordinal));
    }

    /// <summary>A kit gives a whole man nothing (<c>Healer.DoHealing</c>), and he uses none over his line. The race and the retreat count what it gives him on it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_race_of_a_whole_man_counts_the_kit_he_holds(bool kit)
    {
        var rig = new FieldHealRig(60, 60);
        var (_, guard) = Make(kit ? rig.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 20) : rig);
        var next = rig.Now;
        rig.Run(5, () =>
        {
            if (rig.Now >= next)
            {
                next = rig.Now + 1;
                rig.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Drudge Skulker", 4, 0.03, 2, 4, false, 0));
            }

            guard.Step(rig.Session, rig.Now, "travel");
        });

        Assert.True(guard.Race(rig.Session, rig.Now, out var race, out _));
        Assert.Equal((60u, kit, kit), (race.Health, race.HealPaid, race.HealPerSecond > 0));
        Assert.True(guard.AssessHeal(rig.Session, out var healPerSecond, out var payable));
        Assert.Equal((race.HealPerSecond, kit), (healPerSecond, payable));
        Assert.Empty(rig.Used);
    }

    [Fact]
    public void Over_the_line_it_uses_nothing()
    {
        var rig = new FieldHealRig(55, 60);
        var (_, guard) = Make(rig.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 20));
        rig.Run(10, () => Assert.False(guard.Step(rig.Session, rig.Now, "travel")));
        Assert.Empty(rig.Used);
    }
}
