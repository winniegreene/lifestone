using Lifestone.Client.Session.BuffBot;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// The bot's portals without a world: his settings file, the tell's hook, the verdict on a tell (the list, a side by its word or a portal by its name, and each refusal by name), the facing a quarter turn either side of
/// the lifestone's heading, and the tie check. The dats' spell facts are <c>BotPortalDatTests</c>'.
/// </summary>
public sealed class BotPortalsTests
{
    private const uint Armory = 22657;
    private const uint Hive = 31042;

    private static readonly KojiSettings Both = KojiSettings.Parse($"""
        # Koji's portals
        portal_left = {Armory}
        portal_left_name = Tusker Armory   # the left side
        portal_right = {Hive}
        portal_right_name = Mite Hive
        """);

    private static BotPortalCall Judge(string words, KojiSettings? settings = null, (uint, uint)? ties = null, int standing = 0, uint mana = 500) =>
        BotPortals.Judge(words, settings ?? Both, ties ?? (Armory, Hive), _ => standing, mana, _ => 110);

    [Fact]
    public void The_settings_file_names_each_side_and_no_file_or_none_sets_nothing()
    {
        Assert.Empty(Both.Problems);
        Assert.Equal(new KojiPortal(BuffBotPortalSide.Left, Armory, "Tusker Armory"), Both.Left);
        Assert.Equal(new KojiPortal(BuffBotPortalSide.Right, Hive, "Mite Hive"), Both.Right);
        Assert.Same(KojiSettings.None, KojiSettings.Parse(null));
        var none = KojiSettings.Parse("portal_left = none\nportal_right = 0\n");
        Assert.Empty(none.Set);
        Assert.Empty(none.Problems);
        Assert.Equal("left: none; right: none", none.Describe());
    }

    [Theory]
    [InlineData("portal_left = 22657\n", "is not a name players can tell")]
    [InlineData("portal_left = abc\nportal_left_name = A\n", "is not a portal weenie number")]
    [InlineData("portal_left_name = A\n", "is unset")]
    [InlineData("portal_up = 1\n", "is not one of")]
    [InlineData("portal_left = 1\nportal_left = 2\nportal_left_name = A\n", "is set twice")]
    [InlineData("portal_left = 1\nportal_left_name = left\n", "is not a name players can tell")]
    [InlineData("portal_left = 1\nportal_left_name = Same\nportal_right = 2\nportal_right_name = same\n", "both sides are named")]
    public void A_setting_it_cannot_use_is_a_named_problem_and_leaves_the_side_unset(string text, string problem)
    {
        var settings = KojiSettings.Parse(text);
        Assert.Contains(settings.Problems, p => p.Contains(problem, StringComparison.Ordinal));
        Assert.Null(settings.Left);
    }

    [Theory]
    [InlineData("portal left", "left")]
    [InlineData("  PORTAL   Right ", "Right")]
    [InlineData("portal tusker armory", "tusker armory")]
    [InlineData("portal", "")]
    public void A_portal_tell_is_a_portal_hook_with_its_words(string text, string words)
    {
        Assert.True(BotTells.TryHook(text, out var hook, out var answer));
        Assert.Null(answer);
        Assert.Equal(BuffBotHookKind.Portal, hook.Kind);
        Assert.Equal(words, hook.Portal);
    }

    [Fact]
    public void A_side_word_or_a_name_picks_the_portal_and_no_words_lists_them()
    {
        Assert.Equal(Both.Left, Judge("left").Portal);
        Assert.Equal(Both.Left, Judge("TUSKER ARMORY").Portal);
        Assert.Equal(Both.Right, Judge("right").Portal);
        Assert.Equal(Both.Right, Judge("mite hive").Portal);
        var list = Judge(string.Empty);
        Assert.Null(list.Portal);
        Assert.Equal(BuffBotPortalWire.List("Tusker Armory", "Mite Hive"), list.Answer);
    }

