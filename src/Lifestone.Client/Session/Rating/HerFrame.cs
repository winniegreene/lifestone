using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// What her sheet reads of the session besides the pieces and the registry it is given: her qualities, name and spellbook, the caster in her hands, what she wears now, the armour lines the ledger holds and the cast
/// chance her wardrobe keeps. <see cref="Live"/> reads the state as it stands; <see cref="Frozen"/> copies it on the game thread, so the outfit search builds its sheets on the thinking thread while messages change the
/// state (docs/rating.md, "The outfit search").
/// </summary>
public sealed class HerFrame
{
    public const string UnlistedTodo = "TODO(outfit-frame-unlisted): an outfit's sheet asked for the armour lines of a piece the frozen frame did not list";

    private readonly Lazy<IReadOnlyList<WornPiece>> _wornNow;

    private HerFrame(PlayerQualities qualities, string name, uint guid, Func<uint, bool> knows, HerCaster caster, HisHands? hands, Lazy<IReadOnlyList<WornPiece>> wornNow, ArmourSheet.PieceLines lines, double keepCastChance)
    {
        (Qualities, Name, Guid, Knows, Caster, Hands, _wornNow, Lines, KeepCastChance) = (qualities, name, guid, knows, caster, hands, wornNow, lines, keepCastChance);
    }

    internal PlayerQualities Qualities { get; }

    internal string Name { get; }

    internal uint Guid { get; }

    internal Func<uint, bool> Knows { get; }

    internal HerCaster Caster { get; }

    internal HisHands? Hands { get; }

    /// <summary>What she wears and wields now (<see cref="SelfEquipJudge.Worn"/>).</summary>
    internal IReadOnlyList<WornPiece> WornNow => _wornNow.Value;

    /// <summary>The Impenetrability and bane the ledger holds on a piece against one damage type, at the frame's clock.</summary>
    internal ArmourSheet.PieceLines Lines { get; }

    /// <summary>The cast chance her wardrobe keeps (<see cref="Quartermaster.Wardrobe.KeepCastChance"/>).</summary>
    internal double KeepCastChance { get; }

    /// <summary><see cref="GearBuffs.Regrow"/> of the buffs the frame stands under, or null.</summary>
    internal Func<IEnumerable<EnchantmentDesc>, ImmutableArray<EnchantmentDesc>>? Regrow { get; private init; }

    internal HerFrame WithBuffs(GameState state, GearBuffs buffs) => new(buffs.Qualities, Name, Guid, Knows, HerCaster.Of(state, buffs.Qualities), Hands, _wornNow,
        (piece, type) => buffs.Armour(type, Lines(piece, type)), KeepCastChance)
    {
        Regrow = buffs.Regrow,
    };

    /// <summary>The frame with another weapon in his hands and <paramref name="worn"/> on him.</summary>
    internal HerFrame WithHands(HisHands hands, IReadOnlyList<WornPiece> worn) => new(Qualities, Name, Guid, Knows, Caster, hands, new Lazy<IReadOnlyList<WornPiece>>(worn), Lines, KeepCastChance)
    {
        Regrow = Regrow,
    };

    /// <summary>The state as it stands, read as it is asked: the game thread's.</summary>
    /// <param name="state">The live state.</param>
    /// <param name="now">The session clock, for the armour lines the ledger holds.</param>
    public static HerFrame Live(GameState state, double now)
    {
        ArgumentNullException.ThrowIfNull(state);
        var ledger = ArmourBuffLedger.For(state);
        var book = state.Self.Spellbook;
        return new HerFrame(state.Self.Qualities, state.Self.Name ?? string.Empty, state.Self.Guid, book.Knows, HerCaster.Of(state), HisHands.Of(state), new Lazy<IReadOnlyList<WornPiece>>(() => SelfEquipJudge.Worn(state), LazyThreadSafetyMode.None),
            (piece, type) => LiveFightLine.PieceLines(ledger, piece, type, now), Quartermaster.Wardrobe.For(state).KeepCastChance);
    }

