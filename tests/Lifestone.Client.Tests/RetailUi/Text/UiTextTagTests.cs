using DatReaderWriter.DBObjs;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Data.Dat;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Text;

/// <summary>
/// Retail's text tags (docs/retail-ui.md section 21.2.1): <c>TextTagFactory::MakeTag</c> and <c>TextTag::ParseEndTag</c> over a synthetic EnumMapper 0x18 shaped as the dats' (0x10000001 Tell; its
/// base 1 DID, 2 IID, 3 IIDEnum, 4 IIDString), and the text element's scan, pre-parsed text and click.
/// </summary>
public sealed class UiTextTagTests
{
    private const string BobTag = "<Tell:IIDString:1342177281:Bob>";

    // The same tag as TextTag::BuildStartTag writes it back: the id as 0x%08X.
    private const string BobTagRebuilt = "<Tell:IIDString:0x50000001:Bob>";

    internal static EnumMapperNames Names()
    {
        var tags = new EnumMapper { BaseEnumMap = 0x22000031 };
        tags.IdToStringMap[0x10000001] = "Tell";
        var formats = new EnumMapper();
        formats.IdToStringMap[0] = "Invalid";
        formats.IdToStringMap[1] = "DID";
        formats.IdToStringMap[2] = "IID";
        formats.IdToStringMap[3] = "IIDEnum";
        formats.IdToStringMap[4] = "IIDString";
        var mappers = new Dictionary<uint, EnumMapper> { [0x22000020] = tags, [0x22000031] = formats };
        return new EnumMapperNames(e => e == 0x18 ? 0x22000020u : null, did => mappers.GetValueOrDefault(did));
    }

    [Fact]
    public void A_tell_tag_parses_into_its_type_format_id_and_name()
    {
        Assert.True(UiTextTagParser.TryMakeTag(BobTag, Names(), out var tag));
        Assert.Equal(0x10000001u, tag!.Type);
        Assert.Equal(4u, tag.Format);
        Assert.Equal(0x50000001u, tag.Id);
        Assert.Equal("Bob", tag.Text);
        Assert.Equal(BobTag, tag.StartText);
        Assert.True(UiTextTagParser.TryMakeTag("<tell:iidstring:5:x>", Names(), out _)); // the names are compared case-blind
    }

    [Theory]
    [InlineData("<Tell IIDString 1:Bob>")]
    [InlineData("<Shout:IIDString:1:Bob>")]
    [InlineData("<Tell:IIDString:abc:Bob>")]
    [InlineData("<Tell:IIDString:1:>")]
    [InlineData("<Tell:IIDString:1:Bob")]
    [InlineData("<3>")]
    public void A_malformed_candidate_is_no_tag(string candidate) => Assert.False(UiTextTagParser.TryMakeTag(candidate, Names(), out _));

    [Fact]
    public void An_end_tag_ends_only_its_own_type()
    {
        UiTextTagParser.TryMakeTag(BobTag, Names(), out var tag);
        Assert.True(UiTextTagParser.IsEndTag("<\\Tell>", tag!, Names()));
        Assert.False(UiTextTagParser.IsEndTag("<\\IID>", tag!, Names()));
        Assert.Equal("<\\Tell>", UiTextTagParser.BuildEndTag(tag!, Names()));
    }

    // TextTag_IIDEnum::ParseStartTag (11.6096 0x00479030) and BuildStartTagData (0x00478F90): the id up to the first ':' as wcstoul reads it, then an enum name EnumMapper 0x18 knows (its base
    // map included, compared case-blind); the rebuilt tag writes the id in hex and the enum's own name.
    [Theory]
    [InlineData("<Tell:IIDEnum:5:IID>", 5u, 2u, "<Tell:IIDEnum:0x00000005:IID>")]
    [InlineData("<tell:iidenum:0x50000001:tell>", 0x50000001u, 0x10000001u, "<Tell:IIDEnum:0x50000001:Tell>")]
    [InlineData("<Tell:IIDEnum:010:iidstring>", 8u, 4u, "<Tell:IIDEnum:0x00000008:IIDString>")]
    [InlineData("<Tell:IIDEnum:0:Invalid>", 0u, 0u, "")] // a parse with the enum 0 is a tag, but BuildStartTagData refuses it, so nothing is written back
    public void An_iidenum_tag_parses_its_id_and_enum_and_is_rebuilt_with_the_enums_name(string candidate, uint id, uint value, string rebuilt)
    {
        Assert.True(UiTextTagParser.TryMakeTag(candidate, Names(), out var tag));
        Assert.Equal((3u, id, value, string.Empty), (tag!.Format, tag.Id, tag.Enum, tag.Text));
        Assert.Equal(rebuilt, UiTextTagParser.BuildStartTag(tag, Names()));
    }

