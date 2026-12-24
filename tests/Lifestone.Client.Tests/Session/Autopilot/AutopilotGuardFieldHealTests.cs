using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Recording;
using Lifestone.Client.Session.State;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Vitals;
using Lifestone.Data.Magic;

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

    [Fact]
    public void Over_the_line_it_uses_nothing()
    {
        var rig = new FieldHealRig(55, 60);
        var (_, guard) = Make(rig.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 20));
        rig.Run(10, () => Assert.False(guard.Step(rig.Session, rig.Now, "travel")));
        Assert.Empty(rig.Used);
    }
}
