using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The fight's counts ask the session's threat board (docs/automation-engine.md E2, <c>TODO(engine-threat-flip)</c>): <see cref="FightScenario.AttackersNow"/> and the four readers that count by it, the vitals policy's
/// heal-spend attackers, the mana loop's, the field wear's quiet read and the combine's safety read. A creature killed since the last pick, and one heard longer ago than <see cref="FightOptions.DefendForgetSeconds"/>, is not
/// counted, though the fight's list still holds it until the pick.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly Regex AttackersOnHer = new(@"^(\d+) attacker\(s\) on her$", RegexOptions.CultureInvariant);

    /// <summary>The count in the combine's and the field wear's words, 0 when they name no attacker.</summary>
    private static int CountIn(string? why) => why is not null && AttackersOnHer.Match(why) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;

    private static T Asked<T>(FightScenario scenario, string method, params object?[] args) => (T)typeof(FightScenario).GetMethod(method, Hidden)!.Invoke(scenario, args)!;

    /// <summary>The creature's Dead motion, as ACE sends it at a death (no swing order: the motion carries no sticky object).</summary>
    private static void Die(Rig r, uint guid) =>
        r.R.H.R.Reducer.OnUpdateMotion(r.R.H.R.Context, new UpdateMotionMsg(guid, 1, 9, 1, false, new ServerMotionState { MovementType = MovementType.Interpreted, Stance = 0x003C, Forward = WorldObjectTable.DeadMotionLowWord }));

    /// <summary>The attackers the vitals policy's facts carry (<c>TryPolicyFacts</c>, engaged), or -1 with the reason when the facts are not read.</summary>
    private static int PolicyAttackers(Rig r, FightScenario scenario, double clock, out string why)
    {
        var here = r.View.State.Self.Position!.Value;
        var q = r.View.State;
        Assert.True(q.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax));
        Assert.True(q.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax));
        var args = new object?[] { r.View, clock, here, mana, manaMax, stamina, staminaMax, true, null, null, null };
        var read = Asked<bool>(scenario, "TryPolicyFacts", args);
        why = (string?)args[10] ?? string.Empty;
        return read ? ((VitalsPolicyFacts)args[8]!).Attackers : -1;
    }

    /// <summary>The attackers the mana loop by the sum puts in its facts, as its "none" line names them (full bars: no press, no drain, so the line is the decision's).</summary>
    private static int ManaLoopAttackers(Rig r, FightScenario scenario, double clock)
    {
        var q = r.View.State.Self.Qualities;
        Assert.True(q.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var manaMax));
        Assert.True(q.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var staminaMax));
        typeof(FightScenario).GetField("_manaLoopNoted", Hidden)!.SetValue(scenario, null); // the loop says a decision once: ask it afresh
        var before = r.Log.Lines.Count;
        Asked<bool>(scenario, "ManaLoopBySum", r.View, clock, manaMax, manaMax, staminaMax, staminaMax);
        var line = Assert.Single(r.Log.Lines.Skip(before), l => l.Contains("mana loop: none:", StringComparison.Ordinal));
        return int.Parse(Regex.Match(line, @"attackers (\d+),", RegexOptions.CultureInvariant).Groups[1].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Five readers on one scripted sequence, each through the board: two creatures swing at her (the first at once, the second 15 s later) and count 2; the first is quiet past the forgetting bound and no more counts; a
    /// creature's Dead motion, and a kill the fight settled where the table still shows the body, end the count at once, though the fight's list still holds both until its next pick (the old readers counted that list).
    /// </summary>
    [Fact]
    public void The_fights_counts_ask_the_board_a_kill_since_the_last_pick_and_a_hitter_past_the_bound_do_not_count()
    {
        const double Bound = 20;
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = Bound });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100); // a target of the profile, out of the bolts' range
        r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 100, flags: Attackable);
        r.Add(VirindiTwo, Virindi, Den, PlayerY + 9, "Virindi", hitsToKill: 100, flags: Attackable);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));
        Swing(r, VirindiGuid, 2);
        var firstAt = r.Now;
        r.R.Tick(15);
        Swing(r, VirindiTwo, 2);
        var secondAt = r.Now;

        var readers = new (string Reader, Func<double, int> Count)[]
        {
            ("the count", clock => scenario.AttackersNow(r.View, clock)),
            ("the vitals policy's facts", clock =>
            {
                var count = PolicyAttackers(r, scenario, clock, out var why);
                Assert.True(count >= 0, "the policy's facts are not read: " + why);
                return count;
            }),
            ("the mana loop's facts", clock => ManaLoopAttackers(r, scenario, clock)),
            ("the field wear's quiet read", clock => CountIn(Asked<string?>(scenario, "FieldUnquiet", r.View, clock))),
            ("the combine's safety read", clock => CountIn(Asked<string?>(scenario, "CombineUnsafe", r.View, clock))),
        };

        void Counts(string when, int expected, double clock)
        {
            var wrong = readers.Select(x => (x.Reader, Count: x.Count(clock))).Where(x => x.Count != expected).Select(x => $"{x.Reader} counts {x.Count}").ToList();
            Assert.True(wrong.Count == 0, $"{when}: expected {expected}, but {string.Join("; ", wrong)}");
        }

        Counts("two heard inside the bound", 2, secondAt);
        Counts("the first quiet past the bound, the second heard 5.5 s ago", 1, firstAt + Bound + 0.5);
        Counts("both quiet past the bound", 0, secondAt + Bound + 0.5);

        Die(r, VirindiGuid); // the Dead motion comes; no frame has run, so no pick has pruned the list
        Assert.Equal([VirindiGuid, VirindiTwo], scenario.AttackerGuids.Order());
        Counts("the first is dead, before the next pick", 1, secondAt);

        var killed = (List<uint>)typeof(FightScenario).GetField("_killed", Hidden)!.GetValue(scenario)!;
        killed.Add(VirindiTwo); // the kill the fight settled where the table still showed the body standing
        Assert.Equal(2, scenario.AttackerGuids.Length);
        Counts("the second is the fight's kill, before the next pick", 0, secondAt);
    }
}