    [Theory]
    [InlineData("<Tell:IIDEnum:1:2>")] // the enum is a name, not a number
    [InlineData("<Tell:IIDEnum:1:Nothing>")]
    [InlineData("<Tell:IIDEnum:1:>")]
    [InlineData("<Tell:IIDEnum::IID>")]
    [InlineData("<Tell:IIDEnum:x:IID>")]
    [InlineData("<Tell:IIDEnum:5>")]
    [InlineData("<Tell:IIDEnum:1:IID:2>")] // the rest after the first ':' is the name, colon and all
    public void A_malformed_iidenum_is_no_tag(string candidate) => Assert.False(UiTextTagParser.TryMakeTag(candidate, Names(), out _));

    [Fact]
    public void An_iidenum_tag_tags_its_glyphs_and_a_click_on_one_has_no_listener_and_is_noted_once()
    {
        var scene = Create();
        scene.Text.SetText("<Tell:IIDEnum:7:IID>Item<\\Tell> here");
        Assert.Equal("Item here", scene.Text.Text);
        Assert.Equal(2u, scene.Text.Glyphs.Glyphs[0].Tag!.Enum);
        Assert.Equal("<Tell:IIDEnum:0x00000007:IID>Item<\\Tell> here", scene.Text.PreParsedText);

        var clicks = new List<UiTextTag>();
        scene.Manager.TextTagClicked += (tag, _) => clicks.Add(tag);
        scene.Text.MouseDown(3, 5, UiMouseActions.Left);
        scene.Text.MouseUp(3, 5, UiMouseActions.Left);
        Assert.Empty(clicks); // ECM_UI::SendNotice_TextTag_IIDEnumClick has no listener in retail
        var log = (RecordingLogSink)scene.Manager.Services.Log;
        Assert.Single(log.Entries, e => e.Message.Contains("IIDEnum", StringComparison.Ordinal));
    }

