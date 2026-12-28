using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// dungeon-fit (docs/dungeon-fit.md, "A build at any level"): a character build. These are her six starting attributes, the values ACE's character creation sets (<c>PlayerFactory.Create</c>: <c>StartingValue</c> from the
/// creation's abilities, PlayerFactory.cs:146-151 @95ef426d), on the climber's skills, credits and spending. Everything after creation is grown by the climber's own rules (<see cref="BuildGrowth"/>). The base character
/// (<paramref name="Base"/>) gives what a build does not: her heritage, the skills she chose at creation, her spell book, what she wears and wields.
/// </summary>
/// <param name="Name">The build's name, for the report.</param>
/// <param name="Base">The saved character the build stands on, or null for the simulator's default.</param>
/// <param name="Start">Each attribute's starting value, by id (<see cref="MageTemplate.Strength"/> to <see cref="MageTemplate.Self"/>).</param>
public sealed record CharacterBuild(string Name, string? Base, IReadOnlyDictionary<uint, uint> Start)
{
    /// <summary>The kind of climber it is, whose credits, shares and buffs it grows by: the build file's <c>plays_as</c>, a war mage without one.</summary>
    public CharacterRole Role { get; init; } = CharacterRole.WarMage;

    /// <summary>ACE's bounds on one starting attribute (PlayerFactory.ValidateAttributeCredits, PlayerFactory.cs:622 @95ef426d).</summary>
    public const uint LowestStart = 10, HighestStart = 100;

    /// <summary>The attributes by the names a build file uses, in ACE's order.</summary>
    public static IReadOnlyList<(string Name, uint Id)> AttributeNames { get; } =
        [("Strength", MageTemplate.Strength), ("Endurance", MageTemplate.Endurance), ("Coordination", MageTemplate.Coordination), ("Quickness", MageTemplate.Quickness), ("Focus", MageTemplate.Focus), ("Self", MageTemplate.Self)];

    /// <summary>
    /// Reads a build file: <c>{"name": "...", "base": "Qwinnie", "start": {"Strength": 10, "Endurance": 10, ...}}</c>. Every attribute must be given; "Willpower" is read as Self (the attribute's retail name).
    /// <c>"plays_as": "fighter"</c> makes it a swordsman, by the settings file's word (<see cref="AutopilotPlaysAs"/>).
    /// </summary>
    /// <param name="json">The file's text.</param>
    public static CharacterBuild Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var name = root.TryGetProperty("name", out var n) ? n.GetString() ?? "a build" : "a build";
        var baseName = root.TryGetProperty("base", out var b) ? b.GetString() : null;
        var playsAs = AutopilotPlaysAs.Climber;
        if (root.TryGetProperty(AutopilotSettingsFile.PlaysAsKey, out var plays) && !(Enum.TryParse(plays.GetString(), ignoreCase: true, out playsAs) && playsAs is AutopilotPlaysAs.Climber or AutopilotPlaysAs.Fighter))
        {
            throw new FormatException($"the build's {AutopilotSettingsFile.PlaysAsKey} is '{plays}', and a build is a climber or a fighter");
        }

        if (!root.TryGetProperty("start", out var start) || start.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("a build file needs \"start\": the six starting attributes, e.g. {\"Strength\": 10, \"Endurance\": 100, ...}");
        }

        var values = new Dictionary<uint, uint>();
        foreach (var p in start.EnumerateObject())
        {
            var key = p.Name.Equals("Willpower", StringComparison.OrdinalIgnoreCase) ? "Self" : p.Name;
            var match = AttributeNames.FirstOrDefault(a => a.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (match.Name is null)
            {
                throw new FormatException($"the build's start names '{p.Name}', which is not an attribute ({string.Join(", ", AttributeNames.Select(a => a.Name))})");
            }

            values[match.Id] = p.Value.GetUInt32();
        }

        var missing = AttributeNames.Where(a => !values.ContainsKey(a.Id)).Select(a => a.Name).ToArray();
        if (missing.Length > 0)
        {
            throw new FormatException("the build's start lacks " + string.Join(", ", missing));
        }

        return new CharacterBuild(name, baseName, values) { Role = CharacterRole.Of(playsAs) };
    }

