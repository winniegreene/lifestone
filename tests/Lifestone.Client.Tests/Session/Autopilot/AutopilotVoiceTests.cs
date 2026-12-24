using System.Text.RegularExpressions;
using Lifestone.Client.RetailUi.LifestonePanels;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Repository;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// What is said of a man says "he" (<see cref="AutopilotVoice"/>, docs/session.md section 212): in the rule's own cases, in every sentence <see cref="AutopilotPlain"/> can make, and in the source of everything else a player reads.
/// A sentence the rule cannot decide fails here.
/// </summary>
public sealed partial class AutopilotVoiceTests(ITestOutputHelper output)
{
    private const int NotSent = 0;
    private const int Woman = 2;
    private const string PlayHost = "src/Lifestone.Game/scripts";

    [Theory]
    // the four words, and where a sentence begins
    [InlineData("She sells her loot herself: the villa is hers.", "He sells his loot himself: the villa is his.")]
    [InlineData("Her health was low.", "His health was low.")]
    [InlineData("Stopped: her settings say to stop.", "Stopped: his settings say to stop.")]
    [InlineData("Done. Herself again, she's off.", "Done. Himself again, he's off.")]
    [InlineData("SHE-WOLF and HER are no words of ours.", "SHE-WOLF and HER are no words of ours.")]
    // her before a thing, and her for the character
    [InlineData("A trap hurt her on the way in: healing her wounds.", "A trap hurt him on the way in: healing his wounds.")]
    [InlineData("2 creatures are attacking her.", "2 creatures are attacking him.")]
    [InlineData("Something is after her, and her mana is spent.", "Something is after him, and his mana is spent.")]
    [InlineData("It already lets her in, so she goes.", "It already lets him in, so he goes.")]
    [InlineData("The command would hold her still for 15 seconds.", "The command would hold him still for 15 seconds.")]
    [InlineData("The spot lets her rest, and her rest is short.", "The spot lets him rest, and his rest is short.")]
    [InlineData("The settings have her take it with her own hands.", "The settings have him take it with his own hands.")]
    [InlineData("Her second-best wand is in her full-size pack.", "His second-best wand is in his full-size pack.")]
    // words that go with both
    [InlineData("Her supplies call her home, near her home town and to her home.", "His supplies call him home, near his home town and to his home.")]
    [InlineData("It opens at level 10, her next, and it is her last.", "It opens at level 10, his next, and it is his last.")]
    [InlineData("It suits her best and does her no harm.", "It suits him best and does him no harm.")]
    [InlineData("It keeps her safe, and her safe spot keeps her waiting.", "It keeps him safe, and his safe spot keeps him waiting.")]
    [InlineData("It costs her more than her right hand can pay.", "It costs him more than his right hand can pay.")]
    [InlineData("It costs her 40 mana of her 60.", "It costs him 40 mana of his 60.")]
    [InlineData("It hit her 3 times and broke her 2 wands.", "It hit him 3 times and broke his 2 wands.")]
    [InlineData("Too many follow her closely, so she sold her supply.", "Too many follow him closely, so he sold his supply.")]
    [InlineData("That left her stuck beside her free slots.", "That left him stuck beside his free slots.")]
    [InlineData("It leaves her unbuffed for her next step.", "It leaves him unbuffed for his next step.")]
    [InlineData("It brings her back with her pack on her back.", "It brings him back with his pack on his back.")]
    [InlineData("It takes her past Holtburg, with the shield in her off hand.", "It takes him past Holtburg, with the shield in his off hand.")]
    [InlineData("Attack her later, on her way back.", "Attack him later, on his way back.")]
    [InlineData("A Drudge that attacks her stays near her camp, and attacks her camp now and then.", "A Drudge that attacks him stays near his camp, and attacks his camp now and then.")]
    [InlineData("The last arrow hit her 3 s ago: her last 3 s were quiet.", "The last arrow hit him 3 s ago: his last 3 s were quiet.")]
    [InlineData("It is worth her while, for it costs her less.", "It is worth his while, for it costs him less.")]
    [InlineData("She makes her offering while a wolf attacks her and her camp.", "He makes his offering while a wolf attacks him and his camp.")]
    [InlineData("It lets her sell and helps her recover.", "It lets him sell and helps him recover.")]
    [InlineData("Puts it on her back.", "Puts it on his back.")]
    [InlineData("Sells from her back pack.", "Sells from his back pack.")]
    [InlineData("Leaves her clothing in the chest.", "Leaves his clothing in the chest.")]
    [InlineData("Her health is low: her will is not.", "His health is low: his will is not.")]
    [InlineData("Wearing her (worn) helmet, with a Drudge near her (asleep).", "Wearing his (worn) helmet, with a Drudge near him (asleep).")]
    // names and someone's own words
    [InlineData("On a quest: Her Lost Locket.", "On a quest: Her Lost Locket.")]
    [InlineData("Hunting She Who Lost Her Name with her sword.", "Hunting She Who Lost Her Name with his sword.")]
    [InlineData("Left the Female Tusker and the Usher's Herald to her brother.", "Left the Female Tusker and the Usher's Herald to his brother.")]
    [InlineData("The Warden has no gem for her yet: \"She must earn her gem.\"", "The Warden has no gem for him yet: \"She must earn her gem.\"")]
    [InlineData("Uses her \"Fire Arrow\" on the key her-locket.", "Uses his \"Fire Arrow\" on the key her-locket.")]
    [InlineData("Her Foci of Strife is not in her pack.", "His Foci of Strife is not in his pack.")]
    [InlineData("Topping up her She Who Lost Her Names.", "Topping up his She Who Lost Her Names.")]
    [InlineData("pin 0x80000001 'the Warden's gift for her': pinned; in force at her next safe point", "pin 0x80000001 'the Warden's gift for her': pinned; in force at his next safe point")]
    [InlineData("The bandits' key is in her pack, not the guards' or hers.", "The bandits' key is in his pack, not the guards' or his.")]
    public void The_words_go_by_what_follows_them(string sentence, string his)
    {
        Assert.Equal(his, AutopilotVoice.ForAMan(sentence, out var unsure));
        Assert.Equal(sentence.EndsWith(": Her Lost Locket.", StringComparison.Ordinal) ? "Her Lost Locket." : null, unsure); // kept as a name, and said to be a guess: no sentence of the code begins so
        Assert.Same(sentence, AutopilotVoice.Of(sentence, Woman));
        Assert.Same(sentence, AutopilotVoice.Of(sentence, NotSent));
        Assert.Equal(his, AutopilotVoice.Of(sentence, AutopilotVoice.Man));
    }

