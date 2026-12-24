using System.Text.Json;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Value ordinary improvements on a newly imbued spare before Wren returns it.</summary>
internal static class WrenFollowups
{
    internal const string Steel = "Steel", Opal = "Opal";
    internal const double SurvivalFloor = 0.99; // Policy for the whole series, conditional on winning the imbue.
    internal const int ArmorGain = 20; // ACE RecipeManager mutation 0x38000011.
    internal const int Limit = 10; // ACE RecipeManager.TinkeringDifficulty, including the imbue.

    // Qwinnie supplies the same bolt and known auras that her caster judge uses.
    internal sealed record Casting(uint Owner, uint Item, int Skill, uint Mana, uint Power, double Link, double Drinker)
    {
        internal double OpalFactor(int manaBonus)
        {
            if (Skill <= 0 || Mana == 0 || Power == 0 || Link <= 0) return 1;
            double Cost(int points) => ManaConversionModel.ExpectedCost(Mana, Power,
                (uint)Math.Round(Skill * (1 + points / 100.0 * Link)));
            return Cost(manaBonus) / Cost(manaBonus + 1);
        }
    }

    private static string TermsKey(uint element) => element == WrenCasters.Bludgeon ? "bludgeon-terms" : "fire-terms";

    internal static void PublishCasting(GameState state, uint item, uint element)
    {
        var skills = new QualitiesSkills(state.Self.Qualities);
        var terms = CasterTerms.OfLadder(state, SaleDesk.For(state).Spells, element, out _,
            Wardrobe.For(state).KeepCastChance);
        var skill = skills.AdvancementClass(MageTemplate.ManaConversion) >= SkillRules.TrainedClass
            ? skills.Current(MageTemplate.ManaConversion) ?? 0 : 0;
        WrenOffice.Publish(TermsKey(element), JsonSerializer.Serialize(new Casting(state.Self.Guid, item, skill,
            terms.Bolt?.BaseMana ?? 0, terms.Bolt?.Power ?? 0, terms.Auras.ManaConversionFactor, terms.Auras.ElementalAdd)));
    }

    internal static Casting? ReadCasting(uint owner, uint item, uint element)
    {
        if (WrenOffice.Read(TermsKey(element)) is not { } json) return null;
        try
        {
            var terms = JsonSerializer.Deserialize<Casting>(json);
            return terms?.Owner == owner && terms.Item == item ? terms : null;
        }
        catch (JsonException) { return null; }
    }

    // ACE RecipeManager.GetTinkerChance, GetMaterialMod and TinkeringDifficulty. Ordinary rolls
    // do not have the imbue divisor. Keep single precision through the difficulty floor.
    internal static double Chance(int skill, int work, float bag, int slot, string material)
    {
        ReadOnlySpan<float> attempts = [1f, 1.1f, 1.3f, 1.6f, 2f, 2.5f, 3f, 3.5f, 4f, 4.5f];
        if (skill <= 0 || work is < 1 or > 10 || bag is not (>= 1 and <= 10) || slot is < 2 or > Limit) return 0;
        var modifier = material switch { Steel or WrenGreen.Material => 12f, Opal => 11f, _ => 0f };
        if (modifier == 0) return 0;
        var difficulty = (int)Math.Floor((modifier * 5 + work * modifier * 2 - bag * (bag >= work ? 2 : 1) * modifier / 5)
            * attempts[slot - 1]);
        return ManaConversionModel.SkillChance(skill, difficulty);
    }

    // RecipeManager_New.GetNewRecipe, Steel 3860 and WorldObject.IsEnchantable.
    internal static bool SteelTarget(uint type, uint? locations, Appraisal face) =>
        (type == 2 || (type == 4 && locations is 1 or 0x20 or 0x100)) &&
        (face.Int(AppraisalIds.ResistMagic) ?? 0) < 9999 && ArmourBase.Level(face) > 0;

    internal static int ManaBonus(Appraisal a) =>
        (int)Math.Round(CasterIntrinsic.Of(a.Guid, a, CasterFold.None).ManaConversion * 100);

