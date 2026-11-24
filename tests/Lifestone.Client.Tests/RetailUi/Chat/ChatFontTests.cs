using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// The chat logs' font (<c>ChatInterface::RecvNotice_FontSettingsChanged</c>, docs/retail-ui.md section 21.2.1): the Config tab's face and size name a font of the dats' map <c>UI_ChatFonts</c>, every
/// chat window's log takes it when the chat is made and again at each change, and the text already there keeps its colours.
/// </summary>
public sealed class ChatFontTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [Theory]
    [InlineData(2u, 1u, "Chat_PalatinoLinotype_Small")] // the preferences' start values
    [InlineData(0u, 0u, "Chat_Arial_Tiny")]
    [InlineData(4u, 4u, "Chat_TimesNewRoman_XL")] // the font's name says XL; the file's choice is XLarge
    [InlineData(5u, 1u, null)] // past the five faces
    [InlineData(1u, 5u, null)]
    public void The_face_and_size_choices_name_the_font(uint face, uint size, string? name) => Assert.Equal(name, ChatFontRules.FontName(face, size));

    [RequiresLocalDatsFact]
    public void Every_face_and_size_is_a_font_of_the_dats_chat_font_map()
    {
        var maps = fixture.Dats.EnumMaps;
        Assert.True(maps.TryResolve(ChatFontRules.MapGroup, ChatFontRules.MapEnum, out var map));
        Assert.Equal(0x25000012u, map); // UNIQUEDB enum 0x10000001: the map named UI_ChatFonts
        Assert.Equal("UI_ChatFonts", maps.NameOf(ChatFontRules.MapGroup, ChatFontRules.MapEnum));
        var fonts = new Lifestone.Data.Ui.UiFonts(fixture.Dats);
        for (var face = 0u; face < ChatFontRules.Faces.Count; face++)
        {
            for (var size = 0u; size < ChatFontRules.Sizes.Count; size++)
            {
                Assert.True(ChatFontRules.TryFontDid(maps, face, size, out var did), ChatFontRules.FontName(face, size));
                Assert.True(fonts.TryGetFont(did, out _), $"{ChatFontRules.FontName(face, size)} -> 0x{did:X8}");
            }
        }

        Assert.True(ChatFontRules.TryFontDid(maps, 2, 1, out var start));
        Assert.Equal(0x40000000u, start);
        Assert.True(ChatFontRules.TryFontDid(maps, 0, 1, out var arial));
        Assert.Equal(0x40000027u, arial);
    }

    [RequiresLocalDatsFact]
    public void The_logs_take_the_preferences_font_at_the_start_and_change_with_it_keeping_the_old_lines_colours()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var prefs = new UserPreferences(log: rig.Log);
        rig.Manager.Services.Preferences = prefs;
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        Assert.True(rig.RunUntil(() => rig.Flow.CurrentScreen is GamePlayScreen { IsBuilt: true }, 20), "the game screen was not built");
        var chat = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen).Chat!;
        Assert.All(chat.Windows, w => Assert.Equal(0x40000000u, w.Log!.CurrentFont!.Did)); // Chat_PalatinoLinotype_Small

        chat.Deliver(ChatTextTypes.Speech, "Font check line");
        var log = chat.Main!.Log!;
        var colours = log.Glyphs.Glyphs.Select(static g => g.Color).ToArray();
        Assert.NotEmpty(colours);

        prefs.Set(ChatFontRules.FacePreference, 0u, true); // Arial
        Assert.All(chat.Windows, w => Assert.Equal(0x40000027u, w.Log!.CurrentFont!.Did)); // Chat_Arial_Small
        Assert.All(log.Glyphs.Glyphs.Where(static g => g.Font is not null && g.Char != '\n'), g => Assert.Equal(0x40000027u, g.Font!.Did));
        Assert.Equal(colours, log.Glyphs.Glyphs.Select(static g => g.Color));
        Assert.Contains("Font check line", log.Text, StringComparison.Ordinal);
        Assert.Equal(0x40000027u, chat.ChatFont!.Did);
        Assert.DoesNotContain(rig.Log.Lines, l => l.Contains("RecvNotice_FontSettingsChanged", StringComparison.Ordinal));
    }
}
