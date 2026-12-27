using System.Text.Json;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Qwinnie owns the shortlist. Wren only files and works on explicitly transferred IDs.</summary>
internal static class WrenCasters
{
    internal const int PerElement = 3;
    internal const int FromLevel = 20;
    internal const uint Fire = 16, Bludgeon = 4;
    internal const string WhiteSapphire = "White Sapphire";
    internal static readonly SalvageMaterial Red = SalvageMaterials.ByName("Red Garnet")!;
    internal static readonly SalvageMaterial White = SalvageMaterials.ByName(WhiteSapphire)!;
    internal static SalvageMaterial MaterialFor(uint element) => element switch
    {
        Bludgeon => White,
        Fire => Red,
        _ => throw new ArgumentOutOfRangeException(nameof(element)),
    };

    internal static WrenStorage.Bag BestBag(IEnumerable<WrenStorage.Bag> stock, uint element)
    {
        var material = MaterialFor(element);
        return stock.Where(b => b.Material == material && b.Workmanship is >= 1 and <= 10)
            .OrderByDescending(b => b.Workmanship).ThenBy(b => b.Guid).FirstOrDefault();
    }

    internal sealed record Candidate(uint Id, uint Wcid, int Work, int Bonus, int Defence, int Mana, int Cantrips, int Score)
    {
        // Derive from the class so saved fire-only rosters need no migration.
        internal uint Element => Native(Wcid) == Bludgeon ? Bludgeon : Fire;
    }

    // ACE CasterWcids and world weenie_properties_int (DamageType, 45).
    internal static uint Native(uint wcid) => wcid switch
    {
        29260 or 31821 or 37225 => Bludgeon,
        29262 or 31823 or 37220 => Fire,
        _ => 0,
    };

    internal static bool Matches(Candidate c, uint element, Appraisal face) =>
        c.Element == element && Native(c.Wcid) == (face.Int(SelfEquipJudge.DamageTypeInt) ?? 0) &&
        (Native(c.Wcid) != 0 || c.Wcid is 2366 or 2472 or 2547 or 2548);

    internal static bool Active(bool paired, int level) => paired && level >= FromLevel;
    internal static bool Active(GameState state) => Active(WrenOffice.Paired(state), state.Self.Qualities.Level);

    private static bool Qualifies(uint wcid, int work, int bonus) =>
        Native(wcid) != 0 && work is >= 1 and <= 5 && bonus >= (wcid is 37220 or 37225 ? 7 : 4);

    internal static Candidate? Rate(uint id, uint wcid, int element, int work, int bonus, int defence, int mana, int cantrips)
    {
        if (element != Native(wcid) || !Qualifies(wcid, work, bonus)) return null;

        // Preserve the scale of scores already on file.
        var score = 1000 + 6 * bonus + 2 * defence + mana + 8 * cantrips
            + (defence >= 8 ? 4 : 0) + (mana >= 6 ? 4 : 0) - 5 * work;
        return new(id, wcid, work, bonus, defence, mana, cantrips, score);
    }

    internal static bool Untouched(Appraisal a) => a.Success && a.Workmanship is >= 1 and <= 10 &&
        (a.Int(171) ?? 0) == 0 && (a.Int(179) ?? 0) == 0 && !GearScore.Attuned(a) &&
        !GearScore.Bonded(a) && a.Int(AppraisalIds.ResistanceModifierType) is not > 0;

    internal static Candidate? Read(GameState state, WorldObject item, Appraisal? a)
    {
        if ((item.ItemType & SelfEquipJudge.CasterType) == 0 || a is null || !Untouched(a) ||
            RareItems.Is(item) || VendorStock.Retained(item, a) || KeepAsideRule.DefenceSkillNeeded(a) != null ||
            item.WielderId is > 0 || state.Self.Inventory.TryGetEquipped(item.Guid, out _)) return null;
        var own = CasterIntrinsic.Of(item.Guid, a, CasterFold.Of(state));
        var spells = SaleDesk.For(state).Spells;
        var useful = CantripJudge.Of(state).AllOf(a, id => spells.TryGetValue(id, out var s) ? s.Name : null).Count(c => c.Keeps);
        static int Points(double fraction) => (int)Math.Round(fraction * 100);
        return Rate(item.Guid, item.Weenie.WeenieClassId, a.Int(SelfEquipJudge.DamageTypeInt) ?? 0, a.Workmanship!.Value,
            Points((own.Elemental ?? 1) - 1), Points(own.Defence - 1), Points(own.ManaConversion), useful);
    }

