using System.Collections.Immutable;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Mage;

public sealed class MageResearchTests
{
    [Theory]
    [InlineData(38456u, true)]
    [InlineData(38920u, true)]
    [InlineData(41979u, false)] // shattered, needs repair
    [InlineData(39513u, false)] // boxed, cannot open a lock
    [InlineData(39287u, false)] // Golden Key
    [InlineData(38314u, false)] // Society Treasure Key
    public void Only_actual_forge_keys_are_reported_and_preserved_as_forge_keys(uint wcid, bool forge)
    {
        Assert.Equal(forge, MageResearch.IsManaForgeKey(wcid));
        Assert.Equal(forge, MageResearch.KeepReason(wcid) == "Mana Forge Key reserved for a chest");
    }

    [Theory]
    [InlineData(37361u)] // Ink of Direction
    [InlineData(38750u)] // prepared quill
    [InlineData(37777u)] // Flame Bolt inscription
    [InlineData(37155u)] // dual-use Mana Scarab
    public void Sale_keeps_research_even_when_the_caster_cannot_yet_use_it(uint wcid)
    {
        var state = new WorldActionRig().H.State;
        var item = LootRulesTests.Item(0x80, 1, wcid: wcid);
        var book = SaleContext.For(state, GroundCatalog.Get("tusker-armory"), "Qwinnie", ImmutableDictionary<uint, SpellInfo>.Empty);
        Assert.Equal("quest-item", SaleVerdict.Of(item.Guid, item, false, book).Rule);
        Assert.Contains(wcid, ResupplyRun.QuestItemWcids);
    }

    [Fact]
    public void Readiness_uses_the_furthest_held_step_and_checks_each_spell_independently()
    {
        var bolt = MageResearch.Recipes.Single(r => r.Spell == 4439);
        var vuln = MageResearch.Recipes.Single(r => r.Spell == 4481);
        var book = new Spellbook();
        var held = new Dictionary<uint, int> { [bolt.Raw.Wcid] = 1, [37155] = 1, [bolt.Ink.Wcid] = 1, [vuln.Ink.Wcid] = 1, [bolt.Glyph.Wcid] = 1 };

        Assert.Equal("materials-held", MageResearch.Assess(bolt, held, book).Status);
        Assert.Equal("materials-held", MageResearch.Assess(vuln, held, book).Status);
        held = new() { [bolt.Infused.Wcid] = 1, [bolt.Glyph.Wcid] = 1 };
        Assert.Equal([bolt.Ink], MageResearch.Assess(bolt, held, book).Missing);
        held = new() { [bolt.Prepared.Wcid] = 1 };
        Assert.Equal([bolt.Glyph], MageResearch.Assess(bolt, held, book).Missing);
        held[bolt.Glyph.Wcid] = 1;
        Assert.Equal("materials-held", MageResearch.Assess(bolt, held, book).Status);
        Assert.NotEqual("materials-held", MageResearch.Assess(vuln, held, book).Status);
        held = new() { [bolt.Inscription] = 1 };
        Assert.Equal("inscription-held", MageResearch.Assess(bolt, held, book).Status);
        book.ApplyDescription(new PlayerDescriptionMsg { Spells = ImmutableDictionary<uint, float>.Empty.Add(bolt.Spell, 1) });
        Assert.Equal("learned", MageResearch.Assess(bolt, held, book).Status);
    }

    [Fact]
    public void Gear_reports_exact_held_key_charges_and_scanned_stacks()
    {
        const uint key = 0x80001901, scarabs = 0x80001902, falseKey = 0x80001903;
        var rig = new WorldActionRig();
        rig.H.State.Policy = Policies.Of("plays_as = climber");
        Stage(key, 38917, charges: 1); // braced template starts with two uses
        Stage(scarabs, 37155, stack: 3);
        Stage(falseKey, 39287, charges: 2);
        rig.Describe([new ContentDesc(key, 0), new ContentDesc(scarabs, 0), new ContentDesc(falseKey, 0)]);

        using var json = JsonDocument.Parse(SteerPicture.Sheet(SteerPicture.ArmourSection, new J3aView(rig), null));
        var research = json.RootElement.GetProperty("research");
        Assert.True(research.GetProperty("book_known").GetBoolean());
        Assert.True(research.GetProperty("pack_known").GetBoolean());
        Assert.Equal(3, research.GetProperty("mana_scarabs").GetInt32());
        var actual = Assert.Single(research.GetProperty("keys").EnumerateArray());
        Assert.Equal("0x80001901", actual.GetProperty("guid").GetString());
        Assert.Equal(38917, actual.GetProperty("wcid").GetInt32());
        Assert.Equal(1, actual.GetProperty("charges").GetInt32());

        void Stage(uint guid, uint wcid, ushort? charges = null, ushort? stack = null)
        {
            var item = LootRulesTests.Item(0x80, 1, guid: guid, wcid: wcid);
            var weenie = item.Weenie with
            {
                Header = item.Weenie.Header | WeenieHeaderFlags.Container
                    | (charges.HasValue ? WeenieHeaderFlags.Structure : 0) | (stack.HasValue ? WeenieHeaderFlags.StackSize : 0),
                ContainerId = WorldActionRig.Player,
                Structure = charges,
                StackSize = stack,
            };
            rig.H.R.Reducer.OnCreateObject(rig.H.R.Context, item.Created with { Weenie = weenie }, isUpdate: false);
        }
    }

