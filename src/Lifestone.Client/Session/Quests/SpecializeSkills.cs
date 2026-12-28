using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quests;

/// <summary>What a specialize quest raises (<see cref="Quest.Specializes"/>).</summary>
/// <param name="Skill">ACE's skill id.</param>
/// <param name="Name">The skill's name.</param>
/// <param name="Gem">The Gem of Enlightenment the warden gives.</param>
/// <param name="Source">Where the warden and the gem come from.</param>
public sealed record QuestSpecialize(uint Skill, string Name, QuestThing Gem, string Source) : QuestSkillGem(Skill, Name, Gem, Source)
{
    /// <inheritdoc/>
    public override string Question => SpecializeSkills.Question(Name);

    /// <inheritdoc/>
    public override string Word => "specialize";
}

/// <summary>One skill's Warden of Enlightenment at Asheron's Castle.</summary>
/// <param name="Skill">ACE's skill id (the gem's SkillToBeAltered, PropertyInt 186).</param>
/// <param name="Warden">The warden.</param>
/// <param name="At">Where he stands.</param>
/// <param name="Gem">The gem his use gives.</param>
public sealed record SpecializeRow(uint Skill, QuestThing Warden, QuestPlace At, QuestThing Gem);

/// <summary>Why a gem will not specialize a skill now.</summary>
/// <param name="Stop">The quest's stop.</param>
/// <param name="Sentence">The sentence the HUD shows.</param>
/// <param name="Why">The reason for the log.</param>
public sealed record GemRefusal(string Stop, string Sentence, string Why);

/// <summary>
/// The quests that specialize one trained skill each, <c>specialize-&lt;skill&gt;</c>, made from one template over the embedded <c>specialize-skills.json</c> (docs/session.md section 80, "Specializing a skill"): go to the skill's
/// warden at Asheron's Castle, talk to him (his use gives the gem without a word and without a condition), use the gem, answer its question yes. The credits are taken at the gem's use, and the experience spent on the skill stays in
/// it (ACE <c>Player.SpecializeSkill</c>, Player_Skills.cs:213-242 @95ef426d). The credit plan alone asks for one (<see cref="CreditStepKind.Specialize"/>), so they are in no character's list of quests (<see cref="QuestCatalog.All"/>).
/// </summary>
public static class SpecializeSkills
{
    /// <summary>The key prefix of the specialize quests.</summary>
    public const string KeyPrefix = "specialize-";

    /// <summary>The credits of specialized skills the server allows in all (<c>SkillAlterationDevice.VerifyRequirements</c> @95ef426d).</summary>
    public const int MostCredits = 70;

    private static readonly HashSet<string> Refusals = new(StringComparer.Ordinal) { "specialize:already", "specialize:untrained", "specialize:credits", "specialize:too-many", "specialize:failed", "specialize:no-route" };

    private static readonly Lazy<(IReadOnlyList<SpecializeRow> Rows, string Source, string Place)> Loaded = new(Load);

    private static readonly Lazy<IReadOnlyList<Quest>> QuestsLazy = new(() => [.. Rows.Select(Of)]);

    /// <summary>Every warden and gem, by skill id.</summary>
    public static IReadOnlyList<SpecializeRow> Rows => Loaded.Value.Rows;

    /// <summary>Where the table comes from.</summary>
    public static string Source => Loaded.Value.Source;

    /// <summary>The name of the place the wardens stand at.</summary>
    public static string Place => Loaded.Value.Place;

    /// <summary>The specialize quests, one for each skill with a warden, in skill order.</summary>
    public static IReadOnlyList<Quest> Quests => QuestsLazy.Value;

    /// <summary>The specialize quest of <paramref name="key"/>, or null.</summary>
    /// <param name="key">The quest's key.</param>
    public static Quest? Find(string key) => key is not null && key.StartsWith(KeyPrefix, StringComparison.Ordinal) ? Quests.FirstOrDefault(q => q.Key == key) : null;

    /// <summary>The specialize quest's key for <paramref name="skill"/>: <c>specialize-shield</c>.</summary>
    /// <param name="skill">ACE's skill id.</param>
    public static string KeyOf(uint skill) => KeyPrefix + DowngradeSkills.SkillName(skill).ToLowerInvariant().Replace(' ', '-');

    /// <summary>True when another trip would be answered the same as <paramref name="stop"/>: her sheet lacks what the gem asks, or no way to its warden is known.</summary>
    /// <param name="stop">The quest's stop, alone or at the end of the run's own name for it.</param>
    public static bool IsRefusal(string? stop) => stop is not null && Refusals.Any(r => stop == r || stop.EndsWith(":" + r, StringComparison.Ordinal));

