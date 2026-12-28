using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// M6 14 the Atlan wand (the owner, 2026-11-16): what the jobs she is about to take need, read at each cycle's start of the level up job (<see cref="LadderJobNeeds"/>). The jobs are the ladder errands of her band (D118: a quest file's
/// <c>ladder</c> band holds her level, it was never recorded done, and the run's quest selection runs it; one set aside after a failure is still a job). Two needs, both from the quest files' facts:
/// <list type="bullet">
/// <item>the skill a roll needs (a recipe step's <see cref="QuestStep.RecipeSkill"/>: the Atlan wand's Alchemy): the credit order's need (D136, <see cref="SkillCreditPlan.OrderOf"/>), so the level-up spend trains it from her banked credits;</item>
/// <item>the bolt line a hunt needs (<see cref="JobBolt.Needs"/>: the line the hunted creatures take best, when it is not fire): the learn plan's order lines (<see cref="LogisticsCounters.OrderLines"/>, the trip's
/// <c>LearnTravelLines</c>), so a trip buys and reads it by the plan's chance rule; and the errand waits for one trip's learn when the book lacks the line's planned level (<see cref="ErrandWaitsForLearn"/>).</item>
/// </list>
/// Each change of either is one log line.
/// </summary>
public sealed partial class AutopilotScenario
{
    private IReadOnlyList<uint> _jobSkills = [];
    private IReadOnlyList<JobBoltNeed> _jobBolts = [];
    private string _jobNeedsText = string.Empty;
    private readonly HashSet<string> _jobLearnWaited = new(StringComparer.Ordinal);

    /// <summary>The quests whose ladder band holds <paramref name="level"/>, run by the selection. One set aside after a failure is still a job: it is weighed again, and its needs are bought meanwhile.</summary>
    private IReadOnlyList<Quest> LadderJobs(int level) =>
        [.. QuestCatalog.For(_options.Role).Where(q => q.Ladder is { } band && band.Fits(level) && Picks(level).Allows(q.Key)
            && QuestMaterials.StillToRun(q, _context.QuestTimersInUse))];

    /// <summary>
    /// M6 14 (the Atlan wand's ingot): true when a quest station's <c>fail=</c> is a lost roll (<c>combine:failed-roll</c> or <c>apply:failed-roll</c>, <see cref="RecipeOutcomes.FailedRoll"/>): the roll's sources are gone and ACE's fail result is in
    /// the pack, so the errand is not a failure of the run: it stays callable and the next way home starts it again from what she holds (the hunt for fresh motes).
    /// </summary>
    /// <param name="fail">The station's <c>fail=</c> token, or null.</param>
    internal static bool RecipeRollLost(string? fail) => fail is not null && fail.EndsWith(":" + RecipeOutcomes.FailedRoll, StringComparison.Ordinal);

    /// <summary>
    /// Each errand's failed walks, by its key, with the last one's stop (docs/session.md section 213.4). The move-on's hand-over and a re-seat carry them (<see cref="ErrandWalkCarry"/>); they count from nothing when the errand's
    /// set-aside is handed back (<see cref="AsideWatch"/>) or the errand is done (<see cref="QuestEnded"/>).
    /// </summary>
    private readonly Dictionary<string, ErrandWalkCarry> _errandWalkFails = new(StringComparer.Ordinal);
    private IReadOnlyList<ErrandWalkCarry>? _seatWalks; // a re-seat's walk counts, taken at the first tick with its set-asides (AsideSeated)

    /// <summary>M6 14: true when a quest station's <c>fail=</c> names a walk step (a go: <c>go:...</c>, the travel, the hop, the retreat), except a portal whose quest she lacks (<see cref="QuestGated"/>).</summary>
    /// <param name="fail">The station's <c>fail=</c> token, or null.</param>
    internal static bool ErrandWalkFailed(string? fail) => fail is not null && fail.StartsWith("go:", StringComparison.Ordinal) && !QuestGated(fail);

    /// <summary>
    /// True when a quest station's <c>fail=</c> names a portal that asks a quest she does not hold: <c>go:quest-gate:&lt;edge&gt;</c> from the trip's check before any walk, <c>go:hop:quest-gate:&lt;edge&gt;</c> from the server's refusal
    /// (WeenieError 0x0474). No walk try changes it, so the errand is set aside at once.
    /// </summary>
    /// <param name="fail">The station's <c>fail=</c> token, or null.</param>
    internal static bool QuestGated(string? fail) => fail is not null && fail.Contains(":" + TownNetworkTrip.QuestGatePrefix, StringComparison.Ordinal);

