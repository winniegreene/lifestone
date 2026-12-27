using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>Appraised item growth and the mage's conservative comparisons for the back, blue and yellow sigil slots.</summary>
public static class GrowingEquipment
{
    internal const uint CloakSlot = (uint)EquipMask.Cloak;
    internal const uint BlueSlot = (uint)EquipMask.SigilOne;
    internal const uint YellowSlot = (uint)EquipMask.SigilTwo;
    internal const uint BlueWcid = Quests.MageMilestones.BlueSigil;
    internal const uint YellowWcid = Quests.MageMilestones.YellowSigil;
    private const uint SigilSlots = BlueSlot | YellowSlot | (uint)EquipMask.SigilThree;
    internal const uint SetId = 265, ProcSpell = 55, CloakWeaveProc = 352;
    private static readonly uint[] RatingIds = [307, 308, 314, 315, 316, 317, 323, 331, 350, 351, 383, 384];
    private static readonly ConditionalWeakTable<GameState, HashSet<uint>> FailedWields = new();

    internal readonly record struct Growth(int Rank, int Cap, ulong TotalXp, ulong NextXp)
    {
        internal static Growth? Read(Appraisal? appraisal)
        {
            if (appraisal is not { Success: true } a || a.Int64(5) is not (> 0 and var baseXp)
                || a.Int(319) is not (>= 1 and <= 5 and var cap) || a.Int(320) is not (>= 1 and <= 3 and var scheme))
            {
                return null;
            }

            var xp = (ulong)Math.Max(0, a.Int64(4) ?? 0);
            var rank = ExamineItemWords.ItemTotalXpToLevel(xp, (ulong)baseXp, cap, scheme);
            var next = ExamineItemWords.ItemLevelToTotalXp(Math.Min(rank + 1, cap), (ulong)baseXp, cap, scheme);
            return new Growth(rank, cap, xp, next);
        }
    }

    internal sealed record Piece(GearCandidate Item, Growth Growth, int Set, int Effect, int Proc, bool Ring, bool DefensiveProc)
    {
        internal bool SkillCloak => Item.ValidLocations == CloakSlot && Set is 81 or 68
            && !DefensiveProc && Item.Appraisal?.DataId(ProcSpell) == 5753;

        // A cloak's passive grows each rank. Count its proc once when it turns on.
        // These weights express preferences, not trigger odds. Sigils keep their surge weighting.
        private int Score(int rank) => Item.ValidLocations == CloakSlot
            ? rank * Effect + (rank > 0 ? Proc : 0)
            : rank * (Effect + Proc);

        internal int Current => Score(Growth.Rank);
        internal int Potential => Score(Growth.Cap);
    }

    internal static bool OwnsSlot(uint locations) => locations is CloakSlot or BlueSlot or YellowSlot;

    internal static uint SigilSlotFor(uint wcid) => wcid switch
    {
        BlueWcid => BlueSlot,
        YellowWcid => YellowSlot,
        _ => 0,
    };

    internal static int SigilLevel(uint slot) => slot switch { BlueSlot => 75, YellowSlot => 150, _ => 0 };

    internal static bool SigilUnlocked(GameState state, uint slot) => SigilLevel(slot) is > 0 and var level
        && state.Self.Qualities.Level >= level
        && state.Self.Qualities.TryGetInt(GamePaperDoll.AetheriaBitfieldProperty, out var bits)
        && (bits & (slot == BlueSlot ? 1 : 2)) != 0;

    internal static bool BlueUnlocked(GameState state) => SigilUnlocked(state, BlueSlot);

    internal static bool YellowUnlocked(GameState state) => SigilUnlocked(state, YellowSlot);

