using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Client.Tests.Session.Mage;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// The Atlan sword's chain as its file: the wand's job with another glyph, two other recipes and the Heavy Weapons check (docs/hazzard.md, "His goals"). The rows themselves against the pinned zip are <c>QuestCatalogSqlTests</c>,
/// exhaustive.
/// </summary>
public sealed class AtlanSwordTests
{
    private const uint Mote = 6353, Bar = 6329, QualityIngot = 6331, Dross = 6330, Glyph = 19409, Infused = 6345, Sword = 46088, Stone = 6320, StonedSword = 46094;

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
}
