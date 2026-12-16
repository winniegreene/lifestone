using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The recall-home station's mana need on the way home before a stop (AutopilotScenario.RecallManaMiss): the held drink at the station and the repeated press of Lifestone Recall, under each <c>recall_dance</c> mode. Mana paid
/// casts the recall and asks nothing; unpaid with a Mana Potion held drinks first; unpaid with none presses again and again in <c>on</c> (the default), logs the press in <c>report</c> and fails the station as before in <c>off</c>.
/// The recall is never cast unpaid: ACE refuses a cast whose cost is over the mana held (<c>Player.CalculateManaUsage</c>, <c>Player_Magic.cs</c>).
/// </summary>
public sealed class AutopilotRecallMissTests(ITestOutputHelper output)
{
    private const string Attacker = "Tusker Guard";
    private const uint ManaCurrent = 6;
    private const double WaitSeconds = 40; // sim seconds after the way home begins; every wait here is this one bound

    private ApWorld Climber(int potions)
    {
        var w = new ApWorld(AutopilotRig.Temple, output, atHome: false)
        {
            Spells = new Dictionary<uint, SpellInfo>
            {
                [RecallHome.LifestoneRecallSpell] = WorldActionRig.Spell(RecallHome.LifestoneRecallSpell, SpellType.Boost, SpellFlags.SelfTargeted) with { Name = "Lifestone Recall", BaseMana = 50 },
                [FightScenario.EmergencySpellId] = WorldActionRig.Spell(FightScenario.EmergencySpellId, SpellType.Boost, SpellFlags.SelfTargeted) with { Name = "Drain Health Other I", BaseMana = 10 },
            },
        };
        var r = w.Trip.Vendor.H.R;
        r.Reducer.OnPlayerDescription(
            r.Context,
            new GameEventHeader(WorldActionRig.Player, 90, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Inventory = [.. w.Trip.View.State.Self.Inventory.Pack.Select(e => new ContentDesc(e.Guid, e.ContainerType))], Vitals = [new VitalDesc(1, 100, 0, 0, 100), new VitalDesc(3, 100, 0, 0, 100), new VitalDesc(5, 100, 0, 0, 100)] });
        w.Level(5);
        var book = w.Trip.Vendor.State.Self.Spellbook;
        book.IsKnown = true;
        foreach (var spell in ScrivenerCatalog.Default.Spells.Where(l => l.SpellId != RecallHome.LifestoneRecallSpell))
        {
            book.Learn(spell.SpellId);
        }

        book.Learn(RecallHome.LifestoneRecallSpell);
        w.Factory.RecallNeeds = new RecallHomeStation().Needs;
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "sold=3 bought=2") : null;
        var held = w.Trip.Vendor.State.Self.Inventory.Pack.Any(e => w.Trip.Vendor.State.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == FighterKit.ManaPotionWcid);
        if (potions > 0 && !held)
        {
            w.Trip.Own("Mana Potion", FighterKit.ManaPotionWcid, VendorRig.MiscType, 170, (ushort)potions);
        }

