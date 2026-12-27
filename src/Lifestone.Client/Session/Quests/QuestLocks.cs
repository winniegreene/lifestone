using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Quests;

/// <summary>A lockpick of the world database (the embedded <c>lockpicks.json</c>).</summary>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Name">Its name.</param>
/// <param name="Bonus">PropertyInt 88 LockpickMod, added to her Lockpick skill.</param>
/// <param name="Uses">PropertyInt 91 MaxStructure, the uses a new one holds.</param>
public sealed record Lockpick(uint Wcid, string Name, int Bonus, int Uses);

/// <summary>A lockpick she holds.</summary>
/// <param name="Guid">The object.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="UsesLeft">Its Structure (PropertyInt 92).</param>
public readonly record struct HeldPick(uint Guid, uint Wcid, int UsesLeft);

/// <summary>
/// The lockpicks and the arithmetic of a pick (docs/session.md section 80, "unlock"). The table is the embedded <c>lockpicks.json</c>, whose source is a read-only SELECT of the world database: the client cannot read a pick's bonus,
/// since ACE sends no LockpickMod in an appraisal (PropertyInt 88 carries no AssessmentProperty, <c>PropertyInt.cs</c>). ACE's chance is <c>SkillCheck.GetSkillChance(effective, ResistLockpick)</c>, the effective skill her current
/// Lockpick times the pick's PropertyFloat 40 plus its PropertyInt 88 (<c>UnlockerHelper.GetEffectiveLockpickSkill</c>, <c>WorldObjects/Lock.cs</c>); the float is 1 on every pick, so the bonus is added.
/// </summary>
public static class Lockpicks
{
    /// <summary>
    /// Lifestone's own bound on the tries one unlock makes: as many as bring the chance that one of them opens the lock to this, never more than the uses she holds (<see cref="Tries"/>). Every try, won or lost, takes a use
    /// (<c>UnlockerHelper.ConsumeUnlocker</c>).
    /// </summary>
    public const double Sure = 0.99;

    private static readonly Lazy<(IReadOnlyList<Lockpick> Picks, string Source)> Loaded = new(Load);

    /// <summary>Every lockpick, in the file's order.</summary>
    public static IReadOnlyList<Lockpick> All => Loaded.Value.Picks;

    /// <summary>Where the table comes from.</summary>
    public static string Source => Loaded.Value.Source;

    /// <summary>The lockpick of <paramref name="wcid"/>, or null for any other weenie.</summary>
    /// <param name="wcid">A weenie class.</param>
    public static Lockpick? Of(uint wcid) => All.FirstOrDefault(p => p.Wcid == wcid);

    /// <summary>Only a full pick of the requested grade covers one new pick on a quest shopping list.</summary>
    internal static int FullCount(Lockpick pick, IEnumerable<HeldPick> held) =>
        held.Count(h => h.Wcid == pick.Wcid && h.UsesLeft >= pick.Uses);

    /// <summary>The skill a pick tries with: her current Lockpick plus the pick's bonus, never under 0.</summary>
    /// <param name="current">Her current Lockpick.</param>
    /// <param name="bonus">The pick's bonus.</param>
    public static uint Effective(uint current, int bonus) => (uint)Math.Max(0, (long)current + bonus);

    /// <summary>ACE's chance that a pick opens a lock of <paramref name="difficulty"/> (ResistLockpick) at her current skill.</summary>
    /// <param name="current">Her current Lockpick.</param>
    /// <param name="bonus">The pick's bonus.</param>
    /// <param name="difficulty">The lock's ResistLockpick.</param>
    public static double Chance(uint current, int bonus, uint difficulty) => RecipeChance.Of(Effective(current, bonus), difficulty);

    /// <summary>
    /// The pick she uses: the highest bonus she holds, the fewest uses left among those (a worn pick is spent before a new one), then the lowest guid; null when she holds none with a use left.
    /// </summary>
    /// <param name="held">The picks she holds.</param>
    public static HeldPick? Choose(IEnumerable<HeldPick> held)
    {
        ArgumentNullException.ThrowIfNull(held);
        return held.Where(h => h.UsesLeft > 0 && Of(h.Wcid) is not null)
            .OrderByDescending(h => Of(h.Wcid)!.Bonus).ThenBy(h => h.UsesLeft).ThenBy(h => h.Guid)
            .Select(h => (HeldPick?)h).FirstOrDefault();
    }

