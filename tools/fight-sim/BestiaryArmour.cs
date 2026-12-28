// The bestiary's bodies (BestiaryModel.cs; docs/fight-sim.md, "The bestiary"): what ACE reads of a creature when a player's melee or missile strike lands on it: which part each height and side may strike, the
// part's armour, and the creature's own armour by damage type. A body or a set several creatures share is written once and named by its number. No ACE type; also compiled into Lifestone.Client.Tests.

namespace Lifestone.FightSim;

/// <summary>The bodies and the armour-by-type sets of the creature weenies, each distinct one once, in the order the weenie classes first use them.</summary>
/// <param name="Bodies">A body's cell: a list of its parts by key, each <c>[key, base armour, its weights]</c>.</param>
/// <param name="Versus">A set's seven numbers.</param>
/// <param name="Of">A creature's body, -1 for none, and its set.</param>
internal sealed record ArmourSets(IReadOnlyList<Cell> Bodies, IReadOnlyList<Cell[]> Versus, IReadOnlyDictionary<uint, (int Body, int Versus)> Of);

/// <summary>Reads the bodies out of the world's rows.</summary>
internal static class Armour
{
    /// <summary>The weights a part is written with when the four sides hold the same three: high, medium, low. Else all twelve, in the order of ACE's BodyPartTable.</summary>
    private const int Heights = 3, Sides = 4;

    /// <summary>ImbuedEffectType.MeleeDefense (Source/ACE.Entity/Enum/ImbuedEffectType.cs).</summary>
    private const long MeleeDefenseImbue = 0x400;

    /// <summary>The bits of the <c>gear</c> column.</summary>
    private const long WornArmour = 1, HeldShield = 2, DefendingItem = 4, SpellItem = 8;

    public static ArmourSets SetsOf(WorldFacts world)
    {
        if (world.ArmourCache is { } known)
        {
            return known;
        }

        var (bodies, versus, of) = (new List<Cell>(), new List<Cell[]>(), new Dictionary<uint, (int, int)>());
        var (bodyOf, versusOf) = (new Dictionary<string, int>(StringComparer.Ordinal), new Dictionary<string, int>(StringComparer.Ordinal));
        foreach (var wcid in world.Creatures)
        {
            var body = -1;
            if (world.BodyParts.TryGetValue(wcid, out var parts) && parts.Count > 0)
            {
                body = Number(Cell.List([.. parts.OrderBy(p => p.Key).Select(PartOf)]), c => c, bodyOf, bodies);
            }

            var entry = new Entry(world, wcid);
            Cell[] set = [.. BestiaryTables.Versus.Where(c => c.Source != Source.Rule).Select(c => Bestiary.Value(c, entry))];
            of[wcid] = (body, Number(Cell.List(set), _ => set, versusOf, versus));
        }

        return world.ArmourCache = new ArmourSets(bodies, versus, of);
    }

    /// <summary>The numbers of a creature's body and set; -1 each for a weenie that is no creature of the tables.</summary>
    public static (long Body, long Versus) NumbersOf(Entry entry) => SetsOf(entry.World).Of.TryGetValue(entry.Wcid, out var numbers) ? (numbers.Body, numbers.Versus) : (-1, -1);

    /// <summary>
    /// What a creature's build may hold or wear that a strike on it reads beside its body (<see cref="Arms.Possible"/>): armour over its parts (Creature_BodyPart.GetArmorLayers), a shield (Creature.GetShieldMod), an item
    /// of melee defence (Creature.GetEffectiveDefenseSkill) or a spell an item casts on it (<see cref="StopsABlow"/>). The table holds none of them, so a reader knows which creatures' figures lack something.
    /// </summary>
    public static Cell Gear(Entry entry)
    {
        var world = entry.World;
        long Number(uint item, int id) => world.Numbers.TryGetValue((Source.Int, item, id), out var value) ? value : 0;
        var bits = 0L;
        foreach (var item in Arms.Possible(world, entry.Wcid).Distinct())
        {
            bits |= entry.TypeOf(item) == AceIds.Clothing && Number(item, AceIds.ArmorLevel) != 0 ? WornArmour : 0;
            bits |= Number(item, AceIds.CombatUse) == AceIds.Shield ? HeldShield : 0;
            bits |= (world.Floats.TryGetValue((item, AceIds.WeaponDefense), out var defence) && defence != 1) || (Number(item, AceIds.ImbuedEffects[0]) & MeleeDefenseImbue) != 0 ? DefendingItem : 0;
            bits |= world.ItemSpells.TryGetValue(item, out var book) && book.Any(spell => StopsABlow(world, spell)) ? SpellItem : 0;
        }

        return bits;
    }