    internal static string CloakReview(GameState state, WorldObject item)
    {
        var c = SelfEquipJudge.CandidateOf(state, item);
        var p = Read(c);
        var worn = Incumbent(state, CloakSlot);
        var old = Candidate(state, worn.Guid) is { } equipped ? Read(equipped) : null;
        var decision = p is null ? "unread or unsupported" : p.Ring ? "ring attack" : p.Potential == 0 ? "no mage bonus"
            : item.Guid == Wardrobe.For(state).CloakBackupGuid ? "keep as backup"
            : !KeepsCloak(state, item) ? "no upgrade"
            : state.Self.Qualities.Level < p.Growth.Cap * 30 ? "keep for later level" : "keep for outfit review";
        return $"cloak review: '{item.Name}' 0x{item.Guid:X8} set={c.Appraisal?.Int(SetId)} proc={c.Appraisal?.DataId(ProcSpell)} reduction={c.Appraisal?.Int(CloakWeaveProc) == 2} rank={p?.Growth.Rank}/{p?.Growth.Cap} score={p?.Current}/{p?.Potential} preferred={p?.SkillCloak} worn=0x{worn.Guid:X8} wornScore={old?.Current}/{old?.Potential} decision={decision}";
    }

    internal const int SigilSpares = 2;
    internal const int ReviewBatch = 1 + SigilSpares;

    internal static IEnumerable<WorldObject> PackedSigils(GameState state, uint slot)
    {
        var held = new List<uint>();
        GearInventory.Collect(state, held);
        foreach (var guid in held.Distinct())
        {
            if (state.Self.Inventory.Find(guid).Kind is InventoryPlaceKind.MainPack or InventoryPlaceKind.InSidePack
                && state.Objects.TryGet(guid, out var item) && SigilSlotFor(item.Weenie.WeenieClassId) == slot)
                yield return item;
        }
    }

    // Before unlock, collect one starter set. Afterwards, a bounded batch of unknown
    // rolls can challenge the worn sigil and its spares at the next gear review.
    internal static int ReviewRoom(GameState state, uint slot)
    {
        var packed = PackedSigils(state, slot);
        var pending = SigilUnlocked(state, slot) && Incumbent(state, slot).Guid != 0
            ? packed.Count(o => o.Weenie.ValidLocations != slot || o.Name != "Aetheria")
            : packed.Count();
        return Math.Max(0, ReviewBatch - pending);
    }

    // A pre-unlock backlog can be larger than the whole starter set. The cap
    // (ItemMaxLevel) is visible on a sealed piece. Its bonuses are not.
    internal static bool SealedBlue(WorldObject item) => item.Weenie.WeenieClassId == BlueWcid
        && item.Name == "Coalesced Aetheria" && (item.Weenie.ValidLocations ?? 0) == 0;

    internal static int SealedBlueCap(WorldObject item, Appraisal? appraisal)
    {
        if (!SealedBlue(item) || appraisal is not { Success: true } || appraisal.Int(319) is not (>= 1 and <= 5 and var cap))
            return 0;
        // ACE's LootGenerationFactory_Aetheria sets this overlay from the cap.
        // An inconsistent icon and appraisal should never release an item.
        return item.Weenie.IconOverlayId is > 0 and var icon && icon != 0x06006C33u + cap ? 0 : cap;
    }

    // Before blue unlock, only release sealed cap-one pieces if a complete
    // higher-cap starter set remains. After unlock always use the full review.
    internal static HashSet<uint> SigilSurplus(GameState state)
    {
        var surplus = new HashSet<uint>();
        foreach (var slot in new[] { BlueSlot, YellowSlot })
        {
            var worn = Incumbent(state, slot);
            if (slot == BlueSlot && worn.Guid == 0 && !SigilUnlocked(state, slot))
            {
                var better = 0;
                var ones = new List<uint>();
                foreach (var item in PackedSigils(state, slot))
                {
                    if (!state.Appraisals.TryGet(item.Guid, out var read)) continue;
                    var cap = SealedBlueCap(item, read);
                    if (cap == 1) ones.Add(item.Guid);
                    if (cap > 1) better++;
                }
                if (better >= ReviewBatch) surplus.UnionWith(ones);
                continue;
            }
            if (!SigilUnlocked(state, slot) || worn.Guid == 0
                || !state.Objects.TryGet(worn.Guid, out var live) || SigilSlotFor(live.Weenie.WeenieClassId) != slot
                || Candidate(state, worn.Guid) is not { } candidate || Read(candidate) is null)
                continue;

            var pieces = new List<Piece>();
            foreach (var item in PackedSigils(state, slot))
            {
                if (item.Guid == worn.Guid || item.Name != "Aetheria" || item.Weenie.ValidLocations != slot
                    || Candidate(state, item.Guid) is not { } c || Read(c) is not { } piece)
                    continue;
                pieces.Add(piece);
            }

            if (pieces.Count <= SigilSpares) continue;
            var upgrade = Best(state, slot)?.Item.Guid;
            foreach (var piece in Ranked(pieces, upgrade).Skip(SigilSpares))
                surplus.Add(piece.Item.Guid);
        }
        return surplus;
    }

