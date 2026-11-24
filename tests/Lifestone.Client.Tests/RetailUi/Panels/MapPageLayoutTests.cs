using System.Globalization;
using System.Text;
using Lifestone.Data.Checkout;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The map page's templates (panel 16; docs/retail-ui.md section 23.15): the element <c>gmMapUI::PostInit</c> (11.6096 0x004A1FA0) makes for each town note (the map's tooltip template, enum property 0x47 and
/// layout property 0x48 of the map button 0x100001EC) and the house marker's tooltip template are dumped to <c>cache/map/</c> (gitignored; derived from the dats, never committed), with the page's subtree beside
/// them in <c>cache/m3/2-2/layout-16.txt</c> (<see cref="PanelLayoutDumpTests"/>).
/// </summary>
public sealed class MapPageLayoutTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static string CacheFolder()
    {
        var root = CheckoutLocator.EnclosingCheckouts(AppContext.BaseDirectory).FirstOrDefault()
            ?? throw new InvalidOperationException("TODO(panel-layout-dump): the test is not running inside a checkout");
        return Path.Combine(root, "cache", "map");
    }

    [RequiresLocalDatsTheory]
    [InlineData(0x21000026u, 0x100001F0u, "template-note.txt")]
    [InlineData(0x21000041u, 0x10000398u, "template-house-tooltip.txt")]
    [InlineData(0x21000025u, 0x100001E7u, "template-house-line.txt")]
    public void A_map_page_template_is_a_top_level_element_of_its_layout_and_is_dumped(uint layoutId, uint elementId, string file)
    {
        var layouts = new UiLayouts(fixture.Dats);
        var layout = layouts.GetLayout(layoutId);
        Assert.True(layout.Elements.TryGetValue(elementId, out var desc), $"element 0x{elementId:X8} is not a top-level element of layout 0x{layoutId:X8}");
        var folder = CacheFolder();
        Directory.CreateDirectory(folder);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"# layout 0x{layoutId:X8} element 0x{elementId:X8}: the template, resolved (derived from the retail dats; never committed)\n");
        PanelLayoutDumpTests.Dump(layouts, desc, 0, text);
        File.WriteAllText(Path.Combine(folder, file), text.ToString());
    }
}
