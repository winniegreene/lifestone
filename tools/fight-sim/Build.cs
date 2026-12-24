using System.Globalization;
using System.Text;
using ACE.Common;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Entity.Models;
using ACE.Server.Entity;
using ACE.Server.WorldObjects;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;

namespace Lifestone.FightSim;

/// <summary>
/// dungeon-fit (docs/dungeon-fit.md, "A build at any level"): a build file (<see cref="CharacterBuild"/>) grown to a level by the climber's own rules (<see cref="BuildGrowth"/>) and put on the base character in memory, so every
/// command fights the build. The base gives her heritage, her creation's skills, her spell book, what she wears and wields, and her buffs; the build gives her starting attributes; the growth gives every rank, her level and her
/// experience. Nothing is saved.
/// </summary>
internal static class Build
{
    /// <summary>What stands on a grown build (<c>--build-buffs</c>).</summary>
    internal enum Buffs
    {
        /// <summary>Its own lines, as its buff cycle casts them at the grown skills.</summary>
        Self,

        /// <summary>The base's enchantments as saved.</summary>
        Base,

        /// <summary>The round its kind asks the buff bot for (<see cref="CharacterRole.BuffBotRound"/>), then its own lines the round does not hold.</summary>
        Bot,
    }

    private static DatSet? _dats;
    private static XpTableData? _table;

    private static IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo>? _spells;

    /// <summary>The retail dats ACE reads.</summary>
    internal static DatSet Dats => _dats ??= DatSet.Open(ConfigManager.Config.Server.DatFilesDirectory);

    /// <summary>The client's SpellTable from those dats, the table the client's own rules read (<c>SpellTableData</c>).</summary>
    internal static IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo> ClientSpells => _spells ??= Lifestone.Data.Magic.SpellTableData.Load(Dats).Spells;

    internal static XpTableData Table => _table ??= XpTableData.Load(Dats);

    private static MageTemplate.ClimberCreationPlan CreationOf(CharacterRole role) => ClimberCreateScenario.PlanOf(role, Dats, buffBot: false);

    /// <summary>The build of <paramref name="file"/> grown to <paramref name="level"/> for <paramref name="her"/> (her book, her load and her trained skills read as the base's).</summary>
    public static (CharacterBuild Build, GrownBuild Grown) Grow(Player her, string file, int level, Buffs buffs = Buffs.Self)
    {
        var build = CharacterBuild.Parse(File.ReadAllText(file));
        foreach (var id in build.Role.SpecializedAtCreation)
        {
            if (her.GetCreatureSkill((Skill)id).AdvancementClass != SkillAdvancementClass.Specialized)
            {
                throw new ArgumentException($"the build '{build.Name}' is {build.Role.Title}'s, whose creation specialises {MageTemplate.SkillName(id)}, and its base {her.Name} does not have it specialised: name a base of that kind (--her)");
            }
        }

        var heritage = (uint)(her.GetProperty(PropertyInt.HeritageGroup) ?? (int)HeadlessCharacter.Heritage);
        var credits = CharGenData.Load(Dats).GetHeritage(heritage).AttributeCredits;
        if (build.Invalid(credits) is { } why)
        {
            throw new ArgumentException($"the build '{build.Name}' is not one ACE would create: {why}");
        }

        // The Strength floor's want: the base's base Strength, the Strength the climber's floor bought for the load she carries (XpSpendRule.FloorRanks, StrengthFloor.Want); the build buys it from its own start.
        // Her load at a lower level is not modelled: the base's load stands for every level, and the report's line says so.
        var strengthWant = (int)her.Strength.Base;
        var book = (her.Biota.PropertiesSpellBook?.Keys ?? []).Select(id => (uint)id).ToHashSet();
        bool Knows(string line, int lvl) => ScrivenerCatalog.Default.LineSpells(line).FirstOrDefault(s => s.Level == lvl) is { } spell && book.Contains(spell.SpellId);
        bool Needed(uint skill) => her.GetCreatureSkill((Skill)skill).AdvancementClass >= SkillAdvancementClass.Trained; // a last line (Alchemy) is trained when the base trained it, as its job needed it
        var pieces = her.EquippedObjects.Values.Count(i => (i is Clothing || i.IsShield) && i.IsEnchantable); // what an armour line is charged for (Creature_Magic.cs CalculateManaUsage)
        return (build, BuildGrowth.Grow(Table, LadderLoader.For(build.Role), build, level, CreationOf(build.Role), strengthWant, Knows, Needed, buffs == Buffs.Bot ? build.Role.BuffBotRound : null, new CastPrices(ClientSpells.GetValueOrDefault, pieces)));
    }