    private static IOrderedEnumerable<Piece> Ranked(IEnumerable<Piece> pieces, uint? upgrade = null) => pieces
        .OrderByDescending(p => p.Item.Guid == upgrade)
        .ThenByDescending(p => p.SkillCloak ? p.Growth.Cap : 0)
        .ThenByDescending(p => p.Current)
        .ThenByDescending(p => p.Potential)
        .ThenByDescending(p => p.Growth.TotalXp)
        .ThenBy(p => p.Item.Guid);

    /// <summary>True for a cloak worth reading or protecting as an eligible or future mage upgrade.</summary>
    public static bool KeepsCloak(GameState state, WorldObject item)
    {
        if (item.Weenie.ValidLocations != CloakSlot)
        {
            return false;
        }

        var worn = Incumbent(state, CloakSlot);
        if (worn.Guid == item.Guid || Wardrobe.For(state).CloakBackupGuid == item.Guid)
        {
            return true;
        }

        var candidate = SelfEquipJudge.CandidateOf(state, item);
        if (candidate.Appraisal is not { Success: true })
        {
            return true;
        }

        if (Read(candidate) is not { } pick || pick.Ring || pick.Potential == 0)
        {
            return false;
        }

        var old = Candidate(state, worn.Guid);
        if (old is null)
        {
            return true;
        }

        var current = Read(old);
        if (current is null || Beats(pick, current))
        {
            return true;
        }

        // Skill cloak transitions already compare caps, even if a drop isn't wearable yet.
        if (pick.SkillCloak || current.SkillCloak) return false;

        // A higher cap can become useful after a character level gate, or after a future
        // manually approved swap. Keep only an objectively stronger long-term cloak.
        return PreservesItemBonuses(pick, current) && pick.Potential > current.Potential
            && (!current.DefensiveProc || pick.DefensiveProc);
    }

    internal static Piece? Read(GearCandidate item)
    {
        if (!OwnsSlot(item.ValidLocations) || Growth.Read(item.Appraisal) is not { } growth
            || item.Appraisal is not { } a || a.Int(SetId) is not { } set)
        {
            return null;
        }

        // Effects are conservative preferences for a solo War Mage, not estimated XP/hour.
        var spell = a.DataId(ProcSpell);
        if (item.ValidLocations == CloakSlot && set is >= 49 and <= 88 or 90)
        {
            var effect = set switch
            {
                81 or 68 or 71 => 4, // War Magic, Magic Defense, Melee Defense
                65 or 70 or 72 => 2, // Life Magic, Mana Conversion, Missile Defense
                _ => 0,
            };
            if (a.Int(CloakWeaveProc) == 2)
            {
                return new Piece(item, growth, set, effect, 5, Ring: false, DefensiveProc: true);
            }

            return spell switch
            {
                5753 => new Piece(item, growth, set, effect, 2, Ring: false, DefensiveProc: false),
                5754 => new Piece(item, growth, set, effect, 1, Ring: false, DefensiveProc: false),
                5755 or 5756 => new Piece(item, growth, set, effect, 0, Ring: false, DefensiveProc: false),
                >= 1783 and <= 1789 or 5361 => new Piece(item, growth, set, effect, 0, Ring: true, DefensiveProc: false),
                _ => null,
            };
        }

        if (item.ValidLocations is not (BlueSlot or YellowSlot) || set is < 35 or > 39)
        {
            return null;
        }

        var sigil = set switch
        {
            35 or 36 => 5, // Defense, Destruction
            38 or 39 => 3, // Growth, Vigor
            _ => 2, // Fury
        };
        var surge = spell switch
        {
            5206 => 4, // Protection
            5204 or 5208 => 2, // Destruction, Regeneration
            5205 or 5207 => 1, // Affliction, Festering
            _ => -1,
        };
        return surge < 0 ? null : new Piece(item, growth, set, sigil, surge, Ring: false, DefensiveProc: spell == 5206);
    }