    /// <summary>The part of the gem's question the confirm step answers (<c>SkillAlterationDevice.ActOnUse</c>: "This action will specialize your X skill and cost N credits.").</summary>
    /// <param name="name">The skill's name.</param>
    public static string Question(string name) => $"specialize your {name} skill and cost ";

    /// <summary>The credits <paramref name="q"/>'s specialized skills hold, as the server counts them: without the ones an augmentation specializes (<c>SkillAlterationDevice.GetTotalSpecializedCredits</c> @95ef426d).</summary>
    /// <param name="q">The character.</param>
    /// <param name="costOf">What specializing a skill costs in all.</param>
    public static int CreditsHeld(PlayerQualities q, Func<uint, int> costOf)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(costOf);
        return q.Skills.Where(s => s.Value.AdvancementClass >= SkillRules.SpecializedClass && !DowngradeSkills.AugmentationOf.ContainsKey(s.Key)).Sum(s => costOf(s.Key));
    }

    /// <summary>Why the server would refuse the gem now, in its own order (<c>SkillAlterationDevice.VerifyRequirements</c> @95ef426d); null when it would take it.</summary>
    /// <param name="q">The character.</param>
    /// <param name="skill">ACE's skill id.</param>
    /// <param name="cost">What the gem costs.</param>
    /// <param name="costOf">What specializing a skill costs in all.</param>
    public static GemRefusal? Refusal(PlayerQualities q, uint skill, int cost, Func<uint, int> costOf)
    {
        ArgumentNullException.ThrowIfNull(q);
        var name = DowngradeSkills.SkillName(skill);
        q.TryGetSkill(skill, out var held);
        if (held.AdvancementClass >= SkillRules.SpecializedClass)
        {
            return new("specialize:already", AutopilotPlain.SpecializedAlready(name), "the gem asks for a trained skill");
        }

        if (held.AdvancementClass < SkillRules.TrainedClass)
        {
            return new("specialize:untrained", AutopilotPlain.SkillNotTrained(name), "the gem asks for a trained skill");
        }

        if (q.AvailableSkillCredits < cost)
        {
            return new("specialize:credits", AutopilotPlain.SpecializingCostsMore(name, cost, q.AvailableSkillCredits), "the gem takes them at its use");
        }

        var sum = CreditsHeld(q, costOf) + costOf(skill);
        return sum <= MostCredits ? null : new("specialize:too-many", AutopilotPlain.TooManySpecialized(name), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"her specialized skills would hold {sum} credits, and the server allows {MostCredits}"));
    }

    /// <summary>The specialize quest of one row.</summary>
    /// <param name="row">The row.</param>
    public static Quest Of(SpecializeRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var name = DowngradeSkills.SkillName(row.Skill);
        var raises = new QuestSpecialize(row.Skill, name, row.Gem, Source);
        var none = new QuestExpect(null, null, null);
        QuestStep Step(int index, QuestStepKind kind, string what, QuestPlace? place, QuestThing? target, QuestExpect expect, bool? answer = null) =>
            new() { Index = index, Kind = kind, What = what, Place = place, Target = target, Item = null, Expect = expect, Source = Source, Todo = null, Answer = answer };
        return new Quest
        {
            Key = KeyOf(row.Skill), Name = "Specialize " + name, Giver = row.Warden, Start = row.At, Done = new QuestDone(null, null, null), TimerSeconds = null, Sources = [Source], Specializes = raises,
            Steps =
            [
                Step(0, QuestStepKind.Go, $"to the {row.Warden.Name}", row.At, row.Warden, none),
                Step(1, QuestStepKind.Talk, $"the {row.Warden.Name} gives the gem", null, row.Warden, new QuestExpect(null, null, row.Gem)),
                Step(2, QuestStepKind.Use, $"the {row.Gem.Name}", null, row.Gem, none),
                Step(3, QuestStepKind.Confirm, $"yes to specializing {name}", null, null, new QuestExpect(raises.Question, null, null), answer: true),
            ],
        };
    }

    private static (IReadOnlyList<SpecializeRow>, string, string) Load()
    {
        const string resource = "Lifestone.Client.Session.Quests.specialize-skills.json";
        using var stream = typeof(SpecializeSkills).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"the specialize table {resource} is not embedded (Lifestone.Client.csproj)");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        return (DowngradeSkills.WardenRows(root, static (skill, warden, at, gem) => new SpecializeRow(skill, warden, at, gem)), root.GetProperty("source").GetString()!, root.GetProperty("place").GetString()!);
    }
}
