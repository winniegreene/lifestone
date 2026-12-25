using System.Globalization;
using ACE.Database.Models.Shard;
using ACE.Database.Models.World;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Factories;
using ACE.Server.WorldObjects;

namespace Lifestone.FightSim;

/// <summary>Reads of the world and shard databases through ACE's own models (queries only: no SaveChanges is ever called).</summary>
internal static class World
{
    /// <summary>The creature weenies named <paramref name="subject"/> (a weenie class id, or a name: exact first, else every creature whose name contains it).</summary>
    public static IReadOnlyList<(uint Wcid, string Name, int Level)> FindCreatures(string subject)
    {
        using var world = new WorldDbContext();
        var types = AceIds.CreatureTypes.ToArray(); // M6 item 16 E1e: the bestiary's creature weenies (Creature and Cow), so a kind the tables hold can be built and read here
        var creatures = from w in world.Weenie
                        where types.Contains(w.Type)
                        join n in world.WeeniePropertiesString on w.ClassId equals n.ObjectId
                        where n.Type == (ushort)PropertyString.Name
                        select new { w.ClassId, n.Value };
        if (uint.TryParse(subject, NumberStyles.Integer, CultureInfo.InvariantCulture, out var wcid))
        {
            return [.. creatures.Where(c => c.ClassId == wcid).AsEnumerable().Select(c => (c.ClassId, c.Value, LevelOf(world, c.ClassId)))];
        }

        var exact = creatures.Where(c => c.Value == subject).AsEnumerable().Select(c => (c.ClassId, c.Value, LevelOf(world, c.ClassId))).ToList();
        if (exact.Count > 0)
        {
            return exact;
        }

        return [.. creatures.Where(c => c.Value.Contains(subject)).AsEnumerable().Select(c => (c.ClassId, c.Value, LevelOf(world, c.ClassId)))];
    }

    private static int LevelOf(WorldDbContext world, uint wcid) =>
        world.WeeniePropertiesInt.Where(p => p.ObjectId == wcid && p.Type == (ushort)PropertyInt.Level).Select(p => (int?)p.Value).FirstOrDefault() ?? 0;

    /// <summary>The one creature <paramref name="subject"/> names, built as the server builds it; a name that fits several weenies is refused with the list (the caller picks one by its id).</summary>
    public static Creature BuildCreature(string subject)
    {
        var found = FindCreatures(subject);
        if (found.Count == 0)
        {
            throw new ArgumentException($"the world database holds no creature named or numbered '{subject}'");
        }

        if (found.Count > 1)
        {
            var list = string.Join("\n", found.OrderBy(f => f.Level).ThenBy(f => f.Wcid).Take(60).Select(f => string.Create(CultureInfo.InvariantCulture, $"  {f.Wcid,6}  level {f.Level,3}  {f.Name}")));
            throw new ArgumentException($"'{subject}' fits {found.Count} creature weenies; name one by its id:\n{list}");
        }

        return BuildCreature(found[0].Wcid);
    }

    /// <summary>
    /// The creature of weenie class <paramref name="wcid"/>, built as a generator builds it (its wielded treasure rolled, its vitals full). Each <paramref name="spawn"/> (<see cref="Blows.Spawns"/>) rolls its own treasure, the
    /// same in every process.
    /// </summary>
    public static Creature BuildCreature(uint wcid, int spawn = 0)
    {
        AceRandom.Seed(wcid + ((long)spawn << 32)); // what is worked out on it next (her bolts' screen and sample, its attacks) draws the same in every process
        if (WorldObjectFactory.CreateNewWorldObject(wcid) is not Creature creature)
        {
            throw new ArgumentException($"weenie {wcid} is not a creature");
        }

        if (WieldedSpells)
        {
            CastWieldedSpells(creature);
        }

        creature.SetMaxVitals();
        return creature;
    }