    /// <summary>
    /// Why ACE would refuse this creation, or null when it would take it: each attribute 10 to 100, and their sum no more than the heritage's attribute credits (PlayerFactory.ValidateAttributeCredits, PlayerFactory.cs:606-631,
    /// called with the heritage group's AttributeCredits at PlayerFactory.cs:141 @95ef426d).
    /// </summary>
    /// <param name="attributeCredits">The heritage's attribute credits (the CharGen dat's).</param>
    public string? Invalid(uint attributeCredits)
    {
        foreach (var (attribute, id) in AttributeNames)
        {
            if (Start[id] is < LowestStart or > HighestStart)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{attribute} {Start[id]} is outside ACE's {LowestStart} to {HighestStart}");
            }
        }

        var total = Start.Values.Aggregate(0u, (a, v) => a + v);
        return total > attributeCredits ? string.Create(CultureInfo.InvariantCulture, $"the starting attributes sum to {total}, over the heritage's {attributeCredits}") : null;
    }

    /// <summary>The start line of a report: each attribute's starting value.</summary>
    public string StartLine => string.Join(", ", AttributeNames.Select(a => string.Create(CultureInfo.InvariantCulture, $"{a.Name} {Start[a.Id]}")));
}

/// <summary>
/// A build grown to a level (<see cref="BuildGrowth.Grow"/>): the skills its credits train, the plan of its experience, and the floors and pushes the climber's rules put into that plan.
/// </summary>
/// <param name="Level">The level.</param>
/// <param name="TotalXp">The XpTable's total experience for the level.</param>
/// <param name="Plan">The spend: each stat's target ranks, the experience they cost and what is left.</param>
/// <param name="Credits">The skill credits she has by the level: what the creation left and the levels' (2 up to it), less those of the gems used.</param>
/// <param name="Trained">The skills the credits train by the level, in the climber's order.</param>
/// <param name="Untrained">The climber's later skills the credits do not reach by the level.</param>
/// <param name="Health">The health floor as bought on her way to the level.</param>
/// <param name="StrengthFloorRanks">The Strength floor's ranks over her start.</param>
/// <param name="Pushes">The buff pushes the plan raised first.</param>
public sealed record GrownBuild(int Level, ulong TotalXp, SpendingPlan Plan, int Credits, IReadOnlyList<uint> Trained, IReadOnlyList<uint> Untrained, HealthBuy Health, int StrengthFloorRanks, IReadOnlyList<SkillPush> Pushes)
{
    /// <summary>The creation it stands on, with each gem it has used by the level (<see cref="MageTemplate.ClimberCreationPlan.AfterGem"/>).</summary>
    public required MageTemplate.ClimberCreationPlan Creation { get; init; }

    /// <summary>What the plan leaves out for a build of this kind, by name, for the report that prints it; null: nothing.</summary>
    public string? Open { get; init; }

    /// <summary>The target ranks of a stat, or 0 when the plan does not raise it.</summary>
    /// <param name="kind">The stat's kind.</param>
    /// <param name="id">Its id.</param>
    public int RanksOf(MageStatKind kind, uint id) => Plan.Targets.Where(t => t.Kind == kind && t.Id == id).Select(t => t.Ranks).DefaultIfEmpty().Max();
}

