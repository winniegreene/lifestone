using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.ServerTools;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The owner's ruling of 2026-11-23 on the autopilot (<c>AutopilotScenario.BuffBot.cs</c>, <c>SelfBuffSync</c>): at home in Holtburg on the level up job, with every spell of the bot's in her own book at level VII and her
/// skills landing them, no stop at the bot is planned and the switch is said once; one line a level short and the stop is made as before. The stations are scripted, as in <c>AutopilotBuffBotTests</c>.
/// </summary>
public sealed class AutopilotSelfBuffTests(ITestOutputHelper output)
{
    private static AutopilotOptions LevelUp => new() { Job = AutopilotJob.LevelUp, Minutes = 30, LadderQuests = false };

    /// <summary>A mage of level 10 at Holtburg's lifestone whose book holds level VII of each of her lines under the bot's (less <paramref name="without"/>), on a table with the bot's spells in their lines' categories.</summary>
    private (ApWorld World, Func<bool> BotOn) AtHome(string? without = null)
    {
        var w = new ApWorld("holtburg-outskirts", output, atHome: true);
        w.Level(10);
        w.OwnKit();
        var state = w.Trip.Vendor.State;
        var q = state.Self.Qualities;
        foreach (var id in new[] { MageTemplate.CreatureEnchantment, MageTemplate.ItemEnchantment, MageTemplate.LifeMagic, MageTemplate.WarMagic })
        {
            q.Skills[id] = new SkillDesc(id, 300, 1, 3u, 0, 10u, 0, 0); // specialised, 300 ranks: over the 316 that power 300 asks at the 0.75 bar (GearCasts.Chance)
        }

        var table = new Dictionary<uint, SpellInfo>();
        state.Self.Spellbook.IsKnown = true;
        var category = 1000u;
        foreach (var bot in BuffBotWire.All.Lines)
        {
            var her = BuffProfiles.Climber.LineNamed(bot.Line)!;
            category++;
            foreach (var spell in her.Spells)
            {
                table[spell.Id] = WorldActionRig.Spell(spell.Id, SpellType.Enchantment, SpellFlags.Beneficial | SpellFlags.SelfTargeted) with { Name = spell.Name, School = her.School, Power = spell.Power, Category = category, Duration = spell.DurationSeconds };
            }

            table[bot.SpellId] = WorldActionRig.Spell(bot.SpellId, SpellType.Enchantment, SpellFlags.Beneficial) with { Name = bot.Spell, School = her.School, Power = 300, Category = category, Duration = 3600 };
            if (her.Name != without)
            {
                state.Self.Spellbook.Learn(her.Spells[6].Id);
            }
        }

        w.Spells = table;
        w.Factory.Script = spec => spec.Kind is StationKinds.BuffBot or StationKinds.Buff or StationKinds.Logistics ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "scripted") : null;
        JourneyContext? context = null;
        w.Prime = c => context = c;
        return (w, () => context!.Facts.BuffBotOn!());
    }

    private static ScenarioStatus ToTheFight(ApWorld w, AutopilotScenario run) => w.Run(run, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ => AnswerWieldsAndModes(w));

    [Fact]
    public void With_every_spell_of_the_bots_hers_no_stop_is_planned_and_the_switch_is_said_once()
    {
        var (w, botOn) = AtHome();
        var run = w.Autopilot(LevelUp);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.DoesNotContain(w.Factory.Made, m => m.Kind == StationKinds.BuffBot);
        Assert.Contains(w.Factory.Made, m => m.Kind == StationKinds.Buff); // her own pass at home
        Assert.False(botOn()); // the trip's stop, the fee's reserve and the death's rearm read this
        Assert.True(run.SelfBuffsOn);
        Assert.Single(w.Lines, l => l == "buff: she casts every spell the bot does (28 of 28): the bot is no longer visited for buffs");
        Assert.Contains(w.Lines, l => l == "buff bot: she casts every spell the bot does: her own pass alone, wherever she is (the owner, 2026-11-23)");
        var cover = BuffBotCover.For(w.Trip.Vendor.State);
        Assert.True(cover.SelfBuffs);
        Assert.False(cover.On);

        var said = AutopilotPlain.SelfBuffsOn(28);
        Assert.Null(AutopilotPlain.Jargon(said));
        Assert.Contains(Enumerable.Range(0, run.Story.Count).Select(i => run.Story.Back(i).Text), t => t == said);
    }

    [Fact]
    public void One_line_a_level_short_keeps_the_stop_as_before_and_names_the_line()
    {
        var (w, botOn) = AtHome(without: "Mana Renewal Self");
        var run = w.Autopilot(LevelUp);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Contains(w.Factory.Made, m => m.Kind == StationKinds.BuffBot);
        Assert.True(botOn());
        Assert.False(run.SelfBuffsOn);
        var line = Assert.Single(w.Lines, l => l.StartsWith("buff: she does not cast every spell the bot does (27 of 28): ", StringComparison.Ordinal));
        Assert.Contains("missing: Mana Renewal Self (Battlemage's Boon): level-short: her book holds no spell of its family", line, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("buff: she casts every spell the bot does", StringComparison.Ordinal));
        Assert.False(BuffBotCover.For(w.Trip.Vendor.State).SelfBuffs);
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.SelfBuffsOff(27, 28)));
    }
}