    /// <summary>What the rule only guesses is named, so that the tables below fail on it.</summary>
    [Theory]
    [InlineData("The scroll gives her health.", "her health.")] // to her, or her own
    [InlineData("It lets her juggle.", "her juggle.")] // a verb the rule does not know
    [InlineData("It pushes her home.", "her home.")]
    [InlineData("Watching her casting.", "her casting.")]
    [InlineData("Her Majesty waits.", "Her Majesty waits.")]
    [InlineData("Turns in her daily at home.", "her daily at home.")]
    [InlineData("Makes her offering to the Guardian.", "her offering to the Guardian.")]
    [InlineData("Takes her training at the Academy.", "her training at the Academy.")]
    [InlineData("Makes her home in Holtburg.", "her home in Holtburg.")]
    [InlineData("Watches her step.", "her step.")]
    [InlineData("What is near her will attack.", "her will attack.")]
    [InlineData("The door behind her closed.", "her closed.")]
    [InlineData("It hits her last.", "her last.")]
    [InlineData("A Drudge attacks her allies.", "her allies.")]
    [InlineData("Sells her now empty bottle.", "her now empty bottle.")]
    [InlineData("Gives her Pyreals to the vendor.", "her Pyreals to the vendor.")] // a name follows, and she may be who gets them
    [InlineData("Takes her \"Fire Arrow\".", "her \"Fire Arrow\".")]
    public void What_the_rule_only_guesses_is_named(string sentence, string where)
    {
        AutopilotVoice.ForAMan(sentence, out var unsure);
        Assert.Equal(where, unsure);
    }

