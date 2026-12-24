using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Qwinnie's list of work clothes and jewellery transferred to Wren for wear only. It is independent of her own outfit search.</summary>
internal static class WrenArmor
{
    // The four SkillTable formulas are also checked by StandInSalvageTests.
    internal const uint Strength = 1, Endurance = 2, Coordination = 4, Focus = 5;
    internal sealed record Piece(uint Id, uint Wcid, uint Location, uint Coverage, int Lore, int Level,
        int Burden, Dictionary<uint, int> Bonuses);

    internal static List<CantripStatMod> Effects(Appraisal a) =>
        [.. a.Spells.Distinct().Select(AceCantripStatMods.Of).OfType<CantripStatMod>()
            .Where(row => !row.IsMultipleStat && row.Value > 0 && WearScore.IsCantrip(row.Name) &&
                ((row.IsSkill && row.Key is WrenScenario.Armor or WrenScenario.Weapon or WrenScenario.Item or WrenScenario.MagicItem) ||
                 (row.IsAttribute && row.Key is Focus or Strength or Endurance or Coordination)))
            .GroupBy(row => row.Key).Select(group => group.MaxBy(row => row.Value))];

    internal static Piece? Read(WorldObject item, Appraisal? a)
    {
        if (a is not { Success: true } || a.Spells.IsDefaultOrEmpty ||
            (item.ItemType & 0xE) == 0 || item.Weenie.ValidLocations is not > 0 || RareItems.Is(item) || VendorStock.Retained(item, a) ||
            GearScore.Attuned(a) || GearScore.Bonded(a) || KeepAsideRule.DefenceSkillNeeded(a) != null) return null;
        var gear = SelfEquipJudge.CandidateOf(item, a);
        if (!ArmourStore.IsWeighed(gear)) return null;
        var lines = Effects(a);
        if (lines.Count == 0) return null;
        var level = Math.Max(a.Int(SelfEquipJudge.UseRequiresLevelInt) ?? 0,
            a.WieldRequirements.Where(r => r.Type == 7).Select(r => r.Difficulty).DefaultIfEmpty().Max());
        return new(item.Guid, item.Weenie.WeenieClassId, gear.ValidLocations, gear.Coverage,
            a.Int(AppraisalIds.ArcaneLore) ?? 0, level, gear.Burden, lines.ToDictionary(r => r.Key, r => (int)r.Value));
    }

    // Keep the strongest of each non-stacking line, plus one easier or non-overlapping alternative.
    // One multi-cantrip piece can win several lines. At most sixteen distinct pieces.
    internal static List<Piece> Best(IEnumerable<Piece> pool)
    {
        var all = pool.DistinctBy(p => p.Id).ToList();
        var selected = new HashSet<uint>();
        foreach (var key in all.SelectMany(p => p.Bonuses.Keys).Distinct())
        {
            var eligible = all.Where(p => p.Bonuses.ContainsKey(key));
            var best = eligible.OrderByDescending(p => p.Bonuses[key]).ThenBy(p => p.Level).ThenBy(p => p.Lore)
                .ThenByDescending(p => p.Bonuses.Count).ThenBy(p => p.Burden).First();
            selected.Add(best.Id);
            var alternative = eligible.Where(p => p.Level <= best.Level && p.Lore <= best.Lore &&
                (p.Level < best.Level || p.Lore < best.Lore ||
                 ((p.Location & best.Location) == 0 && (p.Coverage & best.Coverage) == 0)))
                .OrderBy(p => p.Level).ThenBy(p => p.Lore).ThenByDescending(p => p.Bonuses[key])
                .ThenByDescending(p => p.Bonuses.Count).ThenBy(p => p.Burden).FirstOrDefault();
            if (alternative != null) selected.Add(alternative.Id);
        }
        return all.Where(p => selected.Contains(p.Id)).ToList();
    }

