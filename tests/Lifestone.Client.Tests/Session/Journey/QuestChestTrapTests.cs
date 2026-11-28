using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The quest station's chest a key opens once and its stops after trap plates (docs/session.md section 218), over the stand-in ACE (<see cref="QuestRig"/>): the takes decided before the key, one open, the quest's own pieces first, and the
/// named stop when the chest shuts on one (ACE <c>Chest.Open</c>/<c>Reset</c>, <c>UnlockerHelper.ConsumeUnlocker</c>); a mana blight on the walk stops it where she stands until her mana is back, and the walk goes on.
/// </summary>
public sealed class QuestChestTrapTests
{
    private const uint Chest = 0x7F682100;
    private const uint ChestWcid = 7408;
    private const uint Key = 0x80000800;
    private const uint KeyWcid = 7409;
    private const uint Pallium = 0x80000801;
    private const uint Token = 0x80000802;
    private const uint Staff = 0x80000803;
    private const string Unlocked = "The Lady of Aerlinthe's Chest has been unlocked.\nYour key is used up.";

    private static readonly QuestThing ChestThing = new(ChestWcid, "Lady of Aerlinthe's Chest") { Guid = Chest };

    private static string X(uint v) => v.ToString("X8", CultureInfo.InvariantCulture);

    private static QuestRig ChestRig()
    {
        var rig = new QuestRig();
        rig.Npc(Chest, "Lady of Aerlinthe's Chest", ChestWcid, QuestRig.HomeCell, new Vector3(86, 8, 94));
        rig.PackItem(Key, KeyWcid, "Ashen Key");
        rig.ChestItem(Pallium, 28045, "Aerfalle's Pallium", Chest);
        rig.ChestItem(Token, 40913, "Aerfalle's Token", Chest);
        rig.ChestItem(Staff, 28058, "Staff of Aerfalle", Chest);
        rig.OnRecipe = (_, _) =>
        {
            rig.System(Unlocked); // ConsumeUnlocker's line, then the key leaves the pack (Structure 1 -> 0)
            rig.Removed(Key);
            rig.R.UseDone();
        };
        rig.OnOpen[Chest] = () => rig.ChestOpens(Chest, Pallium, Token, Staff);
        return rig;
    }

    /// <summary>The key's use, then the chest's three pick-ups in file order: the staff first, as the file could list them; the plan takes the quest's own two first.</summary>
    private static Quest ChestQuest(QuestCarry? carry) =>
        QuestRig.Quest(
            "test-lady-chest",
            new QuestDone(null, null, new QuestThing(28045, "Aerfalle's Pallium")),
            null,
            QuestRig.Step(0, QuestStepKind.Use, "the key on the chest", target: ChestThing, item: new QuestThing(KeyWcid, "Ashen Key"), expect: new QuestExpect("has been unlocked.", null, null)) with { Chest = new QuestChest(30, "test") },
            QuestRig.Step(1, QuestStepKind.PickUp, "the staff", target: ChestThing, item: new QuestThing(28058, "Staff of Aerfalle")) with { Burden = 250 },
            QuestRig.Step(2, QuestStepKind.PickUp, "the pallium", target: ChestThing, item: new QuestThing(28045, "Aerfalle's Pallium")) with { Burden = 200 },
            QuestRig.Step(3, QuestStepKind.PickUp, "the token", target: ChestThing, item: new QuestThing(40913, "Aerfalle's Token")) with { Burden = 20 }) with { Carry = carry };

