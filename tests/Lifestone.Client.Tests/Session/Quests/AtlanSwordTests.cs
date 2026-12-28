using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Client.Tests.Session.Mage;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// The Atlan sword's chain as its file: the wand's job with another glyph, two other recipes and the Heavy Weapons check (docs/hazzard.md, "His goals"). The rows themselves against the pinned zip are <c>QuestCatalogSqlTests</c>,
/// exhaustive.
/// </summary>
public sealed class AtlanSwordTests
{
    private const uint Mote = 6353, Sliver = 6355, Nugget = 6354, Bar = 6329, QualityIngot = 6331, Dross = 6330, Glyph = 19409, Infused = 6345, Sword = 46088, Stone = 6320, StonedSword = 46094;

    /// <summary>The two recipes that differ from the wand's: source, target, result and the one line both branches say.</summary>
    public static TheoryData<int, uint, uint, uint, string> Recipes => new()
    {
        { 806, Glyph, QualityIngot, Infused, "You strongly imbue the pyreal with the essence of a sword." },
        { 6066, Stone, Sword, StonedSword, "The gem slips into the weapon altering its properties." },
    };

    private static Quest File => QuestCatalog.Get("atlan-sword");

    private static Quest Wand => QuestCatalog.Get("atlan-wand");

    private static QuestStep Recipe(uint source) => File.Steps.Single(s => s.Kind is QuestStepKind.Combine or QuestStepKind.Apply && s.Item!.Wcid == source);

    /// <summary>Step for step the same job: only the hunt's own words, the glyph, what is made of it and the thing worn at the end are the sword's.</summary>
    [Fact]
    public void Its_steps_are_the_wands_but_for_the_hunt_the_glyph_and_what_is_made()
    {
        Assert.Equal(Wand.Steps.Select(s => s.Kind), File.Steps.Select(s => s.Kind));
        Assert.Equal([4, 18, 19, 20, 24, 25], File.Steps.Zip(Wand.Steps).Where(p => Words(p.First) != Words(p.Second)).Select(p => p.First.Index));
        Assert.Equal(Wand.Start, File.Start);
        Assert.Null(File.Giver);
        Assert.Null(File.TimerSeconds);
        Assert.Null(File.Level);
        Assert.Empty(File.Todos);
    }

    // Records compare their lists by reference; a file's words are compared whole
    private static string Words(QuestStep step) => ErrandCompiler.Json(Wand with { Steps = [step with { Index = 0 }] });

    [Fact]
    public void It_is_the_climbs_once_for_a_swordsman_of_base_heavy_weapons_325_and_is_done_when_the_stoned_sword_arrives()
    {
        Assert.Equal(new QuestLadder(60, 126, true) { Wield = new QuestWield(StonedSword, FighterTemplate.HeavyWeapons, 325) }, File.Ladder);
        Assert.Equal((Wand.Ladder!.FromLevel, Wand.Ladder.BeforeLevel, Wand.Ladder.Once), (File.Ladder!.FromLevel, File.Ladder.BeforeLevel, File.Ladder.Once));
        Assert.Equal((StonedSword, StonedSword, QuestStepKind.Wear), (File.Done.Item!.Wcid!.Value, File.Steps[^1].Item!.Wcid!.Value, File.Steps[^1].Kind));
        Assert.EndsWith("Atlan Sword", File.Done.Item.Name, StringComparison.Ordinal); // how the finish goal finds it (FinishRule.ErrandOf)
        Assert.Null(QuestOffer.WhyNot(File, CharacterRole.Fighter));
        Assert.Equal("it asks for Heavy Weapons, a skill that is never trained", QuestOffer.WhyNot(File, CharacterRole.WarMage));
        Assert.Equal([FighterTemplate.HeavyWeapons, MageTemplate.Alchemy], QuestOffer.SkillsOf(File));
    }

    [Theory]
    [MemberData(nameof(Recipes))]
    public void Its_own_recipe_steps_are_their_rows_and_no_roll_is_in_them(int recipe, uint source, uint target, uint result, string line)
    {
        var s = Recipe(source);
        Assert.Equal((QuestStepKind.Apply, target, result, line, 1), (s.Kind, s.Target!.Wcid!.Value, s.Expect.Item!.Wcid!.Value, s.Expect.Reply!, s.Count ?? 1));
        Assert.Equal((line, result), (s.FailReply, s.FailItem!.Wcid!.Value));
        Assert.Null(s.RecipeSkill);
        Assert.Contains($"recipe row {recipe}", s.Source, StringComparison.Ordinal);
        Assert.Equal((MageTemplate.Alchemy, 150u), Assert.Single(File.Steps, t => t.RecipeSkill is not null) is { RecipeSkill: { } skill, RecipeDifficulty: { } difficulty } ? (skill, difficulty) : default);
    }