    internal static List<Piece> Roster() => WrenOffice.Read("work-armor") is { Length: > 0 } json
        ? JsonSerializer.Deserialize<List<Piece>>(json) ?? [] : [];

    private static void Save(List<Piece> pieces) => WrenOffice.Publish("work-armor", JsonSerializer.Serialize(pieces));

    internal static void Remove(uint id)
    {
        var pieces = Roster();
        if (pieces.RemoveAll(p => p.Id == id) > 0) Save(pieces);
    }

    internal static bool Wanted(GameState state, WorldObject item, Appraisal? a) =>
        WrenOffice.Paired(state) && ((item.ItemType & 0x6) != 0 || ReserveGear.For(state).TravelLight) &&
        item.WielderId is not > 0 && !state.Self.Inventory.TryGetEquipped(item.Guid, out _) &&
        Read(item, a) is { } p && Best(Roster().Append(p)).Any(x => x.Id == p.Id);

    internal static bool Held(GameState state, WorldObject item) =>
        WrenOffice.Paired(state) && (item.ItemType & 0xE) != 0 && state.Appraisals.TryGet(item.Guid, out var a) && Wanted(state, item, a);

    internal static MageLootItem Mark(MageLootItem loot, Appraisal a)
    {
        var lines = Effects(a);
        var grade = CantripGrade.Of([.. lines.Select(row => new CantripVerdict(row.Id, row.Name,
            row.IsSkill ? CantripUse.Trained : CantripUse.Attribute, "Wren's tinkering"))]);
        return loot with
        {
            KeepAside = loot.KeepAside ?? "Wren's tinkering armor, " + string.Join(", ", lines.Select(r => r.Name)),
            GreatCantrip = loot.GreatCantrip || grade.UsefulTier >= CantripGrade.MajorTier,
            Cantrips = grade > loot.Cantrips ? grade : loot.Cantrips,
        };
    }

    internal static Piece? Wearable(WorldObject item, Appraisal face, IGearSkills wearer) =>
        !GearScore.OutOfMana(face) && SelfEquipJudge.Unmet(face, wearer) == null ? Read(item, face) : null;

    // Only the strongest cantrip per stat stacks. Search up to three contributors:
    // the skill itself, Focus, and the other attribute. Compare in half skill points.
    internal static List<Piece> Outfit(IEnumerable<Piece> candidates, uint skill, uint occupied, uint covered)
    {
        var other = skill switch
        {
            WrenScenario.Armor => Endurance,
            WrenScenario.Weapon => Strength,
            WrenScenario.Item => Coordination,
            WrenScenario.MagicItem => Focus,
            _ => 0u,
        };
        if (other == 0) return [];
        var choices = candidates.Where(p => p.Bonuses.ContainsKey(skill) || p.Bonuses.ContainsKey(Focus) ||
            p.Bonuses.ContainsKey(other)).OrderBy(p => p.Id).ToArray();
        List<Piece> best = [], trial = [];
        var high = 0;
        Search(0, occupied, covered, 0, 0, 0);
        return best;

        void Search(int index, uint slots, uint coverage, int direct, int focus, int attribute)
        {
            var score = 2 * direct + focus + attribute;
            if (score > high || score == high && trial.Count < best.Count)
            {
                high = score;
                best = [.. trial];
            }
            if (trial.Count == 3) return;
            for (var i = index; i < choices.Length; i++)
            {
                var p = choices[i];
                if ((coverage & p.Coverage) != 0) continue;
                // Rings and bracelets offer alternative slots. Armour occupies its entire mask.
                var jewellery = p.Coverage == 0 && (p.Location & ArmourStore.JewelleryLocations) != 0;
                var free = jewellery ? p.Location & ArmourStore.JewelleryLocations & ~slots :
                    (slots & p.Location) == 0 ? p.Location : 0u;
                while (free != 0)
                {
                    var slot = jewellery ? free & (~free + 1u) : free;
                    free &= ~slot;
                    trial.Add(p.Location == slot ? p : p with { Location = slot });
                    Search(i + 1, slots | slot, coverage | p.Coverage,
                        Math.Max(direct, p.Bonuses.GetValueOrDefault(skill)), Math.Max(focus, p.Bonuses.GetValueOrDefault(Focus)),
                        Math.Max(attribute, p.Bonuses.GetValueOrDefault(other)));
                    trial.RemoveAt(trial.Count - 1);
                }
            }
        }
    }

