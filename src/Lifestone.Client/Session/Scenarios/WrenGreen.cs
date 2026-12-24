using System.Text.Json;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>A paired, explicit order for the next two ordinary improvements after Fire Rending.</summary>
internal sealed record WrenGreen(uint Owner, uint Wren, uint Target, uint Wcid, int Work, int FireBonus,
    uint FirstBag, uint SecondBag, double FirstFloor, double SecondFloor)
{
    internal const string Material = "Green Garnet";
    private static readonly SalvageMaterial Green = SalvageMaterials.ByName(Material)!;

    internal static WrenGreen? Read(uint owner, uint wren)
    {
        if (WrenOffice.Read(FormattableString.Invariant($"green-{owner}")) is not { } json) return null;
        try
        {
            var order = JsonSerializer.Deserialize<WrenGreen>(json);
            return order is { Target: > 0, Wcid: > 0, Work: >= 1 and <= 10, FireBonus: > 0,
                FirstBag: > 0, SecondBag: > 0, FirstFloor: >= 0.99 and <= 1, SecondFloor: >= 0.99 and <= 1 }
                && order.FirstBag != order.SecondBag && order.Owner == owner && order.Wren == wren ? order : null;
        }
        catch (JsonException) { return null; }
    }

    // ACE RecipeManager.GetNewRecipe (5202), GetMaterialMod, TinkeringDifficulty and
    // GetTinkerChance. Ordinary improvements use the full skill chance, without the imbue divisor.
    internal static double Chance(int skill, int work, float bag, int slot)
    {
        if (skill <= 0 || work is < 1 or > 10 || bag is not (>= 1 and <= 10) || slot is not (2 or 3)) return 0;
        const float modifier = 12;
        var difficulty = (int)Math.Floor((modifier * 5 + work * modifier * 2 - bag * (bag >= work ? 2 : 1) * modifier / 5)
            * (slot == 2 ? 1.1f : 1.3f));
        return ManaConversionModel.SkillChance(skill, difficulty);
    }

    internal uint Bag(int slot) => slot switch { 2 => FirstBag, 3 => SecondBag, _ => 0 };

    internal bool Supplied(string? manifest, int slot) =>
        manifest != null && slot is 2 or 3 && Enumerable.Range(slot, 4 - slot).All(i =>
            manifest.Split('\n').Contains(FormattableString.Invariant($"{Green.Id} {Bag(i)}")));

    internal bool Matches(GameState state, Appraisal a) =>
        state.Objects.TryGet(Target, out var caster) && caster.Weenie.WeenieClassId == Wcid &&
        (caster.ItemType & SelfEquipJudge.CasterType) != 0 && a.Guid == Target && a.Success &&
        a.Workmanship == Work && a.Int(SelfEquipJudge.DamageTypeInt) == WrenCasters.Fire && WarFactor.RendsFire(a) &&
        !GearScore.Bonded(a) && !GearScore.Attuned(a) && !RareItems.Is(caster) && !VendorStock.Retained(caster, a);

    internal static int? Bonus(Appraisal a, CasterFold fold) =>
        CasterIntrinsic.Of(a.Guid, a, fold).Elemental is { } value ? (int)Math.Round((value - 1) * 100) : null;

    internal int Next(Appraisal a, CasterFold fold)
    {
        if (a.Guid != Target || !a.Success || a.Workmanship != Work || !WarFactor.RendsFire(a) ||
            a.Int(SelfEquipJudge.DamageTypeInt) != WrenCasters.Fire ||
            a.Int(171) is not (1 or 2) || Bonus(a, fold) != FireBonus + a.Int(171) - 1) return 0;
        var next = a.Int(171)!.Value + 1;
        return WrenHistory.CanFollow(Owner, Target, Work, next) ? next : 0;
    }

    internal WrenHistory.Roll? Plan(IGameSessionView session, Appraisal a, int slot)
    {
        var state = session.State;
        var inv = state.Self.Inventory;
        var bag = Bag(slot);
        if (bag == 0 || !inv.ListsComplete || !inv.Contains(Target) || inv.TryGetEquipped(Target, out _) ||
            !Matches(state, a) || !inv.Contains(bag) || !state.Objects.TryGet(bag, out var tool) ||
            tool.Weenie.WeenieClassId != Green.BagWcid || tool.Weenie.Structure != SalvageMaterials.BagUnits ||
            tool.Weenie.Workmanship is not (>= 8 and <= 10) ||
            !state.Self.Qualities.TryGetSkill(WrenScenario.MagicItem, out var trained) ||
            trained.AdvancementClass < SkillRules.TrainedClass ||
            WrenOffice.Skill(session, WrenScenario.MagicItem) is not { } skill) return null;
        var odds = Chance(skill, Work, tool.Weenie.Workmanship.Value, slot);
        if (odds < (slot == 2 ? FirstFloor : SecondFloor)) return null;
        var original = WrenHistory.Read(Owner)?.FirstOrDefault(r => r.Target == Target);
        return original == null ? null : new(session.Clock.Time.GetUtcNow(), Target, original.Item, Work,
            Material, tool.Weenie.Workmanship, skill, odds, "unconfirmed", Slot: slot, ExpectedFire: FireBonus + slot - 1);
    }
}
