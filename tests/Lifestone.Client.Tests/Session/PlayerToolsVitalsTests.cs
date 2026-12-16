using System.Globalization;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Mage;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The player tools' <c>vitals</c>: the request is the mod's own ToolsWire text, the reply is read into a typed <see cref="VitalsResult"/>, a value above its maximum is a
/// failure and no result, and the cheat-free guard refuses it for a climber while Dora, whose policy has the guards off, is sent it.
/// </summary>
public sealed class PlayerToolsVitalsTests
{
    private static readonly VitalsData Filled = new(300, 40, 92, 300, 250, 400, 300, 250, 400);

    private static string IdOf(ActionHandle handle) => "a" + handle.Id.ToString(CultureInfo.InvariantCulture);

    private static ActionHarness Ready(string name = "Someone Else", CharacterPolicy? policy = null)
    {
        var h = new ActionHarness();
        h.Present();
        h.State.Self.Name = name;
        h.State.Policy = policy ?? CharacterPolicy.Other;
        h.Tick();
        return h;
    }

    [Fact]
    public void Filling_vitals_sends_the_mods_request_and_confirms_with_the_before_after_and_maximums()
    {
        var h = Ready(TestAccounts.DoraCharacter, Policies.TestClimber());
        var fill = h.Api.Tools.FillVitals(ActionSource.Host);
        h.Tick();
        Assert.Equal("@lifestone vitals #" + IdOf(fill), h.Net.ToolRequests()[^1]);
        Assert.Equal(ActionKind.ToolVitals, fill.Kind);

        h.ServerMessage(ToolsWire.Reply(ToolReply.Success(IdOf(fill), ToolVerbs.Vitals, Filled), Filled.Describe()));
        h.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, fill.Outcome!.Value.Kind);
        Assert.Equal(new VitalsResult(new VitalTriple(300, 40, 92), new VitalTriple(300, 250, 400), new VitalTriple(300, 250, 400)), fill.Result);
        Assert.True(fill.Result!.Full);
        Assert.Equal(1, h.Api.Tools.Verbs.Of(ModVerb.Vitals));
    }

    [Theory]
    [InlineData(301u, 250u, 400u)]
    [InlineData(300u, 251u, 400u)]
    [InlineData(300u, 250u, 401u)]
    public void A_vital_above_its_maximum_is_a_failure_the_caller_sees_and_no_result(uint health, uint stamina, uint mana)
    {
        var h = Ready();
        var fill = h.Api.Tools.FillVitals(ActionSource.Host);
        h.Tick();
        var data = Filled with { Health = health, Stamina = stamina, Mana = mana };
        h.ServerMessage(ToolsWire.Reply(ToolReply.Success(IdOf(fill), ToolVerbs.Vitals, data), data.Describe()));
        h.Tick();
        Assert.Equal(new ActionOutcome(ActionOutcomeKind.ServerError, 0, "failed: the reply's vitals are above their maximums"), fill.Outcome);
        Assert.Null(fill.Result);
    }

    [Theory]
    [InlineData(MageTemplate.ClimberName, "climber", true)]
    [InlineData(MageTemplate.ModelClimberName, "model", true)]
    [InlineData(TestAccounts.DoraCharacter, "test", false)] // the live test character's file has the guards off
    [InlineData("Anyone At All", "climber", true)] // a climber's file refuses whatever the name
    [InlineData(MageTemplate.ModelClimberName, "other", false)] // her name decides nothing: a file that does not say she plays the ladder lets the request through
    [InlineData(TestAccounts.DoraCharacter, "climber", true)]
    public void The_cheat_free_guard_refuses_a_character_whose_file_says_so_whatever_its_name(string name, string file, bool refused)
    {
        var policy = file switch { "climber" => Policies.Climber(), "model" => Policies.ModelClimber(), "test" => Policies.TestClimber(), _ => CharacterPolicy.Other };
        var h = Ready(name, policy);
        var sent = h.Net.ToolRequests().Count;
        var fill = h.Api.Tools.FillVitals(ActionSource.Host);
        h.Tick();
        Assert.Equal(policy.CheatFree, refused);
        if (refused)
        {
            Assert.Equal(ActionOutcomeKind.Refused, fill.Outcome!.Value.Kind);
            Assert.Contains("is never granted or placed", fill.Outcome.Value.Detail, StringComparison.Ordinal);
            Assert.Equal(sent, h.Net.ToolRequests().Count);
            Assert.Equal(0, h.Api.Tools.Verbs.Of(ModVerb.Vitals));
        }
        else
        {
            Assert.Equal(ActionStatus.Sent, fill.Status);
            Assert.Equal(sent + 1, h.Net.ToolRequests().Count);
        }
    }
}
