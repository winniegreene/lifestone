using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// A quest leg's shots on the skirmish: one shot ledger a leg (<c>QuestStepLeg.Skirmish.cs</c>). The skirmish's other answers are <c>QuestSkirmishTests</c>'.
/// </summary>
public sealed class QuestKillShotTests
{
    private const uint First = 0x80001960;
    private const string Name = "Drudge Skulker";

    private sealed class Defence(JourneyContext context) : QuestStepLeg("shot-probe", context)
    {
        public string Shots => ShotFields;

        protected override IEnumerable<ActionHandle?> Script()
        {
            Watch();
            foreach (var h in Until(() => LiveAttacker() != 0, 5)) { yield return h; }

            var here = S.State.Self.Position!.Value;
            foreach (var h in KillOne(0, "the attackers", here.CellId, here.Origin, new Victim())) { yield return h; }
        }
    }

    private sealed class FixedCheck(params ShotVerdict[] answers) : IShotCheck
    {
        private int _next;

        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => answers[Math.Min(_next++, answers.Length - 1)];
    }

    private static int CastsAt(QuestRig rig, uint guid) => rig.Events.Count(e => e.StartsWith("cast:", StringComparison.Ordinal) && e.EndsWith($"@{guid:X8}", StringComparison.Ordinal));

    private static ScenarioStatus RunGuarded(QuestRig rig, Lifestone.Client.Session.Scenarios.Journey.IStationRun leg)
    {
        var running = Task.Run(() => rig.Run(leg).Status);
        Assert.True(running.Wait(TimeSpan.FromSeconds(60)), "the kill spun inside one frame");
        return running.Result;
    }

    /// <summary>
    /// One ledger a leg: on the skirmish, a bolt the check called clear that the server lets no projectile fly for is booked once, on the leg's ledger: a wasted cast and a disagreement each. Before, the leg's cast booked it on the
    /// step's ledger and the skirmish on its own, so the leg's fields read <c>shot_disagreements=0</c>.
    /// </summary>
    [Fact]
    public void On_the_skirmish_a_no_bolt_end_is_booked_once_on_the_legs_one_ledger()
    {
        var rig = new QuestRig();
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.R.Api.UseShots(new FixedCheck(new ShotVerdict(ShotAnswer.Clear, "open air")));
        rig.After(0.5, () => rig.Attacker(First, Name, 6f));
        var leg = new Defence(rig.Context());

        RunGuarded(rig, leg);

        Assert.Equal(1, CastsAt(rig, First)); // after one no-bolt end the skirmish casts at it from here no more (Skirmish.cs)
        Assert.Contains("wasted_casts=1 shots_blocked=0 shot_disagreements=1", leg.Shots, StringComparison.Ordinal);
        Assert.Single(rig.Lines("shot check: DISAGREEMENT"));
        Assert.Single(rig.Lines($"wasted cast 1 of {ShotLedger.WastedBeforeDrop} on 0x{First:X8} ({Name}): the cast ended with no bolt: "));
    }
}