    /// <summary>
    /// Whether a strike on the creature may read a spell its item casts on it. It reads no aura of the creature's own weapon damage, weapon speed or attack (Blood Drinker, Swift Killer and Heart Seeker), no skill but its Melee Defense
    /// and neither its Strength, its Focus nor its Self. A spell with no row in the spell table counts.
    /// </summary>
    private static bool StopsABlow(WorldFacts world, int spell) => world.SpellsOnWielder.Contains(spell)
        && !(ChangeOf(world, spell) is var (type, key, _) && ((type & AceIds.StatChanged) switch
        {
            AceIds.StatSkill => key != AceIds.MeleeDefense,
            AceIds.StatAttribute => key is AceIds.Strength or AceIds.Focus or AceIds.Self,
            _ => AceIds.OwnBlows.Contains((type & AceIds.StatKinds, key)),
        }));

    /// <summary>What a spell changes and by how much, or null for one with no row in the spell table.</summary>
    private static (long Type, long Key, double Value)? ChangeOf(WorldFacts world, int spell) =>
        world.Spells.TryGetValue((uint)spell, out var row) && row.TryGetValue("StatModType", out var type) && row.TryGetValue("StatModKey", out var key)
            ? (type.Whole, key.Whole, row.TryGetValue("StatModVal", out var value) ? value.Kind == CellKind.Whole ? value.Whole : value.Real : 0)
            : null;

    /// <summary>What spells change together, by kind and property: of one category the one of most power stands (EnchantmentManager), and those of several add up.</summary>
    private static Dictionary<(long Kind, long Key), double> Together(WorldFacts world, IEnumerable<int> spells) =>
        spells.Distinct().GroupBy(s => world.SpellLayers.TryGetValue(s, out var layer) ? layer.Category : -s)
            .Select(g => ChangeOf(world, g.MaxBy(s => world.SpellLayers.TryGetValue(s, out var layer) ? layer.Power : 0)))
            .GroupBy(c => c is var (type, key, _) ? (type & AceIds.StatChanged, key) : (-1, -1))
            .ToDictionary(g => g.Key, g => g.Sum(c => c?.Value ?? 0));

