using System.Reflection;
using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-gear-lore</c>; docs/session.md section 146): the field's replace and its check after, on the scripted ACE of the re-wield tests (<see cref="RelightCloset"/>: a wield answered as ACE answers it, its spells cast
/// on her only when the test says ACE's activation lets them). Run 10 (<c>cache/m6/sprint/run10/step3-levelup.log</c>, 2026-11-21): the replace of 08:26:02.167 took off the Shoes 0x80007000, lit on her, and put on Shoes
/// 0x8000DB5B, whose spells ACE left off; the check after logged <c>gear-spells-not-lit</c> at 08:26:06.713 and nothing followed. What these prove: the field's own judge (the trip's published pick, read by the loot
/// step) takes no working great cantrip off for a find whose own cannot light now; a replace whose new piece did not light, where the old one had, is undone at once through the wear service, each step checked; and
/// with the old piece dark there is nothing to undo.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const uint GearLoreMinorQuickness = 2582, GearLoreMajorEndurance = 2573, GearLoreMajorFocus = 2574;

    /// <summary>The re-wield rig with the spells these pieces cast in its table (illustrative rows: the schools are the spells', the categories and powers stand-ins).</summary>
    private static Rig GearLoreRig()
    {
        var r = RelightRig();
        r.Table[GearLoreMinorQuickness] = RelightRow(GearLoreMinorQuickness, "Minor Quickness", MagicSchool.CreatureEnchantment, 903, 1);
        r.Table[GearLoreMajorEndurance] = RelightRow(GearLoreMajorEndurance, "Major Endurance", MagicSchool.CreatureEnchantment, 904, 2);
        r.Table[GearLoreMajorFocus] = RelightRow(GearLoreMajorFocus, "Major Focus", MagicSchool.CreatureEnchantment, 902, 2);
        return r;
    }

    /// <summary>The loot step's own check before of a replace (its <c>BeginSwap</c>), asked as the Wearing stage asks it for a decided replace: the old piece worn, the new one in her pack.</summary>
    private static void BeginReplace(Rig r, object loot, uint find, uint old)
    {
        var choice = new SelfEquipChoice(SelfEquipKind.Replace, find, "Shoes", RelightChest, old, "a test's replace (the shape of run 10's 08:26:02.166 verdict)");
        var olds = SelfEquipJudge.Worn(r.R.H.State).Where(w => w.Guid == old).ToList();
        var args = new object?[] { r.View, r.Now, choice, (IReadOnlyList<WornPiece>)olds, false, null };
        var begun = (bool)loot.GetType().GetMethod("BeginSwap", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(loot, args)!;
        Assert.True(begun, (string?)args[5]);
    }

    [Fact]
    public void M6_gear_lore_a_replace_whose_new_piece_did_not_light_where_the_old_one_had_is_undone_at_once_and_each_step_is_checked()
    {
        const uint Old = 0x80007C01, Find = 0x80007C02;
        var r = GearLoreRig();
        var closet = new RelightCloset(r);
        var scenario = r.Scenario(new FakeWalk());
        var loot = ToTheLoot(r, scenario, closet);
        closet.Lore(200);
        closet.WornPiece("Shoes", Old, RelightChest, RelightChestCoverage, 100, RelightMinorFocus);
        closet.Cast(closet.Entry(RelightMinorFocus, 1, Old)); // lit on her
        closet.Lights[Old] = [closet.Entry(RelightMinorFocus, 1, Old)]; // ACE lights it again at its next wield
        closet.PackPiece("Shoes", Find, RelightChest, RelightChestCoverage, 900, RelightMinorFocus, GearLoreMinorQuickness); // ItemDifficulty over her lore: ACE wields it and casts nothing (no Lights entry)
        Assert.True(WearScore.LitOn(r.R.H.State.Self.Qualities, Old));

        BeginReplace(r, loot, Find, Old);
        WearingPass(r, scenario, loot, closet, frames: 80);

        var lines = string.Join(" | ", GearLines(r));
        Assert.True(LinesWith(r, $"loot: gear: replace: check before: no attacker on her; worn 'Shoes' 0x{Old:X8} at 0x200 (lit on her); 'Shoes' 0x{Find:X8} in her pack") == 1, lines);
        Assert.True(LinesWith(r, $"loot: gear: replace: check after: 'Shoes' 0x{Find:X8} worn, its spells not seen on her within 3 s (named: gear-spells-not-lit)") == 1, lines);
        Assert.True(LinesWith(r, $"loot: gear: replace: recovery (named: gear-unlit-put-back): 'Shoes' 0x{Find:X8} went on with its spells off (activation: Arcane Lore ") == 1, lines);
        Assert.True(LinesWith(r, $" < 900 (its spells would stay off; retail: \"Your Arcane Lore is too low to use that item's magic.\")) and 'Shoes' 0x{Old:X8} was lit on her before the swap: the swap is undone at once") == 1, lines);
        Assert.True(LinesWith(r, $"loot: gear: replace: recovery: check before: 'Shoes' 0x{Find:X8} worn at 0x200; off to ") == 1, lines);
        Assert.True(LinesWith(r, $"loot: gear: replace: recovery: 'Shoes' 0x{Find:X8} off: ") == 1 && LinesWith(r, "check: off, in her pack") == 2, lines); // the old piece's take-off and the new one's
        Assert.True(LinesWith(r, $"loot: gear: replace: recovery: 'Shoes' 0x{Old:X8} back on at 0x200: ") == 1 && LinesWith(r, "check: worn again") == 1, lines);
        Assert.True(LinesWith(r, $"loot: gear: replace: recovery: check after (named: gear-unlit-put-back): 'Shoes' 0x{Old:X8} worn again, its spells active on her; 'Shoes' 0x{Find:X8} in her pack, not worn again by the field this run") == 1, lines);

        Assert.True(closet.Worn(Old) && WearScore.LitOn(r.R.H.State.Self.Qualities, Old), lines);
        Assert.True(!closet.Worn(Find) && r.R.H.State.Self.Inventory.Find(Find).Held, lines);
        Assert.Equal((1, 1, 1, 1), (closet.TakeOffs(Old), closet.Wields(Old), closet.TakeOffs(Find), closet.Wields(Find)));
        Assert.DoesNotContain(r.Log.Entries, e => e.Severity == LogSeverity.Error && e.Line.Contains("loot: gear:", StringComparison.Ordinal));
    }

    [Fact]
    public void M6_gear_lore_a_replace_whose_new_piece_did_not_light_where_the_old_one_was_dark_too_is_not_undone()
    {
        const uint Old = 0x80007C03, Find = 0x80007C04;
        var r = GearLoreRig();
        var closet = new RelightCloset(r);
        var scenario = r.Scenario(new FakeWalk());
        var loot = ToTheLoot(r, scenario, closet);
        closet.Lore(200);
        closet.WornPiece("Shoes", Old, RelightChest, RelightChestCoverage, 900, RelightMinorFocus); // its spells off on her (no entry cast by it), and her lore short of it
        closet.PackPiece("Shoes", Find, RelightChest, RelightChestCoverage, 900, RelightMinorFocus, GearLoreMinorQuickness);

        BeginReplace(r, loot, Find, Old);
        WearingPass(r, scenario, loot, closet, frames: 80);

        var lines = string.Join(" | ", GearLines(r));
        Assert.True(LinesWith(r, "(named: gear-spells-not-lit)") == 1, lines);
        Assert.True(LinesWith(r, "gear-unlit-put-back") == 0, lines);
        Assert.True(closet.Worn(Find) && !closet.Worn(Old), lines);
        Assert.Equal((1, 0, 0, 1), (closet.TakeOffs(Old), closet.Wields(Old), closet.TakeOffs(Find), closet.Wields(Find)));
    }

    [Fact]
    public void M6_gear_lore_the_fields_own_judge_takes_no_working_great_cantrip_off_for_a_find_whose_own_cannot_light_now()
    {
        // Run 10's set at a corpse: the worn Shoes casting a Major Endurance lit on her, the worn pauldrons casting a second Major Endurance, and the find in her pack, eight times the armour, casting Major Focus behind an
        // ItemDifficulty over her lore. The loot step judges it with the trip's published pick (FightScenario.WearJudge, the gear phase's judge with its terms), as it judged the live find.
        const uint Old = 0x80007C05, Pauldrons = 0x80007C06, Find = 0x80007C07;
        var r = GearLoreRig();
        var closet = new RelightCloset(r);
        var scenario = r.Scenario(new FakeWalk());
        var spells = new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>(r.Table);
        var ladder = LadderLoader.WarMage;
        var terms = new WearTerms(ladder.WearScore, new CasterTerms(ladder.CasterScore, new CasterBolt("Flame Bolt V", 25, 200), CasterAuras.None), 171, ladder.RungFor(49).Health!.Hitter, ArmourLines.Of(ladder.GateOf("abode"))) { Capacity = 17_250 };
        var judge = Wardrobe.For(r.R.H.State).JudgeOn(GroundCatalog.Get("tusker-abode"), spells).WithWear(terms);
        typeof(FightScenario).GetField("<WearJudge>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(scenario, (Func<SelfEquipJudge?>)(() => judge));
        var loot = ToTheLoot(r, scenario, closet);
        closet.Lore(200);
        closet.ArmourLevel = 100;
        closet.WornPiece("Shoes", Old, RelightChest, RelightChestCoverage, 100, GearLoreMajorEndurance);
        closet.Cast(closet.Entry(GearLoreMajorEndurance, 1, Old));
        closet.WornPiece("Scalemail Pauldrons", Pauldrons, 0x1000, 0x2000, 100, GearLoreMajorEndurance);
        closet.Cast(closet.Entry(GearLoreMajorEndurance, 2, Pauldrons));
        closet.ArmourLevel = 800;
        closet.PackPiece("Shoes", Find, RelightChest, RelightChestCoverage, 900, GearLoreMajorFocus);
        var verdict = judge.Judge(SelfEquipJudge.CandidateOf(r.R.H.State, r.R.H.State.Objects.TryGet(Find, out var o) ? o : throw new InvalidOperationException("no find")), SelfEquipJudge.Worn(r.R.H.State), new QualitiesSkills(r.R.H.State.Self.Qualities));

        // the Wearing stage with the find to judge, as the corpse's own finds are queued. Before the fix: "replace with 'Shoes' ...: wear pick: beats what it displaces by more than the swap margin 0.1", the
        // great cantrips tied (the pauldrons' Major Endurance stays), and the swap ran, as live
        ((Queue<uint>)LootField(loot, "_wear").GetValue(loot)!).Enqueue(Find);
        WearingPass(r, scenario, loot, closet, frames: 40);

        var lines = string.Join(" | ", GearLines(r));
        Assert.True(LinesWith(r, "loot: gear: replace") == 0, lines + " || " + verdict.Why);
        Assert.True(closet.Worn(Old) && !closet.Worn(Find), lines);
        Assert.Equal((0, 0), (closet.TakeOffs(Old), closet.Wields(Find)));

        // the verdict the field read: kept for the review with the lore it waits on, the guard's line said
        Assert.True(verdict.Kind == SelfEquipKind.Review && verdict.LoreNeed == 900, verdict.Why);
        Assert.Contains($"the worn 'Shoes' 0x{Old:X8} casts a great cantrip useful to her that works for her now (its spells are on her) and this piece's own great cantrip cannot light now (not yet: activation: Arcane Lore ", verdict.Why, StringComparison.Ordinal);
    }
}