    [Fact]
    public void Silencia_sells_the_glyph_and_her_golem_makes_the_bare_sword_of_the_infused_ingot()
    {
        var buy = File.Steps.Single(s => s.Kind == QuestStepKind.Buy);
        Assert.Equal((2498u, Glyph, 1), (buy.Target!.Wcid!.Value, buy.Item!.Wcid!.Value, buy.Count!.Value));
        var give = File.Steps.Single(s => s.Kind == QuestStepKind.Give);
        Assert.Equal((6356u, Infused, Sword), (give.Target!.Wcid!.Value, give.Item!.Wcid!.Value, give.Expect.Item!.Wcid!.Value));
        Assert.Null(give.Expect.Reply); // the golem's emote 40711 says nothing: the sword arriving is the check
        Assert.Equal((Mote, 16, "crater-caves"), File.Steps.Single(s => s.Kind == QuestStepKind.HuntUntil) is { Item.Wcid: { } item, Count: { } count, Ground: { } ground } ? (item, count, ground) : default);
        Assert.Null(File.Steps.Single(s => s.Kind == QuestStepKind.HuntUntil).KillRate); // the wand's counts bolts
    }

    private static Quest Only(QuestStep step, QuestThing done) => QuestRig.Quest("test-sword", new QuestDone(null, null, done), null, step with { Index = 0 });

    /// <summary>The way home between the forge's parts: he sends /lifestone where he stands, with no spell in his book and no change of stance; a mage casts it.</summary>
    [Fact]
    public void A_way_home_is_the_command_for_him_and_the_spell_for_her()
    {
        var home = File.Steps.First(s => s.Kind == QuestStepKind.Recall);
        foreach (var (policy, knows, fail) in new[] { (Policies.Swordsman(), false, (string?)null), (Policies.Climber(), false, "recall:not-known") })
        {
            var rig = new QuestRig { RecallTo = (home.Place!.Cell, home.Place.Point!.Value) };
            rig.R.H.State.Policy = policy;
            Assert.Equal(knows, rig.R.H.State.Self.Spellbook.Knows(RecallHome.LifestoneRecallSpell));
            rig.Put(0x90D00100, new System.Numerics.Vector3(58.2f, 110.8f, 297.2f));

            var quest = Only(home, new QuestThing(StonedSword, "Minor Smoldering Atlan Sword"));
            rig.Run(new QuestRun(rig.Context(), quest, JourneyPlans.FromHome, null));

            Assert.Equal(fail is null ? ["recall", "mode:1"] : [], rig.Acts.Where(a => a == "recall" || a.StartsWith("mode:", StringComparison.Ordinal))); // 1 is peace, once home
            Assert.Equal(fail is null ? home.Place.Cell >> 16 : 0x90D0u, rig.R.H.State.Self.Position!.Value.CellId >> 16);
            Assert.Equal(fail is not null, rig.Lines("quest: key=test-sword").Any(l => l.Contains("fail=recall:not-known", StringComparison.Ordinal)));
        }
    }

    /// <summary>
    /// The last combine's roll lost: both bars are gone and the dross is in his pack. The run stops by name, which keeps the errand callable (<c>AutopilotSwordsmanTests</c>), and the chain starts again at its first step with the whole
    /// hunt open.
    /// </summary>
    [Fact]
    public void A_lost_roll_goes_back_to_the_hunt()
    {
        var rig = new QuestRig();
        var state = rig.R.H.State;
        state.Policy = Policies.Swordsman();
        rig.PackItem(0x80000701, Bar, "Pyreal Bar");
        rig.PackItem(0x80000702, Bar, "Pyreal Bar");
        rig.OnRecipe = (source, target) =>
        {
            rig.Removed(target);
            rig.Removed(source);
            rig.PackItem(0x80000703, Dross, "Pyreal Ingot");
            rig.System("You combine the two bars into an ingot.");
            rig.R.UseDone();
        };
        int Held(uint wcid) => GearInventory.CountOf(state, [], wcid);
        var roll = Recipe(Bar);
        Assert.Equal(roll.Index, QuestResume.From(File, Held).Step);

        var (_, status) = rig.Run(new QuestRun(rig.Context(), Only(roll, new QuestThing(QualityIngot, "Quality Pyreal Ingot")), JourneyPlans.FromHome, null));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("fail=combine:failed-roll", Assert.Single(rig.Lines("quest: key=test-sword from=")), StringComparison.Ordinal);
        Assert.True(AutopilotScenario.RecipeRollLost("combine:failed-roll"));
        Assert.Equal((0, 1), (Held(Bar), Held(Dross)));
        Assert.Equal(0, QuestResume.From(File, Held).Step);
        var open = HuntStockRule.OpenHunt(File, Held)!.Value;
        Assert.Equal((QuestStepKind.HuntUntil, 16, 0), (open.Step.Kind, open.Step.Count, open.Held));
    }

