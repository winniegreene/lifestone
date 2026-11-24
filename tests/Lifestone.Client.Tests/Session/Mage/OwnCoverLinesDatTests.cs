using DatReaderWriter.Enums;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The owner's ruling of 2026-11-22 against the retail dats: the eight lines of the bot's she now recasts herself (<see cref="OwnCoverLines"/>) are lines of her profile, each id's name, power and duration the SpellTable's
/// (0x0E00000E), the school each line's, and each a beneficial self spell.
/// </summary>
public sealed class OwnCoverLinesDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [Fact]
    public void Her_profile_holds_the_bots_eight_other_lines_in_its_order()
    {
        foreach (var name in OwnCoverLines.Names)
        {
            var line = BuffProfiles.Climber.LineNamed(name);
            Assert.NotNull(line);
            Assert.True(line!.ByPlay, name); // cast only at the levels her book holds
            Assert.Contains(name, BuffProfiles.Climber.BuffOrder.Select(l => l.Name));
        }
    }

    [RequiresDatsFact]
    public void Every_line_is_the_SpellTables_in_name_power_duration_and_school()
    {
        var table = SpellTableData.Load(fixture.Dats).Spells;
        foreach (var line in OwnCoverLines.Lines)
        {
            Assert.Equal(8, line.Spells.Count);
            foreach (var spell in line.Spells)
            {
                var info = table[spell.Id];
                output.WriteLine($"{spell.Id} {info.Name}: power {info.Power}, {info.Duration} s, school {info.School}, flags {info.Flags}");
                Assert.Equal((spell.Name, spell.Power, spell.DurationSeconds), (info.Name, info.Power, info.Duration));
                Assert.Equal(line.School, info.School);
                Assert.True((info.Flags & SpellFlags.Beneficial) != 0 && (info.Flags & SpellFlags.SelfTargeted) != 0, info.Name);
            }
        }
    }
}
