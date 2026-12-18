using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>Where she stands for the bot's round (<see cref="BuffBotStation.StandMetres"/>) is within every spell's reach of the bot, against the retail dats' SpellTable.</summary>
public sealed class BuffBotStandDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>The bot's Creature Enchantment and Life Magic as ACE's range reads them: init 10 plus 226 ranks (a read-only SELECT of <c>biota_properties_skill</c> for 0x5000010C, types 31 and 33, 2026-11-22).</summary>
    private const int BotSkill = 236;

    /// <summary>ACE's cap on a player's spell range (<c>Player.MaxRadarRange_Outdoors</c>, Player.cs 74 @95ef426d).</summary>
    private const double Cap = 75;

    [RequiresDatsFact]
    public void Every_line_of_every_profile_reaches_where_she_stands()
    {
        var table = SpellTableData.Load(fixture.Dats).Spells;
        foreach (var profile in BuffBotWire.Profiles)
        {
            foreach (var line in profile.Lines)
            {
                var info = table[line.SpellId];
                var reach = Math.Min(info.BaseRangeConstant + (BotSkill * info.BaseRangeMod), Cap); // Player_Magic.cs 490-505 @95ef426d
                output.WriteLine($"{profile.Key} {line.SpellId} {info.Name}: {info.BaseRangeConstant} + {BotSkill} x {info.BaseRangeMod} = {reach} m");
                Assert.True(reach >= BuffBotStation.StandMetres, $"{info.Name} reaches {reach} m, short of {BuffBotStation.StandMetres} m");
            }
        }
    }
}