    /// <summary>
    /// For an errand that ended on a portal whose quest she lacks (<see cref="QuestGated"/>): one line, and the story's sentence naming the portal (<see cref="AutopilotPlain.PortalNeedsQuest"/>); null for any other failure.
    /// </summary>
    /// <param name="key">The errand's key.</param>
    /// <param name="stop">The errand's stop name.</param>
    /// <param name="fail">The station's <c>fail=</c> token, or null.</param>
    private Func<string, int, string>? QuestGatePlain(string key, string stop, string? fail)
    {
        if (fail is null || !QuestGated(fail))
        {
            return null;
        }

        var edgeKey = fail[(fail.IndexOf(TownNetworkTrip.QuestGatePrefix, StringComparison.Ordinal) + TownNetworkTrip.QuestGatePrefix.Length)..];
        var edge = _context.Routes.Edges.FirstOrDefault(e => e.Key == edgeKey);
        _log.Warn(LogCategory, $"autopilot quest: key={key}: {stop}: the portal {edge?.Name ?? edgeKey} asks the quest {edge?.QuestRestriction ?? "the travel file does not name"}, which she does not hold: no walk try changes that, so the errand is set aside until she holds it");
        if (edge?.QuestRestriction is { } flag)
        {
            _gateFlags[key] = flag;
        }

        return edge is null ? null : (what, _) => AutopilotPlain.PortalNeedsQuest(what, edge.Name);
    }

    /// <summary>Counts a failed walk of <paramref name="key"/>'s errand, ended by <paramref name="stop"/>; true while the count is within her settings file's tries before she moves on (<see cref="TriesBeforeMovingOn"/>): until then a failed walk leaves the errand callable at the next way home.</summary>
    private bool ErrandWalkTry(string key, string stop)
    {
        var fails = (_errandWalkFails.TryGetValue(key, out var was) ? was.Fails : 0) + 1;
        _errandWalkFails[key] = new ErrandWalkCarry(key, fails, stop);
        return fails <= TriesBeforeMovingOn;
    }

    /// <summary>The walk counts a hand-over or a re-seat carries, or null when none failed.</summary>
    private IReadOnlyList<ErrandWalkCarry>? ErrandWalksNow => _errandWalkFails.Count == 0 ? null : [.. _errandWalkFails.Values.OrderBy(c => c.Key, StringComparer.Ordinal)];

    /// <summary>The walk counts a restart or a re-seat brought (<paramref name="carried"/>), one line each: the count goes on from them.</summary>
    /// <param name="carried">The carried counts, or null.</param>
    /// <param name="by">How they came (the hand-over, the re-seat), for the line.</param>
    private void ErrandWalksCarried(IReadOnlyList<ErrandWalkCarry>? carried, string by)
    {
        foreach (var c in carried ?? [])
        {
            _errandWalkFails[c.Key] = c;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot quest: key={c.Key}: {c.Fails} of {TriesBeforeMovingOn} walk tries failed earlier in this process run, {by}, the last by {c.Stop}: the count goes on"));
        }
    }

    private int _errandHuntHeld;
    private readonly List<uint> _huntScratch = [];

    /// <summary>
    /// M6 14: how many of the items <paramref name="key"/>'s hunt-until steps hunt she holds now (0 with no session or no such step); for a quest that fetches what is missing (<see cref="Quest.FetchesWhatIsMissing"/>), how many of the
    /// things its steps pick up.
    /// </summary>
    private int HuntHeld(string key) =>
        _session is { } session && QuestOf(key) is { } quest // M7 S5 (B16): the order quest book first (a compiled errand hunts nothing, so it reads 0)
            ? quest.Steps.Where(s => s.Kind == QuestStepKind.HuntUntil && s.Item?.Wcid is not null).Sum(s => QuestCombineChain.HuntHeld(quest, s, w => GearInventory.CountOf(session.State, _huntScratch, w))) // M6 14 combine3: the equivalents along the no-roll chain
                + (quest.FetchesWhatIsMissing ? quest.Steps.Count(s => s.Kind == QuestStepKind.PickUp && s.Item?.Wcid is { } thing && GearInventory.CountOf(session.State, _huntScratch, thing) > 0) : 0)
            : 0;