    internal static List<Candidate> Best(IEnumerable<Candidate> pool) =>
        pool.Where(c => Qualifies(c.Wcid, c.Work, c.Bonus)).DistinctBy(c => c.Id)
            .GroupBy(c => c.Element).SelectMany(g => g.OrderByDescending(c => c.Score).ThenBy(c => c.Id).Take(PerElement))
            .OrderByDescending(c => c.Score).ThenBy(c => c.Id).ToList();

    // This is the custody record. Even an obsolete spare stays here until Qwinnie receives it.
    internal static List<Candidate> Roster() => WrenOffice.Read("casters") is { Length: > 0 } json
        ? JsonSerializer.Deserialize<List<Candidate>>(json) ?? [] : [];

    private static void Save(List<Candidate> roster) => WrenOffice.Publish("casters", JsonSerializer.Serialize(roster));

    internal static string Attempt(uint owner, uint item) => FormattableString.Invariant($"attempt-{owner}-{item}");

    private static IEnumerable<Candidate> Carried(GameState state) =>
        state.Self.Inventory.Carried.Select(e => state.Objects.TryGet(e.Guid, out var o) &&
            (o.ItemType & SelfEquipJudge.CasterType) != 0 && state.Appraisals.TryGet(e.Guid, out var a)
            ? Read(state, o, a) : null).OfType<Candidate>();

    internal static List<Candidate> Shortlist(GameState state, IEnumerable<Candidate>? finds = null) =>
        Best(Carried(state).Concat(Roster()).Concat(finds ?? [])
            .Where(c => WrenOffice.Read(Attempt(state.Self.Guid, c.Id)) is null));

    internal static bool Held(GameState state, WorldObject item) =>
        (item.ItemType & SelfEquipJudge.CasterType) != 0 && Active(state) &&
        Shortlist(state).Any(c => c.Id == item.Guid);

    // ACE 95ef426d RecipeManager.GetTinkerChance and SkillCheck.GetSkillChance.
    // Peridot (4435), White Sapphire (4453) and Red Garnet (4452) use the default material modifier of 20.
    // Fresh items only. Ignore augmentation bonuses to err on the safe side.
    internal static double Chance(int skill, int work, float bag)
    {
        if (work is < 1 or > 10 || bag is not (>= 1 and <= 10)) return 0;
        var difficulty = (int)Math.Floor(100f + work * 40f - bag * (bag >= work ? 2f : 1f) * 20f / 5f);
        return ManaConversionModel.SkillChance(skill, difficulty) / 3;
    }

    internal static int Skill(PlayerQualities q)
    {
        var formula = new SkillTableFormula(0, 1, 1, 2, 5, 1);
        return q.TryGetSkill(WrenScenario.Weapon, out var s) && s.AdvancementClass >= SkillRules.TrainedClass &&
            SkillRules.TryCurrent(q, WrenScenario.Weapon, formula, SkillRules.TrainedClass, out var value) ? (int)value : 0;
    }

    internal static WrenStorage.Move? File(GameState state, IReadOnlyList<Candidate> roster)
    {
        var pack = PackLayout.SidePacks(state).ElementAtOrDefault(WrenStorage.PackCount - 1);
        if (pack.Guid == 0) return null;
        var inv = state.Self.Inventory;
        var ordered = Best(roster.Where(c => state.Objects.TryGet(c.Id, out var obj) && obj.Weenie.WeenieClassId == c.Wcid &&
            (obj.ItemType & SelfEquipJudge.CasterType) != 0 && inv.Find(c.Id).Kind is InventoryPlaceKind.InSidePack or InventoryPlaceKind.MainPack));
        var filed = inv.ItemsIn(pack.Guid).Where(e => ordered.Any(c => c.Id == e.Guid)).ToArray();
        for (var i = 0; i < ordered.Count; i++)
        {
            var id = ordered[i].Id;
            if (i < filed.Length && filed[i].Guid == id) continue;
            if (pack.Free == 0 && inv.Find(id).Container != pack.Guid) return null;
            var slot = i < filed.Length ? inv.Find(filed[i].Guid).Placement : pack.Count;
            return new(id, pack.Guid, (uint)slot);
        }
        return null;
    }

