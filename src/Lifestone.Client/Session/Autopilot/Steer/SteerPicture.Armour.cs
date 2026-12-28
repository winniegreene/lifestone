using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>The <c>armour</c> section (docs/autopilot-steer-contract.md section 6): what her armour does to her, from the live state only. The numbers are <see cref="ArmourSheet"/>'s.</summary>
public static partial class SteerPicture
{
    /// <summary>The armour section's name.</summary>
    public const string ArmourSection = "armour";

    /// <summary>The section that judges the pieces the order gives, which she does not hold, as the <c>armour</c> section judges a carried one.</summary>
    public const string AwaySection = "away";

    /// <summary>The order argument that lists the <c>away</c> section's pieces.</summary>
    public const string AwayPiecesArg = "pieces";

    /// <summary>The carried spells whose effect was named unread once this process (<see cref="ArmourSheet.CarriedEffectsTodo"/> is logged once a spell).</summary>
    private static readonly ConcurrentDictionary<uint, byte> CarriedEffectsNamed = new();

    private static void WriteArmourSheet(Utf8JsonWriter w, IGameSessionView session, in SteerSheetArgs args)
    {
        var state = session.State;
        var q = state.Self.Qualities;
        var registry = q.Enchantments;
        var clock = session.Clock.Now;
        var ledger = ArmourBuffLedger.For(state);
        ArmourSheet.PieceLines lines = (piece, type) => LiveFightLine.PieceLines(ledger, piece, type, clock);
        var worn = SelfEquipJudge.Worn(state);
        var body = FightLines.BodyArmour(registry);
        var parts = PartTable(worn, registry, lines);

        w.WriteNumber("level", AutopilotHostLogic.LevelOf(session));
        w.WriteNumber("body_armour", Math.Round(body, 2));
        WriteCantripsInEffect(w, session, worn);
        w.WriteStartArray("parts");
        for (var i = 0; i < ArmorReport.HitShares.Count; i++)
        {
            var (part, _, share) = ArmorReport.HitShares[i];
            w.WriteStartObject();
            w.WriteString("part", ArmourSheet.PartKey(part));
            w.WriteNumber("share", Math.Round(share, 4));
            w.WriteNumber("unread", parts[i].Max(t => t.Unread));
            w.WriteStartObject("types");
            for (var t = 0; t < ArmourSheet.DamageTypes.Count; t++)
            {
                var cell = parts[i][t];
                w.WriteStartObject(ArmourSheet.DamageTypes[t].Key);
                WriteNullableReal(w, "now", cell.Now is { } n ? Math.Round(n, 2) : null);
                w.WriteNumber("bare", Math.Round(cell.Bare, 2));
                WriteNullableReal(w, "factor", cell.Factor is { } f ? Math.Round(f, 4) : null);
                w.WriteNumber("bare_factor", Math.Round(cell.BareFactor, 4));
                w.WriteNumber("resist", Math.Round(cell.Resist, 4));
                w.WriteEndObject();
            }

            w.WriteEndObject();
            w.WriteEndObject();
        }

        w.WriteEndArray();

        w.WriteStartArray("worn");
        foreach (var piece in worn)
        {
            w.WriteStartObject();
            WriteItemFacts(w, session, piece, lines);
            if (ArmourSheet.Examined(piece))
            {
                WriteActivates(w, piece.Appraisal!, new QualitiesSkills(q));
            }
            else
            {
                w.WriteNull("activates");
            }

            w.WriteStartObject("part_share");
            if (ArmourSheet.Examined(piece))
            {
                foreach (var (part, share) in ArmourSheet.PartShares(piece, worn, body, lines))
                {
                    WriteNullableReal(w, part, share is { } s ? Math.Round(s, 4) : null);
                }
            }

            w.WriteEndObject();
            WriteDeltas(w, "effects", ArmourSheet.Deltas(q, session.SkillTable, registry, ArmourSheet.Without(registry, new HashSet<uint> { piece.Guid })));
            w.WriteEndObject();
        }

        w.WriteEndArray();

        var pinned = args.Orders?.PolicyStore?.Pins.Select(p => p.Guid).ToHashSet() ?? [];
        var wornPlan = PathwardenWear.WornOf(state);
        var inventory = state.Self.Inventory;
        w.WriteStartArray("carried");
        foreach (var entry in inventory.Pack)
        {
            WriteCarried(w, session, entry.Guid, "main", worn, wornPlan, pinned, parts, lines, args.Log);
        }

        foreach (var pack in inventory.SidePacks)
        {
            foreach (var entry in inventory.ItemsIn(pack.Guid))
            {
                WriteCarried(w, session, entry.Guid, "side", worn, wornPlan, pinned, parts, lines, args.Log);
            }
        }

        w.WriteEndArray();
        if (state.Policy.WarLadder)
        {
            WriteMageResearch(w, MageResearch.Read(state));
        }
    }

