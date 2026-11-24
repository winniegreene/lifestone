using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// m6-home-pass-mana (the owner's ruling of 2026-11-22; docs/session.md sections 144 and 196): the home station's 60% mana need (<c>JourneyStations.MageBuffManaPercent</c>) is asked only of a pass that will cast. Sprint run 11
/// (<c>cache/m6/sprint/run11/step3-levelup.log</c>) at 16:39:55.695 UTC read mana 209 of 382 after the gate recast's pass and pressed Meditative Trance for 4.2 s before a pass that cast nothing. Here her mana is 40 of 100, under the
/// need, at home, the real vitals keeper wired, as <c>AutopilotKeeperFightTests</c>.
/// </summary>
public sealed class HomePassManaTests(ITestOutputHelper output)
{
    /// <summary>The keeper's needs line as the home station asks it with the 60% need, and without it.</summary>
    private const string Needs60 = ", mana 60% and ";
    private const string Needs0 = ", mana 0% and ";

    /// <summary>Her mana to <paramref name="mana"/> (the server's private vital update; the rig's description gave every vital at 100 and her skills).</summary>
    private static void ReadVitals(ApWorld w, uint mana)
    {
        w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(1, 6, mana));
        w.Trip.Vendor.R.Tick();
    }

    /// <summary>Her four magic schools and Mana Conversion specialized at 300 ranks (the server's private skill updates), so a pass reaches its lines' high levels and the count is read, never in doubt.</summary>
    private static void Skilled(ApWorld w)
    {
        var r = w.Trip.Vendor.H.R;
        byte sequence = 200;
        foreach (var id in (uint[])[MageTemplate.CreatureEnchantment, MageTemplate.ItemEnchantment, MageTemplate.LifeMagic, MageTemplate.WarMagic, MageTemplate.ManaConversion])
        {
            r.Reducer.OnPrivateUpdate(r.Context, new PrivateUpdateMsg(PrivateUpdateKind.Skill, ++sequence, id, 0, default, default, new SkillDesc(id, 300, 1, 3, 0, 0, 0, 0.0)));
        }

        w.Trip.Vendor.R.Tick();
    }

    /// <summary>The world's spell table with every level of the autopilot's Focus Self line in it (the rig's table holds the bolts and the fight's lines only), so that line is one a pass can cast.</summary>
    private static void Castable(ApWorld w)
    {
        var read = new BuffCycle(w.Trip.View, w.Trip.Context().Spells, new BuffOptions(), NullLogSink.Instance);
        var lines = new List<BuffCycle.LineState>();
        read.ReadLines(w.Now, lines);
        var focus = lines.First(l => l.Line.Name == "Focus Self").Line;
        var table = new Dictionary<uint, SpellInfo>(w.Trip.Context().Spells);
        foreach (var spell in focus.Spells)
        {
            table[spell.Id] = WorldActionRig.Spell(spell.Id, SpellType.Enchantment, SpellFlags.Beneficial | SpellFlags.SelfTargeted) with { Name = spell.Name, School = MagicSchool.CreatureEnchantment, Power = spell.Power, BaseMana = 10 };
        }

        w.Spells = table;
    }

    /// <summary>Every wanted line of the autopilot's own cycle stands on her for an hour (as <c>FightBackLootTests.AllLinesStand</c>), the armour memory seeded: a pass begun now casts nothing.</summary>
    private static void AllLinesStand(ApWorld w)
    {
        var state = w.Trip.Vendor.State;
        var read = new BuffCycle(w.Trip.View, w.Context().Spells, new BuffOptions(), NullLogSink.Instance);
        var lines = new List<BuffCycle.LineState>();
        read.ReadLines(w.Now, lines);
        Assert.NotEmpty(lines);
        var category = (ushort)0x7000;
        var entries = lines.Select(l => l.Line.Spells.Last(s => !l.Line.ByPlay || state.Self.Spellbook.Knows(s.Id)))
            .Select(s => new ActiveEnchantment(new EnchantmentDesc((ushort)s.Id, 1, category++, 0, s.Power, 0.0, 3600, WorldActionRig.Player, 0f, 0f, 0.0, 0x9001, 1, 0f, 0, EnchantmentBucket.Additive), w.Now));
        state.Self.Qualities.SetActiveEnchantments([.. entries]);
        ArmourBuffLedger.For(state).MarkSeeded();
        read.ReadLines(w.Now, lines);
        Assert.All(lines, l => Assert.True(l.Active, l.Line.Name));
    }

    /// <summary>A world at home with the real keeper and <paramref name="mana"/> of 100; <paramref name="stand"/>: every line stands (nothing due), else none is up (every line due, the memory seeded).</summary>
    private (ApWorld World, AutopilotScenario Autopilot) AtHome(bool stand, bool rule, uint mana = 40)
    {
        ApWorld? world = null;
        var w = new ApWorld(Den, output) { KeeperMaker = c => new VitalsKeeper(world!.Trip.View, c.Spells, new VitalsOptions(), c.Log), Prime = Proven };
        world = w;
        Skilled(w);
        Castable(w);
        ReadVitals(w, mana);
        if (stand)
        {
            AllLinesStand(w);
        }
        else
        {
            ArmourBuffLedger.For(w.Trip.Vendor.State).MarkSeeded(); // the count is read, not in doubt: every line is due
        }

        var autopilot = w.Autopilot(new AutopilotOptions());
        autopilot.HomePassManaSkips = rule;
        w.Run(autopilot, _ => w.Lines.Any(l => l.Contains("vitals: needs ", StringComparison.Ordinal)), 400);
        return (w, autopilot);
    }

    /// <summary>The bind and the den's tie proven this session (as <c>AutopilotAuditTests</c>), so the audit at home goes to her pass, not to the lifestone.</summary>
    private static void Proven(Lifestone.Client.Session.Scenarios.Journey.JourneyContext c)
    {
        c.Facts.LifestoneTied = true;
        c.Facts.SetPortalTie(Den, Lifestone.Client.Session.Scenarios.Journey.PortalTie.Tied);
    }

    private static string[] With(ApWorld w, string text) => [.. w.Lines.Where(l => l.Contains(text, StringComparison.Ordinal))];

    /// <summary>
    /// Nothing due: the pass's own reading names 0 lines, the act drops the mana need, and the keeper is asked mana 0% (no top-up dance before the pass). Switched off, the fault comes back as live: the keeper is asked 60% mana with
    /// the same nothing due.
    /// </summary>
    [Fact]
    public void A_home_pass_with_nothing_due_asks_no_mana_first()
    {
        var (w, _) = AtHome(stand: true, rule: true);

        var before = Assert.Single(With(w, AutopilotScenario.HomePassManaPrefix + "check before (m6-home-pass-mana): "));
        Assert.Contains("a pass begun now would cast 0 line(s), by its own choice and its start margin 2700 s; mana 40 of 100 (40%), the station's need 60% mana", before, StringComparison.Ordinal);
        var act = Assert.Single(With(w, AutopilotScenario.HomePassManaPrefix + "act: "));
        Assert.Contains("no line is due or about to be due: the station asks no mana before its pass", act, StringComparison.Ordinal);
        Assert.Contains("check after: its needs read health 0%, stamina 0%, mana 0%", act, StringComparison.Ordinal);
        var needs = Assert.Single(With(w, "vitals: needs "));
        Assert.Contains(Needs0, needs, StringComparison.Ordinal);

        var (off, _) = AtHome(stand: true, rule: false);
        Assert.Empty(With(off, AutopilotScenario.HomePassManaPrefix));
        Assert.Contains(Needs60, Assert.Single(With(off, "vitals: needs ")), StringComparison.Ordinal);
    }

    /// <summary>A line due (no line up, the armour memory seeded): the pass's own reading names lines to cast, and the 60% need stands as before.</summary>
    [Fact]
    public void A_home_pass_with_a_line_due_keeps_its_mana_need()
    {
        var (w, _) = AtHome(stand: false, rule: true);

        var before = Assert.Single(With(w, AutopilotScenario.HomePassManaPrefix + "check before (m6-home-pass-mana): "));
        Assert.DoesNotContain("would cast 0 line(s)", before, StringComparison.Ordinal);
        Assert.Contains("a line is due or about to be due", Assert.Single(With(w, AutopilotScenario.HomePassManaPrefix + "act: the need stands: 60% mana before the pass, as before")), StringComparison.Ordinal);
        Assert.Contains(Needs60, Assert.Single(With(w, "vitals: needs ")), StringComparison.Ordinal);
    }
}