    /// <summary>
    /// Whether a built creature has the spells of the weapons, the ammunition and the shield it wields cast on it, as it has on the server a tenth of a second after its build. On by default (the owner,
    /// 2026-11-30): with it the simulator's creature matches the server's; a run made before it was on is of a creature without them, so a stored run is made again once.
    /// </summary>
    public static bool WieldedSpells { get; set; } = true;

    /// <summary>
    /// Casts on <paramref name="creature"/> the spells of the weapons, the ammunition and the shield it wields, as ACE does a tenth of a second after it wields each (Creature.TryWieldObject and
    /// TryActivateItemSpells, Creature_Equipment.cs:282-309 @95ef426d: on a creature that may be attacked). ACE queues them behind a delay and offline nothing runs the queue. A piece of clothing's spells are
    /// cast in the build itself (TryWieldObjectWithBroadcasting, 339-348).
    /// </summary>
    public static void CastWieldedSpells(Creature creature)
    {
        if (!creature.Attackable)
        {
            return;
        }

        foreach (var item in creature.EquippedObjects.Values.Where(i => i.WeenieType != ACE.Entity.Enum.WeenieType.Clothing).ToList())
        {
            foreach (var spell in ACE.Entity.Models.BiotaExtensions.GetKnownSpellsIds(item.Biota, item.BiotaDatabaseLock))
            {
                creature.CreateItemSpell(item, (uint)spell);
            }
        }
    }

    /// <summary>The spells of the world database's spell table named in <paramref name="names"/> (exact names, separated by semicolons); a name the table does not hold is refused.</summary>
    public static IReadOnlyList<ACE.Server.Entity.Spell> SpellsNamed(string names)
    {
        using var world = new WorldDbContext();
        var found = new List<ACE.Server.Entity.Spell>();
        foreach (var name in names.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var id = world.Spell.Where(s => s.Name == name).Select(s => (uint?)s.Id).FirstOrDefault() ?? throw new ArgumentException($"the spell table holds no spell named '{name}'");
            var spell = new ACE.Server.Entity.Spell(id);
            if (spell.NotFound)
            {
                throw new ArgumentException($"spell {id} '{name}' is in the database but not in the dat's spell table");
            }

            found.Add(spell);
        }

        return found;
    }

    /// <summary>The ids of the spells <c>--with</c> names, for the fight with her heals (<see cref="HerFight.Of"/>), or null when the option is not given.</summary>
    public static IReadOnlyCollection<uint>? TriedIds(string? names) => names is null ? null : [.. SpellsNamed(names).Select(s => s.Id)];