    private readonly HashSet<string> _roundWaitTold = new(StringComparer.Ordinal);

    /// <summary>
    /// Why <paramref name="quest"/> is not called now although it is due: a walk it still has to make asks for more of the buff bot's round from here than stands on her (<see cref="QuestRound"/>). On a run that visits him that is the
    /// next walk, as a later visit renews the round for the later ones; on a run that does not, any of them. Null when it lasts, or no round is asked for. Read again at every pick, so her next visit to him frees it.
    /// </summary>
    /// <param name="quest">The errand's quest.</param>
    /// <param name="tell">True to say it in the story, once for each quest.</param>
    private string? RoundWait(Quest quest, bool tell = false)
    {
        if (_session is not { } session)
        {
            return null;
        }

        int Asked(QuestStep walk) => walk.Place is { } place ? QuestRound.SecondsFor([quest], _context.Routes, session.State.Self.Position?.CellId ?? 0, place.Cell, walk.RoundSeconds) : walk.RoundSeconds ?? 0;
        var visits = BuffBotApplies();
        var walks = quest.WalksLeft(w => GearInventory.CountOf(session.State, _huntScratch, w));
        if ((visits ? walks.FirstOrDefault() : walks.MaxBy(Asked)) is not { } walk || Asked(walk) is not (> 0 and var seconds))
        {
            return null;
        }

        var left = BuffBotRule.SecondsLeft(BotProfile, session.State.Self.Qualities, session.Clock.Now);
        if (tell && left < seconds && _roundWaitTold.Add(quest.Key))
        {
            _story.Add(_clock, AutopilotPlain.WaitsForWalkBuffs(QuestPlain(quest.Key), visits));
        }

        return left >= seconds ? null : string.Create(CultureInfo.InvariantCulture,
            $"the walk {walk.What} asks for {seconds} s of the buff bot's round, and {left:0} s are left: {(visits ? "her next visit to him renews it" : "this run does not visit him")}");
    }

    /// <summary>M6 audit (fix 10): true when a quest station's <c>fail=</c> is a roll held under <see cref="RecipeChance.RollFloor"/> (<c>&lt;kind&gt;:roll-held</c>): nothing was used, the errand stays callable.</summary>
    /// <param name="fail">The station's <c>fail=</c> token, or null.</param>
    internal static bool RecipeRollHeld(string? fail) => fail is not null && fail.EndsWith(":roll-held", StringComparison.Ordinal);

    /// <summary>M6 audit (fix 10): the first roll step of the ladder errands of her band (its skill and difficulty, the quest's key), or null.</summary>
    private (uint Skill, uint Difficulty, string Quest)? JobRoll()
    {
        if (_session is not { } session || !_options.LadderQuests)
        {
            return null;
        }

        foreach (var quest in LadderJobs(session.State.Self.Qualities.Level))
        {
            if (quest.Steps.FirstOrDefault(s => s.RecipeSkill is not null && s.RecipeDifficulty is not null) is { } step)
            {
                return (step.RecipeSkill!.Value, step.RecipeDifficulty!.Value, quest.Key);
            }
        }

        return null;
    }

    /// <summary>M6 audit (fix 10): her current value of <paramref name="skill"/> (the SkillTable's formula, her buffs in), or null when untrained or unread.</summary>
    private uint? CurrentSkill(IGameSessionView session, uint skill)
    {
        var q = session.State.Self.Qualities;
        return session.SkillTable is { } table && table.TryGetSkill(skill, out var entry) && q.TryGetSkill(skill, out var held) && held.AdvancementClass >= SkillRules.TrainedClass && SkillRules.TryCurrent(q, skill, entry!.Formula, entry.MinLevel, out var value)
            ? value
            : null;
    }

    /// <summary>
    /// Her skill as it will stand at a roll she has not walked to yet: the current value plus what the Mastery Self she knows adds when the quest station casts it before the roll (<see cref="RollMastery.Gain"/>); null
    /// while the skill is untrained or unread.
    /// </summary>
    private uint? SkillAtRoll(IGameSessionView session, uint skill) =>
        CurrentSkill(session, skill) is { } current ? current + (uint)RollMastery.GainAtRoll(session.State, skill) : null;

