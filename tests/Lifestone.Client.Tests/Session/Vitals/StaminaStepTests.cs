using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The stamina step (<see cref="VitalsPolicy.StaminaStep(in StaminaAsk)"/>, <see cref="RestPolicy.Ends"/>, <see cref="RestPolicy.CapSeconds"/>): the owner's answer for each asker, one row to a case (the fight's mana
/// order in FightScenario, the keeper's RestStamina arm in VitalsKeeper, the pull rest's bound).
/// </summary>
public sealed class StaminaStepTests
{
    private static StaminaChoice Ask(ManaStep step, RestAsker asker, bool drain = false, bool policy = false, bool lie = false, bool aside = false, double? keeperCap = null, int payable = 3)
    {
        var decision = new ManaDecision(step, 2, 40, 90, "why", 0, 0);
        var options = keeperCap is { } cap ? new VitalsOptions { RestCapSeconds = cap } : null;
        return VitalsPolicy.StaminaStep(new StaminaAsk(decision, asker, 20, 100, payable, drain, policy, lie, aside, options));
    }

    [Fact]
    public void Each_asker_gets_the_owners_answer()
    {
        var rows = new (string Name, StaminaChoice Got, StaminaMove Move, int Index, RestPosture Posture, uint Target, double Cap)[]
        {
            ("fight revitalize, no policy: the drain first", Ask(ManaStep.Revitalize, RestAsker.Fight, drain: true), StaminaMove.DrainStamina, 2, RestPosture.Stand, 90, 0),
            ("fight revitalize, policy: no drain re-pick", Ask(ManaStep.Revitalize, RestAsker.Fight, drain: true, policy: true), StaminaMove.Revitalize, 2, RestPosture.Stand, 90, 0),
            ("fight revitalize, no drain", Ask(ManaStep.Revitalize, RestAsker.Fight), StaminaMove.Revitalize, 2, RestPosture.Stand, 90, 0),
            ("fight rest, the mana pays a level: Revitalize first", Ask(ManaStep.RestStamina, RestAsker.Fight), StaminaMove.Revitalize, 2, RestPosture.Stand, 90, 0),
            ("fight rest, nothing payable, no policy: rests standing under 300 s", Ask(ManaStep.RestStamina, RestAsker.Fight, payable: 0), StaminaMove.Rest, -1, RestPosture.Stand, 90, 300),
            ("fight rest under 36: lies down", Ask(ManaStep.RestStamina, RestAsker.Fight, policy: true, lie: true, payable: 0), StaminaMove.Rest, -1, RestPosture.Lie, 90, 300),
            ("fight rest from 36: goes on", Ask(ManaStep.RestStamina, RestAsker.Fight, policy: true, payable: 0), StaminaMove.GoOn, -1, RestPosture.Stand, 0, 0),
            ("fight rest, nothing payable, the aside holds: waits in magic", Ask(ManaStep.RestStamina, RestAsker.Fight, payable: 0, aside: true), StaminaMove.WaitInMagic, -1, RestPosture.Stand, 90, 0),
            ("fight wait waits in magic", Ask(ManaStep.Wait, RestAsker.Fight), StaminaMove.WaitInMagic, -1, RestPosture.Stand, 0, 0),
            ("fight ready goes on", Ask(ManaStep.Ready, RestAsker.Fight), StaminaMove.GoOn, -1, RestPosture.Stand, 0, 0),
            ("keeper rest, policy off rests standing", Ask(ManaStep.RestStamina, RestAsker.Keeper, payable: 0), StaminaMove.Rest, -1, RestPosture.Stand, 90, 600),
            ("keeper rest under 36 lies", Ask(ManaStep.RestStamina, RestAsker.Keeper, policy: true, lie: true, keeperCap: 30, payable: 0), StaminaMove.Rest, -1, RestPosture.Lie, 90, 30),
            ("keeper rest from 36: goes on", Ask(ManaStep.RestStamina, RestAsker.Keeper, policy: true, payable: 0), StaminaMove.GoOn, -1, RestPosture.Stand, 0, 0),
            ("keeper never revitalizes", Ask(ManaStep.Revitalize, RestAsker.Keeper), StaminaMove.GoOn, -1, RestPosture.Stand, 0, 0),
            ("keeper wait is its own mana rest", Ask(ManaStep.Wait, RestAsker.Keeper), StaminaMove.GoOn, -1, RestPosture.Stand, 0, 0),
        };
        foreach (var row in rows)
        {
            Assert.True((row.Move, row.Index, row.Posture, row.Target, row.Cap) == (row.Got.Move, row.Got.Index, row.Got.Posture, row.Got.Target, row.Got.CapSeconds), $"{row.Name}: got {row.Got}");
        }
    }

    [Fact]
    public void A_rest_ends_as_each_asker_ended_it()
    {
        var rows = new (string Name, RestEnd Got, RestEnd Want)[]
        {
            ("fight goes on", RestPolicy.Ends(RestAsker.Fight, 10, 50, 90, 100, 100, false, 300), RestEnd.Goes),
            ("fight health fall", RestPolicy.Ends(RestAsker.Fight, 10, 50, 90, 100, 99, false, 300), RestEnd.Hit),
            ("fight health fall beats the target", RestPolicy.Ends(RestAsker.Fight, 10, 95, 90, 100, 99, false, 300), RestEnd.Hit),
            ("fight health unread", RestPolicy.Ends(RestAsker.Fight, 10, 50, 90, 100, null, false, 300), RestEnd.Goes),
            ("fight target", RestPolicy.Ends(RestAsker.Fight, 10, 90, 90, 100, 100, false, 300), RestEnd.Reached),
            ("fight cap at 300 s", RestPolicy.Ends(RestAsker.Fight, 300, 50, 90, 100, 100, false, 300), RestEnd.Cap),
            ("fight under the cap", RestPolicy.Ends(RestAsker.Fight, 299.9, 50, 90, 100, 100, false, 300), RestEnd.Goes),
            ("keeper stands after a hit and goes on", RestPolicy.Ends(RestAsker.Keeper, 10, 50, 90, 100, 60, true, 600), RestEnd.Goes),
            ("keeper cap is passed, not reached", RestPolicy.Ends(RestAsker.Keeper, 600, 50, 90, 100, 100, false, 600), RestEnd.Goes),
            ("keeper cap over", RestPolicy.Ends(RestAsker.Keeper, 600.1, 50, 90, 100, 100, false, 600), RestEnd.Cap),
            ("pull target", RestPolicy.Ends(RestAsker.Pull, 10, 90, 90, 100, 60, false, 600), RestEnd.Reached),
            ("pull cap", RestPolicy.Ends(RestAsker.Pull, 600, 50, 90, 100, 100, false, 600), RestEnd.Cap),
        };
        foreach (var row in rows)
        {
            Assert.True(row.Want == row.Got, $"{row.Name}: got {row.Got}");
        }
    }

    [Fact]
    public void The_caps_are_the_fights_300_the_keepers_option_and_the_pull_rests_600()
    {
        Assert.Equal(300, RestPolicy.CapSeconds(RestAsker.Fight, new VitalsOptions { RestCapSeconds = 30 }));
        Assert.Equal(30, RestPolicy.CapSeconds(RestAsker.Keeper, new VitalsOptions { RestCapSeconds = 30 }));
        Assert.Equal(600, RestPolicy.CapSeconds(RestAsker.Keeper, null));
        Assert.Equal(600, RestPolicy.CapSeconds(RestAsker.Pull, null));
        Assert.Equal(600, PullRestRule.CapSeconds);
    }
}