    /// <summary>The tries one unlock makes at most: the fewest whose chance of one success reaches <see cref="Sure"/>, never more than <paramref name="usesHeld"/>; 0 when the chance is 0.</summary>
    /// <param name="chance">One try's chance.</param>
    /// <param name="usesHeld">The uses of every pick she holds.</param>
    public static int Tries(double chance, int usesHeld)
    {
        if (chance <= 0 || usesHeld <= 0)
        {
            return 0;
        }

        var wanted = chance >= Sure ? 1 : (int)Math.Ceiling(Math.Log(1 - Sure) / Math.Log(1 - chance));
        return Math.Min(Math.Max(1, wanted), usesHeld);
    }

    private static (IReadOnlyList<Lockpick>, string) Load()
    {
        const string name = "Lifestone.Client.Session.Quests.lockpicks.json";
        using var stream = typeof(Lockpicks).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"the lockpick table {name} is not embedded (Lifestone.Client.csproj)");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        var picks = root.GetProperty("picks").EnumerateArray()
            .Select(p => new Lockpick(p.GetProperty("wcid").GetUInt32(), p.GetProperty("name").GetString()!, p.GetProperty("bonus").GetInt32(), p.GetProperty("uses").GetInt32()))
            .ToList();
        return (picks.AsReadOnly(), root.GetProperty("source").GetString()!);
    }
}

/// <summary>What one try of a pick did, as the server said it.</summary>
public enum UnlockOutcome
{
    /// <summary>Nothing the reader knows was heard.</summary>
    None,

    /// <summary>The pick won: the lock is open.</summary>
    Opened,

    /// <summary>The pick lost; a use is gone and the lock holds.</summary>
    Failed,

    /// <summary>Lockpick is untrained: nothing was used.</summary>
    Untrained,

    /// <summary>The lock was unlocked already: nothing was used.</summary>
    AlreadyUnlocked,

    /// <summary>The door or chest stands open: nothing was used.</summary>
    Open,

    /// <summary>The object cannot be picked (no lock, a ResistLockpick of 9999 or more): nothing was used.</summary>
    CannotPick,
}

/// <summary>
/// The server's answer to one pick, read from the use's error code and the chat lines after it (ACE <c>UnlockerHelper.UseUnlocker</c> and <c>ConsumeUnlocker</c>, <c>WorldObjects/Lock.cs</c>). Pure.
/// </summary>
public static class UnlockRead
{
    /// <summary>ACE's line for a won pick (<c>ConsumeUnlocker</c>), its start.</summary>
    public const string Won = "You have successfully picked the lock!";

    /// <summary>ACE's line for a lost pick (<c>ConsumeUnlocker</c>), its start.</summary>
    public const string Lost = "You have failed to pick the lock.";

    /// <summary>WeenieError LockAlreadyUnlocked (<c>WeenieError.cs</c>).</summary>
    public const uint AlreadyUnlockedCode = 0x04AF;

    /// <summary>WeenieError YouCannotLockOrUnlockThat.</summary>
    public const uint CannotCode = 0x04B0;

    /// <summary>WeenieError YouCannotLockWhatIsOpen: ACE's answer to a pick on an open door or chest.</summary>
    public const uint OpenCode = 0x04B1;

    /// <summary>WeenieError YouArentTrainedInLockpicking.</summary>
    public const uint UntrainedCode = 0x04B4;

    /// <summary>The outcome of one pick.</summary>
    /// <param name="code">The use's error code (0 for none).</param>
    /// <param name="lines">The chat lines heard since the use was sent.</param>
    public static UnlockOutcome Of(uint code, IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        switch (code)
        {
            case UntrainedCode:
                return UnlockOutcome.Untrained;
            case AlreadyUnlockedCode:
                return UnlockOutcome.AlreadyUnlocked;
            case OpenCode:
                return UnlockOutcome.Open;
            case CannotCode:
                return UnlockOutcome.CannotPick;
        }

        foreach (var line in lines)
        {
            if (line.StartsWith(Won, StringComparison.Ordinal))
            {
                return UnlockOutcome.Opened;
            }

            if (line.StartsWith(Lost, StringComparison.Ordinal))
            {
                return UnlockOutcome.Failed;
            }
        }

        return UnlockOutcome.None;
    }