    // The ordinary sale must first release the piece. No transfers of unreviewed or protected gear.
    internal static bool Spare(uint id, WorldObject item, SaleContext book) =>
        book.GearKeep(id) is not { Held: true } && book.OutfitHolds(id) == null && book.OutfitUnweighed(id) == null &&
        SaleVerdict.Of(id, item, false, book with { WorkArmor = static _ => false, SalvageKeeps = static _ => null }).Action == PackAction.Sell;

    internal static bool DeliveryDue(IGameSessionView session, HuntingGround ground)
    {
        var state = session.State;
        var inv = state.Self.Inventory;
        if (!WrenOffice.Paired(state) || !inv.ListsComplete || !ReserveGear.For(state).TravelLight ||
            !uint.TryParse(WrenOffice.Read("ready"), out var wren) || !WrenOffice.Verified(state, wren) ||
            !string.IsNullOrEmpty(WrenOffice.Read("job"))) return false;
        var book = SaleDesk.For(state).BookOn(ground);
        return inv.Carried.Any(e => state.Objects.TryGet(e.Guid, out var item) && Held(state, item) && Spare(e.Guid, item, book));
    }

    internal static IEnumerable<ActionHandle?> Deposit(IGameSessionView session, uint wren, HuntingGround ground)
    {
        var state = session.State;
        var inv = state.Self.Inventory;
        if (!WrenOffice.Paired(state) || !inv.ListsComplete) yield break;
        var roster = Roster();
        if (roster.RemoveAll(p => inv.Contains(p.Id)) != 0) Save(roster);
        var book = SaleDesk.For(state).BookOn(ground);
        Piece? Released(uint id) => state.Objects.TryGet(id, out var o) && o.WielderId is not > 0 &&
            !inv.TryGetEquipped(id, out _) && session.TryGetAppraisal(id, out var a) && Read(o, a) is { } p &&
            Spare(id, o, book) ? p : null;
        var incoming = inv.Carried.Select(e => Released(e.Guid)).OfType<Piece>()
            .Where(p => p.Coverage != 0 || ReserveGear.For(state).TravelLight);
        var wanted = Best(roster.Concat(incoming));
        foreach (var piece in wanted.Where(p => inv.Contains(p.Id)).OrderByDescending(p => p.Burden))
        {
            if (Released(piece.Id) == null) continue;
            // Register before the give. A failed give leaves the piece protected on Qwinnie.
            roster.Add(piece);
            Save(roster);
            yield return session.Actions.Give(wren, piece.Id, 1, ActionSource.Automation);
            if (inv.Contains(piece.Id))
            {
                roster.Remove(piece);
                Save(roster);
                break; // still return pieces displaced by earlier successful transfers
            }
        }

        // Wren returns superseded pieces intact. Only Qwinnie's normal gear review can release them.
        var keep = Best(roster).Select(p => p.Id).ToHashSet();
        foreach (var old in roster.Where(p => !keep.Contains(p.Id)).ToList())
        {
            WrenOffice.Publish("job", FormattableString.Invariant($"{state.Self.Guid} {old.Id} armor-return"));
            var until = session.Clock.Now + 10;
            while (!inv.Contains(old.Id) && session.Clock.Now < until) yield return null;
            if (!inv.Contains(old.Id)) yield break;
            roster.Remove(old);
            Save(roster);
            WrenOffice.Publish("job", "");
            yield return session.Actions.Identify(old.Id);
        }
    }
}
