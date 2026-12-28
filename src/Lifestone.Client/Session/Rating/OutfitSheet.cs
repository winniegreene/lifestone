using System.Collections.Immutable;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Rating;

/// <summary>Her sheet wearing an outfit in place of what she wears: the live read with the outfit's pieces and the registry it would leave on her. docs/rating.md, "An outfit's sheet".</summary>
public static class OutfitSheet
{
    public const string SpellUnreadTodo = "TODO(outfit-spell-unread): a lit spell of a piece going on is not in the spell table at hand (no school, category or power); it counts as nothing";

    public const string ItemSpellTodo = "TODO(outfit-item-spell-values): a lit Creature or Life spell of a piece going on is no cantrip of the extract, so its stat mod is not at hand; it counts as nothing";

    /// <summary>
    /// The sheet she would have wearing <paramref name="outfit"/> (every piece on her, the held caster among them) in place of what she wears. A piece's spells count when it is lit on her now, or when ACE would light it with her
    /// Arcane Lore at <paramref name="loreAt"/> (her own lore when null), the rule of the wear pick (<see cref="WearScore.SpellsCount"/>). The caster in her hands is read from the state.
    /// </summary>
    /// <param name="state">The live state.</param>
    /// <param name="tables">The SpellTable: a cantrip's category and power.</param>
    /// <param name="now">The session clock, for the armour lines the ledger holds.</param>
    /// <param name="outfit">The pieces she would wear.</param>
    /// <param name="loreAt">The Arcane Lore the activation is read at, or null for hers.</param>
    public static HerSheet With(GameState state, HerTables tables, double now, IReadOnlyList<WornPiece> outfit, int? loreAt) => With(HerFrame.Live(state, now), tables, outfit, loreAt);

    /// <summary>The sheet of <see cref="With(GameState, HerTables, double, IReadOnlyList{WornPiece}, int?)"/> read from <paramref name="frame"/>: on a frozen frame, on any thread.</summary>
    /// <param name="frame">Her state, live or frozen.</param>
    /// <param name="tables">The SpellTable: a cantrip's category and power.</param>
    /// <param name="outfit">The pieces she would wear.</param>
    /// <param name="loreAt">The Arcane Lore the activation is read at, or null for hers.</param>
    public static HerSheet With(HerFrame frame, HerTables tables, IReadOnlyList<WornPiece> outfit, int? loreAt)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(outfit);
        var registry = Registry(frame, tables, outfit, loreAt, out var todos);
        var read = HerSheetLive.ReadOf(frame, outfit, new QualitiesSkills(frame.Qualities, registry), registry, tables.Skills, herLines: true);
        return HerSheet.Build(todos.Count == 0 ? read : read with { Todos = read.Todos.AddRange(todos) }, tables with { FightCastChance = frame.KeepCastChance });
    }

    /// <summary>
    /// The registry the outfit leaves on her: hers, less the rows cast by a piece coming off, plus a row for each counted cantrip of a piece going on, with the extract's type, key and value (<see cref="AceCantripStatMods"/>) and the
    /// SpellTable's category and power. For one who swings an ordinary spell of the piece counts too (<see cref="SwingItemSpells"/>). ACE's duel then keeps one layer of a line (<c>GetEnchantments_TopLayer</c>,
    /// EnchantmentManager.cs:123-129 @95ef426d), as every reader of the registry does.
    /// A Creature or Life spell goes on her; an Item spell goes on the piece (<c>Creature.CreateItemSpell</c>, Creature_Magic.cs:98-134), where the armour read finds it in the appraisal, but for the auras of a weapon.
    /// </summary>
    internal static ImmutableArray<EnchantmentDesc> Registry(HerFrame frame, HerTables tables, IReadOnlyList<WornPiece> outfit, int? loreAt, out List<string> todos)
    {
        var q = frame.Qualities;
        todos = [];
        var on = new HashSet<uint>(outfit.Select(p => p.Guid));
        var off = new HashSet<uint>(frame.WornNow.Where(w => !on.Contains(w.Guid)).Select(w => w.Guid));
        var rows = ImmutableArray.CreateBuilder<EnchantmentDesc>();
        foreach (var e in q.Enchantments.IsDefault ? [] : q.Enchantments)
        {
            if (!off.Contains(e.Caster))
            {
                rows.Add(e);
            }
        }

        var live = new QualitiesSkills(q);
        var skills = loreAt is { } lore ? SelfEquipJudge.WithLore(live, live.Current(MageTemplate.ArcaneLore) ?? 0, lore) : live;
        foreach (var piece in outfit)
        {
            AddOwn(rows, piece, q, skills, tables.Spell, frame.Hands is not null, todos);
        }

        return frame.Regrow?.Invoke(rows) ?? rows.ToImmutable();
    }

    /// <summary>
    /// Adds what <paramref name="piece"/> casts on the character once it is on and lit. A piece lit now has its rows there already. The spells of a weapon that ACE casts on the weapon itself go in too: a swing reads the sum of both
    /// (<see cref="SwingAuras"/>).
    /// </summary>
    internal static void AddOwn(ImmutableArray<EnchantmentDesc>.Builder rows, WornPiece piece, PlayerQualities q, IGearSkills skills, Func<uint, SpellInfo?> spellOf, bool swings, List<string> todos)
    {
        if (WearScore.LitOn(q, piece.Guid) || !WearScore.SpellsCount(piece, skills, 0, null))
        {
            return;
        }

        foreach (var id in piece.Appraisal!.Spells)
        {
            if (spellOf(id) is not { } spell)
            {
                Once(todos, SpellUnreadTodo);
                continue;
            }

            var own = RowOf(id, swings);
            if (spell.School is not (MagicSchool.CreatureEnchantment or MagicSchool.LifeMagic) && !(swings && own is var (_, raises, _) && SwingItemSpells.RaisesWeapon(raises)))
            {
                continue;
            }

            if (own is not var (type, key, value))
            {
                Once(todos, ItemSpellTodo);
                continue;
            }

            var row = new EnchantmentDesc((ushort)id, 1, (ushort)spell.Category, 0, spell.Power, 0, -1, piece.Guid, 0, 0, 0, type, key, (float)value, 0, default);
            if (EnchantmentRules.TryClassify(in row, out var bucket))
            {
                rows.Add(row with { Bucket = bucket });
            }
        }
    }

    /// <summary>What a spell of a worn piece changes on the character: a cantrip's row, and for one who swings an ordinary spell's too. Null for one that is not known.</summary>
    private static (uint Type, uint Key, double Value)? RowOf(uint spell, bool swings) =>
        AceCantripStatMods.Of(spell) is { } cantrip ? (cantrip.Type, cantrip.Key, cantrip.Value)
        : swings && SwingItemSpells.Of(spell) is { } own ? (own.Type, own.Key, own.Value)
        : null;

    private static void Once(List<string> todos, string todo)
    {
        if (!todos.Contains(todo))
        {
            todos.Add(todo);
        }
    }
}