    /// <summary>Everyone else keeps the word they have: Koji, the temple's wardens and its Guardian.</summary>
    [Fact]
    public void Someone_elses_word_stays()
    {
        (string Said, string His)[] lines =
        [
            (AutopilotPlain.KojiTurnWaits, "Waiting for Koji: he buffs another character first."),
            (AutopilotPlain.KojiPortalWalks("Drudge Hideout", "koji-portal:refused:not-set"), "No portal from Koji (he holds no portal that way): walking to Drudge Hideout instead."),
            (AutopilotPlain.KojiPortalWalks("Drudge Hideout", "koji-portal:refused:no-tie"), "No portal from Koji (he is not tied to it): walking to Drudge Hideout instead."),
            (AutopilotPlain.KojiPortalWalks("Drudge Hideout", "koji-portal:refused:low-mana"), "No portal from Koji (he is low on mana): walking to Drudge Hideout instead."),
            (AutopilotPlain.KojiPortalWalks("Drudge Hideout", "koji-portal:absent"), "No portal from Koji (he is not at his post): walking to Drudge Hideout instead."),
            (AutopilotPlain.KojiPortalWalks("Drudge Hideout", "koji-portal:no-answer"), "No portal from Koji (he did not answer): walking to Drudge Hideout instead."),
            (AutopilotPlain.KojiPortalWalks("Drudge Hideout", "koji-portal:tell-refused"), "No portal from Koji (his tell could not reach Koji): walking to Drudge Hideout instead."),
            (AutopilotPlain.KojiPortalWalks("Drudge Hideout", "koji-portal:walk"), "No portal from Koji (he could not reach Koji): walking to Drudge Hideout instead."),
            (AutopilotPlain.CutOverOff("Koji", 20, 24, 22), "Back to Koji for buffs: casts only 20 of his 24 buffs at level VII, and needs 22."),
            (AutopilotPlain.GuardianAsks("Guardian", "Amaranth"), "The Guardian asks for Amaranth: giving it to him."),
            (AutopilotPlain.GuardianRefuses("Guardian", "Tell her to come back with her offering."), "The Guardian turned him away: \"Tell her to come back with her offering.\""),
            (AutopilotPlain.WardenWaits("Warden of Strife", "She has my leave when she is ready."), "The Warden of Strife has no gem for him yet: \"She has my leave when she is ready.\""),
            ("Could not finish the Minor Stinging Stone: use the Warden: he flags her for the Blackmire Temple portal.", "Could not finish the Minor Stinging Stone: use the Warden: he flags him for the Blackmire Temple portal."),
        ];
        Assert.All(lines, l => Assert.Equal(l.His, AutopilotVoice.Of(l.Said, AutopilotVoice.Man)));
    }