    /// <summary>
    /// A copy of the state as it stands, which no message changes: her qualities copied, the armour lines of <paramref name="pieces"/> and of what she wears read now for every rated damage type. A sheet that asks the lines
    /// of a piece not listed throws <see cref="UnlistedTodo"/>. Game thread; the frame may then be read on any thread.
    /// </summary>
    /// <param name="state">The live state.</param>
    /// <param name="now">The session clock.</param>
    /// <param name="pieces">The pieces an outfit may hold.</param>
    public static HerFrame Frozen(GameState state, double now, IEnumerable<uint> pieces)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(pieces);
        var ledger = ArmourBuffLedger.For(state);
        var wornNow = SelfEquipJudge.Worn(state);
        var lines = new Dictionary<(uint Piece, uint Type), (double, double)>();
        foreach (var piece in pieces.Concat(wornNow.Select(w => w.Guid)).Distinct())
        {
            for (var e = 0; e < RatingElements.Count; e++)
            {
                var type = RatingElements.BitOf(e);
                lines[(piece, type)] = LiveFightLine.PieceLines(ledger, piece, type, now);
            }
        }

        var spells = state.Self.Spellbook.Spells;
        return new HerFrame(state.Self.Qualities.Copy(), state.Self.Name ?? string.Empty, state.Self.Guid, spells.ContainsKey, HerCaster.Of(state), HisHands.Of(state), new Lazy<IReadOnlyList<WornPiece>>(wornNow),
            (piece, type) => lines.TryGetValue((piece, type), out var held) ? held : throw new InvalidOperationException($"{UnlistedTodo}: 0x{piece:X8}"), Quartermaster.Wardrobe.For(state).KeepCastChance);
    }
}

/// <summary>The caster in her hands on each element, as <see cref="CasterWar.Of"/> reads it, its melee defence and mana conversion modifiers with her aura, and whether it was unread.</summary>
internal sealed record HerCaster(ImmutableArray<WarFactor> Factors, bool Mastered, double DefenceMod, double ManaMod, bool Unread)
{
    private static readonly HerCaster None = new(default, false, 1.0, 1.0, false);

    public static HerCaster Of(GameState state, PlayerQualities? projected = null)
    {
        var fold = CasterFold.Of(state);
        if (fold.WieldedCaster == 0)
        {
            return None;
        }

        if (!state.Appraisals.TryGet(fold.WieldedCaster, out var a) || a.IsNotFound)
        {
            return None with { Unread = true };
        }

        var intrinsic = CasterIntrinsic.Of(fold.WieldedCaster, a, fold);
        // Appraisals include the real aura. Strip that first, then apply the one the gear check predicts.
        if (projected is not null)
        {
            fold = CasterFold.Over(fold.WieldedCaster, projected.Enchantments);
        }

        var enchantments = a.ItemEnchantments.IsDefaultOrEmpty ? [] : a.ItemEnchantments.ToArray();
        var add = CasterSpells.Top(enchantments, CasterFold.ElementalKey, aura: true, 0) + CasterSpells.Top(enchantments, CasterFold.ElementalKey, aura: false, 0) + fold.Elemental;
        var defenceAdd = CasterSpells.Top(enchantments, CasterFold.DefenceKey, aura: true, 0) + CasterSpells.Top(enchantments, CasterFold.DefenceKey, aura: false, 0) + fold.Defence;
        var baseWar = new QualitiesSkills(projected ?? state.Self.Qualities).Base(MageTemplate.WarMagic) ?? 0;
        var factors = ImmutableArray.CreateBuilder<WarFactor>(RatingElements.Count);
        for (var e = 0; e < RatingElements.Count; e++)
        {
            factors.Add(WarFactor.Of(a, RatingElements.BitOf(e), intrinsic.Elemental, add, baseWar));
        }

        var manaFactor = CasterSpells.Top(enchantments, CasterFold.ManaKey, aura: true, 1.0) * CasterSpells.Top(enchantments, CasterFold.ManaKey, aura: false, 1.0) * fold.ManaFactor;
        var tough = factors[0].Tough;
        return new HerCaster(factors.MoveToImmutable(), !tough, intrinsic.Defence + defenceAdd, 1.0 + (intrinsic.ManaConversion * manaFactor), false);
    }
}
