using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// <c>UseOnTarget</c>, the UI's tool on any target (GameAction 0x0035, ACE @95ef426d <c>WorldObjects/Player_Use.cs:29-170</c>): the handle says how the server ended the use, never what it did.
/// </summary>
public sealed class UseOnTargetTrackerTests
{
    private const uint Player = WorldActionRig.Player;
    private const uint Key = 0x80000C11;
    private const uint Chest = 0x80000C12;

    private static WorldActionRig Rig()
    {
        var r = new WorldActionRig();
        r.Describe([new ContentDesc(Key, 0)], []);
        r.Item(Key, Player);
        return r;
    }

    [Fact]
    public void The_use_sends_0x0035_with_the_tool_first_and_a_remote_target_second_on_the_heal_lane()
    {
        var r = Rig();
        var handle = r.Api.UseOnTarget(Key, Chest, ActionSource.Ui);
        r.Tick();

        var sent = Assert.Single(r.H.Net.Of(FakeSendKind.UseWithTarget));
        Assert.Equal(Key, sent.Guid);
        Assert.Equal(Chest.ToString("X8", CultureInfo.InvariantCulture), sent.Target);
        Assert.Equal(ActionKind.UseOnTarget, handle.Kind);
        Assert.Equal(ActionSource.Ui, handle.Source);
        Assert.Equal(ActionStatus.Sent, handle.Status);
    }

    [Fact]
    public void A_UseDone_0_confirms_with_the_last_line_heard()
    {
        var r = Rig();
        var handle = r.Api.UseOnTarget(Key, Chest);
        r.Tick();
        r.H.ServerMessage("You unlock the Chest.", 0x18);
        r.UseDone();
        r.Tick();

        Assert.Equal(ActionOutcomeKind.Confirmed, handle.Outcome!.Value.Kind);
        Assert.Contains("You unlock the Chest.", handle.Outcome!.Value.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_UseDone_with_a_code_or_an_error_before_it_is_a_server_error()
    {
        var r = Rig();
        var handle = r.Api.UseOnTarget(Key, Chest);
        r.Tick();
        r.UseDone(0x001D);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.ServerError, handle.Outcome!.Value.Kind);
        Assert.Equal(0x001Du, handle.Outcome!.Value.Code);

        var second = r.Api.UseOnTarget(Key, Chest);
        r.Tick();
        r.WeenieError(0x043B);
        r.UseDone();
        r.Tick();
        Assert.Equal(ActionOutcomeKind.ServerError, second.Outcome!.Value.Kind);
        Assert.Equal(0x043Bu, second.Outcome!.Value.Code);
    }

    [Fact]
    public void Refused_at_once_for_no_guid_and_for_a_tool_not_held()
    {
        var r = Rig();
        Assert.Equal(ActionOutcomeKind.Refused, r.Api.UseOnTarget(0, Chest).Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.Refused, r.Api.UseOnTarget(Key, 0).Outcome!.Value.Kind);

        var notHeld = r.Api.UseOnTarget(0x80000CFF, Chest);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, notHeld.Outcome!.Value.Kind);
        Assert.Equal(ActionReason.NotHeld, notHeld.Outcome!.Value.Reason);
        Assert.Empty(r.H.Net.Of(FakeSendKind.UseWithTarget));
    }
}