    /// <summary>
    /// Puts the grown build on <paramref name="her"/> through ACE's own fields: each attribute's StartingValue (what creation sets, PlayerFactory.cs:146-151), ranks and experience spent; each vital's ranks and experience; each skill's
    /// class, InitLevel, ranks and experience; her level and experience. A skill the plan raises gets its ranks; one the credits do not reach by the level is untrained; one the plan does not raise keeps the base's ranks (the creation's
    /// own). Her vitals are filled. The line says what was set.
    /// </summary>
    public static string Apply(Player her, string file, int level, Buffs buffs = Buffs.Self)
    {
        var (build, grown) = Grow(her, file, level, buffs);
        var (role, creation, t) = (build.Role, CreationOf(build.Role), Table);
        foreach (var (name, id) in CharacterBuild.AttributeNames)
        {
            var a = her.Attributes[(PropertyAttribute)id];
            var ranks = (uint)grown.RanksOf(MageStatKind.Attribute, id);
            a.StartingValue = build.Start[id];
            a.Ranks = ranks;
            a.ExperienceSpent = t.AttributeXpList[(int)ranks];
        }

        foreach (var (vital, id) in new[] { (PropertyAttribute2nd.MaxHealth, MageTemplate.MaxHealth), (PropertyAttribute2nd.MaxStamina, MageTemplate.MaxStamina), (PropertyAttribute2nd.MaxMana, MageTemplate.MaxMana) })
        {
            var v = her.Vitals[vital];
            var ranks = (uint)grown.RanksOf(MageStatKind.Vital, id);
            v.Ranks = ranks;
            v.ExperienceSpent = t.VitalXpList[(int)ranks];
        }

        var trainedLater = role.Split.TrainedLater.Concat(SkillCreditPlan.OrderOf(creation, _ => true, role).Select(l => l.Skill)).ToHashSet();
        foreach (var skill in her.Skills.Keys.ToArray())
        {
            var s = her.GetCreatureSkill(skill);
            var id = (uint)skill;
            if (trainedLater.Contains(id) && creation.ClassOf(id) is null && !grown.Trained.Contains(id))
            {
                // A later skill the credits do not reach by this level.
                s.AdvancementClass = SkillAdvancementClass.Untrained;
                s.InitLevel = 0;
                s.Ranks = 0;
                s.ExperienceSpent = 0;
                continue;
            }

            if (trainedLater.Contains(id) && grown.Trained.Contains(id) && s.AdvancementClass < SkillAdvancementClass.Trained)
            {
                s.AdvancementClass = SkillAdvancementClass.Trained;
                s.InitLevel = 0;
            }

            var planned = grown.Plan.Targets.FirstOrDefault(x => x.Kind == MageStatKind.Skill && x.Id == id);
            if (planned is null || s.AdvancementClass < SkillAdvancementClass.Trained)
            {
                continue; // the plan does not raise it: the base's (the creation's) ranks stand
            }

            var list = s.AdvancementClass == SkillAdvancementClass.Specialized ? t.SpecializedSkillXpList : t.TrainedSkillXpList;
            var r = Math.Min(planned.Ranks, list.Count - 1);
            s.Ranks = (ushort)r;
            s.ExperienceSpent = list[r];
        }

        her.Level = level;
        her.TotalExperience = (long)grown.TotalXp;
        her.AvailableExperience = (long)grown.Plan.Remainder;
        var stands = buffs == Buffs.Base ? "her buffs are the base's as saved (--build-buffs base)" : SelfBuffs(her, role, buffs == Buffs.Bot ? role.BuffBotRound : null);
        her.Health.Current = her.Health.MaxValue;
        her.Stamina.Current = her.Stamina.MaxValue;
        her.Mana.Current = her.Mana.MaxValue;
        return Line($"build: '{build.Name}' ({build.StartLine}) grown to level {level} by the climber's rules: {grown.TotalXp:N0} experience, {grown.Plan.Remainder:N0} unspent; credits {grown.Credits}, trained later {string.Join(", ", grown.Trained.Select(MageTemplate.SkillName))}{(grown.Untrained.Count > 0 ? ", not yet " + string.Join(", ", grown.Untrained.Select(MageTemplate.SkillName)) : string.Empty)}; health floor {grown.Health.Health} (Max Health {grown.Health.HealthRanks} and Endurance {grown.Health.EnduranceRanks} ranks), Strength floor {grown.StrengthFloorRanks} ranks; {grown.Pushes.Count} buff pushes; {stands}. The Arcane Lore, caster and recipe rules are not in the plan: Arcane Lore and Alchemy keep the base's ranks (TODO(dungeon-fit-build-held-rules)). The Strength floor wants the base's load at every level (TODO(dungeon-fit-build-load)).{(grown.Open is { } open ? $" {open}." : string.Empty)}");
    }

