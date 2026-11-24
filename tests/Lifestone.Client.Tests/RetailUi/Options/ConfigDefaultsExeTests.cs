using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Options;

/// <summary>
/// The Config tab's Defaults values and the interface volume's start value against the user's own 11.6096 <c>acclient.exe</c> beside the dats (docs/retail-ui.md section 21.8.1): the table holds the 11.4186
/// decompile's values, and the exe's pushes at the rows' sites must equal them. Only equality is asserted, so nothing read from the exe is in the repository.
/// </summary>
public sealed class ConfigDefaultsExeTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [Fact]
    public void Every_option_row_names_the_11_6096_site_of_its_defaults_value()
    {
        var options = ConfigPageRules.Rows.Where(static r => r.Kind is not (ConfigRowKind.Header or ConfigRowKind.Separator)).ToList();
        Assert.Equal(ConfigPageRules.OptionCount, options.Count(static r => r.DefaultAt is not null));
        Assert.All(options.Where(static r => r.Kind == ConfigRowKind.ToggleSlider), static r => Assert.NotNull(r.SliderDefaultAt));
        Assert.Equal(ConfigPageRules.OptionCount + 3, ConfigPageRules.DefaultSites.Count);
        Assert.Equal(ConfigPageRules.DefaultSites.Count, ConfigPageRules.DefaultSites.Select(static s => s.Address).Distinct().Count());

        // Every site lies inside gmConfigUI::InitOptions (11.6096 0x0049E680 to the next function, 0x0049EAA0).
        Assert.All(ConfigPageRules.DefaultSites, static s => Assert.InRange(s.Address, 0x0049E680u, 0x0049EAA0u));
    }

    [RequiresLocalDatsFact]
    public void The_users_11_6096_exe_pushes_the_same_defaults_and_keeps_the_same_interface_volume_start()
    {
        var exe = Path.Combine(fixture.Dats.Directory, RetailMapNotes.ExeFileName);
        if (!File.Exists(exe))
        {
            return; // no exe beside the dats: RetailExeValuesTests covers the reader's refusal
        }

        var interfaceStart = new ExeValueSite(PreferenceTable.InterfaceVolumeStartAt, ExeValueKind.Data32);
        var read = RetailExeValues.Read(exe, [.. ConfigPageRules.DefaultSites, interfaceStart]);
        Assert.Null(read.Problem);
        foreach (var row in ConfigPageRules.Rows.Where(static r => r.DefaultAt is not null))
        {
            Assert.True(Bits(row.Default!) == read.Value(row.DefaultAt!.Value.Address), $"{row.Preference}: the table's Defaults value differs from the 11.6096 push at 0x{row.DefaultAt!.Value.Address:X8}");
            if (row.SliderDefaultAt is { } slider)
            {
                Assert.True(Bits(row.SliderDefault) == read.Value(slider.Address), $"{row.SliderPreference}: the table's Defaults value differs from the 11.6096 push at 0x{slider.Address:X8}");
            }
        }

        Assert.Equal(PreferenceTable.Find("Sound.InterfaceSoundVolume")!.Start, read.Float(PreferenceTable.InterfaceVolumeStartAt));
    }

    private static uint Bits(object value) => value switch
    {
        bool b => b ? 1u : 0u,
        float f => BitConverter.SingleToUInt32Bits(f),
        uint u => u,
        _ => throw new InvalidOperationException($"a Defaults value of type {value.GetType().Name}"),
    };
}
