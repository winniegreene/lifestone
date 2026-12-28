using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Recording;
using Lifestone.Client.Session.Scenarios;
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
    /// While a creature strikes at him, evaded or not, a kit that would take the last of his stamina stays in the pack and his hands stay free for the fight; a drink takes none of it. Once nothing has struck at him for some seconds the kit
    /// goes, at the same stamina.
    /// </summary>
    [Theory]
    [InlineData(60u, true, false, "Handy Healing Kit")]
    [InlineData(4u, true, false, null)]
    [InlineData(4u, false, false, null)]
    [InlineData(4u, true, true, "Potion of Healing")]
    public void Under_attack_a_kit_leaves_him_some_of_his_stamina(uint stamina, bool lands, bool drink, string? used)
    {
        var rig = new FieldHealRig(20, 60, stamina).Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 20);
        var (_, guard) = Make(drink ? rig.Holds(FieldHealRig.Drink, "Potion of Healing", false, 25, 1) : rig);
        rig.Run(3, () => { }); // the notice of the entry is over
        var next = rig.Now;
        rig.Run(6, () =>
        {
            if (rig.Now >= next)
            {
                next = rig.Now + 1;
                rig.R.Server((p, s) => lands ? AceM3Writers.DefenderNotification(p, s, "Drudge Skulker", 4, 0.01, 1, 4, false, 0) : AceM3Writers.EvasionDefenderNotification(p, s, "Drudge Skulker"));
            }

            guard.Step(rig.Session, rig.Now, "travel");
        });
        Assert.Equal(used, rig.Used.FirstOrDefault());
        Assert.Equal(used is null, rig.Used.Count == 0 && !guard.Holding);
        Assert.Equal(stamina > 4 ? 0 : 1, rig.Lines(AutopilotScenario.LogCategory).Count(x => x.Contains("with a healing kit that would take the last of his stamina and no health drink to use", StringComparison.Ordinal)));

        rig.Run(HostileReach.HeardSeconds + 10, () => guard.Step(rig.Session, rig.Now, "travel"));
        Assert.Contains("Handy Healing Kit", rig.Used);
    }

    /// <summary>With a drink of stamina in the pack that goes first, then the kit it was for, and the drink of health stays where it is.</summary>
    [Theory]
    [InlineData(4u)]
    [InlineData(0u)]
    public void Under_attack_a_drink_of_stamina_goes_before_the_kit_that_waits_for_it(uint stamina)
    {
        var rig = new FieldHealRig(20, 60, stamina).Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 20).Holds(FieldHealRig.Drink, "Potion of Healing", false, 25, 3)
            .Holds(FieldHealRig.Tonic, "Stamina Tonic", false, 60, 1, vital: Remedies.Stamina);
        var (_, guard) = Make(rig);
        var next = rig.Now + 3; // the notice of the entry is over
        rig.Run(3, () => { });
        rig.Run(8, () =>
        {
            if (rig.Now >= next)
            {
                next = rig.Now + 1;
                rig.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Drudge Skulker", 4, 0.01, 1, 4, false, 0));
            }

            guard.Step(rig.Session, rig.Now, "travel");
        });

        Assert.Equal(["Stamina Tonic", "Handy Healing Kit"], rig.Used.Take(2));
        Assert.DoesNotContain("Potion of Healing", rig.Used);
        Assert.Single(rig.Lines(AutopilotScenario.LogCategory), x => x.Contains("so a drink of stamina goes before it", StringComparison.Ordinal));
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

    /// <summary>The race over the line counts the heal he will have at the line: a kit heals no more than what is missing, and at full health that is nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void At_full_health_the_race_counts_the_heal_he_will_have_at_his_line(bool holds)
    {
        LosingRaceInput At(uint health)
        {
            var rig = new FieldHealRig(health, 60);
            var (_, guard) = Make(holds ? rig.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 20) : rig);
            rig.Run(3, () => guard.Step(rig.Session, rig.Now, "travel")); // the server says what the kit gives back
            Assert.True(guard.Race(rig.Session, rig.Now, out var input, out _));
            Assert.Empty(rig.Used);
            return input;
        }

        var options = new AutopilotOptions();
        var line = (uint)Math.Ceiling(FightEmergency.Line(0, FightEmergency.SeedCastSeconds, 60, options.EmergencyFloorPercent, options.EmergencyMarginPercent, options.EmergencySafePercent));
        var (whole, there) = (At(60), At(line));
        Assert.Equal((holds, holds), (whole.HealPaid, there.HealPaid));
        Assert.Equal((there.HealPerSecond, there.NextCastSeconds), (whole.HealPerSecond, whole.NextCastSeconds));
        Assert.Equal(holds, whole.HealPerSecond > 1);
    }

    /// <summary>
    /// Hurt by 10 a second he may go home from 181 of 200 down, and /lifestone would take 151 of them. While his kits keep up neither the guard of a walk nor a hunt, which asks the same race, sends him home, and he
    /// heals before he is low. With an empty pack both do, while his health still lasts the way.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void He_goes_home_only_when_nothing_he_holds_keeps_up(bool kits)
    {
        const uint Whole = 200, Hit = 10;
        var rig = new FieldHealRig(Whole, Whole, stamina: 100, healingRanks: 200) { Heals = 70 };
        var (_, guard) = Make(kits ? rig.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 40) : rig);
        guard.LeaveRoad = () => (true, "the road of the test");
        var next = rig.Now;
        uint? walkLeaves = null, huntLeaves = null;
        var (under, least) = (false, Whole);
        rig.Run(60, () =>
        {
            if (walkLeaves is not null)
            {
                return;
            }

            if (rig.Now >= next)
            {
                next = rig.Now + 1;
                rig.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Drudge Skulker", 4, 0.03, Hit, 4, false, 0));
                rig.SetHealth(rig.Health - Hit);
            }

            if (guard.Race(rig.Session, rig.Now, out var race, out var answer))
            {
                under |= answer.Falling && race.Health <= answer.GoesHomeAt;
                huntLeaves ??= answer.Lost ? rig.Health : null;
            }

            guard.Step(rig.Session, rig.Now, "travel");
            walkLeaves = guard.RaceLost ? rig.Health : null;
            least = Math.Min(least, rig.Health);
        });

        Assert.True(under || !kits, "he was never under the line to leave at");
        Assert.Equal((!kits, !kits), (walkLeaves > Hit * RemedyTimes.Lifestone, huntLeaves > Hit * RemedyTimes.Lifestone));
        Assert.True(!kits || (rig.Used.Count > 5 && least > Whole / 2), $"{rig.Used.Count} uses, never under {least}");
    }

    [Fact]
    public void His_stamina_drinks_are_counted_with_what_one_gives_and_a_kit_is_none()
    {
        var rig = new FieldHealRig(55, 60)
            .Holds(FieldHealRig.Drink, "Stamina Potion", false, 25, 8, vital: Remedies.Stamina)
            .Holds(FieldHealRig.SmallDrink, "Stamina Brew", false, 10, 4, vital: Remedies.Stamina)
            .Holds(FieldHealRig.Tonic, "Potion of Healing", false, 25, 5)
            .Holds(FieldHealRig.Kit, "Stamina Kit", true, 10, 30, vital: Remedies.Stamina);
        var (_, guard) = Make(rig);
        rig.Run(10, () => guard.Step(rig.Session, rig.Now, "travel")); // the server says what each gives back

        Assert.Equal(new StaminaDrinks(12, 20, RemedyTimes.Drink(CombatModes.Melee).Whole), Remedies.StaminaDrinksOf(rig.Session.State, [], []));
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
