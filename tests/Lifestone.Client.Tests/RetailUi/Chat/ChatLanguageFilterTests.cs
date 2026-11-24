using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// The FilterLanguage option's filter (<see cref="ChatLanguageFilter"/>; <c>ClientSystem::AddTextToScroll</c> 11.6096 0x005649F0): a banned whole word becomes ****, every time it appears; a word
/// with its punctuation is checked as it is; a longer word holding a banned one is kept by default and starred with retail's flag; no table leaves the line and names the TODO once; and a word the
/// user's own table bans (read at run time, never written here) is starred.
/// </summary>
public sealed class ChatLanguageFilterTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static TabooTableData Table() => TabooTableData.FromAudiences(new Dictionary<uint, IReadOnlyList<TabooRejection>>
    {
        [1] = [new TabooRejection(1, ["blat", "*zorp*"])],
    });

    [Fact]
    public void A_banned_word_is_starred_every_time_and_punctuation_is_part_of_the_word()
    {
        var filter = new ChatLanguageFilter(Table, UiRetailGlitches.None);
        Assert.Equal("a **** b ****", filter.Filter("a blat b BLAT"));
        Assert.Equal("a blat! b", filter.Filter("a blat! b")); // "blat!" is the check string: no match
        Assert.Equal("one ****  two", filter.Filter("one xzorpx  two")); // the double space is kept, its empty word skipped
        Assert.Equal("clean line", filter.Filter("\nclean line\n")); // the line breaks at the two ends are trimmed first
        Assert.Equal("first line\nsecond line", filter.Filter("first line\nsecond line\n")); // one inside stays (AddTextToScroll trims the ends only)
    }

    [Fact]
    public void A_longer_word_holding_a_banned_one_is_kept_by_default_and_starred_with_retails_flag()
    {
        var line = "blat blather";
        Assert.Equal("**** blather", new ChatLanguageFilter(Table, UiRetailGlitches.None).Filter(line));
        Assert.Equal("**** ****her", new ChatLanguageFilter(Table, UiRetailGlitches.LanguageFilterSubstrings).Filter(line)); // replace's wcsstr finds it inside too
    }

    [Fact]
    public void Without_a_table_the_line_is_unchanged_and_the_todo_is_named_once()
    {
        var todos = new List<string>();
        var filter = new ChatLanguageFilter(static () => null, UiRetailGlitches.None, todos.Add);
        Assert.Equal("blat", filter.Filter("blat"));
        Assert.Equal("blat", filter.Filter("blat"));
        Assert.StartsWith("TODO(s23-taboo-table-missing)", Assert.Single(todos), StringComparison.Ordinal);
    }

    [RequiresDatsFact]
    public void A_word_the_users_table_bans_is_starred_in_a_sentence()
    {
        var table = TabooTableData.Load(fixture.Dats);
        Assert.NotNull(table);
        var word = table.Audiences[ChatLanguageFilter.Audience].SelectMany(static r => r.Patterns).First(static p => !p.Contains('*') && p.Length > 0 && !p.Contains(' '));
        var filter = new ChatLanguageFilter(() => table, UiRetailGlitches.None);
        Assert.Equal("you are a **** today", filter.Filter("you are a " + word + " today"));
    }
}