    internal static bool StillSafe(IGameSessionView session, WrenHistory.Roll roll, uint bag)
    {
        var state = session.State;
        var inv = state.Self.Inventory;
        var skill = roll.Material == Steel ? WrenScenario.Armor : WrenScenario.MagicItem;
        return inv.ListsComplete && inv.Contains(roll.Target) && !inv.TryGetEquipped(roll.Target, out _) &&
            state.Objects.TryGet(roll.Target, out var item) && item.Weenie.WeenieClassId == roll.AutoWcid &&
            inv.Contains(bag) && state.Objects.TryGet(bag, out var tool) &&
            tool.Weenie.WeenieClassId == SalvageMaterials.ByName(roll.Material)?.BagWcid &&
            tool.Weenie.Structure == SalvageMaterials.BagUnits && tool.Weenie.Workmanship == roll.BagWork &&
            state.Self.Qualities.TryGetSkill(skill, out var trained) && trained.AdvancementClass >= SkillRules.TrainedClass &&
            WrenOffice.Skill(session, skill) is > 0 and var current && current == roll.Skill &&
            Chance(current, roll.ItemWork, roll.BagWork ?? 0, roll.Slot, roll.Material) == roll.Chance;
    }

    internal sealed record Plan(WrenStorage.Bag First, double Chance, int Count, double Survival, double Expected);

    internal static IEnumerable<WrenStorage.Bag> Available(IEnumerable<WrenStorage.Bag> stock, WrenGreen? order,
        IReadOnlyList<WrenHistory.Roll> history, uint target)
    {
        var spentOpal = history.Any(r => r.Target == target && r.Material == Opal);
        var pending = order != null && !history.Any(r => r.Target == order.Target &&
            (r.Outcome == "destroyed" || (r.Slot >= 3 && r.Outcome == "success")));
        return stock.Where(b => !(spentOpal && b.Material.Name == Opal) &&
            !(pending && (b.Guid == order!.FirstBag || b.Guid == order.SecondBag)));
    }

    // Compare stopping now with every feasible depth. A destroyed piece contributes zero.
    // Try the best N bags, saving the strongest for the hardest slots. Consider one Opal at
    // every insertion point, including before Green Garnet. Replan on each fresh inspection.
    internal static Plan? Choose(IEnumerable<WrenStorage.Bag> stock, int skill, int work, int used,
        double survival, int? armor, int? bonus, int mana, Casting? casting)
    {
        if (used is < 1 or >= Limit || survival is not (>= SurvivalFloor and <= 1)) return null;
        var bags = stock.Where(b => b.Guid != 0 && b.Workmanship is >= 8 and <= 10).DistinctBy(b => b.Guid)
            .OrderByDescending(b => b.Workmanship).ThenBy(b => b.Guid).ToArray();
        var primary = armor > 0 ? Steel : bonus > 0 ? WrenGreen.Material : null;
        var main = bags.Where(b => b.Material.Name == primary).Take(Limit - used).ToArray();
        var opal = bags.FirstOrDefault(b => b.Material.Name == Opal);
        var manaFactor = armor == null && opal.Guid != 0 ? casting?.OpalFactor(mana) ?? 1 : 1;
        var elemental = 1 + (bonus ?? 0) / 100.0 + (casting?.Drinker ?? 0);
        Plan? best = null;
        for (var n = 0; n <= main.Length; n++)
        {
            var benefit = armor is > 0
                ? ArmorReport.FactorOf(armor.Value) / ArmorReport.FactorOf(armor.Value + n * ArmorGain)
                : (elemental + n / 100.0) / elemental;
            if (n > 0) Consider(n, -1, benefit);
            if (manaFactor > 1 && used + n < Limit)
                for (var i = 0; i <= n; i++) Consider(n, i, benefit * manaFactor);
        }
        return best;

        void Consider(int n, int insert, double benefit)
        {
            var count = n + (insert < 0 ? 0 : 1);
            var chance = 1.0;
            var first = insert == 0 ? opal : main[n - 1];
            var firstChance = 0.0;
            for (int i = 0, index = n; i < count; i++)
            {
                var bag = i == insert ? opal : main[--index];
                var p = Chance(skill, work, bag.Workmanship, used + i + 1, bag.Material.Name);
                if (i == 0) firstChance = p;
                chance *= p;
                if (survival * chance < SurvivalFloor) return;
            }
            var expected = chance * benefit;
            if (expected > (best?.Expected ?? 1))
                best = new(first, firstChance, count, survival * chance, expected);
        }
    }
}