    private static void WriteMageResearch(Utf8JsonWriter w, MageResearch.Report report)
    {
        w.WriteStartObject("research");
        w.WriteBoolean("pack_known", report.PackKnown);
        w.WriteBoolean("book_known", report.BookKnown);
        w.WriteNumber("mana_scarabs", report.Scarabs);
        w.WriteStartArray("keys");
        foreach (var key in report.Keys)
        {
            w.WriteStartObject();
            w.WriteString("guid", SteerJson.Guid(key.Guid));
            w.WriteNumber("wcid", key.Wcid);
            w.WriteString("name", key.Name);
            WriteNullable(w, "charges", key.Uses);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("spells");
        foreach (var spell in report.Spells)
        {
            w.WriteStartObject();
            w.WriteString("name", spell.Recipe.Name);
            w.WriteString("status", spell.Status);
            w.WriteStartArray("missing");
            foreach (var missing in spell.Missing)
                w.WriteStringValue(missing.Name);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    /// <summary>Each part of the body (<see cref="ArmorReport.HitShares"/>' order) against each damage type (<see cref="ArmourSheet.DamageTypes"/>' order).</summary>
    private static PartTypeArmour[][] PartTable(IReadOnlyList<WornPiece> worn, ImmutableArray<EnchantmentDesc> registry, ArmourSheet.PieceLines lines)
    {
        var body = FightLines.BodyArmour(registry);
        var table = new PartTypeArmour[ArmorReport.HitShares.Count][];
        for (var i = 0; i < table.Length; i++)
        {
            table[i] = new PartTypeArmour[ArmourSheet.DamageTypes.Count];
            for (var t = 0; t < ArmourSheet.DamageTypes.Count; t++)
            {
                var bit = ArmourSheet.DamageTypes[t].Bit;
                table[i][t] = ArmourSheet.Part(worn, ArmorReport.HitShares[i].Coverage, bit, body, FightLines.ResistanceMod(registry, FightLines.ResistanceKey(bit)), lines);
            }
        }

        return table;
    }

    /// <summary>
    /// The facts every row of a piece shares: the guid, the name, the coverage, the slot, the icon, and from the examination its armour level, protections and spells (null while it is not examined). The slot is where it is worn, or for
    /// a piece off her where it may be worn.
    /// </summary>
    private static void WriteItemFacts(Utf8JsonWriter w, IGameSessionView session, WornPiece piece, ArmourSheet.PieceLines lines)
    {
        w.WriteString("guid", SteerJson.Guid(piece.Guid));
        w.WriteString("name", piece.Name);
        w.WriteStartArray("coverage");
        foreach (var part in ArmourSheet.PartsOf(GearCoverage.OfWorn(piece.Coverage, piece.Location) & GearCoverage.Body))
        {
            w.WriteStringValue(part);
        }

        w.WriteEndArray();
        session.State.Objects.TryGet(piece.Guid, out var item);
        var coalescedSlot = piece.Location == 0 ? GrowingEquipment.SigilSlotFor(item?.Weenie.WeenieClassId ?? 0) : 0;
        w.WriteString("slot", string.Join('|', SlotsOf(coalescedSlot != 0 ? coalescedSlot : piece.Location)));
        if (item is not null)
        {
            var icon = item.ItemFields();
            w.WriteStartObject("icon");
            w.WriteNumber("id", icon.IconId);
            w.WriteNumber("underlay", icon.UnderlayId);
            w.WriteNumber("overlay", icon.OverlayId);
            w.WriteNumber("type", item.ItemType);
            w.WriteNumber("effects", icon.UiEffects);
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("icon");
        }

        WriteNullable(w, "burden", piece.Appraisal?.Burden ?? item?.Weenie.Burden);
        if (GrowingEquipment.OwnsSlot(piece.Location) || coalescedSlot != 0)
        {
            WriteGrowth(w, session, piece.Appraisal, coalescedSlot != 0);
        }

        var examined = ArmourSheet.Examined(piece);
        w.WriteBoolean("examined", examined);
        if (!examined)
        {
            w.WriteNull("al");
            w.WriteNull("protections");
            w.WriteNull("protections_base");
            w.WriteNull("spells");
            w.WriteNull("spell_ids");
            w.WriteNull("cantrips");
            return;
        }

        var a = piece.Appraisal!;
        if (ArmorReport.Covers(piece))
        {
            w.WriteStartObject("al");
            w.WriteNumber("base", ArmourBase.Level(a));
            WriteNullable(w, "now", ArmourSheet.LevelNow(piece, lines));
            w.WriteEndObject();
            w.WriteStartObject("protections");
            foreach (var (key, bit) in ArmourSheet.DamageTypes)
            {
                w.WriteNumber(key, Math.Round(Math.Clamp(ArmourSheet.Folded(piece, bit, lines).GetValueOrDefault().BludgeonMod, -2.0, 2.0), 4)); // ACE clamps a piece's protection with its bane to -2..2 (Monster_Melee.cs:490-530, ArmorReport)
            }

            w.WriteEndObject();
            w.WriteStartObject("protections_base");
            foreach (var (key, bit) in ArmourSheet.DamageTypes)
            {
                w.WriteNumber(key, Math.Round(GearScore.ModVs(a, bit, out _), 4));
            }

            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("al");
            w.WriteNull("protections");
            w.WriteNull("protections_base");
        }

        w.WriteStartArray("spells");
        foreach (var id in a.Spells)
        {
            w.WriteStringValue(session.Spell(id)?.Name ?? "#" + id.ToString(CultureInfo.InvariantCulture));
        }

        w.WriteEndArray();
        w.WriteStartArray("spell_ids");
        foreach (var id in a.Spells)
        {
            w.WriteNumberValue(id);
        }

        w.WriteEndArray();
        var tiers = new int[5];
        foreach (var id in a.Spells.Distinct())
        {
            tiers[CantripGrade.TierOf(session.Spell(id)?.Name)]++;
        }

        w.WriteStartObject("cantrips");
        w.WriteNumber("minor", tiers[1]);
        w.WriteNumber("major", tiers[2]);
        w.WriteNumber("epic", tiers[3]);
        w.WriteNumber("legendary", tiers[4]);
        w.WriteEndObject();
    }

    private static void WriteGrowth(Utf8JsonWriter w, IGameSessionView session, Appraisal? a, bool coalesced)
    {
        w.WriteStartObject("growth");
        if (coalesced)
        {
            w.WriteBoolean("coalesced", true);
        }

        if (GrowingEquipment.Growth.Read(a) is { } growth)
        {
            w.WriteNumber("rank", growth.Rank);
            w.WriteNumber("cap", growth.Cap);
            w.WriteNumber("xp", growth.TotalXp);
            w.WriteNumber("next_xp", growth.NextXp);
        }

        if (a?.Int(GrowingEquipment.SetId) is { } set && ExamineSetLines.SetName(set) is { } setName)
        {
            w.WriteString("set", setName);
        }

        if (a?.Int(GrowingEquipment.CloakWeaveProc) == 2)
        {
            w.WriteString("proc", "Chance to reduce a hit by 200");
        }
        else if (a?.DataId(GrowingEquipment.ProcSpell) is { } spell)
        {
            w.WriteString("proc", session.Spell(spell)?.Name ?? $"Spell {spell}");
        }

        w.WriteEndObject();
    }

    /// <summary>Whether a piece's spells work on her as she stands: its activation requirements met (<see cref="SelfEquipJudge.ActivationUnmet"/>) and mana left at its examination (<see cref="GearScore.OutOfMana"/>).</summary>
    private static bool WriteActivates(Utf8JsonWriter w, Appraisal a, QualitiesSkills skills)
    {
        var unmet = SelfEquipJudge.ActivationUnmet(a, skills);
        var outOfMana = GearScore.OutOfMana(a);
        w.WriteStartObject("activates");
        w.WriteBoolean("ok", unmet is null && !outOfMana);
        w.WriteString("why", unmet ?? (outOfMana ? "out of mana" : string.Empty));
        w.WriteEndObject();
        return unmet is null && !outOfMana;
    }

    /// <summary>
    /// Every cantrip on her registry (<see cref="ArmourSheet.CantripsOn"/>): its spell, tier, whether the server applies it or another entry of its category covers it, and the worn piece that cast it (ACE casts a worn item's
    /// spells with the item as the caster, <see cref="ArmourSheet.Without"/>). A caster she does not wear is named by what her game knows of it, or <c>from</c> is null with the reason.
    /// </summary>
    private static void WriteCantripsInEffect(Utf8JsonWriter w, IGameSessionView session, List<WornPiece> worn)
    {
        var state = session.State;
        w.WriteStartArray("cantrips_in_effect");
        foreach (var c in ArmourSheet.CantripsOn(state.Self.Qualities.ActiveEnchantments, id => session.Spell(id)?.Name))
        {
            var caster = c.Entry.Enchantment.Caster;
            w.WriteStartObject();
            w.WriteString("spell", c.Name);
            w.WriteNumber("id", c.Entry.SpellId);
            w.WriteNumber("tier", c.Tier);
            w.WriteBoolean("in_effect", c.CoveredBy is null);
            if (c.CoveredBy is { } top)
            {
                w.WriteStartObject("covered_by");
                w.WriteString("spell", session.Spell(top.SpellId)?.Name ?? "#" + top.SpellId.ToString(CultureInfo.InvariantCulture));
                w.WriteNumber("id", top.SpellId);
                w.WriteString("guid", SteerJson.Guid(top.Enchantment.Caster));
                w.WriteEndObject();
            }
            else
            {
                w.WriteNull("covered_by");
            }

            if (worn.Find(p => p.Guid == caster) is { } piece)
            {
                w.WriteStartObject("from");
                w.WriteString("guid", SteerJson.Guid(caster));
                w.WriteString("name", piece.Name);
                w.WriteString("slot", string.Join('|', SlotsOf(piece.Location)));
                w.WriteEndObject();
                w.WriteString("from_why", string.Empty);
            }
            else if (caster != 0 && caster == state.Self.Guid)
            {
                w.WriteNull("from");
                WriteSentence(w, state, "from_why", "her own cast");
            }
            else if (caster != 0 && state.Objects.TryGet(caster, out var other))
            {
                w.WriteStartObject("from");
                w.WriteString("guid", SteerJson.Guid(caster));
                w.WriteString("name", other.Name);
                w.WriteNull("slot");
                w.WriteEndObject();
                WriteSentence(w, state, "from_why", "not a piece she wears");
            }
            else
            {
                w.WriteNull("from");
                WriteSentence(w, state, "from_why", "its caster is not known to her game");
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    /// <summary>
    /// One carried piece of armour, clothing or jewellery (<see cref="GearScore.SlotOf"/>): its facts, whether she can wear it (ACE's wield requirements, <see cref="SelfEquipJudge.WieldUnmetNamed"/>) and whether its spells would
    /// work on her (<see cref="SelfEquipJudge.ActivationUnmet"/>), and what wearing it changes: the pieces it takes off (<see cref="PathwardenWear.Plan"/>, the pinned ones named), each part's armour against each type with the
    /// swap, and her stats with its spells on and the taken-off pieces' off (<see cref="ArmourSheet.WearEnchantments"/>). Anything else she carries is left out.
    /// </summary>
    private static void WriteCarried(
        Utf8JsonWriter w,
        IGameSessionView session,
        uint guid,
        string where,
        List<WornPiece> worn,
        List<PathwardenWear.WornPiece> wornPlan,
        HashSet<uint> pinned,
        PartTypeArmour[][] partsNow,
        ArmourSheet.PieceLines lines,
        ILogSink? log)
    {
        var state = session.State;
        if (!state.Objects.TryGet(guid, out var item))
        {
            return;
        }

        var valid = item.Weenie.ValidLocations ?? 0;
        var coverage = item.Weenie.Priority ?? 0;
        if (!GrowingEquipment.OwnsSlot(valid) && GrowingEquipment.SigilSlotFor(item.Weenie.WeenieClassId) == 0
            && GearScore.SlotOf(item.ItemType, coverage, valid) is not (GearSlot.Armour or GearSlot.Jewellery))
        {
            return;
        }

        var piece = new WornPiece(guid, item.Name, item.ItemType, valid, coverage, state.Appraisals.TryGet(guid, out var appraisal) ? appraisal : null);
        w.WriteStartObject();
        WriteItemFacts(w, session, piece, lines);
        w.WriteString("where", where);
        WriteIfWorn(w, session, piece, worn, wornPlan, pinned, partsNow, lines, log);
        w.WriteEndObject();
    }

    /// <summary>
    /// What a piece off her would be on her, for a carried row and an <c>away</c> row alike: <c>wearable</c>, <c>activates</c> and <c>if_worn</c>. A piece whose valid locations are not known has no <c>if_worn</c>: what it takes off
    /// cannot be said.
    /// </summary>
    private static void WriteIfWorn(
        Utf8JsonWriter w,
        IGameSessionView session,
        WornPiece piece,
        List<WornPiece> worn,
        List<PathwardenWear.WornPiece> wornPlan,
        HashSet<uint> pinned,
        PartTypeArmour[][] partsNow,
        ArmourSheet.PieceLines lines,
        ILogSink? log)
    {
        var state = session.State;
        var (guid, valid, coverage) = (piece.Guid, piece.Location, piece.Coverage);
        if (!ArmourSheet.Examined(piece))
        {
            w.WriteStartObject("wearable");
            w.WriteBoolean("ok", false);
            w.WriteString("why", "unexamined");
            w.WriteEndObject();
            w.WriteNull("activates");
            w.WriteNull("if_worn");
            return;
        }

        var a = piece.Appraisal!;
        var q = state.Self.Qualities;
        var skills = new QualitiesSkills(q);
        var wieldUnmet = GrowingEquipment.SigilLevel(valid) is > 0 and var level && !GrowingEquipment.SigilUnlocked(state, valid)
            ? $"The Aetheria slot is locked or requires level {level}"
            : valid == 0 && state.Objects.TryGet(guid, out var item) && GrowingEquipment.SigilSlotFor(item.Weenie.WeenieClassId) != 0
                ? "The sigil must be revealed"
                : SelfEquipJudge.WieldUnmetNamed(a, skills, out _);
        w.WriteStartObject("wearable");
        w.WriteBoolean("ok", wieldUnmet is null);
        w.WriteString("why", wieldUnmet ?? string.Empty);
        w.WriteEndObject();
        var lit = WriteActivates(w, a, skills);
        if (valid == 0)
        {
            w.WriteNull("if_worn");
            return;
        }

        var plan = PathwardenWear.Plan(guid, wornPlan, coverage, valid, new HashSet<uint>(), pinned.Contains);
        var off = plan.TakeOff.Concat(plan.Pinned).Select(p => p.Guid).ToHashSet();
        var registry = q.Enchantments;
        var unread = new List<uint>();
        var added = lit ? ArmourSheet.WearEnchantments(guid, a.Spells, session.Spell, unread) : new List<EnchantmentDesc>();
        var swapped = ArmourSheet.Without(registry, off).AddRange(added);
        List<WornPiece> after = [.. worn.Where(p => !off.Contains(p.Guid)), piece];
        var partsAfter = PartTable(after, swapped, lines);

        w.WriteStartObject("if_worn");
        w.WriteStartObject("parts");
        for (var i = 0; i < partsAfter.Length; i++)
        {
            var changed = false;
            for (var t = 0; t < ArmourSheet.DamageTypes.Count; t++)
            {
                changed |= partsAfter[i][t].Now != partsNow[i][t].Now;
            }

            if (!changed)
            {
                continue;
            }

            w.WriteStartObject(ArmourSheet.PartKey(ArmorReport.HitShares[i].Part));
            for (var t = 0; t < ArmourSheet.DamageTypes.Count; t++)
            {
                WriteNullableReal(w, ArmourSheet.DamageTypes[t].Key, partsAfter[i][t].Now is { } x && partsNow[i][t].Now is { } y ? Math.Round(x - y, 2) : null);
            }

            w.WriteEndObject();
        }

        w.WriteEndObject();
        WriteDeltas(w, "effects", ArmourSheet.Deltas(q, session.SkillTable, swapped, registry));
        w.WriteStartArray("effects_unread");
        foreach (var id in unread)
        {
            w.WriteNumberValue(id);
            if (CarriedEffectsNamed.TryAdd(id, 0))
            {
                log?.Warn(OrderDesk.LogCategory, string.Create(CultureInfo.InvariantCulture, $"armour sheet: {ArmourSheet.CarriedEffectsTodo}: spell {id} ({session.Spell(id)?.Name ?? "not in the SpellTable"}) on '{piece.Name}' 0x{guid:X8} raises a stat the sheet reads, and no table here holds its value: its effect if worn is left out, not guessed"));
            }
        }

        w.WriteEndArray();
        w.WriteStartArray("takes_off");
        foreach (var p in plan.TakeOff.Concat(plan.Pinned))
        {
            w.WriteStringValue(SteerJson.Guid(p.Guid));
        }

        w.WriteEndArray();
        w.WriteStartArray("pinned_in_way");
        foreach (var p in plan.Pinned)
        {
            w.WriteStringValue(SteerJson.Guid(p.Guid));
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    /// <summary>The <c>away</c> section: each piece the order gives, with a carried row's facts and its judgement (<see cref="WriteIfWorn"/>) against what she wears now.</summary>
    private static void WriteAwaySheet(Utf8JsonWriter w, IGameSessionView session, in SteerSheetArgs args)
    {
        var state = session.State;
        var clock = session.Clock.Now;
        var ledger = ArmourBuffLedger.For(state);
        ArmourSheet.PieceLines lines = (piece, type) => LiveFightLine.PieceLines(ledger, piece, type, clock);
        var worn = SelfEquipJudge.Worn(state);
        var parts = PartTable(worn, state.Self.Qualities.Enchantments, lines);
        var wornPlan = PathwardenWear.WornOf(state);
        var pinned = args.Orders?.PolicyStore?.Pins.Select(p => p.Guid).ToHashSet() ?? [];
        w.WriteStartArray("pieces");
        foreach (var piece in args.Away ?? [])
        {
            w.WriteStartObject();
            WriteItemFacts(w, session, piece, lines);
            WriteIfWorn(w, session, piece, worn, wornPlan, pinned, parts, lines, args.Log);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    /// <summary>
    /// The pieces of an <c>away</c> order: each <c>{guid, name, item_type, valid_locations, priority, stats}</c>, the stats in the buff bot's own form (<see cref="BotItemStats"/>). An entry with no guid is left out; one whose stats
    /// cannot be read is kept as not examined.
    /// </summary>
    /// <param name="order">The sheet order.</param>
    internal static IReadOnlyList<WornPiece> AwayPieces(SteerOrder order)
    {
        if (order.Args.ValueKind != JsonValueKind.Object || !order.Args.TryGetProperty(AwayPiecesArg, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var pieces = new List<WornPiece>();
        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("guid", out var id) || id.ValueKind != JsonValueKind.String || InstructionKinds.GuidArg(id.GetString()) is not { } guid)
            {
                continue;
            }

            var name = entry.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()! : "";
            var appraisal = entry.TryGetProperty("stats", out var stats) && stats.ValueKind == JsonValueKind.Object && JsonNode.Parse(stats.GetRawText()) is JsonObject read ? BotItemStats.Read(read, guid) : null;
            pieces.Add(new WornPiece(guid, name, Whole("item_type"), Whole("valid_locations"), Whole("priority"), appraisal));

            uint Whole(string key) => entry.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetUInt32(out var value) ? value : 0;
        }

        return pieces;
    }

    private static void WriteDeltas(Utf8JsonWriter w, string name, List<StatDelta> deltas)
    {
        w.WriteStartArray(name);
        foreach (var d in deltas)
        {
            w.WriteStartObject();
            w.WriteString("stat", d.Stat);
            w.WriteNumber("delta", d.Delta);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }
}
