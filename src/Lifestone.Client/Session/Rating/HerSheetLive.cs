using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Rating;

/// <summary>Her sheet from the live session state: the same reads the fight's own lines make (<see cref="LiveFightLine"/>, <see cref="CasterWar"/>, <see cref="DefenceRead"/>). docs/rating.md, "Her sheet".</summary>
public static class HerSheetLive
{
    public const string ArmourUnreadTodo = "TODO(rating-armour-unread): a worn piece is not appraised yet; it counts as no armour";

    public const string ServerXpTodo = "TODO(rating-server-xp-modifier): the server's xp_modifier is not on the wire; it counts as 1, its default";

    public const string CasterUnreadTodo = "TODO(m6-bolt-element-caster-unread): the caster in her hands is not appraised yet; it counts as a plain one she has not mastered";

    /// <summary>Her sheet now, its fallback bolt seconds read from the session's cast cycle meter (<see cref="HerTables.WithBoltCycle"/>). <paramref name="now"/> is the session clock, for the armour lines the ledger holds (<see cref="ArmourBuffLedger.Remaining"/>); <paramref name="standing"/> the registry it is read by, or null for the live one.</summary>
    public static HerSheet FromState(GameState state, HerTables tables, double now, ImmutableArray<EnchantmentDesc>? standing = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(tables);
        return OfFrame(state, tables, HerFrame.Live(state, now), standing);
    }

