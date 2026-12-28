using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Vitals;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The rest before a pull of a role with lines of its own (<see cref="CharacterPolicy.PullRest"/>): stamina under one line or health under another begins it, both back at the third end it, and it
/// waits for no mana. The war mage's rests are <see cref="FightPullRestTests"/>'.
/// </summary>
public sealed class SwordsmanPullRestTests
{
    private const string Fighter = "[Settings]\nplays_as = fighter\n";

    private const string Climber = "[Settings]\nplays_as = climber\n";

    /// <summary>The default ground's profile gives no rest of its own, so what begins one here is the role. Every kill's worth of mana is gone, and nothing regenerates unless a test says so.</summary>
    private static FightManaTests.Rig Rig(string file, uint stamina, uint health)
    {
        var read = AutopilotSettingsFile.Parse(file);
        Assert.Empty(read.Problems);
        var r = new FightManaTests.Rig(mana: 0, stamina: stamina, fight: new FightOptions { Kills = 1, Seconds = 3600 });
        r.R.H.State.Policy = CharacterPolicy.Of(read.Settings);
        r.Caster.SetHealth(health);
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        if (r.R.H.State.Policy.Role.Attack == RoleAttack.Swing)
        {
            EmptyHands(r);
        }

        return r;
    }

    /// <summary>The least points that are the percent of the scripted sheet's maximum.</summary>
    private static uint At(uint vital, int percent)
    {
        Assert.True(new FightManaTests.Rig(mana: 0, stamina: 0).R.H.State.Self.Qualities.TryGetVitalLevels(vital, out _, out var max));
        return (uint)Math.Ceiling(max * percent / 100.0);
    }

    private static int Lines(FightManaTests.Rig r, string text) => r.Log.Lines.Count(l => l.Contains(text, StringComparison.Ordinal));