    /// <summary>M6 audit (fix 10): the level-up spend's read of the roll a ladder errand of her band makes (<see cref="RecipeSpend"/>), on her skill as it will stand at the roll (<see cref="SkillAtRoll"/>), or null.</summary>
    private RecipeSpendFacts? LadderRecipeFacts() =>
        JobRoll() is { } roll && _session is { } session && SkillAtRoll(session, roll.Skill) is { } current
            ? new RecipeSpendFacts(roll.Skill, current, roll.Difficulty, roll.Quest) { Again = LostRoll(session, roll.Quest) }
            : null;

    /// <summary>
    /// The experience a lost roll of <paramref name="quest"/> costs: the hours his own weapon takes for its materials again (<see cref="Fighter.SwingHunt"/>), at the experience an hour he measures. What the hunt itself earns is not
    /// taken off. Null for a character that raises no roll to its worth, and, said once, while one of the two is not known.
    /// </summary>
    private double? LostRoll(IGameSessionView session, string quest)
    {
        if (!session.State.Policy.RaisesRollsToWorth)
        {
            return null;
        }

        var (rate, why) = MeasuredXpPerHour();
        if (QuestCatalog.Get(quest).Steps.FirstOrDefault(s => s is { Kind: QuestStepKind.HuntUntil, Carriers.Count: > 0 }) is { Ground: { } key } hunt && GroundCatalog.TryGet(key) is { } ground && rate is { } perHour
            && Fighter.SwingHunt.Of(session, ground, hunt, hunt.Count ?? 1, out why) is { } price)
        {
            return price.Hours * perHour;
        }

        if (_rollWaitNoted.Add("again: " + quest))
        {
            _log.Info(LogCategory, $"xp: {quest}'s roll: what a lost one costs is not known yet ({why}): the ranks go to the errand's floor");
        }

        return null;
    }

    /// <summary>
    /// The level-up spend's read of the wield rules of the ladder errands the run takes (<see cref="WieldSpend.Goal"/>: ladder errands on, the quest allowed), or null. The path starts below the errand's band, so the errand's band
    /// is not asked.
    /// </summary>
    private WieldSpendFacts? LadderWieldFacts(Lifestone.Data.CharacterCreation.XpTableData table) =>
        _options.LadderQuests ? WieldSpend.Goal(table, _options.RoleLadder, q => Picks().Keeps(q.Key), _options.Role, _session?.SkillTable, HerQuests, WieldUnread) : null;

    private void WieldUnread(string why)
    {
        if (_wieldWaitNoted.Add(why))
        {
            _log.Warn(LogCategory, "xp: wield: " + why);
        }
    }

    private readonly HashSet<string> _rollWaitNoted = new(StringComparer.Ordinal);

    /// <summary>
    /// M6 audit (fix 10, the owner's decision of 2026-11-19: only start the errand once she could reasonably get the skill to at least an 80% chance): a ladder errand with a roll waits while her current skill's chance is under
    /// <see cref="RecipeChance.RollFloor"/> (the level-up spend buys toward it, <see cref="RecipeSpend"/>, in the caster rule's reach); said once a level.
    /// </summary>
    private bool ErrandWaitsForRoll(string key)
    {
        if (ErrandRoll(key) is not var (skill, wait) || _session is not { } session)
        {
            return false;
        }

        var level = session.State.Self.Qualities.Level;
        if (_rollWaitNoted.Add(key + ":" + level.ToString(CultureInfo.InvariantCulture)))
        {
            _log.Info(LogCategory, $"autopilot quest: key={key}: the errand waits for its roll (m6-audit-roll-floor): {wait}; the level-up spend buys toward it");
            _story.Add(_clock, AutopilotPlain.WaitsForRoll(QuestPlain(key), MageTemplate.SkillName(skill)));
        }

        return true;
    }

