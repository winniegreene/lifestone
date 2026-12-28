using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>What the panel says while the swordsman looks after his health and his stamina, and that the war mage's words are hers as before.</summary>
public sealed class AutopilotPlainStayingAliveTests
{
    private static PlainNow Move(string kind, CharacterRole? role, int? healthPercent = null) =>
        AutopilotPlain.Describe(new PlainFacts(AutopilotState.Travel, AutopilotState.Fight, kind, null, null, Retreating: true, false, false, null, null, "Drudge Hideout", null, InGround: true, HealthPercent: healthPercent, Role: role));

    [Fact]
    public void Each_of_his_moves_has_its_sentence_and_hers_are_as_they_were()
    {
        var (him, her) = (CharacterRole.Fighter, CharacterRole.WarMage);
        var kit = new RemedyUse("Handy Healing Kit", Remedies.Health, 12, 33);
        var drink = new RemedyUse("Stamina Elixir", Remedies.Stamina, 3, 60);
        (PlainNow Said, PlainNow Wanted)[] moves =
        [
            (HisWords.Of(AutopilotPlain.UsesRemedy(in kit)), new("Using a Handy Healing Kit.", "His health was down to 12 of 33.", null)),
            (HisWords.Of(AutopilotPlain.UsesRemedy(in drink)), new("Using a Stamina Elixir.", "His stamina was down to 3 of 60.", null)),
            (HisWords.Of(AutopilotPlain.RestsBeforeAFight(24, 45, 75)), new("Resting before the next fight.", "His stamina is at 24% and his health at 45%: he goes on once both are at 75%.", null)),
            (Move(StationKinds.RecallHome, him), new("Heading home by the lifestone command.", "Too dangerous to stay.", "Left Drudge Hideout: too dangerous to stay.")),
            (Move(StationKinds.RecallHome, her), new("Heading home.", "Too dangerous to stay.", "Left Drudge Hideout: too dangerous to stay.")),
            (Move(StationKinds.RungChange, him), new("Heading home.", "Too dangerous to stay.", "Left Drudge Hideout: too dangerous to stay.")), // on foot or by portal
            (HisWords.Of(Move(StationKinds.HarmHeal, him, 38)), new("Healing up.", "His health fell to 38%.", "Stopped to heal.")),
            (Move(StationKinds.HarmHeal, her, 38), new("Healing up.", "Her health fell to 38%.", "Stopped to heal.")),
            (Move(StationKinds.HarmHeal, null, 38), new("Healing up.", "Her health fell to 38%.", "Stopped to heal.")),
        ];
        (string Said, string Wanted)[] lines =
        [
            (HisWords.Of(AutopilotPlain.RestsFor("health", lying: true)), "Low on health with nothing to restore it: lying down to rest, only until he has enough to go on."),
            (AutopilotPlain.RestsFor("mana", lying: false), "Low on mana with nothing to restore it: resting on her feet, only until she has enough to go on."),
            (HisWords.Of(AutopilotPlain.FightsOnForNow(RemedyTimes.Lifestone)), "Too dangerous to stay, but the lifestone command would hold him still for 15 seconds, longer than his health lasts: fighting on."),
            (HisWords.Of(AutopilotPlain.FightsBeforeHome("Armored Tusker", RemedyTimes.Lifestone)), "Attacked by an Armored Tusker on the way home. The lifestone command would hold him still for 15 seconds with his shield down: fighting back first."),
            (HisWords.Of(AutopilotPlain.GoesHomeAnyway(fought: false)), "Nothing in reach to fight: taking the lifestone command, though his health may not last it."),
            (HisWords.Of(AutopilotPlain.GoesHomeAnyway(fought: true)), "Fighting back did not help: taking the lifestone command, though his health may not last it."),
            (HisWords.Of(AutopilotPlain.WalksOutUnderAttack("the Redoubt")), "Under attack, and his health would not last the lifestone command: walking out of the Redoubt instead."),
            (HisWords.Of(AutopilotPlain.LeavesThemAlone("Armored Tusker", 1)), "An Armored Tusker is more than his health and stamina hold right now: leaving it alone."),
            (HisWords.Of(AutopilotPlain.LeavesThemAlone("Tusker Guard", 1, forNow: false)), "A Tusker Guard is one he could not beat with full health and stamina either: leaving it alone."),
            (HisWords.Of(AutopilotPlain.MoreThanSheCameFor("Tusker Guard", 3, 2)), "A group of 3 with a Tusker Guard in it is more than the 2 at once he came here for: leaving it alone."),
            (HisWords.Of(AutopilotPlain.LeavesThemAlone("Tusker Guard", 3)), "A group of 3 with a Tusker Guard in it is more than his health and stamina hold right now: leaving it alone."),
        ];

        Assert.All(moves, m => Assert.Equal(m.Wanted, m.Said));
        Assert.All(lines, l => Assert.Equal(l.Wanted, l.Said));
        Assert.All(moves.SelectMany(m => new[] { m.Said.Doing, m.Said.Why, m.Said.Story ?? string.Empty }).Concat(lines.Select(l => l.Said)), text => Assert.Null(AutopilotPlain.Jargon(text)));
    }

    /// <summary>The panel reads the kit in his hands from the moment it is sent until the server's answer, whoever used it, and his rest from the fight that waits in it.</summary>
    [Fact]
    public void The_panel_tells_the_kit_while_it_is_used_and_the_rest_while_he_rests()
    {
        var rig = new FieldHealRig(12, 60) { Heals = 40 }.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 20).Enter();
        rig.SetStamina(20);
        var state = rig.Session.State;
        var heal = new FieldHeal(rig.R.H.Log, "test");
        Assert.Null(AutopilotPlain.StaysAlive(state, resting: false));
        Assert.Equal("His stamina is at 20% and his health at 20%: he goes on once both are at 75%.", HisWords.Of(AutopilotPlain.StaysAlive(state, resting: true)!.Value).Why); // 100 stamina and 60 health are his maxima

        var said = new List<string?>();
        rig.Run(6, () =>
        {
            if (rig.Used.Count == 0 || heal.Pending)
            {
                heal.Step(rig.Session, rig.Now, default, "test");
            }

            Assert.Equal(heal.Pending, AutopilotPlain.StaysAlive(state, resting: false) is not null);
            said.Add(AutopilotPlain.StaysAlive(state, resting: false) is { } now ? HisWords.Of(now).Why : null);
        });

        Assert.Equal(["His health was down to 12 of 60."], said.Where(s => s is not null).Distinct());
        Assert.Null(said[^1]);
        state.Policy = CharacterPolicy.Other;
        Assert.Null(AutopilotPlain.StaysAlive(state, resting: true)); // her rests before a pull are told as part of the hunt
    }
}