    /// <summary>The character the options name, with every in-memory stand-in they ask for (<c>--wield</c>, <c>--wear</c>, <c>--enchant</c>, <c>--set</c>, <c>--bars</c>), as <see cref="RestoreHer(string?, string?, string?, string?, string?, string?)"/>.</summary>
    public static Player RestoreHer(Options options)
    {
        var her = options.Build is null ? RestoreHer(options.Her, options.Wield, bars: options.Bars, enchant: options.Enchant, set: options.Set, wear: options.Wear) : RestoreBuild(options);
        if (options.HerSheet is { } sheet)
        {
            Saves.CheckFigures(her, sheet);
        }

        Blows.FromBehind = options.Behind;
        if (options.Behind)
        {
            Console.WriteLine($"--behind: AS IF every attacker stood behind {her.Name}, where no shield counts (Creature_Combat.cs GetShieldMod)");
        }

        if (options.Peace)
        {
            AceOffline.StandInPeace(her);
            Console.WriteLine($"--peace: AS IF {her.Name} stood in peace mode: no shield and no weapon's bonus counts for what hits her (Creature_Combat.cs GetShieldMod, WorldObject_Weapon.cs GetWeaponMeleeDefenseModifier); her own swings or casts below are no answer");
        }

        if (her.GetEquippedMainHand() is null)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"TODO(fight-sim-swing-unarmed): {her.Name} has nothing in the main hand. ACE has such a player punch, or kick above power {Player.KickThreshold:0.00} (Player_Melee.cs GetSwingAnimation); no fist is played here, and what follows is a caster's report"));
        }

        return her;
    }

    private static Player RestoreBuild(Options options)
    {

        // dungeon-fit: a build grown to a level on the base (Build.Apply), after her caster and before the stand-in enchantments, the what-if sheet and the bars, so each stands on the build (its own buffs take every other off).
        var her = RestoreHer(options.Her, options.Wield, wear: options.Wear);
        Console.WriteLine(Build.Apply(her, options.Build!, options.BuildLevel ?? her.Level ?? 1, options.BuildBuffs));
        if (options.Enchant is not null)
        {
            Console.WriteLine(SetEnchantments(her, options.Enchant));
        }

        if (options.Set is not null)
        {
            Console.WriteLine(SetSheet(her, options.Set));
        }

        if (options.Bars is not null)
        {
            Console.WriteLine(SetBars(her, options.Bars));
        }

        return her;
    }

    /// <summary>The character to simulate: the one named, else the character of the shard that logged in last (the one being played) and is not deleted.</summary>
    /// <param name="wield">M6 16 E5e3: a caster she carries to put in her hands first (<see cref="Wield.Swap"/>: in memory only), or null; what was done is printed.</param>
    /// <param name="bars">Her maximum vitals as a stand-in (<c>--bars</c>, <see cref="SetBars"/>), set last, or null; what was done is printed.</param>
    /// <param name="enchant">Enchantments to stand on her (<c>--enchant</c>, <see cref="SetEnchantments"/>), set after the caster, or null; what was done is printed.</param>
    /// <param name="set">Her attributes, skills, vitals and level as a stand-in (<c>--set</c>, <see cref="SetSheet"/>), set after the enchantments, so its figures are read with them on, or null; what was done is printed.</param>
    /// <param name="wear">Pieces to put on her after the caster (<c>--wear</c>, <see cref="Wear.PutOn(Player, string)"/>: in memory only), or null; what was done is printed, a line a piece.</param>
    public static Player RestoreHer(string? name, string? wield = null, string? bars = null, string? enchant = null, string? set = null, string? wear = null)
    {
        name ??= Saves.SheetCharacter() ?? (Saves.DumpFile is not null ? throw new ArgumentException("--save-dump needs --her NAME: the backup holds every character") : null);
        if (name is null)
        {
            using var shard = new ShardDbContext();
            name = shard.Character.Where(c => !c.IsDeleted).OrderByDescending(c => c.LastLoginTimestamp).Select(c => c.Name).FirstOrDefault()
                ?? throw new ArgumentException("the shard database holds no character");
        }

        var her = AceOffline.RestorePlayer(name);
        Console.WriteLine(TakeOffDebuffs(her));
        if (wield is not null)
        {
            Console.WriteLine(Wield.Swap(her, wield));
        }

        if (wear is not null)
        {
            foreach (var line in Wear.PutOn(her, wear))
            {
                Console.WriteLine(line);
            }
        }

        if (enchant is not null)
        {
            Console.WriteLine(SetEnchantments(her, enchant));
        }

        if (set is not null)
        {
            Console.WriteLine(SetSheet(her, set));
        }

        if (bars is not null)
        {
            Console.WriteLine(SetBars(her, bars));
        }

        return her;
    }

    /// <summary>
    /// The harmful enchantments on her save taken off, in memory only: a creature's vulnerability, imperil or skill debuff from the fight she saved in. They wear off before her next fight (some are saved with 0 s left),
    /// and kept they would weaken every simulated fight by whatever was on her that second. Her own buffs and her gear's stay.
    /// </summary>
    public static string TakeOffDebuffs(Player her)
    {
        var taken = new List<string>();
        foreach (var e in (her.Biota.PropertiesEnchantmentRegistry ?? []).ToArray())
        {
            if (new ACE.Server.Entity.Spell(e.SpellId) is { NotFound: false, IsHarmful: true } spell)
            {
                her.EnchantmentManager.Remove(e, false);
                taken.Add(spell.Name);
            }
        }

        return string.Create(CultureInfo.InvariantCulture, $"her save: {taken.Count} creatures' debuffs on her taken off, as they wear off before her next fight{(taken.Count > 0 ? " (" + string.Join(", ", taken.GroupBy(n => n, StringComparer.Ordinal).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key)) + ")" : string.Empty)}");
    }

    /// <summary>
    /// Her maximum vitals set to <paramref name="bars"/> ("health=H,stamina=S,mana=M", any of the three), in memory only: each vital's ranks (CreatureVital.Ranks, the levels bought with experience) are raised or lowered
    /// one at a time until ACE's own CreatureVital.MaxValue (StartingValue + Ranks + the attribute formula, then her enchantments' multipliers and additives) first reaches the figure, and the vital is filled. So every
    /// cast, drain and heartbeat of the fight reads the new bar through ACE. A figure ACE cannot give exactly (a multiplier steps it past) or cannot go under (her attributes alone give more) is the nearest it gives,
    /// and the line says so. Her attributes, skills and regeneration's other inputs stay the saved character's: a stand-in for a climber's bars, not for her whole sheet.
    /// </summary>
    public static string SetBars(Player her, string bars)
    {
        var done = new List<string>();
        foreach (var part in bars.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pair = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || !uint.TryParse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture, out var target) || target == 0)
            {
                throw new ArgumentException($"--bars: '{part}' is not name=number (health, stamina or mana)");
            }

            var vital = pair[0].ToLowerInvariant() switch
            {
                "health" => her.Health,
                "stamina" => her.Stamina,
                "mana" => her.Mana,
                _ => throw new ArgumentException($"--bars: '{pair[0]}' is not health, stamina or mana"),
            };
            var (was, ranksWere) = (vital.MaxValue, vital.Ranks);
            while (vital.MaxValue > target && vital.Ranks > 0)
            {
                vital.Ranks--;
            }

            const uint RanksBound = 10_000;
            while (vital.MaxValue < target && vital.Ranks < RanksBound)
            {
                vital.Ranks++;
            }

            vital.Current = vital.MaxValue;
            var exact = vital.MaxValue == target ? string.Empty : vital.MaxValue > target ? $" (ACE gives no {target}: the nearest at or over it)" : $" (not reached in {RanksBound} ranks)";
            done.Add(string.Create(CultureInfo.InvariantCulture, $"{pair[0].ToLowerInvariant()} {was} -> {vital.MaxValue}{exact}, ranks {ranksWere} -> {vital.Ranks}"));
        }

        return "her bars as a stand-in (--bars, in memory only, her vital ranks): " + string.Join("; ", done);
    }

    /// <summary>
    /// The quests whose portals let her through, sorted: the ones she holds and cannot solve again (ACE's Portal.cs:246-255 @95ef426d: <c>HasQuest &amp;&amp; !CanSolve</c>, read through her own QuestManager), and the ones
    /// <paramref name="asIf"/> names (<c>--quests</c>, separated by semicolons) as if she held them. A registry ACE cannot read offline is a loud TODO and leaves only the stand-ins.
    /// </summary>
    public static IReadOnlyList<string> PortalQuests(Player her, string? asIf)
    {
        var quests = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var name in her.QuestManager.GetQuests().Select(q => q.QuestName).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (her.QuestManager.HasQuest(name) && !her.QuestManager.CanSolve(name))
                {
                    quests.Add(name);
                }
            }
        }
        catch (Exception e) when (e is NullReferenceException or InvalidOperationException or KeyNotFoundException)
        {
            Console.WriteLine(Line($"TODO(fight-sim-quests): her quest registry could not be read offline ({e.GetType().Name}: {e.Message.Split('\n')[0]}); only --quests count as held"));
        }

        foreach (var name in (asIf ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            quests.Add(name);
        }

        return [.. quests];
    }

    /// <summary>The attribute names <c>--set</c> takes, as ACE names them (PropertyAttribute).</summary>
    private static readonly PropertyAttribute[] SheetAttributes =
        [PropertyAttribute.Strength, PropertyAttribute.Endurance, PropertyAttribute.Coordination, PropertyAttribute.Quickness, PropertyAttribute.Focus, PropertyAttribute.Self];

    /// <summary>
    /// Her sheet set to <paramref name="set"/> in memory only, for "what could a character with these figures run" (docs/dungeon-fit.md): comma-separated <c>name=number</c> entries, each one of
    /// <list type="bullet">
    /// <item>an attribute (Strength, Endurance, Coordination, Quickness, Focus, Self);</item>
    /// <item>a skill by ACE's name, spaces allowed ("War Magic", "Life Magic", "Creature Enchantment", "Mana Conversion", "Magic Defense", "Melee Defense", "Run", ...);</item>
    /// <item>a vital (health, stamina, mana), handed to <see cref="SetBars"/>;</item>
    /// <item><c>level</c>, her level (it opens or shuts the portals' level limits; ACE's damage and resist rolls do not read it).</item>
    /// </list>
    /// An attribute's or a skill's figure is the one ACE reads now (Current: her enchantments in, the "buffed" column of <c>her</c>); <c>Name.base=N</c> sets the figure before her enchantments (Base). Each is reached as
    /// <see cref="SetBars"/> reaches a vital: the ranks (CreatureAttribute.Ranks, CreatureSkill.Ranks) raised or lowered one at a time until ACE's own figure first reaches the target; a figure ACE cannot give exactly is the
    /// nearest at or over it, and the line says so. A skill she has not trained is trained in memory first (SkillAdvancementClass.Trained), and the line says so. Attributes are set first (her skills and vitals are
    /// figured from them), then skills, then vitals, then the level.
    /// </summary>
    public static string SetSheet(Player her, string set)
    {
        var attributes = new List<(PropertyAttribute Which, uint Target, bool Base)>();
        var skills = new List<(Skill Which, uint Target, bool Base)>();
        var vitals = new List<string>();
        int? level = null;
        foreach (var part in set.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pair = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2 || !uint.TryParse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture, out var target))
            {
                throw new ArgumentException($"--set: '{part}' is not name=number");
            }

            var name = pair[0];
            var isBase = name.EndsWith(".base", StringComparison.OrdinalIgnoreCase);
            if (isBase)
            {
                name = name[..^5];
            }

            var key = name.Replace(" ", string.Empty, StringComparison.Ordinal);
            if (key.Equals("level", StringComparison.OrdinalIgnoreCase) && !isBase)
            {
                level = (int)target;
            }
            else if (key.ToLowerInvariant() is "health" or "stamina" or "mana" && !isBase)
            {
                vitals.Add(Line($"{key.ToLowerInvariant()}={target}"));
            }
            else if (SheetAttributes.FirstOrDefault(a => a.ToString().Equals(key, StringComparison.OrdinalIgnoreCase)) is var attribute && attribute != PropertyAttribute.Undef)
            {
                attributes.Add((attribute, target, isBase));
            }
            else if (Enum.TryParse<Skill>(key, ignoreCase: true, out var skill) && skill != Skill.None && Enum.IsDefined(skill))
            {
                skills.Add((skill, target, isBase));
            }
            else
            {
                throw new ArgumentException($"--set: '{pair[0]}' is not an attribute, a skill ACE names, health, stamina, mana or level");
            }
        }

        const uint RanksBound = 10_000;
        var done = new List<string>();
        foreach (var (which, target, isBase) in attributes)
        {
            var a = her.Attributes[which];
            uint Figure() => isBase ? a.Base : a.Current;
            var (was, ranksWere) = (Figure(), a.Ranks);
            while (Figure() > target && a.Ranks > 0)
            {
                a.Ranks--;
            }

            while (Figure() < target && a.Ranks < RanksBound)
            {
                a.Ranks++;
            }

            done.Add(Line($"{which}{(isBase ? " base" : string.Empty)} {was} -> {Figure()}{Exact(Figure(), target)}, ranks {ranksWere} -> {a.Ranks}"));
        }

        foreach (var (which, target, isBase) in skills)
        {
            var s = her.GetCreatureSkill(which);
            var trained = string.Empty;
            if (s.AdvancementClass < SkillAdvancementClass.Trained)
            {
                s.AdvancementClass = SkillAdvancementClass.Trained;
                trained = " (trained, in memory)";
            }

            uint Figure() => isBase ? s.Base : s.Current;
            var (was, ranksWere) = (Figure(), s.Ranks);
            while (Figure() > target && s.Ranks > 0)
            {
                s.Ranks--;
            }

            while (Figure() < target && s.Ranks < RanksBound)
            {
                s.Ranks++;
            }

            // The experience spent goes with the ranks: ACE raises a used skill from it (Proficiency.OnSuccessUse -> HandleActionRaiseSkill), so
            // ranks set alone are undone at her first resisted spell and every later attack meets her saved defence.
            var list = s.AdvancementClass == SkillAdvancementClass.Specialized ? Build.Table.SpecializedSkillXpList : Build.Table.TrainedSkillXpList;
            s.ExperienceSpent = list[Math.Min((int)s.Ranks, list.Count - 1)];

            done.Add(Line($"{which}{(isBase ? " base" : string.Empty)} {was} -> {Figure()}{Exact(Figure(), target)}, ranks {ranksWere} -> {s.Ranks}{trained}"));
        }

        if (vitals.Count > 0)
        {
            done.Add(SetBars(her, string.Join(",", vitals)));
        }

        foreach (var vital in new[] { her.Health, her.Stamina, her.Mana })
        {
            vital.Current = vital.MaxValue; // the fights start from full bars, the attributes' change in them included
        }

        if (level is { } l)
        {
            done.Add(Line($"level {her.Level} -> {l}"));
            her.Level = l;
        }

        return "her sheet as a stand-in (--set, in memory only, her ranks): " + string.Join("; ", done);

        static string Exact(uint figure, uint target) => figure == target ? string.Empty : figure > target ? Line($" (ACE gives no {target}: the nearest at or over it)") : Line($" (not reached in {RanksBound} ranks)");
    }

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The spells <paramref name="names"/> names (exact names, separated by semicolons) stood on her, in memory only. For each, every enchantment on her of the spell's category is taken off first
    /// (EnchantmentManager.GetEnchantments(SpellCategory), then Remove), so a lower level stands in for a higher one of the same line: ACE would keep the higher (EnchantmentManager.Add's stacking). Then the spell is added as
    /// cast by herself (EnchantmentManager.Add, as ACE adds her own self buff). Every fight of the command reads it through ACE, and each sampled fight puts her registry back to this one (Blows.RemoveLaid). Use it to compare a
    /// line's levels: the buff bot's level VII against her own VI (sprint 15, 2026-11-22: her Armor and Bludgeon Protection fell from the bot's VII to her VI 45 minutes into each Nubilous Golem fight).
    /// </summary>
    public static string SetEnchantments(Player her, string names)
    {
        var done = new List<string>();
        foreach (var spell in SpellsNamed(names))
        {
            var off = her.EnchantmentManager.GetEnchantments(spell.Category);
            var offNames = off.Select(e => new ACE.Server.Entity.Spell((uint)e.SpellId).Name).ToList();
            foreach (var entry in off)
            {
                her.EnchantmentManager.Remove(entry, false);
            }

            var result = her.EnchantmentManager.Add(spell, her, null);
            done.Add($"{spell.Name} ({spell.Category}): {(offNames.Count == 0 ? "none of its category was on her" : "took off " + string.Join(", ", offNames))}; put on ({result.StackType})");
        }

        return "her enchantments as a stand-in (--enchant, in memory only): " + string.Join("; ", done);
    }
}