    /// <summary>The roll the ladder errand <paramref name="key"/> waits for (<see cref="ErrandWaitsForRoll"/>): its skill, and the wait in words with its numbers; null when it has no roll or her chance is at the floor. It logs nothing: the finish rule reads it too.</summary>
    private (uint Skill, string Wait)? ErrandRoll(string key)
    {
        if (_session is not { } session || HerQuests.FirstOrDefault(q => q.Key == key) is not { } quest || quest.Steps.FirstOrDefault(s => s.RecipeSkill is not null && s.RecipeDifficulty is not null) is not { } step)
        {
            return null;
        }

        var skill = step.RecipeSkill!.Value;
        var difficulty = step.RecipeDifficulty!.Value;
        var current = SkillAtRoll(session, skill);
        var chance = current is { } v ? RecipeChance.Of(v, difficulty) : 0;
        return chance >= RecipeChance.RollFloor
            ? null
            : (skill, string.Create(CultureInfo.InvariantCulture, $"{MageTemplate.SkillName(skill)} {(current is { } c ? c.ToString(CultureInfo.InvariantCulture) + MasteryWords(session, skill) : "untrained")} against {difficulty} is a chance of {chance:0.000}, under {RecipeChance.RollFloor:0.00} (skill {RecipeChance.SkillFor(difficulty, RecipeChance.RollFloor)})"));
    }

    private readonly HashSet<string> _weaponWaitTold = new(StringComparer.Ordinal);

    /// <summary>
    /// Why the ladder errand <paramref name="key"/> waits for a better weapon, or null: nothing he holds hurts what carries its hunt's item (<see cref="ErrandWeapon"/>), or the creatures of the cave of the stone it gets next
    /// are more than he can beat, by the villa's own rule (<see cref="CaveShutBy"/>). A find ends such a wait, and for a cave another level or round of buffs too, so every pick of an errand goes on to the next due one (<see cref="LadderErrandCalled"/>).
    /// Null for a role that swings no weapon.
    /// </summary>
    /// <param name="key">The errand's quest key.</param>
    /// <param name="tell">True to say it in the story, once for each creature.</param>
    private string? WeaponWait(string key, bool tell)
    {
        if (_session is not { } session || session.State.Policy.Role.Attack != RoleAttack.Swing)
        {
            return null;
        }

        string creature, wait, says;
        if (ErrandWeapon(key) is { } hunt)
        {
            (creature, wait) = (hunt.Creature, hunt.Wait);
            says = hunt.TooMuch ? AutopilotPlain.WaitsForCave(QuestPlain(key), creature) : AutopilotPlain.WaitsForWeapon(QuestPlain(key), creature);
        }
        else if (CaveAhead(session, key) is { } cave && CaveShutBy(session, cave) is { } by)
        {
            var many = by.Sum(b => b.Count);
            creature = many == 1 ? Bestiary.Find(by[0].Wcid)?.Identity.Name ?? "creature" : "pack";
            (wait, says) = many == 1
                ? ($"the {creature} of the cave of the {cave.StoneName} is one he cannot beat alone with the weapon in his hand", AutopilotPlain.WaitsForCave(QuestPlain(key), creature))
                : (string.Create(CultureInfo.InvariantCulture, $"the {many} creatures of the cave of the {cave.StoneName} that can come together are more than he can beat as he stands"), AutopilotPlain.WaitsForCavePack(QuestPlain(key), many));
        }
        else
        {
            return null;
        }

        if (tell && _weaponWaitTold.Add(key + ":" + creature))
        {
            _story.Add(_clock, says);
        }

        return wait;
    }

    /// <summary>The stone cave the errand <paramref name="key"/> goes to next, or null: the stone's own errand, or one that has nothing to get before the stone, by what he holds.</summary>
    private StoneCave? CaveAhead(IGameSessionView session, string key)
    {
        var next = HerQuests.FirstOrDefault(q => q.Key == key) is { } quest
            ? quest.Steps.Skip(QuestResume.From(quest, w => GearInventory.CountOf(session.State, _huntScratch, w)).Step).Select(QuestResume.ProductOf).FirstOrDefault(p => p is not null)?.Wcid
            : null;
        return WritFacts.Caves.FirstOrDefault(c => c.QuestKey == key || c.StoneWcid == next);
    }