    [Fact]
    public void Each_refusal_is_answered_by_name()
    {
        var right = KojiSettings.Parse($"portal_right = {Hive}\nportal_right_name = Mite Hive\n");
        Assert.Equal(BuffBotPortalWire.NotSet(BuffBotPortalSide.Left), Judge("left", right).Answer);
        Assert.Equal(BuffBotPortalWire.NotSetNamed("bandit castle", null, "Mite Hive"), Judge("bandit castle", right).Answer);
        Assert.Equal(BuffBotPortalWire.NoTie("Tusker Armory"), Judge("left", ties: (0, Hive)).Answer);
        Assert.Equal(BuffBotPortalWire.NoTie("Mite Hive"), Judge("right", ties: (Armory, Armory)).Answer);
        Assert.Equal(BuffBotPortalWire.NoTie("Mite Hive"), BotPortals.Judge("right", Both, null, _ => 0, 500, _ => 110).Answer);
        Assert.Equal(BuffBotPortalWire.Standing("Tusker Armory", BuffBotPortalSide.Left, 42), Judge("left", standing: 42).Answer);
        Assert.Equal(BuffBotPortalWire.LowMana("Tusker Armory", 109, 110), Judge("left", mana: 109).Answer);
        Assert.Equal(Both.Left, Judge("left", mana: 110).Portal);
    }

    [Fact]
    public void Each_refusal_reads_back_as_its_kind_and_the_up_line_as_its_name_side_and_seconds()
    {
        Assert.True(BuffBotPortalWire.TryReadRefusal(Judge("left", ties: (0, Hive)).Answer, out var noTie));
        Assert.Equal(BuffBotPortalRefusal.NoTie, noTie);
        Assert.True(BuffBotPortalWire.TryReadRefusal(Judge("left", mana: 1).Answer, out var low));
        Assert.Equal(BuffBotPortalRefusal.LowMana, low);
        Assert.True(BuffBotPortalWire.TryReadRefusal(BuffBotPortalWire.NotSet(BuffBotPortalSide.Right), out var unset));
        Assert.Equal(BuffBotPortalRefusal.NotSet, unset);
        Assert.True(BuffBotPortalWire.TryReadUp(BuffBotPortalWire.Up("Tusker Armory", BuffBotPortalSide.Left, 300), out var name, out var side, out var seconds));
        Assert.Equal(("Tusker Armory", BuffBotPortalSide.Left, 300), (name, side, seconds));
    }

    [Theory]
    [InlineData(0f, BuffBotPortalSide.Left, 270f)]
    [InlineData(0f, BuffBotPortalSide.Right, 90f)]
    [InlineData(45.5f, BuffBotPortalSide.Left, 315.5f)]
    [InlineData(300f, BuffBotPortalSide.Right, 30f)]
    [InlineData(359f, BuffBotPortalSide.Right, 89f)]
    public void He_faces_a_quarter_turn_from_the_lifestone_left_or_right(float post, BuffBotPortalSide side, float expected)
    {
        Assert.Equal(expected, BotPortals.SideHeading(post, side), 3);
        Assert.Equal(90f, BotPortals.Off(post, BotPortals.SideHeading(post, side)), 3);
    }

    [Fact]
    public void The_tie_check_reads_the_sides_own_tie()
    {
        Assert.Null(BotPortals.TieMismatch(Both.Left!, Armory, 0));
        Assert.Null(BotPortals.TieMismatch(Both.Right!, 0, Hive));
        Assert.Contains("Primary tie names portal weenie 0", BotPortals.TieMismatch(Both.Left!, 0, Armory), StringComparison.Ordinal);
        Assert.Contains("Secondary tie names portal weenie 22657", BotPortals.TieMismatch(Both.Right!, Hive, Armory), StringComparison.Ordinal);
        Assert.Equal(BotPortals.PrimaryTie, BotPortals.TieSpell(BuffBotPortalSide.Left));
        Assert.Equal(BotPortals.SecondaryTie, BotPortals.TieSpell(BuffBotPortalSide.Right));
    }
}