    [Fact]
    public void A_tag_draws_nothing_and_its_glyphs_carry_it_in_the_tag_colour()
    {
        var scene = Create();
        scene.Text.SetText(BobTag + "Bob<\\Tell> says, \"<3\"");

        Assert.Equal("Bob says, \"<3\"", scene.Text.Text);
        var glyphs = scene.Text.Glyphs.Glyphs;
        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal("Bob", glyphs[i].Tag!.Text));
        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(0xFF00B200u, glyphs[i].Color.ToColor32()));
        Assert.Null(glyphs[3].Tag);
        Assert.Equal(0xFFFFFFFFu, glyphs[3].Color.ToColor32());
        Assert.Equal(BobTagRebuilt + "Bob<\\Tell> says, \"<3\"", scene.Text.PreParsedText);
    }

    [Fact]
    public void An_open_tag_closes_at_the_next_candidate_whatever_it_is_and_one_never_closed_tags_the_rest()
    {
        var scene = Create();
        scene.Text.SetText(BobTag + "a<x>b");
        Assert.Equal("ab", scene.Text.Text);
        Assert.NotNull(scene.Text.Glyphs.Glyphs[0].Tag);
        Assert.Null(scene.Text.Glyphs.Glyphs[1].Tag);

        scene.Text.SetText(BobTag + "Bob rest");
        Assert.All(scene.Text.Glyphs.Glyphs, g => Assert.NotNull(g.Tag));
        Assert.Equal(BobTagRebuilt + "Bob rest<\\Tell>", scene.Text.PreParsedText);

        scene.Text.SetText(BobTag + "Bob<\\TELL>!");
        Assert.Equal(BobTagRebuilt + "Bob<\\Tell>!", scene.Text.PreParsedText); // the end tag is rebuilt too (TextTag::BuildEndTag), not the candidate that closed it
    }

    [Fact]
    public void A_tag_right_after_another_is_drawn_as_text()
    {
        // InqGlyphs: after a tag the next character is a glyph without the '<' test.
        var scene = Create();
        scene.Text.SetText(BobTag + "<\\Tell>x");
        Assert.Equal("<\\Tell>x", scene.Text.Text); // the end tag right after the start tag is text under the open tag
        Assert.All(scene.Text.Glyphs.Glyphs, g => Assert.NotNull(g.Tag));

        scene.Text.SetText(BobTag + "B<\\Tell><Tell:IIDString:2:Eve>E");
        Assert.Equal("B<Tell:IIDString:2:Eve>E", scene.Text.Text); // a start tag right after an end tag is text
        Assert.NotNull(scene.Text.Glyphs.Glyphs[0].Tag);
        Assert.All(scene.Text.Glyphs.Glyphs.Skip(1), g => Assert.Null(g.Tag));
    }

    [Theory]
    [InlineData("<Tell:IIDString:0x50000F06:Bob>", 0x50000F06u)]
    [InlineData("<Tell:IIDString:0X50000f06:Bob>", 0x50000F06u)]
    [InlineData("<Tell:IIDString:017:Bob>", 15u)]
    [InlineData("<Tell:IIDString:0:Bob>", 0u)]
    [InlineData("<Tell:IIDString: 12:Bob>", 12u)]
    [InlineData("<Tell:IIDString:4294967295:Bob>", 0xFFFFFFFFu)]
    [InlineData("<Tell:DID:0x06001234>", 0x06001234u)]
    public void An_id_is_read_as_wcstoul_with_base_0_reads_it(string candidate, uint id)
    {
        Assert.True(UiTextTagParser.TryMakeTag(candidate, Names(), out var tag));
        Assert.Equal(id, tag!.Id);
    }

    [Theory]
    [InlineData("<Tell:IIDString:08:Bob>")]
    [InlineData("<Tell:IIDString:0x:Bob>")]
    [InlineData("<Tell:IIDString:4294967296:Bob>")]
    [InlineData("<Tell:IIDString:12 :Bob>")]
    [InlineData("<Tell:IIDString:+:Bob>")]
    public void An_id_wcstoul_does_not_read_whole_or_overflows_is_no_tag(string candidate) => Assert.False(UiTextTagParser.TryMakeTag(candidate, Names(), out _));

    [Fact]
    public void The_rebuilt_start_tag_carries_the_names_and_the_id_in_hex()
    {
        Assert.True(UiTextTagParser.TryMakeTag("<tell:iidstring:5:x>", Names(), out var tag));
        Assert.Equal("<Tell:IIDString:0x00000005:x>", UiTextTagParser.BuildStartTag(tag!, Names()));
        Assert.True(UiTextTagParser.TryMakeTag("<Tell:DID:100>", Names(), out var did));
        Assert.Equal("<Tell:DID:0x00000064>", UiTextTagParser.BuildStartTag(did!, Names()));
    }

    [Fact]
    public void Without_parsing_the_text_draws_as_written()
    {
        var scene = Create();
        scene.Text.AppendTextWithFont(BobTag + "Bob", 0, 0, parseTags: false);
        Assert.Equal(BobTag + "Bob", scene.Text.Text);
        Assert.All(scene.Text.Glyphs.Glyphs, g => Assert.Null(g.Tag));
    }

    [Fact]
    public void A_click_on_a_tagged_glyph_raises_the_notice_once_and_plain_text_raises_nothing()
    {
        var scene = Create();
        scene.Text.SetText(BobTag + "Bob<\\Tell> hi");
        var clicks = new List<UiTextTag>();
        scene.Manager.TextTagClicked += (tag, _) => clicks.Add(tag);

        scene.Text.MouseDown(3, 5, UiMouseActions.Left);
        scene.Text.MouseUp(3, 5, UiMouseActions.Left);
        Assert.Single(clicks);
        Assert.Equal("Bob", clicks[0].Text);

        scene.Text.MouseDown(60, 5, UiMouseActions.Left);
        scene.Text.MouseUp(60, 5, UiMouseActions.Left);
        Assert.Single(clicks);

        scene.Text.MouseUp(3, 5, UiMouseActions.Left); // the button went down elsewhere
        Assert.Single(clicks);
    }

    private static TextScene Create()
    {
        var properties = new UiProperty[]
        {
            new UiArrayProperty(UiPropertyIds.TextFontColors, [new UiColorProperty(UiPropertyIds.TextFontColor, 0xFFFFFFFF)]),
            new UiArrayProperty(UiPropertyIds.TextTagFontColors, [new UiColorProperty(UiPropertyIds.TextFontColor, 0xFF00B200)]),
        };
        var images = new FakeImageSource();
        var desc = UiDescs.Element(1, UiClassIds.Field, 0, 0, 200, 20, children: [UiDescs.Element(2, UiClassIds.Text, 0, 0, 200, 20, properties: properties)]);
        var manager = new UiElementManager(new UiServices
        {
            Descs = new FakeDescSource([UiDescs.Layout(0x21000001, 800, 600, desc)]),
            Fonts = FakeFontSource.With(new FakeFont()),
            Strings = new FakeStringSource(),
            Log = new RecordingLogSink(),
            Images = images,
            EnumNames = Names(),
        });
        var compositor = new UiCompositor(images);
        compositor.Attach(manager);
        var root = manager.CreateRootElementByDataId(0x21000001, 1)!;
        return new TextScene(manager, (UiTextElement)root.GetChild(2)!);
    }

    private sealed record TextScene(UiElementManager Manager, UiTextElement Text);
}