    /// <summary>
    /// A role that casts nothing in the field fights on the bot's round, which the town stop renews before the way out. While the latest stop at the bot failed and a line of the round is due, an errand with a fight still to come waits,
    /// whatever else stands on him. The hunt of its hold (<see cref="QuestHunt.HoldBeforeStep"/>) is such a fight.
    /// </summary>
    private bool ErrandWaitsForRound(string key)
    {
        if (_session is not { } session || session.State.Policy.Role.CastsInTheField || !BuffBotApplies() || !_botUnavailable || HerQuests.FirstOrDefault(q => q.Key == key) is not { } quest
            || (quest.Hunt?.HoldBeforeStep is null && !quest.Steps.Any(s => s.Kind == QuestStepKind.Kill || (s.Kind == QuestStepKind.HuntUntil && StillHunts(session, quest, s)))))
        {
            return false;
        }

        BuffBotRule.Read(BotProfile, session.State.Self.Qualities, session.Clock.Now, _botReads);
        if (!BuffBotRule.Due(_botReads))
        {
            return false;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot quest: key={key}: the errand waits for the bot's round: {BuffBotRule.CountWith(_botReads, 1)} of {_botReads.Count} lines of '{BotProfile.Key}' are up, the least {BuffBotRule.MinRemaining(_botReads):0} s left (under {BuffBotRule.RenewUnderSeconds:0}): it is asked again at the next way home"));
        _story.Add(_clock, AutopilotPlain.WaitsForRound(QuestPlain(key)));
        return true;
    }

    private bool StillHunts(IGameSessionView session, Quest quest, QuestStep hunt) =>
        hunt.Item?.Wcid is not null && QuestCombineChain.HuntHeld(quest, hunt, w => GearInventory.CountOf(session.State, _huntScratch, w)) < hunt.Count;

    /// <summary>
    /// The creature whose item the ladder errand <paramref name="key"/> still hunts and that stops him, with the wait in words, or null: one no weapon he holds hurts (<see cref="Fighter.SwingHunt.Unhurt"/>), or, on a run whose buffs are
    /// his own lines, the one the hunt is priced on when he cannot beat it alone with the weapon his hands take there (the walls' measure). A run that visits the buff bot fights it on the round, and
    /// <see cref="ErrandWaitsForRound"/> holds that. It logs nothing: the finish rule reads it too.
    /// </summary>
    private (string Creature, string Wait, bool TooMuch)? ErrandWeapon(string key)
    {
        if (_session is not { } session || HerQuests.FirstOrDefault(q => q.Key == key) is not { } quest)
        {
            return null;
        }

        foreach (var hunt in quest.Steps.Where(s => s.Kind == QuestStepKind.HuntUntil && StillHunts(session, quest, s)))
        {
            if (Fighter.SwingHunt.Unhurt(session, hunt) is { } creature)
            {
                return (creature, $"no weapon he holds hurts the {creature} that carries the {hunt.Item!.Name} it hunts", false);
            }

            if (!BuffBotApplies() && hunt.Ground is { } groundKey && GroundCatalog.TryGet(groundKey) is { } ground && Fighter.SwingHunt.Priced(session, ground, hunt) is { } priced
                && _context.Facts.Walls.WhyNotAlone(session, priced.Carrier.Wcid, priced.Weapon) is { } why)
            {
                return (priced.Carrier.Name, $"the {priced.Carrier.Name} that carries the {hunt.Item!.Name} it hunts is too much for him alone with the {priced.Weapon.Name}, and no buff bot renews his round: {why}", true);
            }
        }

        return null;
    }

    private readonly HashSet<string> _wieldWaitNoted = new(StringComparer.Ordinal);

    /// <summary>
    /// A ladder errand whose file names a wield rule waits while her level or her base skill is under it (docs/autopilot-rules.md, "The Atlan wand waits for its wield"): the item it makes is not made before she can hold it. The
    /// level-up spend buys toward the rule (<see cref="WieldSpend"/>); said once a level.
    /// </summary>
    private bool ErrandWaitsForWield(string key)
    {
        if (ErrandWield(key) is not { } wait || _session is not { } session)
        {
            return false;
        }

        var level = session.State.Self.Qualities.Level;
        if (_wieldWaitNoted.Add(key + ":" + level.ToString(CultureInfo.InvariantCulture)))
        {
            _log.Info(LogCategory, $"autopilot quest: key={key}: the errand waits for its wield rule (m6-wand-waits-wield): {wait}; the level-up spend buys toward it");
            _story.Add(_clock, AutopilotPlain.WaitsForWield(QuestPlain(key)));
        }

        return true;
    }

    /// <summary>The wield rule the ladder errand <paramref name="key"/> waits for (<see cref="ErrandWaitsForWield"/>), in words with its numbers; null when its file names none or her level and base skill meet it. It logs nothing: the finish rule reads it too.</summary>
    private string? ErrandWield(string key)
    {
        if (_session is not { } session || HerQuests.FirstOrDefault(q => q.Key == key)?.Ladder?.Wield is not { } wield)
        {
            return null;
        }

        if (wield.Level is { } asked && session.State.Self.Qualities.Level is var level && level < asked)
        {
            return string.Create(CultureInfo.InvariantCulture, $"level {level} is under the {asked} the item it makes ({wield.Wcid}) asks to be wielded");
        }

        if (wield.Skill == 0)
        {
            return null; // it asks a level alone
        }

        var held = BaseSkill(session, wield.Skill);
        return held >= wield.Base
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"base {MageTemplate.SkillName(wield.Skill)} {(held is { } b ? b.ToString(CultureInfo.InvariantCulture) : "unread")} is under the {wield.Base} the item it makes ({wield.Wcid}) asks to be wielded");
    }