    /// <summary>Every sentence of the plain words: hers is the very string as written, his holds none of her words, and both are plain.</summary>
    [Fact]
    public void Every_plain_sentence_has_its_words_for_a_man()
    {
        var (members, sentences, turned) = (new HashSet<string>(), new HashSet<string>(), 0);
        var wrong = new List<string>();
        foreach (var (member, text) in new PlainSentences("Zorn Locket").All())
        {
            members.Add(member);
            if (!sentences.Add(text))
            {
                continue;
            }

            Assert.Same(text, AutopilotVoice.Of(text, Woman));
            Assert.Same(text, AutopilotVoice.Of(text, NotSent));
            var his = AutopilotVoice.ForAMan(text, out var unsure);
            turned += ReferenceEquals(his, text) ? 0 : 1;
            if (unsure is not null || HerWords().IsMatch(Quoted().Replace(his, string.Empty)) || AutopilotPlain.Jargon(his) is not null)
            {
                wrong.Add($"{text} -> {his} [{unsure ?? AutopilotPlain.Jargon(his)}]");
            }
        }

        output.WriteLine($"{members.Count} members, {sentences.Count} sentences, {turned} turned");
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong.Take(40)));
    }

    /// <summary>The panel's story puts a line's age before it. The line then reads as it does alone, for a man and for a woman.</summary>
    [Fact]
    public void Every_plain_sentence_reads_the_same_in_the_story()
    {
        StoryEntry[] story = [.. new PlainSentences("Zorn Locket").All().Select(s => s.Text).Distinct().Select(text => new StoryEntry(20, text))];
        IReadOnlyList<string> Shown(int gender) =>
            AutopilotHudModel.Format(new AutopilotHudInput(AutopilotMode.Running, new PlainNow("Hunting.", "It is near.", null), null, null, [], 0, 1, null, story, 200, Gender: gender)).Story;

        var age = PlainNumbers.Ago(180) + "  ";
        Assert.Contains(story, e => e.Text.StartsWith("She ", StringComparison.Ordinal));
        Assert.Contains(story, e => e.Text.StartsWith("Her ", StringComparison.Ordinal));
        Assert.Empty(story.Zip(Shown(AutopilotVoice.Man)).Where(l => l.Second != age + HisWords.Of(l.First.Text)).Select(l => l.Second).Take(20));
        foreach (var gender in new[] { Woman, NotSent })
        {
            Assert.Empty(story.Zip(Shown(gender)).Where(l => l.Second != age + l.First.Text).Select(l => l.Second).Take(20));
        }
    }

    /// <summary>Where a man with a sword has another reason than a mage, the fact at hand gives him his own sentence, with none of a mage's words in it. Hers is as it was.</summary>
    [Fact]
    public void His_own_reasons_are_told_and_hers_stay()
    {
        var foci = new[] { ("Foci of Artifice", "Item Enchantment") };
        PlainNow Chest(CharacterRole role) => AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.Pathwarden) with { Role = role, ChestSet = ArmourSet.FirstOf(role) });
        PlainNow Stopped(CharacterRole role) => AutopilotPlain.Describe(Facts(AutopilotState.Stopped, null) with { Role = role, StopName = AutopilotScenario.NoBindStop });
        string Armour(CharacterRole role, ArmourStoreEventKind kind, int dark = 0) => AutopilotPlain.ArmourStory(new ArmourStoreEvent(kind, 5, dark), robe: ArmourSet.FirstOf(role) is null);
        PlainNow NoLull(CharacterRole role) => AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RecallHome) with { Role = role, UrgentRecall = true, NoLull = true });
        (string? Hers, string Before, string? His, string Now)[] table =
        [
            (Chest(CharacterRole.WarMage).Why, "It holds a robe, gloves and boots for a new character.",
                Chest(CharacterRole.Fighter).Why, "It holds his first armour: Plate Hauberk, Plate Leggings, Helm, Gauntlets and Sollerets."),
            (Stopped(CharacterRole.WarMage).Why, "Lifestone Recall still failed after binding again.",
                Stopped(CharacterRole.Fighter).Why, "The lifestone command still failed after binding again."),
            (NoLull(CharacterRole.WarMage).Why, "Due in town, but enemies kept coming: recalling home while she can still pay for it.",
                NoLull(CharacterRole.Fighter).Why, "Due in town, but enemies kept coming: going home while his health still lasts the lifestone command."),
            (AutopilotPlain.CastsWithoutFoci(foci), "Her Foci of Artifice is not in her pack: she casts Item Enchantment with the full set of components until she buys it back.",
                AutopilotPlain.CastsWithoutFoci(foci, waits: true), "His Foci of Artifice is not in his pack: his own Item Enchantment buffs wait until he buys it back."),
            (AutopilotPlain.SkipsUntilTrip("Prismatic Taper", ["Strength", "Armor"]), "Out of Prismatic Tapers, which only Strength and Armor use: going on without them until her next trip home.",
                AutopilotPlain.OwnBuffsShort("Prismatic Taper", 25), "Low on Prismatic Tapers (25 left), which only his own buffs use: he buys more on his next trip home."),
            (AutopilotPlain.SkipsUntilTrip("Prismatic Taper", ["Armor"]), "Out of Prismatic Tapers, which only Armor uses: going on without it until her next trip home.",
                AutopilotPlain.OwnBuffsShort("Prismatic Taper", 0), "Out of Prismatic Tapers, which only his own buffs use: he buys more on his next trip home."),
            (Armour(CharacterRole.WarMage, ArmourStoreEventKind.SetWorn), "Her cantrip armour serves her better than the robe: put on the full set of 5 pieces.",
                Armour(CharacterRole.Fighter, ArmourStoreEventKind.SetWorn), "His cantrip armour serves him better than what he wore: put on the full set of 5 pieces."),
            (Armour(CharacterRole.WarMage, ArmourStoreEventKind.SetWorn, 2), "Her cantrip armour serves her better than the robe: put on the full set of 5 pieces, 2 pieces of it waiting on her Arcane Lore to light.",
                Armour(CharacterRole.Fighter, ArmourStoreEventKind.SetWorn, 2), "His cantrip armour serves him better than what he wore: put on the full set of 5 pieces, 2 pieces of it waiting on his Arcane Lore to light."),
            (Armour(CharacterRole.WarMage, ArmourStoreEventKind.SwapFailed), "Could not put on the full set of cantrip armour, so the robe went back on.",
                Armour(CharacterRole.Fighter, ArmourStoreEventKind.SwapFailed), "Could not put on the full set of cantrip armour, so what he wore went back on."),
            (Armour(CharacterRole.WarMage, ArmourStoreEventKind.FetchedFromBot), $"A full set of cantrip armour beats her robe: took back 5 pieces of it from {BuffBotWire.Name}.",
                Armour(CharacterRole.Fighter, ArmourStoreEventKind.FetchedFromBot), $"A full set of cantrip armour beats what he wears: took back 5 pieces of it from {BuffBotWire.Name}."),
            (Armour(CharacterRole.WarMage, ArmourStoreEventKind.FetchedFromVilla), "A full set of cantrip armour beats her robe: took 5 pieces of it out of the villa's chests.",
                Armour(CharacterRole.Fighter, ArmourStoreEventKind.FetchedFromVilla), "A full set of cantrip armour beats what he wears: took 5 pieces of it out of the villa's chests."),
        ];
        Assert.All(table, row =>
        {
            var his = HisWords.Of(row.His!);
            Assert.Equal((row.Before, row.Now), (row.Hers, his));
            Assert.Null(AutopilotPlain.Jargon(his));
            Assert.DoesNotMatch(MagesWords(), his);
        });
    }

    private static PlainFacts Facts(AutopilotState state, string? kind) =>
        new(state, AutopilotState.Fight, kind, null, null, Retreating: false, false, false, null, null, "Drudge Hideout", null, InGround: true);

    /// <summary>A name with her words in it goes through every sentence as it is, and the words round it are what they are for any other name.</summary>
    [Theory]
    [InlineData("Zorn Lost Locket", "Her Lost Locket")]
    [InlineData("Zorn Who Lost Zorn Name", "She Who Lost Her Name")]
    [InlineData("Zornale Tusker", "Female Tusker")]
    [InlineData("Zornit's Chest", "Hermit's Chest")]
    public void No_name_is_touched(string plain, string name)
    {
        var (seen, wrong) = (new HashSet<string>(), new HashSet<string>());
        foreach (var (usual, made) in new PlainSentences(plain).All().Zip(new PlainSentences(name).All()))
        {
            if (!seen.Add(made.Text))
            {
                continue;
            }

            Assert.Equal(usual.Member, made.Member);
            var wanted = AutopilotVoice.ForAMan(usual.Text, out _).Replace(plain, name, StringComparison.Ordinal);
            var his = AutopilotVoice.ForAMan(made.Text, out _);
            if (his != wanted)
            {
                wrong.Add($"{made.Member}: {his} <> {wanted}");
            }
        }

        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong.Take(40)));
    }

    /// <summary>The names the code itself puts into sentences: every ground, every quest and its people.</summary>
    [Fact]
    public void The_grounds_and_quests_of_the_catalogs_keep_their_names()
    {
        string[] names = [.. GroundCatalog.All.Select(g => g.Name), .. QuestCatalog.All.Select(q => q.Name), .. QuestCatalog.All.Select(q => q.Giver?.Name).OfType<string>()];
        Assert.All(names.Distinct(), n => Assert.Equal($"Left {n} for {n}.", AutopilotVoice.Of($"Left {n} for {n}.", AutopilotVoice.Man)));
        Assert.All(QuestCatalog.All.SelectMany(q => q.Steps).Select(s => s.What).OfType<string>(), what =>
        {
            var his = AutopilotVoice.ForAMan(what, out var unsure);
            Assert.Null(unsure);
            Assert.DoesNotMatch(HerWords(), Quoted().Replace(his, string.Empty));
        });
    }

    /// <summary>
    /// Every string of the sources a player's words come from (the autopilot, the panels, the stations, the villa, the quests, the gear and the play host), its holes filled (<see cref="Filled"/>): the rule decides each
    /// "her", and none stands at a string's end, where the next string would decide it. The play host and the autopilot's sentences speak of no other man but the bot and a quest's guardian, so a "his" elsewhere in them was written past the rule.
    /// </summary>
    [Fact]
    public void Every_string_a_player_can_read_is_decided()
    {
        string[] folders =
        [
            "src/Lifestone.Client/Session/Autopilot", "src/Lifestone.Client/Session/Actions", "src/Lifestone.Client/RetailUi", "src/Lifestone.Client/Session/Scenarios/Journey", "src/Lifestone.Client/Session/Housing", "src/Lifestone.Client/Session/Quests",
            "src/Lifestone.Client/Session/Quartermaster", PlayHost,
        ];
        var (read, wrong) = (0, new List<string>());
        foreach (var path in folders.SelectMany(CheckoutFiles.CSharpUnder))
        {
            var file = Path.GetFileName(path);
            var ofTheCharacter = path.StartsWith(PlayHost, StringComparison.Ordinal) ? !file.StartsWith("PlayChecks", StringComparison.Ordinal) // the checks' own lines go to the log
                : file.StartsWith("AutopilotPlain", StringComparison.Ordinal) && file != "AutopilotPlain.KojiPortal.cs";
            foreach (var text in CSharpText.Literals(CheckoutFiles.TryReadText(path)!, Filled))
            {
                read += HerWords().IsMatch(text) ? 1 : 0;
                AutopilotVoice.ForAMan(text, out var unsure);
                if (unsure is not null || EndsInHer().IsMatch(text) || (ofTheCharacter && HisOwnWords().IsMatch(text) && !OfAnother().IsMatch(text)))
                {
                    wrong.Add($"{path}: {unsure ?? (EndsInHer().IsMatch(text) ? "at its end" : "written with his words")}: {text}");
                }
            }
        }

        output.WriteLine($"{read} strings with her words");
        Assert.InRange(read, 500, int.MaxValue); // the scan reads the sources
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }

    /// <summary>What a string's hole is read as: a number by its format, "3 s ago", the bot and "again" by its name, a thing otherwise.</summary>
    private static string Filled(string hole) => NumberFormat().IsMatch(hole) ? "3" : hole.Contains("Ago(", StringComparison.Ordinal) ? "3 s ago" : hole is "{bot}" || hole.Contains("KojiName", StringComparison.Ordinal) ? "Koji" : hole == "{again}" ? "again" : "thing";

    /// <summary>Her sentences cost nothing on the way out, and his only where a word is turned.</summary>
    [Fact]
    public void Her_sentences_are_not_copied()
    {
        const string Text = "She sells her loot herself: the villa is hers.";
        const string NoWord = "Hunting in the Drudge Hideout.";
        AutopilotVoice.Of(NoWord, AutopilotVoice.Man);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            AutopilotVoice.Of(Text, Woman);
            AutopilotVoice.Of(Text, NotSent);
            AutopilotVoice.Of(null, Woman);
            AutopilotVoice.Of(NoWord, AutopilotVoice.Man);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [GeneratedRegex(@"\b(she|her|hers|herself)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HerWords();

    [GeneratedRegex(@":(?:[0#][0#.,%]*|[NFP]\d?)\}+$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberFormat();

    [GeneratedRegex(@"\b(he|him|his|himself)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HisOwnWords();

    [GeneratedRegex(@"\bKoji\b| asks for ", RegexOptions.CultureInvariant)]
    private static partial Regex OfAnother();

    [GeneratedRegex(@"\b(spells?|mana|robe|wands?|scrolls?|bolts?|Lifestone Recall)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MagesWords();

    [GeneratedRegex("\"[^\"]*\"")]
    private static partial Regex Quoted();

    [GeneratedRegex(@"\b[Hh]er +$")]
    private static partial Regex EndsInHer();
}
