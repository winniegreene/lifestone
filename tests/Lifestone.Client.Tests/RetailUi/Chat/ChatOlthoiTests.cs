using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Ui;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// Olthoi speech (docs/retail-ui.md section 21.2.1; <see cref="ChatOlthoi"/>): <c>CPlayerSystem::IsOlthoi</c> (11.6096 0x00560F80) reads the heritage; <c>HearSpeech</c>, <c>HearDirectSpeech</c> and
/// <c>HearEmote</c> swap the words of a speaker across the Olthoi line unless its name carries <c>^</c> or the hearer has NoOlthoiTalk; the roll and the swapped line. No dats: a reducer harness's
/// state and invented lines at the exe's addresses (the user's exe gives the real ones: <c>RetailExeTextTests</c>).
/// </summary>
public sealed class ChatOlthoiTests
{
    private const uint Speaker = 0x50000F06;

    private static PlayerQualities Self(int? heritage, bool noTalk = false)
    {
        var h = new ReducerHarness();
        h.EnterWorld();
        var ints = heritage is { } value ? ImmutableDictionary<uint, int>.Empty.Add(ChatOlthoi.HeritageProperty, value) : ImmutableDictionary<uint, int>.Empty;
        var bools = noTalk ? ImmutableDictionary<uint, bool>.Empty.Add(ChatOlthoi.NoOlthoiTalkProperty, true) : ImmutableDictionary<uint, bool>.Empty;
        h.Reducer.OnPlayerDescription(h.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { IntProperties = ints, BoolProperties = bools });
        return h.State.Self.Qualities;
    }

    private static ChatLine Line(ChatKind kind, string sender, uint guid = Speaker) => new(0, kind, 2, sender, guid, "the words");

    [Theory]
    [InlineData(null, false)]
    [InlineData(1, false)] // Aluvian
    [InlineData(11, false)]
    [InlineData(12, true)] // ACE's Olthoi
    [InlineData(13, true)] // and OlthoiAcid
    [InlineData(14, false)]
    public void The_player_is_an_olthoi_by_heritage_12_or_13(int? heritage, bool olthoi) => Assert.Equal(olthoi, ChatOlthoi.IsOlthoi(Self(heritage)));

    // Each row: the line's kind and speaker, the hearer's heritage and NoOlthoiTalk, whether the words are swapped and for which kind of line.
    [Theory]
    [InlineData(ChatKind.Speech, "Olthoi Soldier&", 1, false, true, true)] // ACE marks an Olthoi speaker with '&'
    [InlineData(ChatKind.RangedSpeech, "Olthoi Soldier&", 1, false, false, false)] // HandleRangedTalkEvent has no Olthoi test (ACE's EmoteManager sends an Olthoi creature's ranged line marked '&')
    [InlineData(ChatKind.Tell, "Olthoi Soldier&", 1, false, true, true)]
    [InlineData(ChatKind.Emote, "Olthoi Soldier&", 1, false, true, true)]
    [InlineData(ChatKind.SoulEmote, "Olthoi Soldier&", 1, false, false, false)] // HearSoulEmote adds the '^' first
    [InlineData(ChatKind.Speech, "Olthoi Soldier&", 12, false, false, false)] // an Olthoi hears an Olthoi
    [InlineData(ChatKind.Speech, "Olthoi Soldier&", 1, true, false, false)] // NoOlthoiTalk
    [InlineData(ChatKind.Speech, "Bob", 12, false, true, false)] // an Olthoi player hears a human: the human lines
    [InlineData(ChatKind.Speech, "Bob", 1, false, false, false)]
    [InlineData(ChatKind.Speech, "Bob^", 12, false, false, false)] // ACE's '^': never swapped
    [InlineData(ChatKind.System, "Olthoi Soldier&", 1, false, false, false)]
    public void Words_across_the_olthoi_line_are_swapped(ChatKind kind, string sender, int heritage, bool noTalk, bool swapped, bool olthoiLines)
    {
        Assert.Equal(swapped, ChatOlthoi.Swaps(Line(kind, sender), Self(heritage, noTalk), ReducerHarness.PlayerGuid, out var senderIsOlthoi));
        if (swapped)
        {
            Assert.Equal(olthoiLines, senderIsOlthoi);
        }
    }

    [Fact]
    public void The_players_own_line_is_never_swapped()
    {
        Assert.False(ChatOlthoi.Swaps(Line(ChatKind.Speech, "Me&", ReducerHarness.PlayerGuid), Self(1), ReducerHarness.PlayerGuid, out _));
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.09, 0)]
    [InlineData(0.1, 1)]
    [InlineData(0.95, 9)]
    [InlineData(1.0, 9)] // retail's draw of exactly 1 would roll 11, an empty line; the tenth line stands
    public void The_roll_is_retails_one_to_ten(double draw, int index) => Assert.Equal(index, ChatOlthoi.Roll(new FixedRandom(draw)));

    [Fact]
    public void The_swapped_line_is_the_name_without_its_mark_a_space_and_the_rolled_line()
    {
        var lines = new Dictionary<uint, string>();
        for (var i = 0; i < 10; i++)
        {
            lines[RetailExeText.OlthoiSpeechLines[i]] = "olthoi line " + i + ".";
            lines[RetailExeText.HumanSpeechLines[i]] = "human line " + i + ".";
        }

        var exe = RetailExeText.From(lines);
        Assert.Equal("Olthoi Soldier olthoi line 3.", ChatOlthoi.SwappedText("Olthoi Soldier&", senderIsOlthoi: true, 3, exe));
        Assert.Equal("Bob human line 0.", ChatOlthoi.SwappedText("Bob", senderIsOlthoi: false, 0, exe));
        Assert.Null(ChatOlthoi.SwappedText("Bob", senderIsOlthoi: false, 0, RetailExeText.Missing("no exe")));
        Assert.Null(ChatOlthoi.SwappedText("Bob", senderIsOlthoi: false, 0, null));
    }

    private sealed class FixedRandom(double draw) : IUiRandom
    {
        public double RollDice(double min, double max) => min + (draw * (max - min));
    }
}