    /// <summary>
    /// Her base value of <paramref name="skill"/> (her own attributes and ranks, no buffs: what ACE's RawSkill wield rule reads), or null when unread. The formula is the session's SkillTable's; with no table stated, the
    /// four magic schools' own (<see cref="Scenarios.GearCasts.TryBaseSkill"/>).
    /// </summary>
    private static uint? BaseSkill(IGameSessionView session, uint skill)
    {
        var q = session.State.Self.Qualities;
        if (session.SkillTable is { } table && table.TryGetSkill(skill, out var entry))
        {
            return SkillRules.TryBase(q, skill, entry!.Formula, entry.MinLevel, out var value) ? value : null;
        }

        return skill is MageTemplate.WarMagic or MageTemplate.LifeMagic or MageTemplate.CreatureEnchantment or MageTemplate.ItemEnchantment && Scenarios.GearCasts.TryBaseSkill(q, skill, out var magic) ? magic : null;
    }

    /// <summary>The Mastery Self counted in <see cref="SkillAtRoll"/>, for a log line; empty when none is.</summary>
    private static string MasteryWords(IGameSessionView session, uint skill) =>
        RollMastery.GainAtRoll(session.State, skill) is > 0 and var gain && RollMastery.AtRoll(session.State, skill) is [var best, ..]
            ? string.Create(CultureInfo.InvariantCulture, $" (with +{gain} from {best.Name}, cast before the roll)")
            : string.Empty;

    /// <summary>
    /// The gear keep's planned jobs (<see cref="GearKeepMemory.Jobs"/>): the skill of each roll the ladder errands of her band make (the Atlan wand's Alchemy, its recipe step's <see cref="QuestStep.RecipeSkill"/>), with the
    /// errand's key; none while the level up job or its ladder errands are off.
    /// </summary>
    private IReadOnlyList<GearKeepJob> GearKeepJobs() =>
        _session is { } session && _options.Job == AutopilotJob.LevelUp && _options.LadderQuests
            ? [.. LadderJobs(session.State.Self.Qualities.Level).SelectMany(q => q.Steps.Where(s => s.RecipeSkill is not null).Select(s => new GearKeepJob(s.RecipeSkill!.Value, q.Key))).DistinctBy(j => j.Skill)]
            : [];

    /// <summary>True when a job she will take needs <paramref name="skill"/> trained (the credit order's need, D136).</summary>
    private bool JobNeedsSkill(uint skill) => _jobSkills.Contains(skill);