/// <summary>
/// dungeon-fit: a build grown to any level by the climber's own rules, offline, whatever its role. It is the same projection the ladder already makes of the war mage (<see cref="SpellPlan"/>'s planned War Magic), for a build of any starting
/// attributes:
/// <list type="bullet">
/// <item>the experience is the XpTable's total for the level;</item>
/// <item>the credits are what the creation left and the levels' (<see cref="SkillCreditPlan"/>), spent on the climber's order (<see cref="SkillCreditPlan.OrderOf"/>), each skill trained once the credits cover it;</item>
/// <item>the spend is <see cref="MageSpendingPlanner.Compute"/> with the climber's split (<see cref="SpendSplit.At"/>: the traditional build's for a mage), the ladder's caps, the Strength floor, the health floor bought on the way to the
/// level (<see cref="ClimberHealthRule"/>, from the build's own Endurance start), and the buff pushes of the skills the plan reaches with no buff bot (<see cref="BuffReach.Push"/>, or the split's <see cref="SpendSplit.OwnBuffs"/>);</item>
/// <item>for a split that counts the creation's free ranks (<see cref="SpendSplit.CountsFreeRanks"/>), those ranks and the live spend's every-attribute and every-skill floors too.</item>
/// </list>
/// The live spend (<see cref="XpSpendRule"/>) chases that plan one rank at a time. What it adds and this does not: the running caps of each allocation (a stat is not caught up to its cap in one go), and the Arcane Lore, caster and
/// recipe rules that read what she holds (<c>TODO(dungeon-fit-build-held-rules)</c>): their experience stays in the shares here.
/// </summary>
public static class BuildGrowth
{
    /// <summary>Grows <paramref name="build"/> to <paramref name="level"/>.</summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="ladder">The ladder whose shares, caps, health needs and buff bar the climber spends by.</param>
    /// <param name="build">The build.</param>
    /// <param name="level">The level.</param>
    /// <param name="creation">The creation: the credits it left and the climber's lines it did not pay (<see cref="MageTemplate.PlanClimberCreation"/>).</param>
    /// <param name="strengthWant">The base Strength her load needs (<see cref="StrengthFloor"/>'s want): the floor buys the ranks from the build's start to it.</param>
    /// <param name="knows">Whether she knows a buff line's level (her spell book), for the pushes.</param>
    /// <param name="creditNeeded">Whether a skill the creation's last lines hold is needed (the ladder's own test); null: none of them.</param>
    /// <param name="bot">The buff bot's profile that covers its lines, for a role that buys its own buffs' ranks. Null: no bot.</param>
    /// <param name="prices">What its casts cost in mana, for a role that buys its own buffs' ranks (<see cref="SpendSplit.OwnBuffs"/>). Null: that is not known, the experience alone decides, and each push says so.</param>
    /// <param name="gemUsed">Whether it uses the gem of a skill (<see cref="MageTemplate.ClimberCreationPlan.ByGem"/>) once the credits cover it. Null: none, and the credits are kept for the errand.</param>
    public static GrownBuild Grow(XpTableData table, Ladder ladder, CharacterBuild build, int level, MageTemplate.ClimberCreationPlan creation, int strengthWant, Func<string, int, bool> knows, Func<uint, bool>? creditNeeded = null, BuffBotProfile? bot = null, CastPrices? prices = null, Func<uint, bool>? gemUsed = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(creation);
        ArgumentNullException.ThrowIfNull(knows);
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        var role = build.Role;
        var split = SpendSplit.At(role, level, ladder.StatCap is not null, MageBuild.Traditional);

        // The credits: what the creation left and each level's from 2 up (ACE adds the XpTable's entry at each level a gain crosses, Player_Xp.cs:295-296 @95ef426d), spent on the order while they cover its next line.
        var earned = (int)table.SkillCreditsThroughLevel(level, 1);
        var left = creation.Left + earned;
        var trained = new List<uint>();
        foreach (var line in SkillCreditPlan.OrderOf(creation, creditNeeded, role, gems: static _ => true))
        {
            if (line.Cost > left)
            {
                break; // the live spend waits for the credits to cover the next line
            }

            left -= line.Cost;
            if (line is not GemLine gem)
            {
                trained.Add(line.Skill);
            }
            else if (gemUsed?.Invoke(gem.Skill) == true)
            {
                trained.Remove(gem.Skill);
                creation = creation.AfterGem(gem);
            }
        }

        split = split.PricedFor(id => creation.ClassOf(id) == HeadlessCharacter.SpecializedSkill);

        // The offline credit order has no Temple respec, so a defense no creation gives stays out; the live spend reads the classes she has.
        var untrained = split.OutWhileUntrained.Where(id => creation.ClassOf(id) is null && !MageTemplate.CreationTrained.Contains(id) && !trained.Contains(id)).ToArray();
        var total = table.XpForLevel(level);
        var health = HealthOnTheWay(table, ladder, build.Start[MageTemplate.Endurance], level);
        var floor = StrengthFloor.Ranks(strengthWant, build.Start[MageTemplate.Strength]);

        // What the creation gives for nothing stands before anything is bought, and the live spend's every-attribute and every-skill floors alone raise what no share names: a swordsman's Focus and Self are among it.
        // A mage's recorded builds rest on a plan without the free ranks and the two floors, which her grown build then says (GrownBuild.Open).
        var floors = split.CountsFreeRanks;
        static StatTarget Held(uint skill, bool specialised, int ranks) => new(MageStatKind.Skill, skill, MageTemplate.SkillName(skill), specialised, ranks);
        StatTarget[] held = !floors ? [] :
        [
            .. MageTemplate.CreationTrained.Select(id => Held(id, false, SpendSplit.CreationRanks)),
            .. creation.Paid.Select(p => p.Class == HeadlessCharacter.SpecializedSkill ? Held(p.Skill, true, 0) : Held(p.Skill, false, SpendSplit.CreationRanks)),
            .. trained.Select(id => Held(id, false, 0)),
        ];
        var free = held.Where(h => h.Ranks > 0).ToDictionary(h => (h.Kind, h.Id), h => (ulong)h.XpList(table)[h.Ranks]);
        SpendingPlan Plan(IReadOnlyList<SkillPush>? push, StatTarget[] buffs)
        {
            var plan = MageSpendingPlanner.Compute(
                table, total + free.Values.Aggregate(0UL, static (sum, xp) => sum + xp), untrained, strengthFloorRanks: floor, healthFloor: health, push: push, cap: ladder.StatCap,
                beforeShares: [.. held.Where(h => h.Ranks > 0 && buffs.All(b => b.Id != h.Id)), .. buffs], spentByStat: floors ? free : null, everyAttribute: floors, skillFloor: floors ? held : null, split: split, earned: total);
            return floors ? plan with { Targets = [.. plan.Targets.GroupBy(t => (t.Kind, t.Id)).Select(g => g.MaxBy(t => t.Ranks)!)] } : plan; // a floor and a share of one stat are two targets, and RanksOf and Qualities read the first
        }

        // The pushes read the skills the plan reaches, as the live spend reads her skills at a level-up.
        var plan = Plan(null, []);
        var q = Qualities(build, level, total, plan, creation, trained);
        IReadOnlyList<SkillPush> pushes;
        if (split.OwnBuffs is { } own)
        {
            pushes = own.Asked(table, Known(q), role.Buffs, ladder.PlanBuffChance, knows, bot, prices);
            plan = pushes.Count == 0 ? plan : Plan(null, [.. pushes.Select(p => OwnBuffRanks.TargetOf(q, p))]);
        }
        else
        {
            pushes = BuffReach.Push(q, ladder.PlanBuffChance, knows); // on a sheet that is not known, where a skill reads as nothing: her recorded builds rest on it
            plan = pushes.Count == 0 ? plan : Plan(pushes, []);
        }

        return new GrownBuild(level, total, plan, creation.Left + earned, trained, untrained, health, floor, pushes)
        {
            Creation = creation,
            Open = floors ? null : "TODO(dungeon-fit-build-floors): the plan counts neither the ranks a creation gives for nothing nor the floors of every attribute and every skill",
        };
    }