    /// <summary>At its line a vital begins no rest, one point under it does; the settings file moves the line, and no line of the file gives the war mage such a rest.</summary>
    [Theory]
    [InlineData(Fighter, 30, 50, 1)]
    [InlineData(Fighter + "pull_rest_stamina_percent = own\npull_rest_health_percent = own\n", 30, 50, 1)]
    [InlineData(Fighter + "pull_rest_stamina_percent = 60\npull_rest_health_percent = 80\n", 60, 80, 1)]
    [InlineData(Climber + "pull_rest_stamina_percent = 60\npull_rest_health_percent = 80\n", 60, 80, 0)]
    public void A_rest_begins_with_the_stamina_or_the_health_under_its_line(string file, int staminaPercent, int healthPercent, int rests)
    {
        foreach (var (staminaShort, healthShort) in new[] { (0u, 0u), (1u, 0u), (0u, 1u) })
        {
            var r = Rig(file, At(MageTemplate.MaxStamina, staminaPercent) - staminaShort, At(MageTemplate.MaxHealth, healthPercent) - healthShort);
            var scenario = r.Scenario();
            r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);

            Assert.Equal(staminaShort + healthShort > 0 ? rests : 0, scenario.PullRests);
        }
    }

    /// <summary>The third line is never under the other two: such a rest would end where it begins, again and again.</summary>
    [Theory]
    [InlineData("", 30, 50, 75)]
    [InlineData("pull_rest_until_percent = 90\n", 30, 50, 90)]
    [InlineData("pull_rest_until_percent = 40\n", 30, 50, 50)]
    [InlineData("pull_rest_stamina_percent = 95\n", 95, 50, 95)]
    public void A_rest_stops_at_the_third_line_or_at_the_higher_of_the_two(string file, int stamina, int health, int until)
    {
        var read = AutopilotSettingsFile.Parse(Fighter + file);
        Assert.Empty(read.Problems);
        Assert.Equal(new RoleRest(stamina, health, until), CharacterPolicy.Of(read.Settings).PullRest);
    }

    [Fact]
    public void The_rest_waits_in_peace_until_both_are_back_at_the_third_line_and_ends_in_his_weapons_stance()
    {
        var r = Rig(Fighter, At(MageTemplate.MaxStamina, 30) - 1, At(MageTemplate.MaxHealth, 50));
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting);
        Assert.Equal((int)CombatMode.NonCombat, r.Caster.ModesSent[^1]);

        r.Caster.StaminaRegenPerSecond = 1000; // the stamina is full at once: the health still holds the rest
        r.Run(scenario, 5, 0.1);
        Assert.True(scenario.PullRestWaiting);
        r.Caster.SetHealth(At(MageTemplate.MaxHealth, 75) - 1);
        r.Run(scenario, 5, 0.1);
        Assert.True(scenario.PullRestWaiting);

        r.Caster.SetHealth(At(MageTemplate.MaxHealth, 75));
        r.Run(scenario, 5, 0.1, () => r.Caster.ModesSent[^1] != (int)CombatMode.NonCombat);
        Assert.Equal((int)CombatMode.Melee, r.Caster.ModesSent[^1]);
        r.Run(scenario, 5, 0.1, () => Lines(r, "ended: the vitals are back") > 0);
        Assert.Equal(1, Lines(r, "ended: the vitals are back"));
        Assert.Equal((1, 0, 0), (scenario.PullRests, scenario.PullRestsCut, scenario.PullRestsRefused));
        Assert.Empty(r.Caster.Answered); // no press and no heal of the mage's: he casts nothing
    }

    /// <summary>The lines of a rest name his posture: the first two the one he goes to, the last the one he was in, with ACE's rate for it (<c>Creature_Vitals.cs</c> <c>GetStanceMod</c>: lying down three times standing).</summary>
    [Theory]
    [InlineData(true, "lying down in peace", "ACE 1.8 ")]
    [InlineData(false, "standing in peace", "ACE 0.6 ")] // no body to take the lie-down key: he stays on his feet
    public void The_lines_of_a_rest_name_his_posture(bool body, string was, string rate)
    {
        var r = Rig(Fighter, At(MageTemplate.MaxStamina, 30) - 1, At(MageTemplate.MaxHealth, 50));
        if (body)
        {
            HasABody(r);
        }

        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        r.Run(scenario, 5, 0.1);
        r.Caster.StaminaRegenPerSecond = 1000;
        r.Caster.SetHealth(At(MageTemplate.MaxHealth, 75));
        r.Run(scenario, 10, 0.1, () => Lines(r, "ended: the vitals are back") > 0);

        string Line(string start) => Assert.Single(r.Log.Lines, l => l.Contains(start, StringComparison.Ordinal));
        Assert.Contains("lying down in peace, at ", Line("rest: begins before the next pull: "), StringComparison.Ordinal);
        Assert.Contains("ACE lying down in peace: 1.8 stamina and 0.18 health a second", Line("rest: waiting lying down where nothing is in sight in peace: "), StringComparison.Ordinal);
        Assert.Contains(rate + "before Rejuvenation", Line("rest: stretch: " + was), StringComparison.Ordinal);
        Assert.Equal(0, r.R.Api.Move.AutomationHeld); // no key of the rest reads as a walk that keeps him from his next swing
    }

    internal static void HasABody(FightManaTests.Rig r) => HasABody(r.R);

    /// <summary>The server answers the posture keys of a body of his.</summary>
    internal static void HasABody(WorldActionRig rig)
    {
        ushort movement = 100;
        var h = rig.H.R;
        rig.Api.Move.Bind(
            new C2VitalsRig.PostureSpy
            {
                Echo = command => h.Reducer.OnUpdateMotion(
                    h.Context,
                    new UpdateMotionMsg(WorldActionRig.Player, 1, ++movement, 1, false, new ServerMotionState { MovementType = MovementType.Interpreted, Stance = 0x003D, Forward = command == VitalsKeeper.LieCommand ? (ushort)(command & 0xFFFF) : null })),
            },
            false);
    }

    /// <summary>What comes in sight while he lies ends the rest: he gets up once and goes to meet it, though it is looked for less often than he takes steps to get up.</summary>
    [Fact]
    public void A_creature_in_sight_gets_him_up_once()
    {
        var r = Rig(Fighter, At(MageTemplate.MaxStamina, 30) - 1, At(MageTemplate.MaxHealth, 50));
        HasABody(r);
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        r.Run(scenario, 3, 0.1);
        r.AddTusker(y: 40); // 20 m off
        r.Run(scenario, 5, 0.1);

        Assert.Equal((1, 1, 1), (scenario.PullRestsCut, Lines(r, "rest: lying down (0x"), Lines(r, "rest: standing up (")));
        Assert.Equal((int)CombatMode.Melee, r.Caster.ModesSent[^1]);
    }

    /// <summary>A creature that the group rule has him leave alone cuts no rest, whether it stood there before or comes in sight while he lies. He is on his feet as long as he rests beside it, and the rest is over once he holds it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_he_leaves_alone_cuts_no_rest_and_has_him_on_his_feet(bool before)
    {
        var r = Rig(Fighter, At(MageTemplate.MaxStamina, 30) - 1, At(MageTemplate.MaxHealth, 50));
        HasABody(r);
        r.TuskerFlags = WorldObjectTable.AttackableFlag;
        var scenario = r.Scenario();
        var call = PullCall.TooMany;
        scenario.GroupRule = (_, _, pull) => new PullAnswer(call, 0, pull.Count, "as the test says", null);
        if (before)
        {
            r.AddTusker(y: 40); // 20 m off
        }

        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        r.Run(scenario, 3, 0.1);
        if (!before)
        {
            Assert.Equal((1, 0), (Lines(r, "rest: lying down (0x"), Lines(r, "rest: standing up (")));
            r.AddTusker(y: 40);
        }

        r.Run(scenario, 10, 0.1);
        Assert.True(scenario.PullRestWaiting);
        Assert.Equal((1, 0, 0), (scenario.PullRests, scenario.PullRestsCut, scenario.PullRestsRefused));
        Assert.Equal(before ? (0, 0) : (1, 1), (Lines(r, "rest: lying down (0x"), Lines(r, "rest: standing up (")));

        call = PullCall.Pull;
        r.Run(scenario, 5, 0.1, () => scenario.PullRestsCut > 0);
        Assert.Equal(1, scenario.PullRestsCut);
        r.Run(scenario, 5, 0.1);
        Assert.Equal((int)CombatMode.Melee, r.Caster.ModesSent[^1]);
    }

    [Fact]
    public void An_attack_ends_the_rest_and_he_stands_in_his_weapons_stance_at_once()
    {
        var r = Rig(Fighter, At(MageTemplate.MaxStamina, 30) - 1, At(MageTemplate.MaxHealth, 50));
        r.AddTusker(y: 48); // 28 m off: past the reach within which a creature in sight begins no rest
        var scenario = r.Scenario();
        r.Run(scenario, 5, 0.1, () => scenario.PullRestWaiting);
        Assert.True(scenario.PullRestWaiting);

        r.R.Server((p, s) => AceM3Writers.EvasionDefenderNotification(p, s, "Tusker Slave"));
        r.Run(scenario, 2, 0.1, () => Lines(r, "ended: an attack came") > 0);
        Assert.Equal((1, 1), (Lines(r, "ended: an attack came"), scenario.PullRestsCut));
        Assert.Equal((int)CombatMode.Melee, r.Caster.ModesSent[^1]);
    }

    /// <summary>The rig's kit is a mage's: with the wand in his hands ACE refuses the melee stance, and his fight begins in it.</summary>
    private static void EmptyHands(FightManaTests.Rig r)
    {
        var wand = r.R.H.State.Objects.All.Single(o => o.Name == "Test Wand").Guid;
        r.R.Server((player, sequence) => AceM3Writers.PutObjInContainer(player, sequence, wand, player, 0, 0));
    }
}