    internal static bool Beats(Piece pick, Piece old)
    {
        if (pick.Ring || pick.Potential == 0 || !PreservesItemBonuses(pick, old))
        {
            return false;
        }

        // Deliberately level War Magic / Magic Defense with Cloaked in Skill from scratch.
        // A ranked backup must never take the slot back while the new cloak earns its first rank.
        if (pick.SkillCloak || old.SkillCloak)
        {
            if (!pick.SkillCloak) return false;
            if (old.Ring || old.Potential == 0) return true;
            if (pick.Growth.Cap != old.Growth.Cap) return pick.Growth.Cap > old.Growth.Cap;
            return !old.SkillCloak || pick.Growth.TotalXp > old.Growth.TotalXp;
        }

        if (pick.Current < old.Current
            || (old.Growth.Rank > 0 && old.DefensiveProc && (!pick.DefensiveProc || pick.Growth.Rank < old.Growth.Rank))
            // Keep ranked defensive and casting-skill effects unless the replacement maintains that same effect.
            || (old.Growth.Rank > 0 && old.Set is 35 or 50 or 56 or 62 or 65 or 68 or 70 or 71 or 72 or 81
                && (old.Set != pick.Set || pick.Growth.Rank < old.Growth.Rank)))
        {
            return false;
        }

        return pick.Current > old.Current || pick.Potential > old.Potential
            || (pick.Current == old.Current && pick.Potential == old.Potential
                && pick.Set == old.Set && pick.Proc == old.Proc && pick.Growth.TotalXp > old.Growth.TotalXp);
    }

    private static bool PreservesItemBonuses(Piece pick, Piece old) =>
        old.Item.Appraisal!.Spells.All(spell => ((old.Ring || pick.SkillCloak) && old.Item.ValidLocations == CloakSlot
                && spell == old.Item.Appraisal.DataId(ProcSpell)) || pick.Item.Appraisal!.Spells.Contains(spell))
        && ArmourBase.Level(pick.Item.Appraisal!) >= ArmourBase.Level(old.Item.Appraisal!)
        && RatingIds.All(id => (pick.Item.Appraisal!.Int(id) ?? 0) >= (old.Item.Appraisal!.Int(id) ?? 0));

    private static EquippedItem Incumbent(GameState state, uint slot) =>
        state.Self.Inventory.Equipped.FirstOrDefault(e => (e.Location & slot) != 0);

    private static GearCandidate? Candidate(GameState state, uint guid) => state.Objects.TryGet(guid, out var item) ? SelfEquipJudge.CandidateOf(state, item) : null;

    internal static Piece? Best(GameState state, uint slot)
    {
        if (slot != CloakSlot && !SigilUnlocked(state, slot))
        {
            return null;
        }

        var worn = Incumbent(state, slot);
        var incumbent = Candidate(state, worn.Guid);
        var old = incumbent is null ? null : Read(incumbent);
        if (worn.Guid != 0 && (old is null || Wardrobe.For(state).IsPinned(worn.Guid)))
        {
            return null;
        }

        var skills = new QualitiesSkills(state.Self.Qualities);
        var linkedSigilSet = slot != CloakSlot && old is { Growth.Rank: > 0 }
            && state.Self.Inventory.Equipped.Any(e => (e.Location & (SigilSlots & ~slot)) != 0
                && (Candidate(state, e.Guid)?.Appraisal?.Int(SetId) is not { } otherSet || otherSet == old.Set));
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        var failed = FailedWields.GetOrCreateValue(state);
        var choices = guids.Where(g => g != worn.Guid && !failed.Contains(g) && state.Self.Inventory.Find(g).Kind is InventoryPlaceKind.MainPack or InventoryPlaceKind.InSidePack)
            .Select(g => Candidate(state, g))
            .Where(c => c?.ValidLocations == slot && (slot == CloakSlot || state.Objects.TryGet(c.Guid, out var o) && SigilSlotFor(o.Weenie.WeenieClassId) == slot))
            .Select(c => Read(c!))
            .OfType<Piece>()
            .Where(p => !p.Ring && p.Potential > 0 && (old is null || Beats(p, old))
                && (!linkedSigilSet || p.Set == old!.Set)
                && (slot != CloakSlot || skills.Level >= p.Growth.Cap * 30)
                && Eligible(p.Item.Appraisal!, skills, old));
        return Ranked(choices).FirstOrDefault();
    }