    /// <summary><see cref="Qualities"/> as the server's description gives them: a skill of a sheet that is not known reads as nothing (<see cref="SkillRules.TryBase"/>), its ranks too.</summary>
    /// <param name="q">The sheet, which is changed.</param>
    internal static PlayerQualities Known(PlayerQualities q)
    {
        q.IsKnown = true;
        q.Ints[SkillRules.JackOfAllTradesProperty] = 1; // an Aluvian is born with it (PlayerFactory.SetInnateAugmentations, PlayerFactory.cs:543-548 @95ef426d)
        q.Vitals.TryAdd(MageTemplate.MaxMana, new VitalDesc(MageTemplate.MaxMana, 0, 0, 0, 0)); // raised by no share of a swordsman's: his Self alone, over a start of 0 (SELECT weenie_properties_attribute_2nd, weenie 1 type 5)
        return q;
    }

    /// <summary>
    /// The health floor of a climber who bought it at each level on her way to <paramref name="level"/>, from <paramref name="enduranceStart"/>: <see cref="ClimberHealthRule.ProjectedBuy"/>'s walk with the build's own Endurance
    /// start in place of the traditional climber's.
    /// </summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="ladder">The ladder.</param>
    /// <param name="enduranceStart">The build's starting Endurance.</param>
    /// <param name="level">The level.</param>
    public static HealthBuy HealthOnTheWay(XpTableData table, Ladder ladder, uint enduranceStart, int level)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(ladder);
        var buy = HealthBuy.None;
        for (var l = 1; l <= Math.Min(level, ladder.TopLevel); l++)
        {
            if (ClimberHealthRule.NeedAt(ladder, l) is { } need)
            {
                buy = ClimberHealthRule.Buy(table, need.Want, enduranceStart, buy.EnduranceRanks, buy.HealthRanks, ladder.StatCap?.Aim(table.XpForLevel(l)) ?? ClimberHealthRule.Budget(table.XpForLevel(l), need.PayPercent));
            }
        }

