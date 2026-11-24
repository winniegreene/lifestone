using Lifestone.Data.Dat;
using Lifestone.Data.Ui;

namespace Lifestone.Data.Tests.Ui;

/// <summary>
/// What the user's layouts hold for two pieces of retail's interface that the end-of-retail client never shows or that Lifestone skips (docs/retail-ui.md section 18 and section 21.2): the movies, and the
/// classic status bar with the indicator bar inside it.
/// </summary>
public sealed class RetailScreensDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint IntroEnum = 0x10000002;
    private const uint IntroLayout = 0x21000001;
    private const uint StatusBarEnum = 0x10000014;
    private const uint IndicatorsEnum = 0x10000016;
    private const uint EpilogueEnum = 0x10000037;
    private const uint EpilogueField = 0x10000399;

    private DatSet Dats => fixture.Dats;

    [RequiresLocalDatsFact]
    public void The_only_movies_are_the_intros_two()
    {
        var layouts = new UiLayouts(Dats);
        Assert.True(layouts.TryResolveLayoutEnum(IntroEnum, out var intro));
        Assert.Equal(IntroLayout, intro);

        var movies = new List<(uint Layout, uint Element, uint State, string File)>();
        foreach (var id in layouts.LayoutIds)
        {
            foreach (var element in layouts.GetLayout(id).AllElements())
            {
                movies.AddRange(element.Media.OfType<UiMovieMedia>().Select(m => (id, element.ElementId, 0u, m.FileName)));
                movies.AddRange(element.States.SelectMany(s => s.Value.Media.OfType<UiMovieMedia>().Select(m => (id, element.ElementId, s.Key, m.FileName))));
            }
        }

        // The Turbine logo, then two splash images, then the Throne of Destiny movie; retail skips a movie whose file does not open (MD_Data_Movie::Update).
        Assert.Equal(
            [(IntroLayout, 0x10000434u, 0x10000038u, "turbine_logo_ac.avi"), (IntroLayout, 0x10000444u, 0x1000003Eu, "AC-ThroneOfDestiny.avi")],
            movies.OrderBy(static m => m.Element));
    }

    [RequiresLocalDatsFact]
    public void The_epilogue_s_field_is_in_the_dats_and_plays_no_movie()
    {
        // gmEpilogueUI::gmEpilogueUI (11.4186 0x004E9B00; not in the 11.6096 map) makes the root 0x10000399 from layout enum 0x10000037; ListenToElementMessage (11.6096 0x004EA8D0) closes on its message 0x10000002.
        var layouts = new UiLayouts(Dats);
        Assert.True(layouts.TryResolveLayoutEnum(EpilogueEnum, out var epilogue));
        var elements = layouts.GetLayout(epilogue).AllElements().ToList();
        Assert.Contains(elements, static e => e.ElementId == EpilogueField);
        Assert.DoesNotContain(elements, static e => e.Media.OfType<UiMovieMedia>().Any() || e.States.Values.Any(static s => s.Media.OfType<UiMovieMedia>().Any()));
    }

    [RequiresLocalDatsFact]
    public void The_status_bar_is_a_plain_bar_around_the_indicator_bar_that_holds_the_only_portal_storm_indicator()
    {
        var layouts = new UiLayouts(Dats);
        Assert.True(layouts.TryResolveLayoutEnum(StatusBarEnum, out var statusBar));
        Assert.True(layouts.TryResolveLayoutEnum(IndicatorsEnum, out var indicators));
        Assert.Equal((0x21000013u, 0x21000015u), (statusBar, indicators));

        // A plain field 800 by 28 (type 3, no class of its own for a controller) with two children: a template of layout 0x21000014 and the indicator bar.
        var root = Assert.Single(layouts.GetLayout(statusBar).Elements.Values);
        Assert.Equal((0x100000E2u, 3u, 800, 28), (root.ElementId, root.Type, root.Box.Width, root.Box.Height));
        Assert.Equal(
            [(0x100000E3u, 0x21000014u, 0x100000E5u), (0x100000E4u, indicators, 0x100000F0u)],
            root.Children.Values.Select(static c => (c.ElementId, c.BaseLayout, c.BaseElement)).OrderBy(static c => c.ElementId));

        // The portal storm indicator (class 0x10000005) is in the indicator bar and nowhere else.
        var storms = layouts.LayoutIds.SelectMany(id => layouts.GetLayout(id).AllElements().Where(static e => e.Type == 0x10000005).Select(e => (id, e.ElementId))).ToArray();
        Assert.Equal([(indicators, 0x100000F1u)], storms);
    }
}