    [Fact]
    public void The_chests_takes_are_decided_before_the_key_and_taken_in_one_open_the_quests_own_first()
    {
        var rig = ChestRig();
        var (_, status) = rig.Run(new QuestRun(rig.Context(), ChestQuest(new QuestCarry(90, 0, [28045, 40913])), JourneyPlans.FromHome, null));

        Assert.Equal(ScenarioStatus.Succeeded, status);
        var lines = rig.R.H.Log.Lines.ToList();
        var planned = lines.FindIndex(l => l.Contains("chest: check before the key: step 2 Aerfalle's Pallium: take", StringComparison.Ordinal));
        var used = lines.FindIndex(l => l.Contains("use: Lady of Aerlinthe's Chest (0x" + X(Chest) + ") with Ashen Key", StringComparison.Ordinal));
        Assert.True(planned >= 0 && used > planned, "the plan comes before the key's use");
        Assert.Single(rig.Events, e => e == "use:" + X(Chest)); // one open for the three
        var taken = rig.Events.Where(e => e.StartsWith("pick-up:", StringComparison.Ordinal)).ToList();
        Assert.Equal(["pick-up:" + X(Pallium), "pick-up:" + X(Token), "pick-up:" + X(Staff)], taken); // the file lists the staff first; the quest's own two go before it
        Assert.Contains(lines, l => l.Contains("chest: check before the key: step 1 Staff of Aerfalle: take: Staff of Aerfalle: burden", StringComparison.Ordinal));
        Assert.Contains("close:" + X(Chest), rig.Events);
        Assert.Contains(rig.Lines("quest_step: n=3 kind=pick-up"), s => s.Contains(" ok=yes ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("use: Ashen Key after the unlock: 0 held", StringComparison.Ordinal));
    }

    [Fact]
    public void A_chest_that_shuts_with_the_pallium_in_it_stops_by_name_no_second_key()
    {
        var rig = ChestRig();
        var quest = ChestQuest(new QuestCarry(90, 0, [28045, 40913]));
        quest = quest with { Steps = [quest.Steps[0] with { Chest = new QuestChest(0.25, "test") }, .. quest.Steps.Skip(1)] }; // it shuts before the open's answer has come: no take fits in its time
        var (run, status) = rig.Run(new QuestRun(rig.Context(), quest, JourneyPlans.FromHome, null));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal("pick-up:chest-reset", ((QuestRun)run).FailName);
        Assert.Contains("no second open comes to her", ((QuestRun)run).Failure, StringComparison.Ordinal);
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("pick-up:", StringComparison.Ordinal));
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.ChestShutOn("Aerfalle's Pallium", "Lady of Aerlinthe's Chest")));
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.ChestTakes("Lady of Aerlinthe's Chest", ["Aerfalle's Pallium", "Aerfalle's Token"], 30)));
    }

    [Fact]
    public void The_chest_plan_takes_the_quests_own_first_whatever_they_weigh_and_the_rest_while_they_fit()
    {
        static QuestStep Pick(int i, uint wcid, int? burden) => QuestRig.Step(i, QuestStepKind.PickUp, "p" + i, target: ChestThing, item: new QuestThing(wcid, "piece " + wcid)) with { Burden = burden };
        var run = new[] { Pick(1, 9010, 50), Pick(2, 28045, 200), Pick(3, 28066, 450), Pick(4, 40913, 20), Pick(5, 28058, null) };
        var carry = new QuestCarry(90, 0, [28045, 40913]);

        var takes = QuestChestPlan.Decide(run, carry, burden: 1000, capacity: 1500, held: _ => false); // 90 % of 1500 is 1350: 1220 with the two, 1270 with the scroll, Ashbane over

        Assert.Equal([28045u, 40913u, 9010u, 28066u, 28058u], takes.Select(t => t.Step.Item!.Wcid!.Value));
        Assert.Equal([true, true, true, false, false], takes.Select(t => t.Take));
        Assert.Contains("the file names no burden", takes[4].Why, StringComparison.Ordinal);
        Assert.All(QuestChestPlan.Decide(run, carry, 0, 10_000, w => w == 28045), t => Assert.Equal(t.Step.Item!.Wcid != 28045 && t.Step.Burden is not null, t.Take));
    }

    [Theory]
    [InlineData(QuestTrapStop.Mana, 264u, 0u, 41, QuestTrapStop.Mana)] // a blight: all her mana
    [InlineData(QuestTrapStop.Mana, 264u, 320u, 41, null)] // mana fell but stays over 75 % of 412: no stop
    [InlineData(QuestTrapStop.Heal, 200u, 412u, 41, QuestTrapStop.Heal)]
    [InlineData(QuestTrapStop.Rebuff, 264u, 412u, 0, QuestTrapStop.Rebuff)] // a dispel: her 41 enchantments gone
    [InlineData(QuestTrapStop.Rebuff, 200u, 0u, 41, null)] // a step that names only a rebuff never stops for the rest
    public void A_trap_stop_is_due_only_when_its_plates_effect_shows_in_her_state(QuestTrapStop named, uint health, uint mana, int buffs, QuestTrapStop? due)
    {
        var traps = new[] { new QuestTrap(0x701F50CB, "plate", named, 11, "test") };
        var before = new QuestTrapRead(264, 264, 412, 412, 41);

        Assert.Equal(due, QuestTrapStops.Due(traps, new Dictionary<QuestTrapStop, int>(), before, new QuestTrapRead(health, 264, mana, 412, buffs), out _));
        Assert.Null(QuestTrapStops.Due(traps, new Dictionary<QuestTrapStop, int> { [named] = 1 }, before, new QuestTrapRead(health, 264, mana, 412, buffs), out _)); // taken as often as named
    }

    [Fact]
    public void A_mana_blight_on_the_walk_stops_it_until_her_mana_is_back_and_the_same_walk_goes_on()
    {
        var rig = new QuestRig();
        Assert.True(rig.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var max));
        var hit = false;
        rig.Travel.RunningSteps = _ =>
        {
            if (!hit)
            {
                hit = true;
                rig.After(1.0, () => rig.SetMana(0)); // the plate's Mana Blight, a second into the walk
                rig.After(4.0, () => rig.SetMana(max)); // her mana back three seconds later
                return 40;
            }

            return 0;
        };
        var go = QuestRig.Step(0, QuestStepKind.Go, "to the lever", place: new QuestPlace(QuestRig.HomeCell, new Vector3(90, 7.7f, 94), "the lever")) with { Traps = [new QuestTrap(0x701F50CB, "Mana Blight", QuestTrapStop.Mana, 11, "test")] };
        var (_, status) = rig.Run(new QuestRun(rig.Context(), QuestRig.Quest("test-trap", new QuestDone(null, "never said", null), null, go), JourneyPlans.FromHome, null));

        Assert.Equal(ScenarioStatus.Failed, status); // the stand-in quest's done reply is never said: the step is what is proved
        Assert.Single(rig.Lines("trap: stop: the walk to to the lever stops where she stands: mana after a plate of the walk (Mana Blight 0x701F50CB)"));
        Assert.Single(rig.Lines("trap: mana: back to"));
        Assert.True(rig.Travel.Requests.Count >= 2, "the walk was planned again after the stop");
        Assert.Single(rig.Lines("trap: step 0: mana named 1, taken 1"));
        Assert.Contains(rig.Lines("quest_step: n=0 kind=go"), s => s.Contains(" ok=yes ", StringComparison.Ordinal));
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.TrapStop("mana", "to the lever")));
    }
}