    /// <summary>
    /// Her buffs as her own buff cycle casts them at the grown build's skills (the owner's rule: on long hunts she relies on her own buffs, not the bot's), the same whatever her save held when it was read: her save is a moment of
    /// a live run, between two passes or just after one. Every enchantment on her is taken off but her gear's (its cantrips) and her vitae; a creature's debuffs are already off (<see cref="World.TakeOffDebuffs"/>). Then each line of
    /// the climber's cycle that lands on her (<see cref="BuffProfiles.Climber"/>, in its order, the bootstrap first) is cast on her by ACE (TryCastSpell on herself) as the cycle chooses (BuffCycle.Wants and Choose): a line whose
    /// school is trained, at the highest level her book holds whose cast chance on her skill now reaches the ladder's buff bar (Ladder.PlanBuffChance; ACE's SkillCheck.GetMagicSkillChance, Player_Magic.cs:536). The walk goes
    /// round again while a line reaches a higher level on the skill the others raised.
    /// TODO(dungeon-fit-build-components): the cycle casts a level only when her pack holds its components (its level floor), and a pack is a moment of a run; the build counts her pack as stocked.
    /// TODO(dungeon-fit-build-item-buffs): the cycle's armour lines land on what she wears, whose buffs are the base's.
    /// </summary>
    private static string SelfBuffs(Player her, CharacterRole role, BuffBotProfile? bot)
    {
        var bar = LadderLoader.For(role).PlanBuffChance;
        var book = (her.Biota.PropertiesSpellBook?.Keys ?? []).Select(id => (uint)id).ToHashSet();
        var gear = her.EquippedObjects.Keys.Select(g => g.Full).ToHashSet();
        var (byHer, byOther) = (0, 0);
        foreach (var e in (her.Biota.PropertiesEnchantmentRegistry ?? []).ToArray())
        {
            if (gear.Contains(e.CasterObjectId) || e.SpellId == (int)SpellId.Vitae)
            {
                continue;
            }

            her.EnchantmentManager.Remove(e, false);
            if (e.CasterObjectId == her.Guid.Full)
            {
                byHer++;
            }
            else
            {
                byOther++;
            }
        }

        var fromBot = (bot?.Lines ?? []).Select(l => new Spell(l.SpellId)).ToArray();
        foreach (var spell in fromBot)
        {
            her.EnchantmentManager.Add(spell, her, null);
        }

        bool Stands(uint id) => new Spell(id) is var s && fromBot.Any(b => b.Category == s.Category && b.Power >= s.Power);
        var onHer = role.Buffs.BuffOrder.Where(l => l.Role is ProfileRole.CreatureBuff or ProfileRole.LifeBuff or ProfileRole.ItemBuffWand && !l.Spells.All(s => Stands(s.Id))).ToArray();
        var known = onHer.Select(l => (Line: l, Spells: l.Spells.Where(s => book.Contains(s.Id) && !Stands(s.Id)).OrderByDescending(s => s.Power).Select(s => new Spell(s.Id)).Where(s => !s.NotFound).ToArray())).ToArray();
        var lacks = known.Where(k => k.Spells.Length == 0).Select(k => k.Line.Name).ToArray();
        var order = known.Where(k => k.Spells.Length > 0 && her.GetCreatureSkill(k.Spells[0].School).AdvancementClass >= SkillAdvancementClass.Trained).ToArray();
        var untrained = known.Where(k => k.Spells.Length > 0 && !order.Contains(k)).Select(k => k.Line.Name).ToArray();
        var at = new Dictionary<string, (Spell Spell, PropertiesEnchantmentRegistry? Entry)>(StringComparer.Ordinal);
        for (var round = 0; round < 10; round++)
        {
            var raised = false;
            foreach (var (line, spells) in order)
            {
                var pick = spells.FirstOrDefault(s => SkillCheck.GetMagicSkillChance((int)her.GetCreatureSkill(s.School).Current, (int)s.Power) >= bar);
                if (pick is null || (at.TryGetValue(line.Name, out var now) && now.Spell.Power >= pick.Power))
                {
                    continue;
                }

                if (at.TryGetValue(line.Name, out var old) && old.Entry is { } entry)
                {
                    her.EnchantmentManager.Remove(entry, false);
                }

                her.TryCastSpell(pick, her, tryResist: false);
                var landed = (her.Biota.PropertiesEnchantmentRegistry ?? []).FirstOrDefault(e => e.SpellId == pick.Id);
                at[line.Name] = (pick, landed);
                raised = true;
            }

            if (!raised)
            {
                break;
            }
        }

        var none = order.Select(k => k.Line.Name).Where(n => !at.ContainsKey(n)).ToArray();
        static string Names(string what, string[] names) => names.Length > 0 ? $"; {what}: {string.Join(", ", names)}" : string.Empty;
        return Line($"her own buffs at the build's skills (her buff cycle's lines): {byHer + byOther} enchantments taken off ({byHer} she cast, {byOther} another caster's){(bot is null ? string.Empty : $", the buff bot's '{bot.Key}' round put on ({fromBot.Length} lines)")}, {at.Count} lines cast at the bar {bar:P0} ({string.Join(", ", order.Select(k => k.Line.Name).Where(at.ContainsKey).Select(n => at[n].Spell.Name))}){Names("no level reaches the bar", none)}{Names("school not trained", untrained)}{Names("her book holds no level", lacks)}; TODO(dungeon-fit-build-components): her pack counted as holding every level's components; TODO(dungeon-fit-build-item-buffs): the buffs on what she wears are the base's");
    }

    /// <summary>The <c>grow</c> command: the build grown to the level, stat by stat beside the base as last saved (her start, ranks and the figure ACE reads).</summary>
    public static int Run(Options options)
    {
        if (options.Build is null)
        {
            Console.Error.WriteLine("grow needs --build FILE (and --build-level N; default: the base's level)");
            return 2;
        }

        var before = World.RestoreHer(options.Her);
        var level = options.BuildLevel ?? before.Level ?? 1;
        var after = World.RestoreHer(options.Her);
        Console.WriteLine(Apply(after, options.Build, level, options.BuildBuffs));
        var text = new StringBuilder();
        text.AppendLine(Line($"{"stat",-22} {"base: start",11} {"ranks",6} {"figure",7}   {"build: start",12} {"ranks",6} {"figure",7}   (base level {before.Level}, build level {level})"));
        foreach (var (name, id) in CharacterBuild.AttributeNames)
        {
            var a = before.Attributes[(PropertyAttribute)id];
            var b = after.Attributes[(PropertyAttribute)id];
            text.AppendLine(Line($"{name,-22} {a.StartingValue,11} {a.Ranks,6} {a.Current,7}   {b.StartingValue,12} {b.Ranks,6} {b.Current,7}"));
        }

        foreach (var (name, vital) in new[] { ("Max Health", PropertyAttribute2nd.MaxHealth), ("Max Stamina", PropertyAttribute2nd.MaxStamina), ("Max Mana", PropertyAttribute2nd.MaxMana) })
        {
            var a = before.Vitals[vital];
            var b = after.Vitals[vital];
            text.AppendLine(Line($"{name,-22} {a.StartingValue,11} {a.Ranks,6} {a.MaxValue,7}   {b.StartingValue,12} {b.Ranks,6} {b.MaxValue,7}"));
        }

        foreach (var skill in before.Skills.Keys.Order())
        {
            var a = before.GetCreatureSkill(skill);
            var b = after.GetCreatureSkill(skill);
            if (a.AdvancementClass < SkillAdvancementClass.Trained && b.AdvancementClass < SkillAdvancementClass.Trained)
            {
                continue;
            }

            text.AppendLine(Line($"{skill + " (" + Short(b.AdvancementClass) + ")",-22} {a.InitLevel,11} {a.Ranks,6} {a.Current,7}   {b.InitLevel,12} {b.Ranks,6} {b.Current,7}"));
        }

        Console.Write(text);
        return 0;

        static string Short(SkillAdvancementClass c) => c switch { SkillAdvancementClass.Specialized => "spec", SkillAdvancementClass.Trained => "trained", _ => "untrained" };
    }

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
