using Lifestone.Client.Session;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.State;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// Two hours of hunting under his own buffs, with the spell for his stamina and without it. He swings down to the line of his rest, gets his stamina back as the rest before a pull does, and his own passes run between fights as they
/// are due. The figures printed are those of docs/hazzard.md, "His stamina".
/// </summary>
public sealed class SwordsmanStaminaHourTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const double Hours = 2;

    /// <summary>The stamina a second that a live hunt at level 30 took (docs/hazzard.md, "His stamina").</summary>
    private const double Burn = 0.97;

    private sealed record Hunted(double Fights, double Casts, double Kits, double BlowKept, double Lowest, Dictionary<string, double> Stood);

    [RequiresDatsTheory]
    [InlineData(20, "tusker-cave", 1627)]
    [InlineData(30, "tusker-abode", 22520)]
    [InlineData(40, "tusker-abode", 22520)]
    public void He_fights_for_more_of_the_hour_and_a_blow_takes_no_more_of_him(int level, string ground, uint creature)
    {
        var (without, with) = (Hunt(level, ground, creature, on: false), Hunt(level, ground, creature, on: true));
        foreach (var (name, h) in new[] { ("without", without), ("with", with) })
        {
            output.WriteLine($"level {level}, {name} the spell: he fights for {h.Fights:0.0} % of the time; an hour: {h.Casts:0.0} casts, {h.Kits:0.0} uses of a kit; a blow keeps {h.BlowKept:0.00} %; the least health he goes to a fight with {h.Lowest:0} %; stood: {string.Join(", ", h.Stood.Select(l => $"{l.Key} {l.Value:0} %"))}");
        }

        Assert.True(with.Casts > 0 && with.Fights > without.Fights + 1);
        Assert.All(without.Stood, line => Assert.InRange(with.Stood[line.Key], line.Value - 2, 100));
        Assert.InRange(with.BlowKept, 0, without.BlowKept + 0.1); // what a line stands less costs him next to nothing
        Assert.InRange(with.Lowest, 75, 100); // the line his rest ends at
    }

    private Hunted Hunt(int level, string ground, uint creature, bool on)
    {
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), BuffBotWire.Sword, trips: true);
        climb.To(level);
        uint[] known = [.. CharacterRole.Fighter.Buffs.Lines.SelectMany(l => l.Spells).Select(s => s.Id).Where(climb.H.State.Self.Spellbook.Knows)];
        var t = new SwordsmanPassRig(climb.Qualities, SpellTableData.Load(fixture.Dats).Spells, known, others: 3);
        t.State.Policy = Policies.Of(["plays_as = fighter", .. on ? Array.Empty<string>() : ["stamina_from_health = off"]]);
        BuffBotCover.For(t.State).Set(false, "the test's", BuffBotWire.Sword);
        t.LandWornSpells();
        (t.Caster.SecondsOf, t.Caster.CeilingCost) = (HerTables.FromDats(fixture.Dats, "hazzard").CastSeconds!, true);
        var q = t.State.Self.Qualities;
        Assert.True(q.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var manaMax) & q.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var most) & q.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var healthMax));
        t.Caster.SetVitals(manaMax, most);
        t.Caster.SetHealth(healthMax);
        t.Examine();
        var kit = t.Hands.Give(SwordsmanSheet.HealingKit with { Flags = Remedies.HealerFlag, Ints = new Dictionary<uint, int> { [89] = 2, [90] = 50, [91] = 20, [92] = 9999 } });
        var deals = ArmourBanes.FieldMask(GroundCatalog.Get(ground));
        var reading = BuffPasses.Reading(t.View, t.Caster.Table, t.Options, t.R.H.Log);
        (reading.FieldDamageTypes, reading.GroundDamageTypes) = (deals, deals);
        _ = ThreatBoard.For(t.View); // it hears an attack from its first use on
        var wind = SecondWind.Of(t.State);
        Meets(t, wind, creature);

        var kits = new KitServer(t, kit);
        var rest = CharacterRole.Fighter.PullRest!;
        var ledger = ArmourBuffLedger.For(t.State);
        var lines = new List<BuffCycle.LineState>();
        var stood = new Dictionary<string, double>(StringComparer.Ordinal);
        var (began, last, fought, kept, lowest) = (t.Now, t.Now, 0.0, 0.0, 1.0);
        double Regen(double stance) => VitalsPolicy.Regen(VitalsPolicy.StaminaAtOne, stance, VitalsPolicy.RegenMultipliers(q).Stamina);
        void Account()
        {
            var seconds = t.Now - last;
            kept += reading.BlowKept(t.Now) * seconds;
            reading.ReadLines(t.Now, lines);
            foreach (var line in lines.Where(l => l.Line.Role == ProfileRole.ItemBuffArmor))
            {
                stood[line.Line.Name] = stood.GetValueOrDefault(line.Line.Name) + (line.Active ? seconds : 0);
                var shield = line.Line.Name + " on the shield";
                stood[shield] = stood.GetValueOrDefault(shield) + (ledger.TryGet(t.Shield, line.Line.Name, out var entry) && entry.ExpiresAt > t.Now ? seconds : 0);
            }

            last = t.Now;
        }

        while (t.Now - began < Hours * 3600)
        {
            (t.Caster.ManaRegenPerSecond, t.Caster.StaminaRegenPerSecond) = (VitalsPolicy.Regen(VitalsPolicy.ManaAtOne, 1, VitalsPolicy.RegenMultipliers(q).Mana), 0);
            t.R.CombatModeIs(CombatModes.Melee);
            lowest = Math.Min(lowest, t.Caster.Health / (double)healthMax);
            while (t.Caster.Stamina > rest.StaminaPercent / 100.0 * most)
            {
                t.Caster.SetVitals(t.Caster.Mana, (uint)Math.Max(0, Math.Round(t.Caster.Stamina - (Burn * 5))));
                t.Tick(5);
                fought += 5;
                Account();
            }

            t.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Tusker", 4, 0.03, 5, 4, false, 0)); // the last blow of the fight
            t.R.CombatModeIs(CombatModes.NonCombat);
            var goal = new WindGoal((uint)Math.Ceiling(rest.UntilPercent / 100.0 * most), (uint)Math.Ceiling(0.85 * healthMax), "rest");
            while (t.Caster.Stamina < goal.Stamina)
            {
                var look = wind.Look(t.View, t.Caster.Table, t.R.H.Log, t.Now);
                if (look.Pick is { } pick)
                {
                    t.Caster.StaminaRegenPerSecond = Regen(VitalsPolicy.CombatStance);
                    wind.Begin(t.View, t.Now, in pick, in goal);
                    for (var until = t.Now + 120; wind.Step(t.View, t.Now);)
                    {
                        Assert.True(t.Now < until, "the move does not end");
                        t.Tick();
                        kits.Serve();
                    }
                }

                t.Caster.StaminaRegenPerSecond = Regen(look.Soon ? 1 : 3); // on his feet while the spell is about to go, else lying down
                t.Tick(0.5);
            }

            Account();
            t.R.CombatModeIs(CombatModes.Melee);
            if (reading.RebuffDue(t.Now, 300).Count > 0 && SwapQuiet.Blocks(t.View, t.Now) is null)
            {
                var pass = t.Pass();
                (pass.FieldDamageTypes, pass.GroundDamageTypes) = (deals, deals);
                t.Caster.StaminaRegenPerSecond = Regen(VitalsPolicy.CombatStance);
                _ = t.Run(pass);
                Account();
            }
        }

        var all = t.Now - began;
        return new Hunted(100 * fought / all, wind.Totals.Casts / Hours, kits.Used / Hours, 100 * kept / all, 100 * lowest, stood.ToDictionary(l => l.Key, l => 100 * l.Value / all, StringComparer.Ordinal));
    }

    // He has fought one here before, so he knows what its blows take
    private static void Meets(SwordsmanPassRig t, SecondWind wind, uint creature)
    {
        var h = t.R.H.R;
        h.Reducer.OnPlayerTeleport(h.Context, new PlayerTeleportMsg(2));
        h.Reducer.OnUpdatePosition(h.Context, ReducerHarness.Move(ActionHarness.Amy, 1, 2, 2, 1, cell: 0x7F7F0101, x: 60));
        var tusker = ReducerHarness.Create(0x80007001, ReducerHarness.Stamps(), ReducerHarness.Position(0x7F7F0101, 70), name: "Tusker", itemType: 0x10);
        h.Reducer.OnCreateObject(h.Context, tusker with { Weenie = tusker.Weenie with { WeenieClassId = creature, ObjectDescriptionFlags = WorldObjectTable.AttackableFlag } }, isUpdate: false);
        Assert.True(wind.LargestBlow(t.View, t.Now) > 0);
        h.Reducer.OnDeleteObject(h.Context, new DeleteObjectMsg(0x80007001, 1));
    }

    // A healing kit as Healer.cs 46-171 has it, each heal the mean of its roll: 0.2 to 0.5 of the skill, and one in ten twice as much
    private sealed class KitServer(SwordsmanPassRig t, uint kit)
    {
        private readonly List<double> _due = [];
        private int _seen;

        public int Used { get; private set; }

        public void Serve()
        {
            var sends = t.R.H.Net.Sends;
            for (; _seen < sends.Count; _seen++)
            {
                if (sends[_seen] is { Kind: FakeSendKind.UseWithTarget } send && send.Guid == kit)
                {
                    _due.Add(t.Now + RemedyTimes.Kit(t.State.Self.Qualities.CombatMode));
                }
            }

            for (var n = _due.RemoveAll(at => at <= t.Now); n > 0; n--)
            {
                Used++;
                t.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var _, out var most);
                _ = RecoveryRules.ReadHealingSkill(t.State.Self.Qualities, out var healing, out var _);
                var heal = (uint)Math.Min(Math.Min(most - t.Caster.Health, t.Caster.Stamina * 5), healing * 0.385);
                t.Caster.SetVitals(t.Caster.Mana, t.Caster.Stamina - (heal / 5));
                t.Caster.SetHealth(t.Caster.Health + heal);
                t.R.H.ServerMessage($"You heal yourself for {heal} Health points. Your Handy Healing Kit has {9999 - Used} uses left.", 0);
                t.R.Raw(AceM3Writers.PublicUpdatePropertyInt((byte)Used, kit, 92, 9999 - Used));
                t.R.UseDone();
            }
        }
    }
}