    /// <summary>True when the outcome leaves the way open: won, unlocked already, or open.</summary>
    /// <param name="outcome">The outcome.</param>
    public static bool Through(UnlockOutcome outcome) => outcome is UnlockOutcome.Opened or UnlockOutcome.AlreadyUnlocked or UnlockOutcome.Open;
}

/// <summary>What <see cref="QuestSkillPlan.Judge"/> finds before an ordered quest leaves home.</summary>
/// <param name="Refusal">The failure's name (<c>skill:credits-short</c>, <c>skill:experience-short</c>, <c>skill:rank-cap</c>), or null when the need can be met.</param>
/// <param name="Sentence">The player's sentence for a refusal, or for the training and raising to come.</param>
/// <param name="TrainCredits">The credits a train costs, 0 when she holds it trained.</param>
/// <param name="RanksFrom">The ranks she holds (0 once trained from untrained).</param>
/// <param name="RanksTo">The ranks the need asks, at least <see cref="RanksFrom"/>.</param>
/// <param name="XpCost">The experience the raise costs.</param>
/// <param name="Why">The numbers, for the log line.</param>
public sealed record QuestSkillVerdict(string? Refusal, string Sentence, int TrainCredits, int RanksFrom, int RanksTo, long XpCost, string Why);

/// <summary>
/// The skill an ordered quest needs (<see cref="QuestSkillNeed"/>), judged whole before anything is spent: trained from her credits at the SkillTable's trained cost (ACE <c>Player.TrainSkill</c>, <c>Player_Skills.cs</c>: ranks 0, no start level,
/// so the base is the formula's part), then raised to the required value with her unassigned experience at the XpTable's price (ACE <c>SpendSkillXp</c> takes the whole sum and sets the ranks it covers). Refused when the credits or the
/// experience fall short, so nothing changes. Pure.
/// </summary>
public static class QuestSkillPlan
{
    /// <summary>Price a quest against the live sheet. Missing attributes leave the price unknown.</summary>
    internal static QuestSkillVerdict? ForCharacter(QuestSkillNeed need, PlayerQualities q, SkillTableEntry entry, IReadOnlyList<uint> xpList, string quest)
    {
        q.TryGetSkill(need.Skill, out var held);
        var trained = held.AdvancementClass >= SkillRules.TrainedClass;
        var from = trained ? held.Ranks : 0;
        var lockpick = need.Skill == MageTemplate.Lockpick;
        var read = lockpick ? SkillRules.TryTrainedCurrentAtRank(q, entry, from, out var now)
            : trained ? SkillRules.TryBase(q, need.Skill, entry.Formula, entry.MinLevel, out now)
            : SkillRules.TryFormulaPart(q, entry.Formula, out now);
        if (!read)
        {
            return null;
        }

        // The same snapshot and formula were readable above. Vitae can make a rank worth less than one point.
        uint CurrentAt(int rank) => SkillRules.TryTrainedCurrentAtRank(q, entry, rank, out var projected) ? projected : 0;
        return Judge(need, trained, q.AvailableSkillCredits, entry.TrainedCost, now, from, held.Experience, xpList, q.AvailableExperience, quest, lockpick ? CurrentAt : null);
    }