        return buy;
    }

    /// <summary>
    /// The read model of the build at the plan's ranks, for the rules that read a character (<see cref="BuffReach"/>): the starting attributes and their ranks, each planned skill in its class (a skill specialised at creation
    /// starts at ACE's InitLevel 10, <see cref="SpellPlan.SpecializedInitLevel"/>; one trained later at 0), the vitals' ranks, the level and the experience. No enchantment stands on it.
    /// </summary>
    /// <param name="build">The build.</param>
    /// <param name="level">The level.</param>
    /// <param name="total">The total experience.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="creation">The creation (its specialisations).</param>
    /// <param name="trained">The skills the credits trained.</param>
    internal static PlayerQualities Qualities(CharacterBuild build, int level, ulong total, SpendingPlan plan, MageTemplate.ClimberCreationPlan creation, IReadOnlyList<uint> trained)
    {
        var q = new PlayerQualities();
        q.Ints[PlayerQualities.LevelProperty] = level;
        q.Int64s[PlayerQualities.TotalExperienceProperty] = (long)total;
        q.Int64s[PlayerQualities.AvailableExperienceProperty] = (long)plan.Remainder;
        foreach (var (_, id) in CharacterBuild.AttributeNames)
        {
            var ranks = (uint)(plan.Targets.FirstOrDefault(t => t.Kind == MageStatKind.Attribute && t.Id == id)?.Ranks ?? 0);
            q.Attributes[id] = new AttributeDesc(id, ranks, build.Start[id], 0);
        }

        foreach (var target in plan.Targets)
        {
            if (target.Kind == MageStatKind.Vital)
            {
                q.Vitals[target.Id] = new VitalDesc(target.Id, (uint)target.Ranks, 0, 0, 0);
            }
            else if (target.Kind == MageStatKind.Skill)
            {
                var specialised = creation.ClassOf(target.Id) == HeadlessCharacter.SpecializedSkill;
                var held = creation.ClassOf(target.Id) is not null || MageTemplate.CreationTrained.Contains(target.Id) || trained.Contains(target.Id);
                q.Skills[target.Id] = new SkillDesc(target.Id, (ushort)target.Ranks, 1, held ? (specialised ? (uint)HeadlessCharacter.SpecializedSkill : (uint)HeadlessCharacter.TrainedSkill) : (uint)HeadlessCharacter.UntrainedSkill, 0, specialised ? SpellPlan.SpecializedInitLevel : 0, 0, 0);
            }
        }

        return q;
    }
}