    /// <summary>The cycle's read of the jobs' needs (see the class remarks); the order lines are the den run's (when ordered) and then the jobs' bolt lines.</summary>
    private void LadderJobNeeds(int level)
    {
        if (_options.Job != AutopilotJob.LevelUp || level <= 0 || !_options.LadderQuests)
        {
            return;
        }

        var jobs = LadderJobs(level);
        _jobSkills = JobBolt.Skills(jobs);
        _jobBolts = _options.Role.CastsInTheField ? JobBolt.Needs(jobs) : [];
        var travel = _options.Task.Kind == AutopilotTaskKind.DenRun ? ScrivenerLearnPlan.DenRunLines :
            StartQuestKey == MageMilestones.Blue ? ScrivenerLearnPlan.UpperLevelLines : [];
        IReadOnlyList<string> lines = [.. travel, .. _jobBolts.Select(b => b.Line)];
        _counters.OrderLines = lines;
        _context.Facts.LearnTravelLines = lines;
        var text = string.Join("; ", _jobBolts.Select(b => $"{b.Quest} needs {b.Line} ({b.Why})").Concat(_jobSkills.Select(s => $"a roll needs {MageTemplate.SkillName(s)} trained")));
        if (text != _jobNeedsText)
        {
            _jobNeedsText = text;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"ladder: job needs at level {level}: {(text.Length == 0 ? "none" : text)} (jobs: {(jobs.Count == 0 ? "none" : string.Join(", ", jobs.Select(j => j.Key)))}; M6 14: the credit order's need, the learn plan's order lines)"));
        }
    }

    // The arm and turn-in talks both omit the kill step. Only the arm prepares for a hunt.
    // Orders and resumed quests can also select just the final steps without a kill-task reason.
    internal static IReadOnlyList<JobBoltNeed> ErrandBolts(Quest quest, QuestReason reason, string? steps, Func<uint, int> held)
    {
        if (reason.HandIn || reason.Purpose == QuestPurpose.Trophy)
        {
            return [];
        }

        var (first, last) = StepRange(reason.Purpose == QuestPurpose.KillTask ? null : steps, quest.Steps.Count);
        if (steps is null && quest.Steps.Any(s => s.Kind is QuestStepKind.Combine or QuestStepKind.Apply))
        {
            first = QuestResume.From(quest, held).Step;
        }

        return JobBolt.Needs([quest], step => step.Index >= first && step.Index <= last &&
            (step.Kind != QuestStepKind.HuntUntil || QuestCombineChain.HuntHeld(quest, step, held) < (step.Count ?? 1)));
    }

    /// <summary>
    /// The ladder errand <paramref name="key"/> waits for one trip's learn (M6 14 the element line): the book lacks the planned level of a bolt line the quest's hunt needs (<see cref="JobBolt.Needs"/>, the learn plan's answer Due or off
    /// home). At a way home the fight stopped for a trip the trip goes first and its end calls the errand again (<see cref="TripEnded"/>); elsewhere the errand is asked at the next way home. Once a key a run: after one trip the errand runs
    /// with what she has, named (the fight casts the best line her book holds, <c>FightScenario.Element.cs</c>; a scroll the trip could not buy is never a stall).
    /// </summary>
    private bool ErrandWaitsForLearn(string key, QuestReason reason, string? steps, bool atTrip)
    {
        if (_session is not { } session || QuestCatalog.For(_options.Role).FirstOrDefault(q => q.Key == key) is not { } quest)
        {
            return false;
        }

        int Held(uint wcid) => GearInventory.CountOf(session.State, _huntScratch, wcid);
        var lacking = JobBolt.Missing(session.State, _ground, _ladder ?? _options.RoleLadder, ErrandBolts(quest, reason, steps, Held));
        if (lacking.Count == 0)
        {
            return false;
        }

        var what = string.Join(", ", lacking.Select(n => $"{n.Spell?.Name ?? n.Line.Name} ({(n.Kind == LearnNeedKind.Due ? "sold at home" : "sold at " + string.Join(", ", n.Towns))})"));
        if (_jobLearnWaited.Contains(key))
        {
            _log.Warn(LogCategory, $"autopilot quest: key={key}: TODO(m6-job-bolt-unbought): the book still lacks {what} after a trip: the errand runs with the lines she holds (the fight casts the hardest of them at each target)");
            return false;
        }

        if (atTrip)
        {
            _jobLearnWaited.Add(key); // one trip a key a run
            _errandAfterTrip = true;
        }

        _log.Info(LogCategory, $"autopilot quest: key={key}: check before: the job's bolt line is not in the book: {what}: {(atTrip ? "the trip first (its learn buys and reads it), the errand from where the trip ends" : "the errand waits for the next trip's learn")} (M6 14 the element line; once a run)");
        return true;
    }
}
