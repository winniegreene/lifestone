using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The rung change's way-out mana need is what its route casts, not a flat 20% (Qwinnie, level 68, 2026-12-09 09:35:55 UTC, <c>cache/m6/sprint/run-fresh-m6r7g/step3-levelup.log</c>: mana 76 of 391, 19.4%, the keeper
/// ready, then <c>autopilot recovery after travel:precondition:mana</c> for a route, <c>by-facility-hub-barracks</c>, that casts nothing). Here the route is the Temple's by Fort Tethana from Holtburg, which ties the entry with Primary
/// Portal Tie; the tie's cost is set in the spell table, her mana is 19 of 100.
/// </summary>
public sealed class TravelRouteManaTests(ITestOutputHelper output)
{
    private const uint TieSpell = DenTravelStation.PortalTieSpell;

    private const string Warning = "the rung-change station's mana need (20%) is not met";

    /// <summary>A climber at home with the book holding the tie and Lifestone Recall, the tie's cost <paramref name="tieMana"/>, and mana 19 of 100.</summary>
    private ApWorld World(uint tieMana, int level, bool untrainedConversion = false)
    {
        var w = new ApWorld(Temple, output) { Prime = c => { c.Facts.LifestoneTied = true; c.Facts.SetPortalTie(Temple, PortalTie.Untied); } };
        w.OwnKit();
        w.Trip.Vendor.State.Self.Name = MageTemplate.ClimberName;
        w.Trip.Vendor.State.Policy = Policies.Climber();
        var r = w.Trip.Vendor.H.R;
        byte sequence = 200;
        foreach (var id in (uint[])[MageTemplate.ManaConversion])
        {
            r.Reducer.OnPrivateUpdate(r.Context, new PrivateUpdateMsg(PrivateUpdateKind.Skill, ++sequence, id, 0, default, default, new SkillDesc(id, (ushort)(untrainedConversion ? 0 : 300), 1, untrainedConversion ? 1u : 3u, 0, 0, 0, 0.0)));
        }

        w.Level(level);
        w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(1, 6, 19));
        w.Trip.Vendor.R.Tick();
        var book = w.Trip.Vendor.State.Self.Spellbook;
        book.IsKnown = true;
        book.Learn(RecallHome.LifestoneRecallSpell);
        book.Learn(TieSpell);
        var table = new Dictionary<uint, SpellInfo>(w.Trip.Context().Spells)
        {
            [TieSpell] = WorldActionRig.Spell(TieSpell, SpellType.Enchantment) with { Name = "Primary Portal Tie", School = MagicSchool.ItemEnchantment, BaseMana = tieMana },
            [RecallHome.LifestoneRecallSpell] = WorldActionRig.Spell(RecallHome.LifestoneRecallSpell, SpellType.Enchantment) with { Name = "Lifestone Recall", School = MagicSchool.CreatureEnchantment, BaseMana = 40 },
        };
        w.Spells = table;
        return w;
    }

    private (ApWorld World, AutopilotScenario Autopilot) AtTheTravelStation(uint tieMana, int level)
    {
        var w = World(tieMana, level);
        ScriptedRung(w);
        w.Factory.ScriptedNeeds = spec => spec.Kind == StationKinds.RungChange ? RungChangeStation.NeedsOf(RungChangeStation.ParseDirection(spec.Arguments.GetValueOrDefault(RungChangeStation.DirectionArgument))) : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, _ => w.Lines.Any(l => l.Contains("-> buff (cycle ", StringComparison.Ordinal))); // the start's supply trip refills her bars: read her mana again at the buff station
        w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(2, 6, 19));
        w.Trip.Vendor.R.Tick();
        w.Run(autopilot, a => a.State == AutopilotState.Fight || w.Lines.Any(l => l.Contains("precondition:mana", StringComparison.Ordinal)), 2000);
        return (w, autopilot);
    }

    private static void ScriptedRung(ApWorld w) =>
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.RungChange)
            {
                return null;
            }

            var arrival = w.Ground.ArrivalDestination().Location.Position;
            return new ScriptedRun(spec.Name, _ => { w.Trip.Vendor.StandAt(arrival.CellId, arrival.Local); return ScenarioStatus.Succeeded; }, () => $"ground={w.Ground.Key} ok=yes fail=none direction=out");
        };

    private static string[] With(ApWorld w, string text) => [.. w.Lines.Where(l => l.Contains(text, StringComparison.Ordinal))];

    /// <summary>A route that casts the tie for 15 mana, with 19 held: the miss of the flat 20% is a named warning and the station runs.</summary>
    [Fact]
    public void A_level_68_climber_holding_the_routes_cost_goes_on_warned_with_the_spell_named()
    {
        var (w, autopilot) = AtTheTravelStation(tieMana: 15, level: 68);

        Assert.DoesNotContain(w.Lines, l => l.Contains("precondition:mana", StringComparison.Ordinal));
        var warning = Assert.Single(With(w, Warning));
        Assert.Contains("Primary Portal Tie (15 mana)", warning, StringComparison.Ordinal);
        Assert.Contains("she goes on", warning, StringComparison.Ordinal);
        Assert.Equal(AutopilotState.Fight, autopilot.State);
    }

    /// <summary>The same route with the tie costing 30 against 19 held: a real shortfall keeps today's stop, and names the spell and its cost.</summary>
    [Fact]
    public void A_level_68_climber_under_the_routes_cost_keeps_the_stop_naming_the_spell()
    {
        var (w, autopilot) = AtTheTravelStation(tieMana: 30, level: 68);

        Assert.Empty(With(w, Warning));
        var stop = Assert.Single(With(w, "station's need mana does not hold"));
        Assert.Contains("Primary Portal Tie (30 mana)", stop, StringComparison.Ordinal);
        Assert.NotEqual(AutopilotState.Fight, autopilot.State);
    }

    /// <summary>Under level 36 with Mana Conversion untrained she may lie down, so the rule does not go on whatever the route costs.</summary>
    [Fact]
    public void A_level_20_mage_without_mana_conversion_is_not_let_go_on()
    {
        var w = World(tieMana: 15, level: 20, untrainedConversion: true);
        var state = w.Trip.Vendor.State;

        Assert.False(StationPreconditions.RouteManaMissGoesOn(RungChangeStation.StationName, "mana", state, 15));
        w.Level(68);
        Assert.False(StationPreconditions.RouteManaMissGoesOn(RungChangeStation.StationName, "mana", state, 30)); // 19 held: short
        Assert.True(StationPreconditions.RouteManaMissGoesOn(RungChangeStation.StationName, "mana", state, 15));
        Assert.False(StationPreconditions.RouteManaMissGoesOn(RungChangeStation.StationName, "mana", state, null)); // the route is not known: today's answer
        Assert.False(StationPreconditions.RouteManaMissGoesOn("buff", "mana", state, 15));
    }
}