    [RequiresPinnedWorldSqlFact]
    public void World_tables_prove_the_recipe_chains_key_family_and_research_chests()
    {
        var targets = MageResearch.Recipes.Select(r => (long)r.Inscription).ToHashSet();
        var products = MageResearch.Recipes.SelectMany(r => new[] { (long)r.Infused.Wcid, r.Prepared.Wcid, r.Inscription }).ToHashSet();
        var steps = new HashSet<long> { 6222, 6224, 6226, 6234, 6235, 6309, 6313, 6319, 6335, 6378, 6437 };
        using var zip = File.OpenRead(RequiresPinnedWorldSqlFactAttribute.Find()!);
        var tables = WorldSqlDump.ReadZip(zip, new Dictionary<string, Func<SqlRow, bool>>
        {
            ["cook_book"] = r => steps.Contains(r.L("recipe_Id")),
            ["recipe"] = r => steps.Contains(r.L("id")) && products.Contains(r.L("success_W_C_I_D")),
            ["weenie_properties_d_i_d"] = r => r.L("type") == 28 && targets.Contains(r.L("object_Id")),
            ["weenie_properties_string"] = r => (r.L("type") == 13 && MageResearch.IsManaForgeKey((uint)r.L("object_Id")))
                || (r.L("type") == 12 && r.L("object_Id") is 38312 or 38445),
            ["weenie_properties_generator"] = r => (r.L("object_Id") == 9460 && r.L("weenie_Class_Id") == MageResearch.ManaForgeKey)
                || (r.L("object_Id") is 38312 or 38445 && r.L("where_Create") == 72),
            ["treasure_death"] = r => r.L("treasure_Type") == 1003,
        });

        var combinations = tables["cook_book"].View().ToLookup(r => (r.L("source_W_C_I_D"), r.L("target_W_C_I_D")));
        var recipes = tables["recipe"].View().ToDictionary(r => r.L("id"));
        var data = tables["weenie_properties_d_i_d"].View().ToDictionary(r => r.L("object_Id"), r => r.L("value"));
        foreach (var row in MageResearch.Recipes)
        {
            Product(row.Raw.Wcid, 37155, row.Infused.Wcid);
            Product(row.Infused.Wcid, row.Ink.Wcid, row.Prepared.Wcid);
            Product(row.Prepared.Wcid, row.Glyph.Wcid, row.Inscription);
            Assert.Equal(row.Spell, data[row.Inscription]);
        }
        var rolls = tables["weenie_properties_generator"].View().ToDictionary(r => r.L("object_Id"), r => r.L("weenie_Class_Id"));
        Assert.Equal(1003, rolls[38312]);
        Assert.Equal(1003, rolls[38445]);
        Assert.Equal(MageResearch.ManaForgeKey, rolls[9460]);
        Assert.Equal(7, Assert.Single(tables["treasure_death"].View()).L("tier"));
        var locks = tables["weenie_properties_string"].View().ToDictionary(r => r.L("object_Id"), r => r.S("value"));
        Assert.Equal("KeySocietyTreasure", locks[38312]);
        Assert.All(MageResearch.Reserves.Where(MageResearch.IsManaForgeKey), wcid => Assert.Equal(locks[38445], locks[wcid]));

        void Product(uint source, uint target, uint expected)
        {
            var recipe = recipes[Assert.Single(combinations[(source, target)]).L("recipe_Id")];
            Assert.Equal(expected, recipe.L("success_W_C_I_D"));
            Assert.Equal(0, recipe.L("skill"));
            Assert.Equal(0, recipe.L("difficulty"));
        }
    }
}
