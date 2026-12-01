using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Rating;

/// <summary>Her sheet from the live session state: the same reads the fight's own lines make (<see cref="LiveFightLine"/>, <see cref="CasterWar"/>, <see cref="DefenceRead"/>). docs/rating.md, "Her sheet".</summary>
public static class HerSheetLive
{
    public const string ArmourUnreadTodo = "TODO(rating-armour-unread): a worn piece is not appraised yet; it counts as no armour";

    public const string ServerXpTodo = "TODO(rating-server-xp-modifier): the server's xp_modifier is not on the wire; it counts as 1, its default";

    public const string CasterUnreadTodo = "TODO(m6-bolt-element-caster-unread): the caster in her hands is not appraised yet; it counts as a plain one she has not mastered";

    /// <summary>Her sheet now. <paramref name="now"/> is the session clock, for the armour lines the ledger holds (<see cref="ArmourBuffLedger.Remaining"/>).</summary>
    public static HerSheet FromState(GameState state, HerTables tables, double now)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(tables);
        var q = state.Self.Qualities;
        var todos = ImmutableArray.CreateBuilder<string>();
        todos.Add(DefenceRead.ModsTodo);
        todos.Add(ServerXpTodo);
        todos.Add(UpkeepItemsTodo);
        var book = state.Self.Spellbook;
        q.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var healthMax);
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var staminaMax);
        q.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var manaMax);
        q.TryGetAttributeLevels(MageTemplate.Strength, out _, out var strength);
        q.TryGetAttributeLevels(MageTemplate.Endurance, out _, out var endurance);
        var (regenHealth, regenStamina, regenMana) = VitalsPolicy.RegenMultipliers(q);
        var fold = CasterFold.Of(state);
        var (caster, mastered, defenceMod, manaMod) = Caster(state, fold, todos);
        var registry = ImmutableArray.CreateBuilder<double>(RatingElements.Count);
        for (var e = 0; e < RatingElements.Count; e++)
        {
            registry.Add(FightLines.ResistanceMod(q.Enchantments, FightLines.ResistanceKey(RatingElements.BitOf(e))));
        }

        return HerSheet.Build(
            new HerRead(state.Self.Name ?? string.Empty, q.Level)
            {
                WarMagic = Skill(q, MageTemplate.WarMagic),
                LifeMagic = Skill(q, MageTemplate.LifeMagic),
                CreatureEnchantment = Skill(q, MageTemplate.CreatureEnchantment),
                ManaConversion = Skill(q, MageTemplate.ManaConversion),
                ManaConversionMod = manaMod,
                Defence = DefenceRead.Of(q),
                MeleeDefenceMod = defenceMod,
                HealthMax = healthMax,
                StaminaMax = staminaMax,
                ManaMax = manaMax,
                StrengthBase = strength,
                EnduranceBase = endurance,
                RegenHealth = regenHealth,
                RegenStamina = regenStamina,
                RegenMana = regenMana,
                RunSkill = SkillRules.TryCurrent(q, MageTemplate.Run, CreaturePace.RunFormula, SkillRules.TrainedClass, out var run) ? run : null,
                Knows = book.Knows,
                Caster = caster,
                CasterMastered = mastered,
                Armour = [.. Levels(state, now, FightLines.BodyArmour(q.Enchantments), enchanted: true, todos).Select(ArmorReport.FactorOf)],
                BodyArmour = FightLines.BodyArmour(q.Enchantments),
                ArmourLevels =
                [
                    .. Levels(state, now, FightLines.BodyArmour(q.Enchantments), enchanted: true, null),
                    .. Levels(state, now, FightLines.BodyArmour(q.Enchantments), enchanted: false, null),
                    .. Levels(state, now, 0, enchanted: true, null),
                    .. Levels(state, now, 0, enchanted: false, null),
                ],
                RegistryResistance = registry.MoveToImmutable(),
                XpModifier = XpModifier(q),
                Upkept = [.. Upkept(state)],
                Todos = todos.ToImmutable(),
            },
            tables);
    }

    /// <summary>What a live sheet's upkeep leaves out: an appraisal lists a piece's spells without their caster or duration.</summary>
    public const string UpkeepItemsTodo = "TODO(rating-upkeep-items-live): the banes and Impenetrability she keeps up on her worn pieces are not in a live sheet's upkeep (an appraisal names no caster and no duration); a saved sheet holds them";

    /// <summary>The enchantments she cast herself that still stand on her (her registry).</summary>
    private static IEnumerable<UpkeptSpell> Upkept(GameState state) => UpkeptSpell.Of(state.Self.Qualities.Enchantments, state.Self.Guid);

    /// <summary>A skill's current value, buffs in, by its own formula (<see cref="QualitiesSkills.Formula"/>: Mana Conversion's is not the magic schools'); 0 for one she has not trained.</summary>
    private static uint Skill(PlayerQualities q, uint skill) => new QualitiesSkills(q).Current(skill) is { } value and > 0 ? (uint)value : 0;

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
        EnchantmentDesc? top = null;
        foreach (var e in q.Enchantments)
        {
            if (e.SpellCategory == XpRaisingCategory && (top is not { } strongest || e.PowerLevel > strongest.PowerLevel))
            {
                top = e;
            }
        }

        var bonus = top is { } t ? ((t.StatModType & EnchantmentRules.Multiplicative) != 0 ? t.StatModValue - 1.0f : t.StatModValue) : 0f;
        var augmentations = q.TryGetInt(AugmentationBonusXpInt, out var count) && count > 0 ? count * 0.05f : 0f;
        return 1.0f + bonus + augmentations; // in ACE's float, as the saved sheet's figure is
    }

    /// <summary>The caster in her hands on each element, as <see cref="CasterWar.Of"/> reads it, and its melee defence modifier with her aura.</summary>
    private static (ImmutableArray<WarFactor> Factors, bool Mastered, double DefenceMod, double ManaMod) Caster(GameState state, CasterFold fold, ImmutableArray<string>.Builder todos)
    {
        if (fold.WieldedCaster == 0)
        {
            return (default, false, 1.0, 1.0);
        }

        if (!state.Appraisals.TryGet(fold.WieldedCaster, out var a) || a.IsNotFound)
        {
            todos.Add(CasterUnreadTodo);
            return (default, false, 1.0, 1.0);
        }

        var intrinsic = CasterIntrinsic.Of(fold.WieldedCaster, a, fold);
        var enchantments = a.ItemEnchantments.IsDefaultOrEmpty ? [] : a.ItemEnchantments.ToArray();
        var add = CasterSpells.Top(enchantments, CasterFold.ElementalKey, aura: true, 0) + CasterSpells.Top(enchantments, CasterFold.ElementalKey, aura: false, 0) + fold.Elemental;
        var defenceAdd = CasterSpells.Top(enchantments, CasterFold.DefenceKey, aura: true, 0) + CasterSpells.Top(enchantments, CasterFold.DefenceKey, aura: false, 0) + fold.Defence;
        var factors = ImmutableArray.CreateBuilder<WarFactor>(RatingElements.Count);
        for (var e = 0; e < RatingElements.Count; e++)
        {
            factors.Add(WarFactor.Of(a, RatingElements.BitOf(e), intrinsic.Elemental, add));
        }

        var manaFactor = CasterSpells.Top(enchantments, CasterFold.ManaKey, aura: true, 1.0) * CasterSpells.Top(enchantments, CasterFold.ManaKey, aura: false, 1.0) * fold.ManaFactor;
        var tough = factors[0].Tough;
        return (factors.MoveToImmutable(), !tough, intrinsic.Defence + defenceAdd, 1.0 + (intrinsic.ManaConversion * manaFactor));
    }

    /// <summary>
    /// Her armour level by damage type and body part: the pieces, the ledger's Impenetrability and bane on them and her body armour <paramref name="body"/>, as <see cref="LiveFightLine"/> reads them for one type.
    /// Not <paramref name="enchanted"/>: the pieces' own level and protection alone (<see cref="HerSheet.ArmourLevels"/>).
    /// </summary>
    private static List<double> Levels(GameState state, double now, double body, bool enchanted, ImmutableArray<string>.Builder? todos)
    {
        var worn = SelfEquipJudge.Worn(state);
        var ledger = ArmourBuffLedger.For(state);
        var parts = ArmorReport.HitShares;
        var armour = new List<double>(RatingElements.Count * parts.Count);
        var unreadAny = false;
        for (var e = 0; e < RatingElements.Count; e++)
        {
            var type = RatingElements.BitOf(e);
            var pieces = ArmorReport.Read(worn, type, out var unread);
            if (!enchanted)
            {
                for (var i = 0; i < pieces.Count; i++)
                {
                    pieces[i] = pieces[i] with { OwnImpenetrability = 0 };
                }
            }

            unreadAny |= unread > 0;
            foreach (var w in worn)
            {
                // the underwear ArmorReport leaves out: ACE counts every layer over a part (HerSheet.LayerCoverage)
                var under = HerSheet.LayerCoverage(w.Coverage & HerSheet.UnderwearCoverage) & GearCoverage.Body;
                if (under == 0 || ArmorReport.Covers(w))
                {
                    continue;
                }

                if (w.Appraisal is not { IsNotFound: false } a)
                {
                    unreadAny = true;
                    continue;
                }

                pieces.Add(new ArmorPiece(w.Name, under, ArmourBase.Level(a), GearScore.ModVs(a, type, out _), 0));
            }

            var (impenetrability, bane, any) = (double.MaxValue, double.MaxValue, false);
            foreach (var w in worn)
            {
                if (ArmorReport.Covers(w) || (w.Coverage & HerSheet.UnderwearCoverage) != 0)
                {
                    any = true;
                    var (pieceImpenetrability, pieceBane) = LiveFightLine.PieceLines(ledger, w.Guid, type, now);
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
}