    /// <summary>
    /// The most that what a creature's build may hold does against a strike from before it, all of it held at once: its shield's level by damage type (Creature.GetShieldMod), what its items add to its Melee Defense and what its weapon
    /// multiplies that by (WorldObject.GetWeaponMeleeDefenseModifier). Its Shield skill may count the shield for less. Null for one whose gear is not all told so: it may wear armour, or an item changes something else a strike on it reads.
    /// </summary>
    public static (double[] Shield, long DefenceAdd, double DefenceTimes)? Held(Entry entry)
    {
        var (world, gear) = (entry.World, Gear(entry).Whole);
        if (gear == 0 || (gear & WornArmour) != 0)
        {
            return null;
        }

        IEnumerable<int> Book(uint item) => world.ItemSpells.TryGetValue(item, out var book) ? book : [];
        double Real(uint item, int id) => world.Floats.TryGetValue((item, id), out var value) ? value : 0;
        long Number(uint item, int id) => world.Numbers.TryGetValue((Source.Int, item, id), out var value) ? value : 0;
        var items = Arms.Possible(world, entry.Wcid).Distinct().ToArray();
        var cast = Together(world, items.SelectMany(Book).Where(s => StopsABlow(world, s)));
        var (skill, aura) = ((AceIds.StatSkill, AceIds.MeleeDefense), (AceIds.StatFloat, AceIds.WeaponAuraDefense));
        if (cast.Keys.Any(k => k != skill && k != aura))
        {
            return null;
        }

        var level = new double[Shields.Length];
        foreach (var item in items.Where(i => Number(i, AceIds.CombatUse) == AceIds.Shield))
        {
            var own = Together(world, Book(item).Where(s => !world.SpellsOnWielder.Contains(s)));
            var armour = Number(item, AceIds.ArmorLevel) + own.GetValueOrDefault((AceIds.StatInt, AceIds.ArmorLevel));
            for (var i = 0; i < level.Length; i++)
            {
                var against = Math.Clamp(Real(item, Shields[i]) + own.GetValueOrDefault((AceIds.StatFloat, Shields[i])), -2, 2);
                level[i] = Math.Max(level[i], Math.Round(armour * against, 2));
            }
        }

        var wards = items.Count(i => (Number(i, AceIds.ImbuedEffects[0]) & MeleeDefenseImbue) != 0);
        var times = items.Select(i => Real(i, AceIds.WeaponDefense)).Append(1).Max() + cast.GetValueOrDefault(aura);
        return (level, wards + (long)Math.Ceiling(cast.GetValueOrDefault(skill)), Math.Round(times, 4));
    }

    /// <summary>The properties that multiply an armour level by damage type, in the order of <c>versus</c>.</summary>
    private static readonly int[] Shields = [.. BestiaryTables.Versus.Where(c => c.Source == Source.Float).Select(c => c.Id)];

    private static Cell PartOf(BodyPart part)
    {
        var weights = part.Weights ?? throw new InvalidOperationException($"TODO(bestiary-body-weights): body part {part.Key} was read without its weights");
        var sidesAlike = Enumerable.Range(0, Heights * Sides).All(i => weights[i] == weights[i % Heights]);
        return Cell.List([(long)part.Key, (long)part.BaseArmour, .. weights.Take(sidesAlike ? Heights : Heights * Sides).Select(w => (Cell)w)]);
    }

    private static int Number<T>(Cell cell, Func<Cell, T> row, Dictionary<string, int> numbers, List<T> rows)
    {
        var text = BestiaryWriter.Text(cell);
        if (!numbers.TryGetValue(text, out var number))
        {
            numbers[text] = number = rows.Count;
            rows.Add(row(cell));
        }

        return number;
    }
}

/// <summary>The rows of creature-armour.json's <c>bodies</c>: one a distinct body, by its number.</summary>
internal sealed record BodyRows(IReadOnlyList<Column> Columns) : RowSet(Columns)
{
    public override string KeyName => "body";

    public override IEnumerable<Cell[]> Rows(WorldFacts world) => Armour.SetsOf(world).Bodies.Select((body, number) => new Cell[] { (long)number, body });
}

/// <summary>The rows of creature-armour.json's <c>held</c>: one a creature whose gear <see cref="Armour.Held"/> tells.</summary>
internal sealed record HeldRows(IReadOnlyList<Column> Columns) : RowSet(Columns)
{
    public override IEnumerable<Cell[]> Rows(WorldFacts world) =>
        world.Creatures.Select(wcid => new Entry(world, wcid)).Where(entry => Armour.Held(entry) is not null).Select(entry => Columns.Select(c => Bestiary.Value(c, entry)).ToArray());
}

/// <summary>The rows of creature-armour.json's <c>versus</c>: one a distinct set of a creature's armour by damage type, by its number.</summary>
internal sealed record VersusRows(IReadOnlyList<Column> Columns) : RowSet(Columns)
{
    public override string KeyName => "set";

    public override IEnumerable<Cell[]> Rows(WorldFacts world) => Armour.SetsOf(world).Versus.Select((set, number) => new Cell[] { (long)number }.Concat(set).ToArray());
}
