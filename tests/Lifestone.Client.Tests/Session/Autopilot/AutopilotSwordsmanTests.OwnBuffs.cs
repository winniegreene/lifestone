using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Tests.Shared.Net;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>His own buff pass in the level up job (docs/hazzard.md, "His own buffs"): where it stands, what ends a fight for it, and what the panel says. The pass itself is <see cref="SwordsmanOwnBuffsTests"/>'.</summary>
public sealed partial class AutopilotSwordsmanTests
{
    [Fact]
    public void At_home_his_own_pass_follows_the_bots_round_and_then_he_goes_out()
    {
        var (w, hands) = Swordsman(Outskirts, atHome: true);
        DirkAndShieldInHand(hands);
        w.Factory.Script = spec => spec.Kind != StationKinds.BuffBot ? null : new ScriptedRun(
            spec.Name,
            _ =>
            {
                LandHisRound(w);
                return ScenarioStatus.Succeeded;
            },
            () => "word=sword");
        var autopilot = w.Autopilot(new AutopilotOptions { CharacterPolicy = Policies.Swordsman(), Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30, LadderQuests = false });
        var said = new List<PlainNow>();

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ =>
        {
            hands.Pump();
            said.Add(autopilot.Plain);
        });

        Assert.Null(autopilot.StopName);
        string[] kinds = [.. w.Factory.Made.Select(m => m.Kind).Where(k => k is StationKinds.BuffBot or StationKinds.Buff or StationKinds.DenFight)];
        Assert.Equal([StationKinds.BuffBot, StationKinds.Buff, StationKinds.DenFight], kinds.Distinct());
        Assert.Contains(said, p => p.Doing == "Seeing to his buffs.");
        Assert.DoesNotContain(said, p => p.Doing.Contains("her buffs", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith(AutopilotScenario.OwnPassPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public void In_the_ground_with_no_buff_up_his_own_pass_runs_before_the_first_fight()
    {
        var (w, hands) = Swordsman(Den, atHome: false);
        DirkAndShieldInHand(hands);
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ => hands.Pump());

        Assert.Null(autopilot.StopName);
        Assert.Equal([StationKinds.Buff, StationKinds.DenFight], w.Factory.Made.Select(m => m.Kind).Where(k => k is StationKinds.Buff or StationKinds.DenFight).Distinct());
    }

    /// <summary>
    /// A line is due in the field. His fight is never asked to cast it between kills, as a mage's is (<c>AutopilotF23Tests</c>): it goes on while something can attack him, the panel says why the buffs wait, and it stops for the pass
    /// once nothing can.
    /// </summary>
    [Fact]
    public void A_due_line_waits_for_quiet_and_then_his_fight_stops_for_the_pass()
    {
        var (w, hands) = Swordsman(Den, atHome: false);
        DirkAndShieldInHand(hands);
        foreach (var spell in CharacterRole.Fighter.Buffs.Lines.SelectMany(l => l.Spells))
        {
            w.Trip.Vendor.State.Self.Spellbook.Learn(spell.Id);
        }

        ArmourBuffLedger.For(w.Trip.View.State).MarkSeeded();
        var fights = new List<AutopilotF23Tests.RefreshingFight>();
        w.Factory.WrapFight = f =>
        {
            fights.Add(new AutopilotF23Tests.RefreshingFight(f));
            return fights[^1];
        };
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Fight, perFrame: _ => hands.Pump());
        var at = w.Trip.View.State.Self.Position!.Value;
        var r = w.Trip.Vendor.H.R;
        var basis = ReducerHarness.Create(StandingCreature, ReducerHarness.Stamps(), ReducerHarness.Position(at.CellId, at.Frame.Origin.X + 22, at.Frame.Origin.Y, at.Frame.Origin.Z), name: "Tusker Guard");
        r.Reducer.OnCreateObject(r.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x10, ObjectDescriptionFlags = WorldObjectTable.AttackableFlag, WeenieClassId = w.Ground.TargetWcids()[0] } }, isUpdate: false);
        var said = new List<PlainNow>();
        var until = w.Now + 60;
        w.Run(autopilot, _ => w.Now >= until, perFrame: a =>
        {
            hands.Pump();
            said.Add(a.Plain);
        });

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.DoesNotContain(arrows, a => a.To == AutopilotState.Upkeep);
        Assert.Contains(w.Lines, l => l.Contains("the upkeep is deferred while Tusker Guard 0x80000BD1 can attack within 24 m", StringComparison.Ordinal));
        Assert.Contains(said, p => p.Why == AutopilotPlain.BuffsWaitWhy);

        CreatureGone(w);
        w.Run(autopilot, a => a.State == AutopilotState.Upkeep, perFrame: _ => hands.Pump());
        Assert.Contains(arrows, a => a.To == AutopilotState.Upkeep && a.Why.StartsWith("buff-margin: ", StringComparison.Ordinal));
        Assert.All(fights, f => Assert.Empty(f.Asked));
        Assert.Equal("Seeing to his buffs.", autopilot.Plain.Doing);
    }

    /// <summary>The panel follows the hands through a pass, whichever station moves them.</summary>
    [Fact]
    public void The_panel_says_what_his_hands_do_for_his_buffs()
    {
        var (w, hands) = Swordsman(Den, atHome: false);
        DirkAndShieldInHand(hands);
        CasterSwap? swap = null;
        var aside = 0;
        w.Factory.Script = spec => spec.Kind != StationKinds.Buff ? null : new ScriptedRun(
            spec.Name,
            _ =>
            {
                if (swap is null)
                {
                    swap = CasterSwap.For(w.Trip.View.Actions, w.Trip.View.State, null, w.Trip.Vendor.H.Log)!;
                    swap.Begin(SwapDirection.In, w.Now);
                }

                if (swap.Step(w.Now) == SwapStatus.Running)
                {
                    return null;
                }

                Assert.Equal(SwapStatus.Done, swap.Status);
                if (swap.Direction == SwapDirection.Out)
                {
                    return ScenarioStatus.Succeeded;
                }

                if (++aside == 5)
                {
                    w.Trip.Vendor.R.CombatModeIs(CombatModes.NonCombat); // the pass's wait for mana
                }
                else if (aside == 10)
                {
                    swap.Begin(SwapDirection.Out, w.Now);
                }

                return null;
            },
            () => "buffs=scripted");
        var autopilot = w.Autopilot(new AutopilotOptions());
        var said = new List<PlainNow>();

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, a =>
        {
            hands.Pump();
            if (said.Count == 0 || said[^1] != a.Plain)
            {
                said.Add(a.Plain);
            }
        });

        const string Both = "the Training Dirk and the Round Shield";
        string[] doing = [.. said.Select(p => p.Doing)];
        output.WriteLine(string.Join(" | ", doing));
        var first = Array.IndexOf(doing, "Putting away " + Both + ".");
        Assert.True(first > 0);
        Assert.Equal(["Seeing to his buffs.", "Putting away " + Both + ".", "Casting his buffs.", "Waiting for mana.", "Taking back " + Both + "."], doing[(first - 1)..(first + 4)]);
        Assert.Equal("Training Dirk + Round Shield", hands.Hands);
    }
}