    /// <summary>His sheet now with <paramref name="weapon"/> in his hand in place of what it holds (<see cref="Fighter.WeaponWorth.InHands"/>). Null when he swings no weapon, or this one is not appraised.</summary>
    internal static HerSheet? WithWeapon(GameState state, HerTables tables, double now, GearCandidate weapon)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(tables);
        var frame = HerFrame.Live(state, now);
        return frame.Hands is { } hands && Fighter.WeaponWorth.For(state).InHands(weapon) is { } him
            ? OfFrame(state, tables, frame.WithHands(hands with { Weapon = him.Held }, him.Worn), him.On)
            : null;
    }

    private static HerSheet OfFrame(GameState state, HerTables tables, HerFrame frame, ImmutableArray<EnchantmentDesc>? standing)
    {
        var q = state.Self.Qualities;
        var meter = Casting.CastCycleMeter.For(state);
        var cycles = ImmutableDictionary.CreateBuilder<uint, double>();
        foreach (var id in state.Self.Spellbook.Spells.Keys)
        {
            if (meter.TryMean(id, out var seconds, out _))
            {
                cycles[id] = seconds;
            }
        }

        var read = ReadOf(frame, frame.WornNow, new QualitiesSkills(q, standing), standing ?? q.Enchantments, tables.Skills) with
        {
            LifeComponents = LevelFloor.HeldForAccount(state, DatReaderWriter.Enums.MagicSchool.LifeMagic, tables.Account),
            CastCycles = cycles.ToImmutable(),
        };
        return HerSheet.Build(read, tables.WithBoltCycle(state) with { FightCastChance = frame.KeepCastChance });
    }

    /// <summary>
    /// What a hunt is not rated by: how long a line another cast has to last (<paramref name="Others"/>), the seconds within which his own mana has to renew one of his own (<paramref name="Own"/>), and the SpellTable for the mana a
    /// cast takes. All 0 for a role that casts in the field: her pass renews what is hers and lays her own under what is not.
    /// </summary>
    internal readonly record struct LineMargins(double Others, double Own, Func<uint, SpellInfo?>? Spell);

    /// <summary>
    /// Marks the lines that end before the hunt a pick is for and that nothing renews, and counts them: another's, and his own. Under another's that is about to end his pass lays his own, and the server keeps both
    /// (<c>EnchantmentManager.Add</c>, EnchantmentManager.cs:134-204 @95ef426d), so his own is what then counts. His own are renewed as they end, the first to end first, with the mana he has by then: what he has now and what comes back,
    /// never more than his pool, less what those before it took. One the pool is short for is off until the mana is back, and takes the first of it (<c>BuffCycle.PassPays</c>). A line under a stronger one that outlasts it is gone and not missed.
    /// Read each frame, so it allocates nothing.
    /// </summary>
    private static (int Others, int Own) Mark(GameState state, double now, in LineMargins margins, Span<bool> ends)
    {
        var (q, self) = (state.Self.Qualities, state.Self.Guid);
        var active = q.ActiveEnchantments;
        var (others, own) = (0, 0);
        for (var i = 0; i < active.Length; i++)
        {
            ends[i] = active[i].Enchantment.Caster != self && active[i].RemainingSeconds(now) < margins.Others;
            others += ends[i] ? 1 : 0;
        }

        if (margins is not { Own: > 0, Spell: { } spell } || !q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var most))
        {
            return (others, own);
        }

        var back = VitalsPolicy.Regen(VitalsPolicy.ManaAtOne, 1.0, VitalsPolicy.RegenMultipliers(q).Mana);
        var (has, at, last) = ((double)mana, 0.0, -1);
        while (NextToEnd(active, self, now, at, last) is var next and >= 0 && active[next].RemainingSeconds(now) is var left && left < margins.Own)
        {
            has = Math.Min(most, has + (back * (left - at)));
            (at, last) = (left, next);
            if (ends[next] = Outlasted(active, now, next))
            {
                continue;
            }

            has -= spell(active[next].SpellId)?.BaseMana ?? 0;
            ends[next] = has < 0;
            own += ends[next] ? 1 : 0;
        }

        return (others, own);
    }

    /// <summary>The line of his own that ends next after line <paramref name="last"/>, which ends in <paramref name="at"/> seconds; -1 for none.</summary>
    private static int NextToEnd(ImmutableArray<ActiveEnchantment> active, uint self, double now, double at, int last)
    {
        var (next, soonest) = (-1, double.PositiveInfinity);
        for (var i = 0; i < active.Length; i++)
        {
            var left = active[i].RemainingSeconds(now);
            if (active[i].Enchantment.Caster == self && left > 0 && left < soonest && (left > at || (left == at && i > last)))
            {
                (next, soonest) = (i, left);
            }
        }

        return next;
    }

    /// <summary>True when a stronger line of the same category stands over line <paramref name="i"/> until after its end.</summary>
    private static bool Outlasted(ImmutableArray<ActiveEnchantment> active, double now, int i)
    {
        var (line, left) = (active[i].Enchantment, active[i].RemainingSeconds(now));
        foreach (var other in active)
        {
            if (other.Enchantment.SpellCategory == line.SpellCategory && other.Enchantment.PowerLevel > line.PowerLevel && other.RemainingSeconds(now) >= left)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>How many lines a pick made now would not count (<see cref="Mark"/>): another's, and his own.</summary>
    internal static (int Others, int Own) Ending(GameState state, double now, in LineMargins margins)
    {
        var count = state.Self.Qualities.ActiveEnchantments.Length;
        return Mark(state, now, margins, count <= 256 ? stackalloc bool[count] : new bool[count]);
    }

    /// <summary>The registry less those lines.</summary>
    internal static ImmutableArray<EnchantmentDesc> Lasting(GameState state, double now, in LineMargins margins)
    {
        var active = state.Self.Qualities.ActiveEnchantments;
        var ends = new bool[active.Length];
        Mark(state, now, margins, ends);
        return [.. active.Where((_, i) => !ends[i]).Select(line => line.Enchantment)];
    }

    /// <summary>
    /// What her sheet is built from: her frame (<paramref name="frame"/>), read through the pieces she wears (<paramref name="worn"/>), her skills, attributes and vitals (<paramref name="skills"/>) and the registry on her
    /// (<paramref name="enchantments"/>). <see cref="FromState"/> passes what she has now; <see cref="OutfitSheet"/> passes an outfit's. The caster in her hands is the frame's.
    /// </summary>
    /// <param name="frame">Her state, live or frozen.</param>
    /// <param name="worn">The pieces whose armour is read.</param>
    /// <param name="skills">Her skills, attributes and vitals.</param>
    /// <param name="enchantments">The registry on her: her resistances, body armour, defences, Run, regeneration, experience bonus and upkeep.</param>
    /// <param name="table">The SkillTable, for one who swings.</param>
    /// <param name="herLines">True for an outfit: each piece's armour carries the Impenetrability and bane the ledger holds on it, and a piece of armour it holds none for carries her lines' (<see cref="LinedLayers"/>).</param>
    internal static HerRead ReadOf(HerFrame frame, IReadOnlyList<WornPiece> worn, IGearSkills skills, ImmutableArray<EnchantmentDesc> enchantments, Lifestone.Data.CharacterCreation.SkillTableData? table, bool herLines = false)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(skills);
        var q = frame.Qualities;
        var todos = ImmutableArray.CreateBuilder<string>();
        todos.Add(DefenceRead.ModsTodo);
        todos.Add(ServerXpTodo);
        todos.Add(UpkeepItemsTodo);
        var (regenHealth, regenStamina, regenMana) = VitalsPolicy.RegenMultipliersOver(enchantments);
        var (caster, mastered, defenceMod, manaMod, casterUnread) = frame.Caster;
        if (casterUnread)
        {
            todos.Add(CasterUnreadTodo);
        }

        var registry = ImmutableArray.CreateBuilder<double>(RatingElements.Count);
        for (var e = 0; e < RatingElements.Count; e++)
        {
            registry.Add(FightLines.ResistanceMod(enchantments, FightLines.ResistanceKey(RatingElements.BitOf(e))));
        }

        var body = FightLines.BodyArmour(enchantments);
        var swing = frame.Hands?.With(q, enchantments, worn, frame.Lines, table, todos);
        return new HerRead(frame.Name, q.Level)
        {
            WarMagic = Skill(skills, MageTemplate.WarMagic),
            LifeMagic = Skill(skills, MageTemplate.LifeMagic),
            CreatureEnchantment = Skill(skills, MageTemplate.CreatureEnchantment),
            ManaConversion = Skill(skills, MageTemplate.ManaConversion),
            ManaConversionMod = manaMod,
            Defence = DefenceRead.Over(q, enchantments),
            MeleeDefenceMod = frame.Hands?.Weapon.Weapon?.DefenceFactor(enchantments) ?? defenceMod,
            MeleeDefenceImbues = worn.Count(p => p.MeleeImbued),
            HealthMax = Max(skills, MageTemplate.MaxHealth),
            StaminaMax = Max(skills, MageTemplate.MaxStamina),
            ManaMax = Max(skills, MageTemplate.MaxMana),
            StrengthBase = skills.Attribute(MageTemplate.Strength) is { } strength ? (uint)strength : 0,
            EnduranceBase = skills.Attribute(MageTemplate.Endurance) is { } endurance ? (uint)endurance : 0,
            RegenHealth = regenHealth,
            RegenStamina = regenStamina,
            RegenMana = regenMana,
            RunSkill = SkillRules.TryCurrentOver(q, MageTemplate.Run, CreaturePace.RunFormula, SkillRules.TrainedClass, enchantments, out var run) ? run : null,
            Knows = swing is null ? frame.Knows : static _ => false,
            Caster = caster,
            CasterMastered = mastered,
            Armour = [.. Levels(frame, worn, body, enchanted: true, todos, herLines).Select(ArmorReport.FactorOf)],
            BodyArmour = body,
            ArmourLevels =
            [
                .. Levels(frame, worn, body, enchanted: true, null, herLines),
                .. Levels(frame, worn, body, enchanted: false, null, herLines),
                .. Levels(frame, worn, 0, enchanted: true, null, herLines),
                .. Levels(frame, worn, 0, enchanted: false, null, herLines),
            ],
            RegistryResistance = registry.MoveToImmutable(),
            XpModifier = XpModifierOver(q, enchantments),
            Upkept = [.. UpkeptSpell.Of(enchantments, frame.Guid)],
            Swing = swing,
            Todos = todos.ToImmutable(),
        };
    }

    /// <summary>What a live sheet's upkeep leaves out: an appraisal lists a piece's spells without their caster or duration.</summary>
    public const string UpkeepItemsTodo = "TODO(rating-upkeep-items-live): the banes and Impenetrability she keeps up on her worn pieces are not in a live sheet's upkeep (an appraisal names no caster and no duration); a saved sheet holds them";

    /// <summary>A skill's current value, buffs in, by its own formula (<see cref="QualitiesSkills.Formula"/>: Mana Conversion's is not the magic schools'); 0 for one she has not trained.</summary>
    private static uint Skill(IGearSkills skills, uint skill) => skills.Current(skill) is { } value and > 0 ? (uint)value : 0;

    /// <summary>A vital's maximum, buffs in (<see cref="PlayerQualities.TryGetVitalLevels"/>); 0 when not read.</summary>
    private static uint Max(IGearSkills skills, uint vital) => skills.VitalMax(vital) is { } max ? (uint)max : 0;

    /// <summary>ACE's SpellCategory.TrinketXPRaising: the experience trinkets' enchantment.</summary>
    private const ushort XpRaisingCategory = 615;

    /// <summary>ACE's PropertyInt.AugmentationBonusXp.</summary>
    private const uint AugmentationBonusXpInt = 234;

    /// <summary>
    /// ACE's <c>Player.GetXPAndLuminanceModifier</c> for a kill (Player_Xp.cs:497-509 @95ef426d): 1 plus the strongest experience enchantment on her (<c>EnchantmentManager.GetXPBonus</c>, EnchantmentManager.cs:738-754) plus
    /// 0.05 an augmentation. The server's own <c>xp_modifier</c> is not on the wire (<see cref="ServerXpTodo"/>).
    /// </summary>
    public static double XpModifier(PlayerQualities q)
    {
        ArgumentNullException.ThrowIfNull(q);
        return XpModifierOver(q, q.Enchantments);
    }

    // Player_Xp applies enchantments to quest awards, but augmentation ranks only to kills.
    internal static double QuestXpModifier(PlayerQualities q) => XpModifierOver(q, q.Enchantments, kill: false);

    private static double XpModifierOver(PlayerQualities q, ImmutableArray<EnchantmentDesc> enchantments, bool kill = true)
    {
        EnchantmentDesc? top = null;
        foreach (var e in enchantments.IsDefault ? [] : enchantments)
        {
            if (e.SpellCategory == XpRaisingCategory && (top is not { } strongest || e.PowerLevel > strongest.PowerLevel))
            {
                top = e;
            }
        }

        var bonus = top is { } t ? ((t.StatModType & EnchantmentRules.Multiplicative) != 0 ? t.StatModValue - 1.0f : t.StatModValue) : 0f;
        var augmentations = kill && q.TryGetInt(AugmentationBonusXpInt, out var count) && count > 0 ? count * 0.05f : 0f;
        return 1.0f + bonus + augmentations; // in ACE's float, as the saved sheet's figure is
    }

    /// <summary>
    /// Her armour level by damage type and body part: the pieces of <paramref name="worn"/>, the ledger's Impenetrability and bane on them and her body armour <paramref name="body"/>, as <see cref="LiveFightLine"/> reads them for one type.
    /// Not <paramref name="enchanted"/>: the pieces' own level and protection alone (<see cref="HerSheet.ArmourLevels"/>). <paramref name="herLines"/>: each piece by its own lines (<see cref="LinedLayers"/>).
    /// </summary>
    private static List<double> Levels(HerFrame frame, IReadOnlyList<WornPiece> worn, double body, bool enchanted, ImmutableArray<string>.Builder? todos, bool herLines = false)
    {
        var lines = frame.Lines;
        var parts = ArmorReport.HitShares;
        var armour = new List<double>(RatingElements.Count * parts.Count);
        var unreadAny = false;
        var wornNow = herLines && enchanted ? frame.WornNow : null;
        for (var e = 0; e < RatingElements.Count; e++)
        {
            var type = RatingElements.BitOf(e);
            if (wornNow is not null)
            {
                var lined = LinedLayers(lines, wornNow, worn, type, out var unreadLined);
                unreadAny |= unreadLined > 0;
                foreach (var (_, coverage, _) in parts)
                {
                    armour.Add(ArmorReport.PartArmourLevel(lined, coverage, body, 0, 0));
                }

                continue;
            }

            var pieces = ArmorReport.ReadLayers(worn, type, out var unread);
            if (!enchanted)
            {
                for (var i = 0; i < pieces.Count; i++)
                {
                    pieces[i] = pieces[i] with { OwnImpenetrability = 0 };
                }
            }

            unreadAny |= unread > 0;
            var (impenetrability, bane, any) = (double.MaxValue, double.MaxValue, false);
            foreach (var w in worn)
            {
                if (ArmorReport.CoversLayer(w))
                {
                    any = true;
                    var (pieceImpenetrability, pieceBane) = lines(w.Guid, type);
                    (impenetrability, bane) = (Math.Min(impenetrability, pieceImpenetrability), Math.Min(bane, pieceBane));
                }
            }

            (impenetrability, bane) = any && enchanted ? (impenetrability, bane) : (0, 0);
            foreach (var (_, coverage, _) in parts)
            {
                armour.Add(ArmorReport.PartArmourLevel(pieces, coverage, body, impenetrability, bane));
            }
        }

        if (unreadAny)
        {
            todos?.Add(ArmourUnreadTodo);
        }

        return armour;
    }

    private const uint ArmourOrClothing = 0x2 | 0x4; // ItemType Armor | Clothing

    /// <summary>
    /// An outfit's layers against one damage type, each piece with its own lines folded in (its Impenetrability into <see cref="ArmorPiece.OwnImpenetrability"/>, its bane into its protection), as ACE adds them a piece at a time
    /// (<c>GetArmorMod</c>, Creature_BodyPart.cs:65-100 @95ef426d). A piece carries what the ledger holds on it; a piece with an armour level of its own that the ledger holds nothing for carries her lines' (the highest the ledger holds
    /// on what she wears now): her buff pass casts them on every piece of armour she wears, as <see cref="WearScore.DamageFactor"/> prices them. The pass enchants every worn piece of armour or clothing too (<c>BuffCycle.CollectExpected</c>; ACE enchants Clothing, WorldObject_Magic.cs:2096), so a piece of either type carries them at armour level 0 too (a Tunic worn
    /// with Impenetrability on it, a shirt she does not wear yet); any other piece carries only what the ledger holds on it.
    /// </summary>
    private static List<ArmorPiece> LinedLayers(ArmourSheet.PieceLines lines, IReadOnlyList<WornPiece> wornNow, IReadOnlyList<WornPiece> outfit, uint type, out int unread)
    {
        var (lineImpenetrability, lineBane) = (0.0, 0.0);
        foreach (var w in wornNow)
        {
            var (i, b) = lines(w.Guid, type);
            (lineImpenetrability, lineBane) = (Math.Max(lineImpenetrability, i), Math.Max(lineBane, b));
        }

        unread = 0;
        var lined = new List<ArmorPiece>();
        foreach (var w in outfit)
        {
            var pieces = ArmorReport.ReadLayers([w], type, out var u);
            unread += u;
            var (impenetrability, bane) = lines(w.Guid, type);
            foreach (var p in pieces)
            {
                var (i, b) = p.ArmorLevel > 0 || (w.ItemType & ArmourOrClothing) != 0 ? (impenetrability > 0 ? impenetrability : lineImpenetrability, bane > 0 ? bane : lineBane) : (impenetrability, bane);
                lined.Add(p with { OwnImpenetrability = (int)Math.Max(p.OwnImpenetrability, i), BludgeonMod = p.BludgeonMod + b });
            }
        }

        return lined;
    }
}