        return w;
    }

    /// <summary>The way home before a stop from a won fight, with a hostile on her every 3 s and her mana pinned: what the station does is read from the log.</summary>
    private ApWorld FinalStop(RecallDanceMode? mode, int potions, uint mana, out AutopilotScenario pilot, double paidAfter = double.NaN, Action<int>? paidSeen = null)
    {
        var w = Climber(potions);
        var autopilot = w.Autopilot(new AutopilotOptions { GroundRules = AutopilotGroundRules.Of("Autopilot-Test.ini", AutopilotSettingsFile.Parse(mode is { } m ? "[Settings]\nrecall_dance = " + m.ToString().ToLowerInvariant() + "\n" : "[Settings]\n").Settings) });
        pilot = autopilot;
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 }, 8000);
        Assert.Equal(AutopilotState.Fight, autopilot.State); // the fight she stops from: the named precondition of every row
        if (potions == 0 && w.Trip.Vendor.State.Self.Inventory.Pack.Any(e => w.Trip.Vendor.State.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == FighterKit.ManaPotionWcid))
        {
            w.SetHeld(FighterKit.ManaPotionWcid, 0); // none held when the way home asks: the start's own buy is not this test's subject
        }

        var raw = w.Trip.Vendor.R;
        byte sequence = 0;
        autopilot.RequestStop("test");
        var travelAt = double.NaN;
        var next = 0.0;
        var paidTold = false;
        var answered = 0;
        w.Run(
            autopilot,
            a => !double.IsNaN(travelAt) && w.Now >= travelAt + WaitSeconds,
            4000,
            a =>
            {
                travelAt = double.IsNaN(travelAt) && a.State == AutopilotState.Travel ? w.Now : travelAt;
                if (a.RecallPressesSent != answered)
                {
                    answered = a.RecallPressesSent;
                    raw.Server((p, seq) => AceWireWriters.UseDone(p, seq, 0x0401)); // ACE's YouDontHaveEnoughManaToCast for each press sent (Player_Magic.cs): nothing is taken, the next press may land
                }

                if (w.Now >= next && (double.IsNaN(travelAt) || w.Now < travelAt + WaitSeconds - 10))
                {
                    next = w.Now + 3;
                    var paid = !double.IsNaN(paidAfter) && !double.IsNaN(travelAt) && w.Now >= travelAt + paidAfter;
                    if (paid && !paidTold)
                    {
                        paidTold = true;
                        paidSeen?.Invoke(autopilot.RecallPressesSent);
                    }

                    raw.Raw(AceWireWriters.PrivateUpdatePropertyInt(++sequence, CombatModes.Property, CombatModes.Magic)); // the scripted world holds no wand to switch with: she stands in the magic stance the fight left her in
                    raw.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(++sequence, ManaCurrent, paid ? 100u : mana)); // pinned from the stop's ask, so the station reads it as it begins
                    raw.Server((p, seq) => AceM3Writers.DefenderNotification(p, seq, Attacker, 4, 0.1, 1, 4, false, 0));
                }
            });
        Assert.False(double.IsNaN(travelAt), "the way home before the stop began");
        return w;
    }

    private static bool Line(ApWorld w, string part) => w.Lines.Any(l => l.Contains(part, StringComparison.Ordinal));

    /// <summary>
    /// The miss across modes and mana: paid, unpaid with a potion held, unpaid with none. The drink is the same in every mode (it is the station's own). With nothing to drink, <c>on</c> presses Lifestone Recall again and again, never a
    /// fight-back (the owner, 2026-12-09), <c>report</c> says what it would press and <c>off</c> fails the station as before. The scripted world's potion never raises her mana, so under <c>on</c> the drink's failed check ends in the press.
    /// The scripted server answers each press with ACE's not-enough-mana UseDone (0x0401, <c>Player_Magic.cs</c>): each refusal is answered by the next press, 0.25 s on (<see cref="ManaWayOut.RecallPressSeconds"/>), 4 a second at most.
    /// </summary>
    [Theory]
    [InlineData(RecallDanceMode.Off, 1, 100u, false, false, false)]
    [InlineData(RecallDanceMode.Report, 1, 100u, false, false, false)]
    [InlineData(RecallDanceMode.On, 1, 100u, false, false, false)]
    [InlineData(RecallDanceMode.Off, 1, 5u, true, false, false)]
    [InlineData(RecallDanceMode.Report, 1, 5u, true, false, true)]
    [InlineData(RecallDanceMode.On, 1, 5u, true, true, false)]
    [InlineData(RecallDanceMode.Off, 0, 5u, false, false, false)]
    [InlineData(RecallDanceMode.Report, 0, 5u, false, false, true)]
    [InlineData(RecallDanceMode.On, 0, 5u, false, true, false)]
    [InlineData(null, 0, 5u, false, true, false)] // no recall_dance line: the default is on
    public void The_way_home_before_a_stop_answers_an_unpaid_recall_by_the_recall_dance_mode(RecallDanceMode? mode, int potions, uint mana, bool drinks, bool presses, bool reportLine)
    {
        var w = FinalStop(mode, potions, mana, out var pilot);

        Assert.Equal(drinks, Line(w, "the recall-home station's drink: check before"));
        Assert.False(Line(w, "she fights back (M5 D88), then the way home resumes") && Line(w, "the recall-home station's need mana does not hold"));
        Assert.Equal(reportLine, Line(w, "recall_dance is report, so the station's failure stands as before"));
        if (presses)
        {
            Assert.InRange(pilot.RecallPressesSent, 10, (int)(ManaWayOut_PressesPerSecondMax * WaitSeconds)); // paced, not flooding, and not stopping after a refusal
            Assert.True(Line(w, "way out: Lifestone Recall press 1: check after: Refused NotEnoughMana") || Line(w, "way out: Lifestone Recall press 1: check after"));
        }
        else
        {
            Assert.Equal(0, pilot.RecallPressesSent);
        }

        if (mana >= 50)
        {
            Assert.DoesNotContain(w.Lines, l => l.Contains("precondition:mana", StringComparison.Ordinal));
            Assert.Contains("recall-home", Kinds(w));
        }
    }

    private const double ManaWayOut_PressesPerSecondMax = 1 / ManaWayOut.RecallPressSeconds;

    /// <summary>The presses stop when the mana pays: after 12 s the mana is 100, the station starts and no press is sent after that.</summary>
    [Fact]
    public void The_presses_stop_when_the_mana_pays_and_the_recall_station_starts()
    {
        var atPaid = -1;
        var w = FinalStop(RecallDanceMode.On, 0, 5u, out var pilot, paidAfter: 12, paidSeen: n => atPaid = n);

        Assert.True(atPaid >= 20, "pressed while the mana was short: " + atPaid);
        Assert.InRange(pilot.RecallPressesSent - atPaid, 0, 2); // at most the press in flight when the mana came
        Assert.Contains("recall-home", Kinds(w));
    }
}
