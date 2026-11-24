using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The bound controller's jump bar on the session's bus (<see cref="JumpBarChanged"/>, <c>MoveIntents.PowerBar.cs</c>; docs/retail-ui.md section 23.8.1): only the bound controller is heard, and a bind, a lease or its release
/// moves the subscription and tells the bus the charging state across it.
/// </summary>
public sealed class MoveIntentsJumpBarTests
{
    private sealed class Jumper : IPlayerMovementIntents, IPowerBarSource
    {
        public event Action<bool>? JumpBarChanged;

        public bool JumpCharging { get; private set; }

        public float JumpBarLevel { get; set; }

        public uint InterpretedStyle { get; set; } = 0x8000003C;

        public CellFrame Position => new(0x860201AD, new AcFrame(Vector3.Zero, Quaternion.Identity));

        public bool OnGround => true;

        public void HandleCommand(uint command, bool start, float speed = 1f)
        {
        }

        public void SetHoldRun(bool on)
        {
        }

        public void SetHoldSidestep(bool on)
        {
        }

        public void ToggleAutoRun()
        {
        }

        public void CommenceJump(double now)
        {
            JumpCharging = true;
            JumpBarChanged?.Invoke(true);
        }

        public void DoJump(double now)
        {
            JumpCharging = false;
            JumpBarChanged?.Invoke(false);
        }

        public void StopJumpBuild()
        {
        }

        public void RestartJumpBuild()
        {
        }
    }

    [Fact]
    public void The_bound_controllers_charge_and_release_reach_the_bus_and_an_unbound_one_is_not_heard()
    {
        var h = new ActionHarness();
        var seen = new List<bool>();
        using var _ = h.R.Bus.Subscribe<JumpBarChanged>((in JumpBarChanged e) => seen.Add(e.Charging));
        var jumper = new Jumper { JumpBarLevel = 0.3f, InterpretedStyle = 0x80000046 };
        h.Api.Move.Bind(jumper, runByDefault: false);
        Assert.Empty(seen);
        Assert.Equal(0.3f, h.Api.Move.JumpBarLevel);
        Assert.Equal(0x80000046u, h.Api.Move.InterpretedStyle);

        jumper.CommenceJump(0);
        Assert.True(h.Api.Move.JumpBarCharging);
        jumper.DoJump(0);
        Assert.Equal([true, false], seen);

        h.Api.Move.Unbind();
        jumper.CommenceJump(0);
        Assert.Equal([true, false], seen);
        Assert.Equal(0f, h.Api.Move.JumpBarLevel);
        Assert.Equal(0u, h.Api.Move.InterpretedStyle);
    }

    [Fact]
    public void A_lease_and_its_release_carry_the_charging_state_across()
    {
        var h = new ActionHarness();
        var seen = new List<bool>();
        using var _ = h.R.Bus.Subscribe<JumpBarChanged>((in JumpBarChanged e) => seen.Add(e.Charging));
        var host = new Jumper();
        var scenario = new Jumper();
        h.Api.Move.Bind(host, runByDefault: false);
        host.CommenceJump(0);
        Assert.Equal([true], seen);

        var lease = h.Api.Move.BindOver(scenario, runByDefault: false);
        Assert.Equal([true, false], seen); // the host's bar is no longer the player's

        scenario.CommenceJump(0);
        Assert.True(h.Api.Move.Release(lease));
        Assert.Equal([true, false, true, false, true], seen); // the scenario's ends, the host's (still charging) begins again
    }
}