    /// <summary>Cut short anywhere, his chain starts again where the wand's does for the same things held, the glyph and what is made of it being his own.</summary>
    [Fact]
    public void A_cut_chain_starts_again_where_the_wands_does()
    {
        const uint Home = 0xA9B4, WandGlyph = 19410, WandInfused = 46141, BareWand = 46122, StonedWand = 46128;
        Dictionary<uint, uint> hers = new() { [Glyph] = WandGlyph, [Infused] = WandInfused, [Sword] = BareWand, [StonedSword] = StonedWand };
        foreach (var (held, step) in new ((uint Wcid, int Count)[], int)[]
        {
            ([], 0),
            ([(Mote, 15)], 0),
            ([(Mote, 16)], 6), // at home: the recall after the hunt is passed
            ([(Mote, 2), (Sliver, 2), (Nugget, 1), (Bar, 1)], 7), // 18 motes' worth in the chain's own forms
            ([(Bar, 2)], 9),
            ([(QualityIngot, 1)], 10),
            ([(QualityIngot, 1), (Glyph, 1)], 19),
            ([(Infused, 1)], 20),
            ([(Sword, 1)], 22), // at home: the recall down from the roof is passed
            ([(Stone, 1)], 0), // from the stone's own errand: no forging is skipped
            ([(Sword, 1), (Stone, 1)], 24),
            ([(StonedSword, 1)], 25),
        })
        {
            var his = QuestResume.From(File, w => held.Where(i => i.Wcid == w).Sum(i => i.Count), Home);
            var her = QuestResume.From(Wand, w => held.Where(i => hers.GetValueOrDefault(i.Wcid, i.Wcid) == w).Sum(i => i.Count), Home);
            Assert.True(his.Step == step && her.Step == step && his.WalkFirst == her.WalkFirst, $"{string.Join(", ", held)}: {his} and hers {her}");
        }
    }

    /// <summary>
    /// The last two steps: the stone in the sword, then the sword in his hand. Made before his base Heavy Weapons is 325 it stays in his pack: the errand is done, no wield is sent and the player reads why. At 325 it goes into his hand
    /// in the dirk's place, and his shield stays on.
    /// </summary>
    [Theory]
    [InlineData(323, "worn=waits base=323/325", "Academy Dirk + Round Shield")]
    [InlineData(325, "worn=yes", "Minor Smoldering Atlan Sword + Round Shield")]
    public void The_made_sword_goes_into_his_hand_or_waits_in_his_pack_until_his_skill_is_there(int heavyWeapons, string read, string inHand)
    {
        const string Waits = "Keeping the Minor Smoldering Atlan Sword in her pack for now: it asks for 325 Heavy Weapons before any buff, and she has 323. She takes it in hand once she gets there.";
        var rig = new QuestRig();
        rig.R.H.State.Policy = Policies.Swordsman();
        rig.R.H.Describe(SwordsmanSheet.At(60, (uint)heavyWeapons));
        var hands = new HandsServer(rig.R);
        hands.Wear(HandItem.AcademyDirk);
        hands.Wear(HandItem.RoundShield);
        var bare = hands.Give(HandItem.MadeAtlanSword with { Name = "Atlan Sword", Wcid = Sword });
        rig.PackItem(0x80000E01, Stone, "Minor Smoldering Stone");
        rig.OnRecipe = (source, target) =>
        {
            Assert.Equal((0x80000E01u, bare), (source, target));
            hands.Lose(bare);
            hands.Give(HandItem.MadeAtlanSword);
            rig.System("The gem slips into the weapon altering its properties.");
            rig.R.UseDone();
        };

        var quest = QuestRig.Quest("test-sword", File.Done, null, [.. File.Steps.TakeLast(2).Select((s, i) => s with { Index = i })]) with { Ladder = File.Ladder };
        var (run, status) = rig.Run(new QuestRun(rig.Context(), quest, JourneyPlans.FromHome, null), pump: hands.Pump);

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure);
        Assert.Contains(rig.Lines("quest_step: n=1 kind=wear"), l => l.Contains(read, StringComparison.Ordinal));
        Assert.Equal(inHand, hands.Hands);
        Assert.Equal(heavyWeapons >= 325, hands.Ops.Contains("wield:Minor Smoldering Atlan Sword"));
        Assert.Equal(heavyWeapons >= 325 ? null : Waits, ((IStationSays)run).Said?.Text);
        Assert.Null(AutopilotPlain.Jargon(Waits));
        Assert.Equal("Keeping the Minor Smoldering Atlan Sword in his pack for now: it asks for 325 Heavy Weapons before any buff, and he has 323. He takes it in hand once he gets there.", HisWords.Of(Waits));
    }
}
