using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Quests;

internal enum BladeStage { Heart, Karlun, Marauder, Shade, Chapterhouse, Sanctum, Gateway, Grael, Reward, Exchange }

internal sealed record Silveran(uint Skill, uint Token, uint Ingot, uint Weapon, string Name);

// Read the character's actual weapon skill formulas, including melee and missile, from the dats.
internal sealed class SilveranSkills(IGameSessionView session) : IGearSkills
{
    private readonly QualitiesSkills _skills = new(session.State.Self.Qualities);
    public int Level => _skills.Level;
    public int AdvancementClass(uint skill) => _skills.AdvancementClass(skill);
    public int? Current(uint skill) => _skills.Current(skill);
    public int? Base(uint skill) =>
        session.SkillTable is { } table && table.TryGetSkill(skill, out var entry) &&
        SkillRules.TryBase(session.State.Self.Qualities, skill, entry!.Formula, entry.MinLevel, out var value)
            ? (int)value : _skills.Base(skill);
}

internal static class WhisperingBlade
{
    internal const string Key = "whispering-blade";
    internal const uint Currency = 41713;
    internal const string BuildPrefix = Key + "-build-";

    // ACE world quest and emote actions for Grand Mother, Mekhmet, Harkwull, Hassim, the Watcher and Varlanna.
    internal static readonly (BladeStage Stage, int Minimum, string Stamp)[] Stages =
    [
        (BladeStage.Heart, 5, "SilyunFlagged"),
        (BladeStage.Karlun, 40, "KnightsOfKarlunCompleteSilyun"),
        (BladeStage.Marauder, 50, "MarauderLairComplete"),
        (BladeStage.Shade, 80, "ShadeIronComplete"),
        (BladeStage.Chapterhouse, 100, "AccessWhisperingBladeChapterhouse"),
        (BladeStage.Sanctum, 120, "PheraionsSanctumQuest_Wait"),
        (BladeStage.Gateway, 130, "VissFlagComplete"),
        (BladeStage.Grael, 140, "TrackingGrael_Wait")
    ];

    // ACE vendor 41731, property 48 on the summoned weapons and Eddred's WeaponTrading emotes.
    // Within a skill prefer sword, spear, axe and bow for general use. Greatsword has no dedicated
    // table token. Eddred converts any one of the table tokens to the same currency.
    internal static readonly Silveran[] Weapons =
    [
        new(34, 33509, 41721, 33102, "Slashing Wand"),
        new(41, 33508, 41729, 41083, "Greatsword"),
        new(44, 33506, 41726, 33064, "Spear"),
        new(44, 33504, 41724, 33050, "Dagger"),
        new(44, 33507, 41727, 33097, "Staff"),
        new(45, 33508, 41728, 33053, "Sword"),
        new(45, 33505, 41725, 87555, "Mace"),
        new(46, 33511, 41719, 33058, "Axe"),
        new(46, 33502, 41722, 33126, "Claw"),
        new(47, 33512, 41720, 33116, "Bow"),
        new(47, 33503, 41723, 33121, "Crossbow"),
        new(47, 33510, 41718, 33111, "Atlatl")
    ];

    internal static IEnumerable<uint> Protected => Weapons.SelectMany(w => new[] { w.Token, w.Ingot, w.Weapon })
        .Concat<uint>([Currency, 28772, 28760, 29492, 29495, 29493, 28827, 73081, 73083, 32989, 87529, 32990,
                 33189, 33192, 6353, 6355, 6354, 7604, 30857, 6329, 3694, 31872, 31879, 31880, 31881, 31871, 33500, 33501, 33484]);

    internal const string RetrySanctum = Key + "-retry-sanctum";

    internal static bool Rival(Func<string, bool> flag) =>
        flag("AccessRossuMortaChapterhouse") || flag("SanamarFlagged");

    // Later mandatory flags prove earlier steps even if the NPC has cleared a prerequisite.
    // Vissidal can be acquired separately. It never proves faction membership.
    internal static IEnumerable<BladeStage> Credited(Func<string, bool> flag, bool finished)
    {
        finished |= flag("CanPickupSilveranToken") || flag("PlayerReceivedWhisperingBladeToken") || flag("TrackingGrael_Wait");
        foreach (var (part, _, stamp) in Stages)
            if (flag(stamp) || (finished && part != BladeStage.Sanctum) ||
                (part <= BladeStage.Chapterhouse && Stages.Any(s => s.Stage >= part && s.Stage <= BladeStage.Chapterhouse && flag(s.Stamp))))
                yield return part;
    }

    internal static string Progress(BladeStage stage) => Key + "-" + stage.ToString().ToLowerInvariant();

    internal static string Build(IGearSkills skills) => BuildPrefix +
        string.Join("-", Weapons.Select(w => w.Skill).Distinct().Select(skills.AdvancementClass));

    internal static Silveran? Choose(IGearSkills skills) =>
        Weapons.Where(w => skills.Level >= 140 && skills.AdvancementClass(w.Skill) >= 2)
            .OrderByDescending(w => skills.AdvancementClass(w.Skill))
            .ThenByDescending(w => skills.Base(w.Skill) ?? 0)
            .ThenByDescending(w => w.Skill != 34 || skills.Base(34) >= 350)
            .FirstOrDefault();

    internal static BladeStage? Next(int level, QuestTimers timers, IGearSkills skills, DateTimeOffset now)
    {
        foreach (var (stage, minimum, _) in Stages)
        {
            if (level < minimum) return null;
            if (timers.Get(Progress(stage)) is not null) continue;
            if (stage == BladeStage.Sanctum && timers.Get(RetrySanctum) is { } attempt &&
                (attempt.NextDue > now || Stages.Any(s => s.Stage > stage && level >= s.Minimum && timers.Get(Progress(s.Stage)) is null)))
                continue;
            return stage;
        }

        var last = timers.Entries.Where(e => e.Key.StartsWith(BuildPrefix, StringComparison.Ordinal))
            .MaxBy(e => e.LastCompleted);
        if (last is null) return BladeStage.Reward;
        return last.Key != Build(skills) && Choose(skills) is not null ? BladeStage.Exchange : null;
    }

    internal static TrophyQuestInput Schedule(TrophyQuestInput input, AutopilotSettings settings, IGearSkills skills)
    {
        if (settings.QuestUseAt(Key, input.Level) != AutopilotQuestUse.Auto ||
            Next(input.Level, input.Timers, skills, input.Now) is null) return input;
        return input with
        {
            Quests = [.. input.Quests.Select(q => q.Key == Key ? q with { Ladder = new QuestLadder(5, 276, false) } : q)]
        };
    }
}
