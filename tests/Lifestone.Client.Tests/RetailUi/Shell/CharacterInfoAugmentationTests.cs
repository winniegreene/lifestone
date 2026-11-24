using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Shell;

/// <summary>
/// Retail-gap S15: the character information page's augmentation lines (<c>gmCharacterInfoUI::UpdateAugmentations</c>, 11.6096 0x004B9C90; the carrying line of <c>UpdateLoad</c>, 0x004B9640) and the
/// played time's split (<c>TimeUtils::QueryDuration</c>, 0x00685170). The rules run without the dats; the report renders the dats' own strings.
/// </summary>
public sealed class CharacterInfoAugmentationTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static PlayerQualities Qualities(ImmutableDictionary<uint, int> ints)
    {
        var q = new PlayerQualities();
        foreach (var (key, value) in ints)
        {
            q.Ints[key] = value;
        }

        return q;
    }

    private static readonly ImmutableDictionary<uint, int> Augmented = ImmutableDictionary<uint, int>.Empty
        .Add(0x162, 2) // MeleeMastery: Swords
        .Add(0x14D, 7) // LumAugDamageRating: 5 base, 2 spec
        .Add(0x153, 2) // LumAugItemManaUsage: 5 x 2
        .Add(0xDA, 1) // AugmentationInnateStrength
        .Add(0xE6, 1) // AugmentationIncreasedCarryingCapacity
        .Add(0x146, 1) // AugmentationJackOfAllTrades (no variable)
        .Add(0x151, 3); // LumAugSurgeEffectRating: retail skips it

    [Fact]
    public void The_lines_follow_UpdateAugmentations_order_values_and_caps()
    {
        var lines = CharacterInfoAugmentations.Lines(Qualities(Augmented)).ToList();
        Assert.Equal(
            [
                new AugmentationLine("ID_CharacterInfo_Mastery_Melee", "MASTERY", Text: "Swords"),
                new AugmentationLine("ID_CharacterInfo_Luminance_Header"),
                new AugmentationLine("ID_CharacterInfo_Luminance_Base_Damage", "NUM_AUGMENTATIONS", 5),
                new AugmentationLine("ID_CharacterInfo_Luminance_Spec_Damage", "NUM_AUGMENTATIONS", 2),
                new AugmentationLine("ID_CharacterInfo_Luminance_Base_Mana_Use", "NUM_AUGMENTATIONS", 10),
                new AugmentationLine("ID_CharacterInfo_Augmentation_Attribute_Strength", "NUM_AUGMENTATIONS", 1),
                new AugmentationLine("ID_CharacterInfo_Augmentation_IncreasedCarryingCapacity", "NUM_AUGMENTATIONS", 1),
                new AugmentationLine("ID_CharacterInfo_Augmentation_JackOfAllTrades"),
            ],
            lines);
        Assert.Equal((1, 20), CharacterInfoAugmentations.LoadAugmentation(Qualities(Augmented)));
    }

    [Fact]
    public void With_no_augmentation_only_the_luminance_header_shows_and_unknown_masteries_read_Unknown()
    {
        Assert.Equal([new AugmentationLine("ID_CharacterInfo_Luminance_Header")], CharacterInfoAugmentations.Lines(Qualities(ImmutableDictionary<uint, int>.Empty)));
        Assert.Null(CharacterInfoAugmentations.LoadAugmentation(Qualities(ImmutableDictionary<uint, int>.Empty)));
        Assert.Equal("Unknown", CharacterInfoAugmentations.MeleeMastery(8));
        Assert.Equal("Magical Spells", CharacterInfoAugmentations.RangedMastery(12));
        Assert.Equal("Primalist", CharacterInfoAugmentations.SummoningMastery(1));
    }

    [Theory]
    [InlineData(1, new uint[] { 0, 0, 0, 0, 0, 0, 1 })]
    [InlineData(59, new uint[] { 0, 0, 0, 0, 0, 0, 59 })]
    [InlineData(3_600, new uint[] { 0, 0, 0, 0, 1, 0, 0 })]
    [InlineData(93_784, new uint[] { 0, 0, 0, 1, 2, 3, 4 })]
    [InlineData(31_536_000 + 2_592_000 + 1, new uint[] { 1, 1, 0, 0, 0, 0, 1 })]
    public void QueryDuration_splits_by_unsigned_division(int seconds, uint[] parts) => Assert.Equal(parts, DurationText.Split(seconds));

    [RequiresLocalDatsFact]
    public void The_report_shows_each_line_in_the_dat_s_words_and_the_carrying_line_last()
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        using var _ = rig;
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        var description = new PlayerDescriptionMsg
        {
            IntProperties = Augmented.Add(0x7D, 59).Add(0x186, 2), // Age 59 s; Enlightenment 2
            Attributes =
            [
                new AttributeDesc(1, 0, 90, 0), new AttributeDesc(2, 0, 80, 0), new AttributeDesc(3, 0, 70, 0),
                new AttributeDesc(4, 0, 60, 0), new AttributeDesc(5, 0, 50, 0), new AttributeDesc(6, 0, 40, 0),
            ],
            Vitals = [new VitalDesc(1, 5, 0, 0, 52), new VitalDesc(3, 0, 0, 0, 120), new VitalDesc(5, 0, 0, 0, 75)],
        };
        handler!.OnPlayerDescription(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(1, 1, 0x0013), description);
        rig.Frame();
        var info = Assert.IsType<GameCharacterInfo>(screen.CharacterInfo);
        Assert.True(rig.Manager.DoVisibilityToggleAction(screen.PanelHost!.ElementFor(3)!.VisibilityToggleAction));
        rig.Frame();
        var report = info.Report;

        var strings = rig.Manager.Services.Strings!;
        var language = strings.Language!;
        string Line(AugmentationLine line)
        {
            Assert.True(strings.TryReference(GameCharacterInfo.TableEnum, line.Token, out var reference), line.Token);
            var variables = new UiStringVariables();
            if (line.Variable == "MASTERY")
            {
                variables.SetText(line.Variable, line.Text!);
            }
            else if (line.Variable is { } name)
            {
                variables.SetInteger(StringHash.Tokenize(name), line.Number, language);
            }

            Assert.True(strings.TryGetString(reference, variables, out var text), line.Token);
            return text;
        }

        foreach (var line in CharacterInfoAugmentations.Lines(Qualities(Augmented)))
        {
            Assert.Contains(Line(line), report, StringComparison.Ordinal);
        }

        Assert.Contains("Swords", report, StringComparison.Ordinal);
        Assert.Contains("10", report, StringComparison.Ordinal); // the mana-use line's 5 x 2
        Assert.DoesNotContain("string table error", report, StringComparison.Ordinal);
        var load = new UiStringVariables();
        load.SetInteger(StringHash.Tokenize("NUM_AUGMENTATIONS"), 1, language).SetInteger(StringHash.Tokenize("ADDITIONAL_LOAD"), 20, language);
        Assert.True(strings.TryReference(GameCharacterInfo.TableEnum, "ID_CharacterInfo_Load_Augmentations", out var loadRef));
        Assert.True(strings.TryGetString(loadRef, load, out var loadText));
        Assert.EndsWith(loadText, report, StringComparison.Ordinal);
        Assert.Contains(DurationText.Render(59, strings)!, report, StringComparison.Ordinal);

        // UpdatePlayerBirthAgeDeaths (11.6096 0x004B98D0): the Enlightenment line follows the deaths line.
        Assert.True(strings.TryReference(GameCharacterInfo.TableEnum, "ID_CharacterInfo_Deaths_None", out var deathsRef));
        Assert.True(strings.TryGetString(deathsRef, null, out var deathsText));
        var tiers = new UiStringVariables().SetInteger(StringHash.Tokenize("ENLIGHTENMENT"), 2, language);
        Assert.True(strings.TryReference(GameCharacterInfo.TableEnum, "ID_CharacterInfo_Enlightenment_Tiers", out var tiersRef));
        Assert.True(strings.TryGetString(tiersRef, tiers, out var tiersText));
        Assert.Contains("2", tiersText, StringComparison.Ordinal);
        Assert.True(report.IndexOf(tiersText, StringComparison.Ordinal) > report.IndexOf(deathsText, StringComparison.Ordinal), report);
    }
}