    private static bool Eligible(Appraisal appraisal, IGearSkills skills, Piece? old) =>
        SelfEquipJudge.WieldUnmet(appraisal, skills) is null && SelfEquipJudge.ActivationUnmet(appraisal, skills) is null
        // No swap may depend on a live skill or attribute that the departing item could provide.
        && (old is null || (appraisal.WieldRequirements.All(r => r.Type is 2 or 4 or 6 or 7 or 8)
            && appraisal.Int(AppraisalIds.ArcaneLore) is not > 0));

    /// <summary>Wears the best verified blue sigil in a safe quest or town pause.</summary>
    public static IEnumerable<ActionHandle?> WearBestBlue(IGameSessionView session, Action<string> log) => WearBest(session, BlueSlot, log);

    /// <summary>Wears the best verified yellow sigil in a safe quest or town pause.</summary>
    public static IEnumerable<ActionHandle?> WearBestYellow(IGameSessionView session, Action<string> log) => WearBest(session, YellowSlot, log);

    internal static IEnumerable<ActionHandle?> WearBest(IGameSessionView session, uint slot, Action<string> log, Action<bool>? equipped = null)
    {
        var state = session.State;
        if (Best(state, slot) is not { } pick)
        {
            yield break;
        }

        if (state.Self.Qualities.CombatMode is CombatModes.Melee or CombatModes.Missile or CombatModes.Magic)
        {
            yield return session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Automation);
        }

        var old = Incumbent(state, slot);
        if (state.Self.Qualities.CombatMode is CombatModes.Melee or CombatModes.Missile or CombatModes.Magic
            || Best(state, slot)?.Item.Guid != pick.Item.Guid
            || (old.Guid != 0 && PackView.MainPackFree(state) < 1))
        {
            yield break;
        }

        var item = pick.Item;
        var incumbent = Candidate(state, old.Guid);
        var result = new WieldResult();
        bool InSlot(uint guid) => state.Self.Inventory.Find(guid) is { Kind: InventoryPlaceKind.Equipped, Location: var location } && location == slot;
        var request = new WieldRequest(item.Guid)
        {
            Name = item.Name,
            Location = slot,
            Worn = () => InSlot(item.Guid),
            WornSeconds = 1,
            TakeOff = incumbent is null ? [] : [new WieldBlocker(incumbent.Guid, incumbent.Name) { Into = state.Self.Guid, OffSeconds = 1 }],
        };
        foreach (var h in Wardrobe.PutOn(session, request, result)) { yield return h; }

        log(string.Create(CultureInfo.InvariantCulture,
            $"growing gear: {item.Name} 0x{item.Guid:X8}, item rank {pick.Growth.Rank}/{pick.Growth.Cap}, {pick.Growth.TotalXp} item XP at appraisal: {result.Why}"));
        if (result.Worn)
        {
            if (pick.SkillCloak && incumbent is not null && Read(incumbent) is { Ring: false, Potential: > 0 })
            {
                Wardrobe.For(state).CloakBackupGuid = incumbent.Guid;
                log($"growing gear: keeping {incumbent.Name} 0x{incumbent.Guid:X8} as cloak backup");
            }
            equipped?.Invoke(incumbent is not null);
            yield break;
        }

        FailedWields.GetOrCreateValue(state).Add(item.Guid);
        if (incumbent is not null && !InSlot(incumbent.Guid) && Incumbent(state, slot).Guid == 0)
        {
            var restore = new WieldResult();
            foreach (var h in Wardrobe.PutOn(session, new WieldRequest(incumbent.Guid)
            {
                Name = incumbent.Name,
                Location = slot,
                Worn = () => InSlot(incumbent.Guid),
                WornSeconds = 1,
            }, restore)) { yield return h; }

            log("growing gear recovery: " + restore.Why);
        }
    }
}