    /// <summary>The verdict.</summary>
    /// <param name="need">The need.</param>
    /// <param name="trained">She holds the skill trained or specialised.</param>
    /// <param name="credits">Her available skill credits.</param>
    /// <param name="trainedCost">The SkillTable's trained cost.</param>
    /// <param name="valueNow">Her skill at the starting rank after any training.</param>
    /// <param name="ranks">The ranks she holds (0 when untrained).</param>
    /// <param name="spent">The experience spent on the skill (0 when untrained: ACE's train sets none).</param>
    /// <param name="xpList">The XpTable's cumulative list for its class.</param>
    /// <param name="unassigned">Her unassigned experience.</param>
    /// <param name="quest">The quest's name, for the sentence.</param>
    /// <param name="currentAtRank">Live skill projected at each rank for a current-skill check.</param>
    public static QuestSkillVerdict Judge(QuestSkillNeed need, bool trained, int credits, int trainedCost, uint valueNow, int ranks, long spent, IReadOnlyList<uint> xpList, long unassigned, string quest, Func<int, uint>? currentAtRank = null)
    {
        ArgumentNullException.ThrowIfNull(need);
        ArgumentNullException.ThrowIfNull(xpList);
        var c = CultureInfo.InvariantCulture;
        var name = need.Name;
        var from = trained ? ranks : 0;
        spent = trained ? spent : 0;
        var train = trained ? 0 : trainedCost;
        if (!trained && credits < trainedCost)
        {
            return new QuestSkillVerdict("skill:credits-short", Autopilot.AutopilotPlain.SkillCreditsShort(name, trainedCost, credits), train, from, from, 0,
                string.Create(c, $"{name} untrained: its trained cost {trainedCost} is over her {credits} credits"));
        }

        var basis = currentAtRank is null ? "base" : "current";
        var to = valueNow >= need.AtLeast ? from : from + (int)(need.AtLeast - valueNow);
        if (currentAtRank is not null && valueNow < need.AtLeast)
        {
            var low = from + 1;
            to = xpList.Count;
            while (low < to)
            {
                var mid = low + (to - low) / 2;
                if (currentAtRank(mid) >= need.AtLeast) { to = mid; }
                else { low = mid + 1; }
            }
        }

        if (to >= xpList.Count)
        {
            return new QuestSkillVerdict("skill:rank-cap", Autopilot.AutopilotPlain.SkillOutOfReach(name, need.AtLeast, quest), train, from, to, 0,
                string.Create(c, $"{name} {basis} {valueNow}: {need.AtLeast} is out of reach at the table's last rank {xpList.Count - 1}"));
        }

        var cost = to == from ? 0 : Math.Max(0, (long)xpList[to] - spent);
        if (cost > unassigned)
        {
            return new QuestSkillVerdict("skill:experience-short", Autopilot.AutopilotPlain.SkillExperienceShort(name, need.AtLeast, quest, cost, unassigned), train, from, to, cost,
                string.Create(c, $"{name} {basis} {valueNow}: ranks {from} -> {to} cost {cost:N0}, over her {unassigned:N0} unassigned"));
        }

        var sentence = trained
            ? Autopilot.AutopilotPlain.RaisesSkillFor(name, need.AtLeast, quest)
            : Autopilot.AutopilotPlain.TrainsSkillFor(name, quest, trainedCost);
        return new QuestSkillVerdict(null, sentence, train, from, to, cost,
            string.Create(c, $"{name} {(trained ? "trained" : $"untrained: train for {trainedCost} of {credits} credits")}; {basis} {valueNow}: ranks {from} -> {to} for {cost:N0} of {unassigned:N0} unassigned, to reach {need.AtLeast}"));
    }
}

/// <summary>One deadline a quest run keeps (<see cref="QuestDeadlines"/>).</summary>
/// <param name="Name">The failure's name when it passes.</param>
/// <param name="What">What it times, for the log.</param>
/// <param name="Until">The session time it passes at.</param>
/// <param name="LastStep">The step that must end before it.</param>
public sealed record QuestDeadline(string Name, string What, double Until, int LastStep);

/// <summary>
/// The deadlines of a quest run: the file's <c>timed_part</c> (from the start of its first step to the end of its last) and a lever's window (from the door opening to the end of the next step). Pure: the run reads the clock and asks.
/// </summary>
public sealed class QuestDeadlines
{
    private readonly List<QuestDeadline> _open = [];

    /// <summary>The deadlines open now.</summary>
    public IReadOnlyList<QuestDeadline> Open => _open;

    /// <summary>Opens a deadline.</summary>
    /// <param name="deadline">The deadline.</param>
    public void Add(QuestDeadline deadline) => _open.Add(deadline ?? throw new ArgumentNullException(nameof(deadline)));

    /// <summary>The first open deadline passed at <paramref name="now"/>, or null.</summary>
    /// <param name="now">Session seconds.</param>
    public QuestDeadline? Passed(double now) => _open.FirstOrDefault(d => now > d.Until);

    /// <summary>Step <paramref name="step"/> ended at <paramref name="now"/>: a deadline it closes that has passed is returned; those it closes in time are closed.</summary>
    /// <param name="step">The step's index.</param>
    /// <param name="now">Session seconds.</param>
    public QuestDeadline? End(int step, double now)
    {
        if (_open.FirstOrDefault(d => d.LastStep == step && now > d.Until) is { } late)
        {
            return late;
        }

        _open.RemoveAll(d => d.LastStep == step);
        return null;
    }
}
