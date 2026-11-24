using Lifestone.Client.RetailUi.Screens;

namespace Lifestone.Client.Tests.RetailUi.Screens;

/// <summary>
/// The credits' rules (<see cref="CreditsRules"/>; gmCreditsUI, 11.6096 0x004E7AD0 to 0x004E8660): the duration, the progress and the text's top, the picture order, the alternate keys, and the
/// picture removal whose retail form stacks pictures and keeps the ones that left (the glitch <c>--retail-credits-pictures</c> restores). The numbers are worked inputs, not game data.
/// </summary>
public sealed class CreditsRulesTests
{
    [Theory]
    [InlineData(600, 1000, 10, 20f, 1600.0 / ((100.0 + 600) / 20))] // (fieldH + H) / ((H / n + fieldH) / speed): 1600 / 35 = 45.71 s
    [InlineData(600, 0, 1, 1f, 1.0)] // no text: the field's height at the field's height per second
    [InlineData(400, 400, 4, 2f, 800.0 / (500.0 / 2))] // 3.2 s
    public void Duration_is_retails_formula(int fieldHeight, int textHeight, int firstMissing, float speed, double expected) =>
        Assert.Equal(expected, CreditsRules.Duration(fieldHeight, textHeight, firstMissing, speed), 9);

    [Fact]
    public void Progress_clamps_and_is_one_for_no_duration()
    {
        Assert.Equal(1f, CreditsRules.Progress(5, 5, 0));
        Assert.Equal(0f, CreditsRules.Progress(0, 20, 10)); // before the start: clamped to 0
        Assert.Equal(0.5f, CreditsRules.Progress(5, 10, 10));
        Assert.Equal(1f, CreditsRules.Progress(30, 10, 10)); // past the end
    }

    [Fact]
    public void TextTop_starts_under_the_field_and_ends_with_the_text_above_it()
    {
        Assert.Equal(600, CreditsRules.TextTop(600, 1000, 0f));
        Assert.Equal(600 - 800, CreditsRules.TextTop(600, 1000, 0.5f));
        Assert.Equal(-1000, CreditsRules.TextTop(600, 1000, 1f)); // the text's bottom at the field's top
        Assert.Equal(600 - 1, CreditsRules.TextTop(600, 1000, 0.0007f)); // 1.12 truncated to 1
    }

    [Fact]
    public void NextPicture_takes_element_0_first_cycles_and_is_minus_one_for_none()
    {
        var next = 0;
        var shown = Enumerable.Range(0, 8).Select(_ => CreditsRules.NextPicture(ref next, 7)).ToArray();
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 0], shown);

        var none = 0;
        Assert.Equal(-1, CreditsRules.NextPicture(ref none, 0));
        Assert.Equal(0, none); // no picture: the index does not move
    }

    [Theory]
    [InlineData(0u, false)]
    [InlineData(0x40000000u, false)] // Ctrl
    [InlineData(0x20000000u, false)] // Alt
    [InlineData(0x80000000u, false)] // Shift
    [InlineData(0x60000000u, true)] // Ctrl and Alt
    [InlineData(0xE0000000u, false)] // and Shift
    [InlineData(0xC0000000u, false)] // Ctrl and Shift
    [InlineData(0xA0000000u, false)] // Alt and Shift
    public void IsAlternate_is_ctrl_and_alt_without_shift(uint metaMode, bool alternate) =>
        Assert.Equal(alternate, CreditsRules.IsAlternate(metaMode));

    [Fact]
    public void Retail_removal_overlaps_every_fourth_picture_and_keeps_the_rest()
    {
        var (made, removed, alive, overlaps) = Roll(retail: true);

        Assert.Equal((40, 9, 31, 9), (made, removed, alive, overlaps));
    }

    [Fact]
    public void Lifestone_removal_keeps_the_order_and_no_picture_overlaps()
    {
        var (made, removed, alive, overlaps) = Roll(retail: false);

        Assert.Equal((31, 27, 4, 0), (made, removed, alive, overlaps));
    }

    // ScrollPictures and CreateAndAddPicture over a 600-pixel field with 300-pixel pictures, one pixel a frame for 9,000 frames: a picture's inclusive bottom is top + 299.
    private static (int Made, int Removed, int Alive, int Overlaps) Roll(bool retail)
    {
        const int field = 600;
        const int height = 300;
        var tops = new List<int>();
        int made = 0, removed = 0, overlaps = 0;
        void Make()
        {
            var top = tops.Count == 0 ? CreditsRules.FirstPictureTop(field) : CreditsRules.NextPictureTop(tops[^1] + height - 1);
            if (tops.Contains(top))
            {
                overlaps++;
            }

            tops.Add(top);
            made++;
        }

        for (var frame = 0; frame < 9000; frame++)
        {
            if (tops.Count > 0)
            {
                for (var i = 0; i < tops.Count; i++)
                {
                    tops[i] -= 1;
                }

                if (tops[0] + height - 1 < 0)
                {
                    CreditsRules.RemoveFirst(tops, retail);
                    removed++;
                }
            }
            else
            {
                Make();
            }

            if (tops[^1] < field)
            {
                Make();
            }
        }

        return (made, removed, tops.Count, overlaps);
    }
}
