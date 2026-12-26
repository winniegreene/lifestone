using System.Runtime.ExceptionServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using static Lifestone.Client.Session.Quests.ChasingOswald;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    private bool _oswaldDeparted;

    private IEnumerable<ActionHandle?> OswaldJourney()
    {
        ExceptionDispatchInfo? failed = null;
        using (var steps = OswaldTrail().GetEnumerator())
        {
            while (true)
            {
                try
                {
                    if (!steps.MoveNext()) break;
                }
                catch (InvalidOperationException ex)
                {
                    failed = ExceptionDispatchInfo.Capture(ex);
                    break;
                }
                yield return steps.Current;
            }
        }

        // Leave successful credit and the original failure intact if the return also fails.
        // The outer Station guard handles any stop, disconnect or cancellation.
        var stage = Stage;
        if (_oswaldDeparted && S.State.Self.Travel == SelfTravel.Present)
        {
            Stage = "chasing-oswald:return";
            var original = _failName;
            using var home = RecallHomeByCommand(Key).GetEnumerator();
            while (true)
            {
                try
                {
                    if (!home.MoveNext()) break;
                }
                catch (InvalidOperationException ex) when (failed is not null)
                {
                    Log($"chasing-oswald: return also failed: {ex.Message}");
                    _failName = original;
                    break;
                }
                yield return home.Current;
            }
        }
        if (failed is not null)
        {
            Stage = stage;
            failed.Throw();
        }
    }

    private IEnumerable<ActionHandle?> OswaldTrail()
    {
        Stage = "chasing-oswald:check";
        if (S.State.Self.Qualities.Level < MinimumLevel)
            Stop("oswald:level", $"Chasing Oswald requires level {MinimumLevel}.");
        _oswaldDeparted = S.State.Self.Position?.CellId >> 16 is
            0x26EC or 0x27EC or 0x28EC or 0x001C or 0x001D or 0x001E or 0x02D4;

        var flags = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stamp in new[] { Completed, JournalGiven, PrisonAccess, RuschkAccess, LugianAccess })
        {
            foreach (var h in OswaldRead(stamp, held => { if (held) flags.Add(stamp); })) yield return h;
            if (flags.Contains(Completed))
            {
                RecordOswald("The completion was already recorded");
                yield break;
            }
        }

        if (!flags.Contains(JournalGiven) && !flags.Contains(PrisonAccess))
        {
            if (!flags.Contains(RuschkAccess))
            {
                if (!flags.Contains(LugianAccess))
                {
                    Stage = "chasing-oswald:jaw";
                    if (HeldJaw(Have) == 0)
                        foreach (var h in OswaldGetJaw()) yield return h;
                    var jaw = HeldJaw(Have);
                    if (jaw == 0) Stop("oswald:jaw", "An Abhorrent or Ravenous Eater Jaw is required.");
                    foreach (var h in OswaldDeliver(jaw, LugianAccess)) yield return h;
                }

                Stage = "chasing-oswald:lugian";
                foreach (var h in OswaldEvidence(LugianPortal, LugianCorpse, AlvirreNote, RuschkAccess)) yield return h;
            }

            Stage = "chasing-oswald:ruschk";
            foreach (var h in OswaldEvidence(RuschkPortal, RuschkCorpse, VaretteOrders, PrisonAccess)) yield return h;
        }

        Stage = "chasing-oswald:prison";
        var books = flags.Contains(JournalGiven) ? new[] { Manual } : new[] { Journal, Manual };
        if (books.Any(item => !Have(item)))
            foreach (var h in OswaldBooks(books)) yield return h;

        Stage = "chasing-oswald:journal";
        if (!flags.Contains(JournalGiven))
            foreach (var h in OswaldDeliver(Journal, JournalGiven)) yield return h;

        Stage = "chasing-oswald:manual";
        foreach (var h in OswaldSilyun()) yield return h;
        foreach (var h in OswaldVisit(Huntsman)) yield return h;
        foreach (var h in PeaceMode()) yield return h;
        var q = S.State.Self.Qualities;
        if (!q.IsKnown) Stop("oswald:credits-unread", "The skill credits must be readable before the final hand-in.");
        var before = q.AvailableSkillCredits;
        foreach (var h in GiveStep(OswaldStep(QuestStepKind.Give, Huntsman, Manual))) yield return h;
        foreach (var h in OswaldExpect(Completed)) yield return h;
        foreach (var h in Until(() => q.AvailableSkillCredits != before, AfterSeconds)) yield return h;
        if (q.AvailableSkillCredits != before + 1)
            Stop("oswald:credit-unconfirmed", $"{Completed} is held. Expected one skill credit, observed {before} -> {q.AvailableSkillCredits}.");
        RecordOswald($"Skill credits {before} -> {q.AvailableSkillCredits} (+1)");
    }

    private void RecordOswald(string result)
    {
        if (Context.QuestTimersInUse.Get(Key) is null)
            Context.CompleteQuest(_quest, S.Clock.Time.GetUtcNow(), QuestTimers.HowServerStamp);
        QuestDone = true;
        _timer = Context.QuestStore is null ? "memory" : "saved";
        Log($"chasing-oswald: {Completed}; {result}");
        Say($"Chasing Oswald is complete. {result}.");
        _read = result.Replace(' ', '_');
    }

    private IEnumerable<ActionHandle?> OswaldRead(string stamp, Action<bool> read)
    {
        var request = S.Tools.HasQuest(stamp, ActionSource.Automation);
        yield return request;
        if (request.Outcome is not { Kind: ActionOutcomeKind.Confirmed } || request.Result is null)
            Stop("oswald:flag-unread", $"{stamp}: {Describe(request)}");
        read(request.Result!.Held);
    }

    private IEnumerable<ActionHandle?> OswaldExpect(string stamp)
    {
        for (var poll = 0; poll < 6; poll++)
        {
            var held = false;
            foreach (var h in OswaldRead(stamp, value => held = value)) yield return h;
            if (held) yield break;
            if (poll < 5)
                foreach (var h in Pause(1)) yield return h;
        }
        Stop("oswald:flag-missing", $"The Huntsman did not set {stamp}.");
    }

    private IEnumerable<ActionHandle?> OswaldDeliver(uint item, string stamp)
    {
        foreach (var h in OswaldSilyun()) yield return h;
        foreach (var h in OswaldVisit(Huntsman)) yield return h;
        foreach (var h in PeaceMode()) yield return h;
        foreach (var h in GiveStep(OswaldStep(QuestStepKind.Give, Huntsman, item))) yield return h;
        foreach (var h in OswaldExpect(stamp)) yield return h;
    }

    private IEnumerable<ActionHandle?> OswaldEvidence(uint portal, uint corpse, uint item, string stamp)
    {
        if (!Have(item))
        {
            if (PackView.ReceiveRoom(S.State) < 1)
                Stop("oswald:room", $"Make room for {Item(item).Name}.");
            if (Here().CellId >> 16 != Drop(portal) >> 16)
            {
                foreach (var h in OswaldSilyun()) yield return h;
                foreach (var h in OswaldThrough(PlainsPortal)) yield return h;
                foreach (var h in OswaldThrough(portal)) yield return h;
            }
            foreach (var h in OswaldVisit(corpse)) yield return h;
            foreach (var h in PickUpFromContainer(OswaldStep(QuestStepKind.PickUp, corpse, item))) yield return h;
        }
        foreach (var h in OswaldDeliver(item, stamp)) yield return h;
    }

    private IEnumerable<ActionHandle?> OswaldGetJaw()
    {
        if (PackView.ReceiveRoom(S.State) < 1)
            Stop("oswald:room", "Make room for an Abhorrent Eater Jaw.");
        if (Here().CellId >> 16 != Drop(AbhorrentVault) >> 16)
        {
            foreach (var h in OswaldSilyun()) yield return h;
            foreach (var h in OswaldThrough(PlainsPortal)) yield return h;
            foreach (var h in OswaldThrough(AbhorrentVault)) yield return h;
        }
        foreach (var h in OswaldKill(AbhorrentEater, AbhorrentJaw)) yield return h;
    }

    private IEnumerable<ActionHandle?> OswaldBooks(uint[] required)
    {
        if (PackView.MainPackFree(S.State) < required.Count(item => !Have(item)))
            Stop("oswald:room", "Make room in the main pack for the prison books.");

        if (Here().CellId >> 16 != Drop(PrisonPortal) >> 16)
        {
            foreach (var h in OswaldTown(42839)) yield return h;
            foreach (var h in OswaldThrough(PrisonPortal)) yield return h;
        }

        uint chest = 0;
        // If the Warden attacks during the walk, the usual defense loot can take his key.
        QuestDrop = Have(WardenKey) ? null : WardenKey;
        try
        {
            foreach (var h in OswaldVisit(Chest)) yield return h;
        }
        finally
        {
            QuestDrop = null;
        }
        foreach (var h in Approach(Chest, At(Chest).Name, guid => chest = guid)) yield return h;
        foreach (var h in PeaceMode()) yield return h;
        var open = S.Actions.OpenContainer(chest, ActSource);
        yield return open;
        if (open.Outcome is { Reason: ActionReason.Locked })
        {
            if (!Have(WardenKey))
                foreach (var h in OswaldKill(Warden, WardenKey)) yield return h;
            foreach (var h in Approach(Chest, At(Chest).Name, guid => chest = guid)) yield return h;
            var key = InPack(WardenKey).FirstOrDefault();
            var keySlot = S.State.Self.Inventory.Pack.Any(entry => entry.Guid == key) ? 1 : 0;
            if (key == 0 || PackView.MainPackFree(S.State) + keySlot < required.Count(item => !Have(item)))
                Stop("oswald:unlock", "The Warden's key or room for the books is missing. Chest left locked.");
            var unlock = S.Actions.UseWithTarget(key, chest, ActSource);
            yield return unlock;
            Log($"chasing-oswald: unlock 0x{chest:X8} with 0x{key:X8}: {Describe(unlock)}");
            open = S.Actions.OpenContainer(chest, ActSource);
            yield return open;
        }
        foreach (var h in Until(() => S.State.Containers.ViewedGuid == chest, AfterSeconds)) yield return h;
        if (S.State.Containers.ViewedGuid != chest)
            Stop("oswald:chest", $"Prison Warden's Chest did not open: {Describe(open)}.");

        foreach (var item in required.Where(item => !Have(item)))
        {
            if (S.State.Containers.ViewedGuid != chest) break;
            var book = InContainer(item, chest);
            if (book == 0) continue;
            var take = S.Actions.PickUp(book, 0, 0, ActSource);
            yield return take;
            foreach (var h in Until(() => Have(item) || S.State.Containers.ViewedGuid != chest, AfterSeconds)) yield return h;
            if (!Have(item))
                Log($"chasing-oswald: pickup of {Item(item).Name}: {Describe(take)}");
        }
        if (S.State.Containers.ViewedGuid == chest)
        {
            yield return S.Actions.CloseContainer(chest, ActSource);
            foreach (var h in Until(() => S.State.Containers.ViewedGuid != chest, AfterSeconds)) yield return h;
        }
        if (S.State.Containers.ViewedGuid == chest)
            Stop("oswald:chest-close", "The prison chest is still open.");
        var missing = required.FirstOrDefault(item => !Have(item));
        if (missing != 0)
            Stop("oswald:book", $"{Item(missing).Name} did not arrive. Any recovered book remains in the pack.");
    }

    private IEnumerable<ActionHandle?> OswaldKill(uint creature, uint item)
    {
        QuestDrop = item;
        try
        {
            foreach (var h in OswaldVisit(creature)) yield return h;
            foreach (var h in KillAndLoot(OswaldStep(QuestStepKind.Kill, creature, item))) yield return h;
        }
        finally
        {
            QuestDrop = null;
        }
        if (!Have(item)) Stop("oswald:loot", $"Missing {Item(item).Name} from {At(creature).Name}.");
    }

    private IEnumerable<ActionHandle?> OswaldSilyun()
    {
        if (Here().CellId >> 16 is not (0x26EC or 0x27EC or 0x28EC))
            foreach (var h in OswaldTown(42998)) yield return h;
    }

    private IEnumerable<ActionHandle?> OswaldTown(uint portal)
    {
        _oswaldDeparted = true;
        foreach (var h in RecallHomeByCommand(Key)) yield return h;
        foreach (var h in Through(43065)) yield return h;
        foreach (var h in Through(portal)) yield return h;
    }

    private IEnumerable<ActionHandle?> OswaldThrough(uint portal)
    {
        _oswaldDeparted = true;
        foreach (var h in Through(portal, At(portal), Drop(portal))) yield return h;
    }

    private IEnumerable<ActionHandle?> OswaldVisit(uint target)
    {
        _oswaldDeparted = true;
        foreach (var h in WalkToPlace(At(target), target: target)) yield return h;
    }

    private static QuestStep OswaldStep(QuestStepKind kind, uint target, uint item) => new()
    {
        Index = 0, Kind = kind, What = $"Chasing Oswald {kind} {Item(item).Name}",
        Place = null, Target = new(target, At(target).Name), Item = Item(item),
        Expect = new(null, null, null), Source = "ACE World v0.9.296", Todo = null
    };
}
