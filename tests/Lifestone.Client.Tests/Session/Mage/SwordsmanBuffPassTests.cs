using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The buff cycle's own passes over the swordsman's sheet (docs/hazzard.md, "How he spends experience"): what he has bought by each level and learned on his trips (<see cref="SpendClimb"/>), under the buff bot's sword round. The prices are
/// the retail spell table's and the mana comes back as ACE gives it to a player on his feet. His maximum mana is his Self and little more, so here a level he can land and not pay for shows, and one pass never pays for all of his lines.
/// </summary>
public sealed class SwordsmanBuffPassTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const double ManaASecond = 0.2; // ManaRate 1 every HeartbeatInterval 5 s of the player's weenie (SELECT weenie_properties_float, weenie 1, types 5 and 1); a stance multiplies none of it (Creature_Vitals.cs @95ef426d)

    private static BuffBotProfile Sword => BuffBotWire.Profiles.Single(p => p.Key == "sword");

    /// <summary>The buff cycle on the scripted ACE, over the sheet and the book <paramref name="climb"/> has.</summary>
    private sealed class Pass
    {
        /// <param name="dats">The dats.</param>
        /// <param name="climb">The character.</param>
        /// <param name="armour">The worn pieces ACE charges an armour line for (five or more).</param>
        /// <param name="others">What else is worn: the wand in his hand and the jewelry.</param>
        /// <param name="percent">The share of the maximum mana he starts with.</param>
        /// <param name="waits">True: the war mage's role plays the sheet, whose pass waits for its mana.</param>
        public Pass(DatSet dats, SpendClimb climb, int armour, int others, uint percent, bool waits)
        {
            var spells = SpellTableData.Load(dats).Spells;
            var policy = waits ? Policies.Climber() : climb.H.State.Policy;
            var book = climb.H.State.Self.Spellbook;
            uint[] known = [.. policy.Role.Buffs.Lines.SelectMany(l => l.Spells).Select(s => s.Id).Where(book.Knows)];
            Rig = new WorldActionRig();
            Rig.H.State.Policy = policy;
            Caster = new ScriptedCaster(Rig, 1, 1, lines: [.. policy.Role.Buffs.Lines], known: known) { ManaRegenPerSecond = ManaASecond, CeilingCost = true }; // the ceiling is ACE's price while Mana Conversion is untrained
            foreach (var id in Caster.Table.Keys.ToArray())
            {
                Caster.Table[id] = spells[id];
            }

            Rig.Spells([.. Caster.Table.Values]);
            var worn = Rig.H.State.Self.Inventory.Equipped.Select(e => new EquippedDesc(e.Guid, e.Location, 0)).ToList(); // the scripted ACE's wand and five pieces
            void Wear(uint guid, string name, uint itemType)
            {
                var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
                Rig.H.R.Reducer.OnCreateObject(Rig.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = itemType } }, isUpdate: false);
                worn.Add(new EquippedDesc(guid, 0x40000, 0));
            }

            for (var i = Caster.PieceGuids.Count; i < armour; i++)
            {
                var name = "Piece " + i.ToString(CultureInfo.InvariantCulture);
                Wear(0x80000900 + (uint)i, name, 0x2);
                Caster.MorePieces.Add(name);
            }

            for (var i = 1; i < others; i++)
            {
                Wear(0x80000A00 + (uint)i, "Ring " + i.ToString(CultureInfo.InvariantCulture), 0x8);
            }

            var q = climb.Qualities;
            Rig.H.Describe(new PlayerDescriptionMsg
            {
                Attributes = [.. q.Attributes.Values],
                Vitals = [.. q.Vitals.Values],
                Skills = [.. q.Skills.Values],
                Equipped = [.. worn],
                Inventory = [],
                IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, q.Level).Add(SkillRules.JackOfAllTradesProperty, 1),
                Spells = known.ToImmutableDictionary(id => id, _ => 2f),
                Enchantments = [Stands(2066, 2067), Stands(2090, 2091)], // the round's Focus and Willpower, each with the stat mod of her own line's level VII (SELECT ace_world.spell: the same type, key and value)
                EnchantmentMask = (uint)EnchantmentBucket.Additive,
            });
            EnchantmentDesc Stands(uint id, uint same)
            {
                var mod = BuffStatMods.BySpell[same];
                return new EnchantmentDesc((ushort)id, 1, (ushort)spells[id].Category, 0, spells[id].Power, 0, 3600, 0x50000777, 0f, 0f, 0, mod.Type, mod.Key, (float)mod.Value, 0, EnchantmentBucket.Additive);
            }

            BuffBotCover.For(Rig.H.State).Set(true, "the test's", Sword);
            Rig.CombatModeIs(CombatModes.Magic);
            Assert.True(Rig.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var max));
            Assert.True(Rig.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var stamina));
            MaxMana = max;
            Caster.SetVitals(max * percent / 100, stamina);
            var ledger = new ArmourBuffLedger();
            ledger.MarkSeeded();
            Cycle = new BuffCycle(Rig.Api, Rig.H.State, Caster.Table, new BuffOptions(), Rig.H.Log, ledger, null);
            Assert.Same(policy.Role.Buffs, Cycle.Profile);
        }

        public WorldActionRig Rig { get; }

        public ScriptedCaster Caster { get; }

        public BuffCycle Cycle { get; }

        public uint MaxMana { get; }

        public double Seconds { get; private set; }

        /// <summary>His passes one after another, each begun when it has something to do now, until every line stands or <paramref name="seconds"/> are over.</summary>
        public BuffStatus RunAll(double seconds)
        {
            var clock = Rig.H.R.Clock;
            var began = clock.Now;
            var status = BuffStatus.Failed;
            while (clock.Now < began + seconds)
            {
                if (Cycle.PassCastsNow(clock.Now, []) > 0)
                {
                    status = Run();
                    Assert.InRange(Seconds, 0, 10); // no pass stands for its mana
                }
                else if (!Cycle.LinesDue)
                {
                    break;
                }

                Rig.Tick(5);
                Caster.Pump();
                Rig.Tick();
            }

            Seconds = clock.Now - began;
            return status;
        }

        public BuffStatus Run(Action<Pass>? each = null)
        {
            var clock = Rig.H.R.Clock;
            var began = clock.Now;
            Assert.True(Cycle.Start(began));
            var status = BuffStatus.Running;
            while (status == BuffStatus.Running && clock.Now < began + 1200)
            {
                Rig.Tick(0.25);
                each?.Invoke(this);
                Caster.Pump();
                Rig.Tick();
                status = Cycle.Step(clock.Now);
            }

            Seconds = clock.Now - began;
            return status;
        }
    }

    private Pass Begin(int level, int armour, int others, uint percent, bool waits = false)
    {
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), Sword, trips: true);
        climb.To(level);
        return new Pass(fixture.Dats, climb, armour, others, percent, waits);
    }

    private void Print(Pass pass, BuffStatus status)
    {
        output.WriteLine($"max mana {pass.MaxMana}: {status} in {pass.Seconds:0} s, levels {pass.Cycle.Result?.Levels}, misses [{string.Join("; ", pass.Cycle.Result?.MissDetails ?? [])}] {pass.Cycle.Result?.Failure}");
        foreach (var said in pass.Rig.H.Log.Lines.Where(l => l.Contains("WARN", StringComparison.Ordinal) || l.Contains("buff: pass", StringComparison.Ordinal)))
        {
            output.WriteLine(said);
        }
    }

    /// <summary>
    /// His passes at his levels from six tenths of his mana. Impenetrability at ACE's price is its base mana and the spell's surcharge for each piece (Creature_Magic.cs, CalculateManaUsage @95ef426d): by five pieces 40 at II and 60 at III,
    /// by eight 78 at III and 104 at IV. So IV waits from a maximum of 103 at 30 to one of 106 at 31, whatever his skill lands. At 40 the mana of 1,800 s, how long the shortest line lasts, does not pay for the armour lines after the first.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(5, 5, 1, "Impen:II,BludB:II")]
    [InlineData(8, 5, 1, "Impen:II,BludB:II")]
    [InlineData(10, 5, 3, "ManaR:II,Impen:II,BludB:II")]
    [InlineData(18, 5, 7, "ManaR:II,Impen:III,BludB:III")] // priced by everything worn III would be 102 of 72
    [InlineData(26, 5, 7, "CreM:III,LifeM:III,ItemM:III,ManaR:III,Impen:III,BludB:III")]
    [InlineData(30, 8, 7, "CreM:III,LifeM:III,ItemM:III,ManaR:III,Impen:III,BludB:III")]
    [InlineData(31, 8, 7, "CreM:III,LifeM:III,ItemM:III,ManaR:IV,Impen:IV,BludB:IV")]
    [InlineData(40, 8, 7, "CreM:IV,LifeM:IV,ItemM:IV,ManaR:IV,Impen:IV,BludB:-,PierceB:-,BladeB:-,LightB:-,FlameB:-,FrostB:-,AcidB:-")]
    public void His_pass_ends_done_with_the_levels_his_mana_pays_for(int level, int armour, int others, string expected)
    {
        var pass = Begin(level, armour, others, percent: 60);
        var status = pass.RunAll(1800);
        Print(pass, status);
        Assert.Equal((BuffStatus.Done, expected), (status, pass.Cycle.Result!.Levels));
        Assert.All(pass.Caster.Charged, c => Assert.True(c.Cost <= pass.MaxMana));
    }

    /// <summary>
    /// The bot's Willpower ends while a pass that waits stands for the mana of III: the maximum is then the bare Self, under what the line costs, and no wait brings it. The line is passed over by name and the pass goes on with the next, at a
    /// level that maximum holds.
    /// </summary>
    [RequiresDatsFact]
    public void A_line_the_falling_maximum_no_longer_pays_for_is_passed_over_and_the_pass_goes_on()
    {
        const uint ManaRenewal = 214; // Mana Renewal Self III, the last line before Impenetrability
        var pass = Begin(level: 26, armour: 5, others: 7, percent: 40, waits: true);
        var ended = false;
        var status = pass.Run(p =>
        {
            if (!ended && p.Caster.Landed.Contains(ManaRenewal) && p.Caster.ModesSent.LastOrDefault() == CombatModes.NonCombat)
            {
                p.Rig.Server((player, sequence) => AceM3Writers.MagicRemoveEnchantment(player, sequence, 2090, 1));
                ended = true;
            }
        });
        Print(pass, status);
        Assert.True(ended, "the pass never waited in peace");
        Assert.Equal((BuffStatus.Done, "CreM:III,LifeM:III,ItemM:III,ManaR:III,Impen:-,BludB:II"), (status, pass.Cycle.Result!.Levels));
        Assert.Contains(pass.Cycle.Result.MissDetails, m => m.Contains("Impenetrability III costs up to 60 mana and the maximum is 53", StringComparison.Ordinal));
    }
}
