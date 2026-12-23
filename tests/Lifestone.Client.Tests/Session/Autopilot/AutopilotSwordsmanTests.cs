using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The level up job for a swordsman (<see cref="CharacterRole.Fighter"/>) over the scripted ACE of <see cref="AutopilotRig"/>, his hands answered by <see cref="HandsServer"/>'s rules.</summary>
public sealed class AutopilotSwordsmanTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(Den)]
    [InlineData(Temple)]
    public void The_start_audit_ends_with_weapon_and_shield_in_his_hands_and_the_melee_mode(string key)
    {
        var (w, hands) = Swordsman(key, atHome: false);
        hands.Give(HandItem.TrainingDirk);
        hands.Give(HandItem.RoundShield);
        hands.Give(SwordsmanSheet.FociOfArtifice);
        hands.Wear(HandItem.TrainingWand); // a cast left the wand in his hand, in magic mode
        w.Trip.Vendor.R.CombatModeIs(CombatModes.Magic);
        var autopilot = w.Autopilot(new AutopilotOptions());
        var notices = new List<string>();
        autopilot.ChatNotice += notices.Add;

        w.Run(autopilot, a => a.Audits >= 1, perFrame: _ => hands.Pump());

        Assert.Equal("Training Dirk + Round Shield", hands.Hands);
        Assert.Equal(["mode:1", "pack:Training Wand", "wield:Training Dirk", "wield:Round Shield", "mode:2"], hands.Ops.Where(o => !o.StartsWith("read:", StringComparison.Ordinal)));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot audit waits: hands: the hands hold 'Training Wand'", StringComparison.Ordinal));
        Assert.StartsWith("autopilot audit hands: the hands hold 'Training Dirk' and 'Round Shield': ", AuditLine(w, "hands"), StringComparison.Ordinal);
        Assert.Equal("autopilot audit stance: peace; fix=the melee mode asked: Confirmed (combat mode 1 -> 2); after: melee", AuditLine(w, "stance"));
        Assert.Contains(" hands=set stance=melee-set ", autopilot.LastAudit, StringComparison.Ordinal);
        Assert.Contains(notices, n => n.Contains("'Training Dirk' and 'Round Shield' in the hands", StringComparison.Ordinal) && n.Contains("melee stance set", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot audit caster: the hands", StringComparison.Ordinal));
    }

    [Fact]
    public void Hands_the_audit_cannot_fill_are_a_named_gap_and_the_audit_goes_on()
    {
        var (w, hands) = Swordsman(Den, atHome: false);
        hands.Give(HandItem.RoundShield);
        hands.Give(HandItem.TrainingWand);
        hands.Give(SwordsmanSheet.FociOfArtifice);
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, a => a.Audits >= 1 || a.StopName is not null, perFrame: _ => hands.Pump());

        Assert.Null(autopilot.StopName);
        Assert.Equal(string.Empty, hands.Hands); // the wand stays in the pack
        Assert.Contains("weapon: no one-handed weapon of skill 44 is held", AuditLine(w, "hands"), StringComparison.Ordinal);
        Assert.Contains(" hands=gap stance=left ", autopilot.LastAudit, StringComparison.Ordinal);
    }

    private static string AuditLine(ApWorld w, string check) => Assert.Single(w.Lines, l => l.StartsWith($"autopilot audit {check}: ", StringComparison.Ordinal));

    /// <summary>The ground's scripted world with the swordsman in it (<see cref="SwordsmanSheet"/>, his own settings file, an empty pack), his bind and portal tie proven, and ACE's side of his hands.</summary>
    private (ApWorld World, HandsServer Hands) Swordsman(string key, bool atHome)
    {
        var w = new ApWorld(key, output, atHome: atHome)
        {
            Prime = c =>
            {
                c.Facts.LifestoneTied = true;
                c.Facts.SetPortalTie(key, PortalTie.Tied);
            },
        };
        w.Trip.Vendor.State.Policy = Policies.Swordsman();
        w.Trip.Vendor.H.Describe(SwordsmanSheet.Description(level: 5));
        return (w, new HandsServer(w.Trip.Vendor.R));
    }
}
