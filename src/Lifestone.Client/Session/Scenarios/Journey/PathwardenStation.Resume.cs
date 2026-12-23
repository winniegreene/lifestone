using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class PathwardenStation
{
    /// <summary>What is left of the quest, as the pack shows it. The key is asked first: the unlock that opens the chest uses it up (ACE <c>UnlockerHelper.ConsumeUnlocker</c>), so one still held can open it.</summary>
    /// <param name="state">Where the character stands and what it holds.</param>
    public ResumeAnswer Resume(ResumeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var quest = QuestCatalog.Get("pathwarden");
        var give = quest.Steps.First(s => s.Kind == QuestStepKind.Give);
        var (trinket, key, token) = (quest.Done.Item!, give.Expect.Item!, give.Item!);
        bool Holds(QuestThing thing) => state.Held.Contains(thing.Wcid!.Value);
        return Holds(key) ? new ResumeAnswer(ResumeWord.ToDo, $"the {key.Name} is held: the chest can be opened")
            : Holds(trinket) ? new ResumeAnswer(ResumeWord.ToDo, $"the {trinket.Name} is held and no key is left, so the chest is behind: what was taken is worn and the quest closed")
            : Holds(token) ? new ResumeAnswer(ResumeWord.ToDo, $"the {token.Name} is held: the quest from its start")
            : new ResumeAnswer(ResumeWord.Refused, $"no {token.Name}, {key.Name} or {trinket.Name} is held, so nothing opens the chest and nothing says the quest is done");
    }
}

public sealed partial class PathwardenRun
{
    /// <summary>True for a run that goes on after one that was cut short (<see cref="StationSpec.Resumed"/>).</summary>
    internal bool Resumed { get; init; }

    /// <summary>The chest is behind the character of a run that goes on: the completion is on record, or the quest's trinket is held and no key is left. Any other run plays the quest from its start, which passes over what is held.</summary>
    private bool ChestBehind => Resumed && (Timers.Get(_quest.Key) is not null || (Holds(_quest.Done.Item!) && !Holds(StepOf(QuestStepKind.Give).Expect.Item!)));

    private bool Holds(QuestThing thing) => thing.Wcid is { } wcid && (InPack(wcid).Count > 0 || Worn(wcid));

    /// <summary>
    /// The end of the quest for a character whose chest is behind it: with the completion on record nothing is left; else the held pieces are worn and the quest is closed as after the chest. A piece it does not hold stayed in the chest and is
    /// named.
    /// </summary>
    private IEnumerable<ActionHandle?> GoOnAfterChest(string complete)
    {
        Stage = "resume";
        var trinket = _quest.Done.Item!;
        if (Timers.Get(_quest.Key) is { } done)
        {
            TrinketWorn = Worn(trinket.Wcid!.Value);
            PathwardenDone = true;
            Context.Facts.MarkQuestDone(_quest.Key);
            Log($"resume: the quest is on record as completed ({done.How}, completions {done.Completions}): nothing is left to do and nothing is recorded again");
            yield break;
        }

        var ofTheQuest = _quest.Steps.Where(s => s.Kind == QuestStepKind.PickUp).Select(s => s.Item!).ToList();
        var armour = ArmourSet.OfBlock(_quest.Key, ArmourBlock) is { } set && !ofTheQuest.Any(p => set.InsteadOf.Contains(p.Wcid!.Value) && Holds(p)) ? set : null; // the piece the set stands in for is taken only without the set
        var pieces = armour?.PiecesWith(ofTheQuest) ?? ofTheQuest;
        if (armour is not null)
        {
            Form = ArmourFormKind.Armour;
            _questWcids = [.. pieces.Select(p => p.Wcid!.Value), .. armour.InsteadOf];
        }

        var held = pieces.Where(Holds).ToList();
        Log($"resume: the {trinket.Name} is held and no key is left, so the chest is behind (form {FormName}): from the wear on, with {string.Join(", ", held.Select(p => p.Name))}");
        if (pieces.Count > held.Count)
        {
            Context.Log.Warn("station", $"[live {Name} t={S.Clock.Now:0.0}] resume: not held, so left in the chest by the run that was cut short: {string.Join(", ", pieces.Except(held).Select(p => p.Name))}. The quest is closed without them");
        }

        foreach (var h in WearShedAndClose(held, armour is null, complete)) { yield return h; }
    }
}