    internal static void Remove(uint item)
    {
        var roster = Roster();
        if (roster.RemoveAll(c => c.Id == item) != 0) Save(roster);
    }

    internal static bool HasUsable(GameState state, uint except, uint element, bool requireRend = false)
    {
        var skills = new QualitiesSkills(state.Self.Qualities);
        var held = new List<uint>();
        GearInventory.Collect(state, held);
        return held.Any(id => id != except && state.Objects.TryGet(id, out var o) &&
            (o.ItemType & SelfEquipJudge.CasterType) != 0 && state.Appraisals.TryGet(id, out var a) && a.Success &&
            ((!requireRend && a.Int(SelfEquipJudge.DamageTypeInt) == element) || WarFactor.Rends(a, element)) &&
            SelfEquipJudge.WieldUnmet(a, skills) is null);
    }

    internal static Candidate? Requested(GameState state)
    {
        var roster = Best(Roster());
        Candidate? Spare(string key, uint element) =>
            uint.TryParse(WrenOffice.Read(key), out var id) && id != 0 && !state.Self.Inventory.Contains(id) &&
            WrenOffice.Read(Attempt(state.Self.Guid, id)) is null && HasUsable(state, id, element) ? roster.FirstOrDefault(c => c.Id == id && c.Element == element) : null;
        var blunt = Spare("bludgeon-next", Bludgeon);
        var fire = Spare("fire-next", Fire);
        if (blunt == null || fire == null) return blunt ?? fire;
        if (!HasUsable(state, blunt.Id, Bludgeon, requireRend: true)) return blunt;
        if (!HasUsable(state, fire.Id, Fire, requireRend: true)) return fire;
        return blunt.Score > fire.Score ? blunt : fire;
    }

    // Qwinnie authorizes one transfer at a time, only for ordinary sellable spares.
    internal static IEnumerable<ActionHandle?> Deposit(IGameSessionView session, uint wren, HuntingGround ground)
    {
        var state = session.State;
        var inv = state.Self.Inventory;
        if (!Active(state) || WrenOffice.Read("caster-pack") != wren.ToString(System.Globalization.CultureInfo.InvariantCulture)) yield break;
        var roster = Roster();
        foreach (var c in roster.Where(c => inv.Contains(c.Id)).ToList()) roster.Remove(c);
        Save(roster);
        var selected = Best(roster.Concat(Carried(state).Where(Spare)));
        foreach (var old in roster.Except(selected).ToArray())
        {
            if (PackView.MainPackFree(state) <= GearKeep.TakeBackFreeSlots || !string.IsNullOrEmpty(WrenOffice.Read("job"))) yield break;
            var request = FormattableString.Invariant($"{state.Self.Guid} {old.Id} return");
            WrenOffice.Publish("job", request);
            var until = session.Clock.Now + 10;
            while (!inv.Contains(old.Id) && session.Clock.Now < until) yield return null;
            if (!inv.Contains(old.Id) || WrenOffice.Read("job") != request) yield break;
            roster.Remove(old);
            Save(roster);
            WrenOffice.Publish("job", "");
        }

        foreach (var c in selected.Except(roster).ToArray())
        {
            if (!string.IsNullOrEmpty(WrenOffice.Read("job"))) yield break;
            if (!Spare(c)) continue;
            // Publish before sending so a disconnect cannot orphan a received caster.
            roster.Add(c);
            Save(roster);
            yield return session.Actions.Give(wren, c.Id, 1, ActionSource.Automation);
            if (inv.Contains(c.Id))
            {
                roster.Remove(c);
                Save(roster);
                yield break;
            }
        }

        bool Spare(Candidate candidate)
        {
            if (!inv.Contains(candidate.Id) || WrenOffice.Read(Attempt(state.Self.Guid, candidate.Id)) != null ||
                !state.Objects.TryGet(candidate.Id, out var item) ||
                !session.TryGetAppraisal(candidate.Id, out var a) || Read(state, item, a) is null) return false;
            var book = SaleDesk.For(state).BookOn(ground) with { FireReserve = static _ => false, SalvageKeeps = static _ => null };
            return SaleVerdict.Of(candidate.Id, item, false, book).Action == PackAction.Sell &&
                (HasUsable(state, candidate.Id, candidate.Element) ||
                    SelfEquipJudge.WieldUnmet(a, new QualitiesSkills(state.Self.Qualities)) != null);
        }
    }
}
