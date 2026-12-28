using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using static Lifestone.Client.Session.Quests.WhisperingBlade;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    private void Remember(string key, int? retry = null, string how = QuestTimers.HowServerStamp)
    {
        if (retry is null && !key.StartsWith(BuildPrefix, StringComparison.Ordinal) && Context.QuestTimersInUse.Get(key) is not null) return;
        Context.CompleteQuest(_quest with { Key = key, TimerSeconds = retry }, S.Clock.Time.GetUtcNow(), how);
    }

    private IEnumerable<ActionHandle?> BladeJourney()
    {
        var level = S.State.Self.Qualities.Level;
        if (level < 5) Stop("blade:level", "Eleonora's Heart requires level 5");
        foreach (var h in ReadFlags("AccessRossuMortaChapterhouse", "SanamarFlagged")) yield return h;
        if (Rival(Flag))
            Stop("blade:rival", "Existing Sanamar allegiance. No faction change attempted.");

        var timers = Context.QuestTimersInUse;
        foreach (var h in ReadFlags([.. Stages.Select(x => x.Stamp), "CanPickupSilveranToken", "PlayerReceivedWhisperingBladeToken"])) yield return h;
        var finished = Have(33484) || timers.Get(Progress(BladeStage.Grael)) is not null;
        if (finished || Flag("CanPickupSilveranToken") || Flag("PlayerReceivedWhisperingBladeToken") || Flag("TrackingGrael_Wait"))
            Log("whispering-blade: finale already credited, Altar Nest closed");
        foreach (var part in Credited(Flag, finished)) Remember(Progress(part));

        var skills = new SilveranSkills(S);
        var next = WhisperingBlade.Next(level, timers, skills, S.Clock.Time.GetUtcNow());
        Log($"whispering-blade: level={level} next={next?.ToString() ?? "caught-up"}");
        if (next is { } stage)
        {
            Stage = $"whispering-blade:{stage}";
            if (stage == BladeStage.Chapterhouse && Context.Facts.AllowWhisperingBladeJoin?.Invoke(level) != true)
                Stop("blade:faction-consent", "Set whispering-blade = auto before making the permanent faction choice.");
            // A failed side trip must leave the island and finale available on a later pass.
            if (stage == BladeStage.Sanctum) Remember(RetrySanctum, 3600);
            if (stage == BladeStage.Grael && !Flag("VissFlagComplete")) Stop("blade:vissidal", "Vissidal access unconfirmed");
            foreach (var h in Route(stage)) yield return h;
            if (stage <= BladeStage.Grael)
            {
                var stamp = Stages.Single(x => x.Stage == stage).Stamp;
                foreach (var h in CheckFlag(stamp)) yield return h;
                Remember(Progress(stage));
            }
        }
        foreach (var h in RecallHomeByCommand(Key)) yield return h;
        _read = $"stage={next?.ToString() ?? "caught-up"}";
    }

    private IEnumerable<ActionHandle?> Route(BladeStage stage) => stage switch
    {
        BladeStage.Heart => Heart(),
        BladeStage.Karlun => Karlun(),
        BladeStage.Marauder => Marauder(),
        BladeStage.Shade => Shade(),
        BladeStage.Chapterhouse => Chapterhouse(),
        BladeStage.Sanctum => Sanctum(),
        BladeStage.Gateway => Gateway(),
        BladeStage.Grael => Grael(),
        BladeStage.Reward or BladeStage.Exchange => SilveranReward(stage == BladeStage.Exchange),
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    private IEnumerable<ActionHandle?> CheckFlag(string stamp)
    {
        for (var i = 0; i < 10; i++)
        {
            foreach (var h in ReadFlags(stamp)) yield return h;
            if (Flag(stamp)) yield break;
            foreach (var h in Pause(2)) yield return h;
        }
        Stop("blade:missing-flag", stamp);
    }

    private static QuestStep BladeStep(QuestStepKind kind, uint target, uint item = 0, QuestPlace? place = null) => new()
    {
        Index = 0, Kind = kind, What = $"Whispering Blade {kind} {target} {item}",
        Place = place, Target = target == 0 ? null : new(target, BladePlaces.At(target).Name),
        Item = item == 0 ? null : new(item, $"quest item {item}"), Expect = new(null, null, null),
        Source = "ACE World, BladePlaces", Todo = null
    };

    private IEnumerable<ActionHandle?> Visit(uint target) => WalkToPlace(BladePlaces.Approach(target), target: target);

    private IEnumerable<ActionHandle?> Town(uint portal) => Sequence(RecallHomeByCommand(Key), Through(43065), Through(portal));
    private IEnumerable<ActionHandle?> Ayan() => Sequence(Town(42831), Through(13126), Through(7291), Through(7292));
    private IEnumerable<ActionHandle?> Fort() => Sequence(Town(42998), Through(29500));
    private IEnumerable<ActionHandle?> House() => Sequence(Ayan(), Ring(32990, "WhisperingBladeChapterhouse_Flag"), Through(32993));

    private IEnumerable<ActionHandle?> Ring(uint item, string stamp)
    {
        if (!WornWcid(item))
            foreach (var h in Wear(new(item, $"ring {item}"), source: ActSource)) yield return h;
        foreach (var h in CheckFlag(stamp)) yield return h;
    }

    private IEnumerable<ActionHandle?> Meet(uint npc, uint item = 0, string? stamp = null, uint landing = 0, bool returned = false)
    {
        foreach (var h in Visit(npc)) yield return h;
        foreach (var h in PeaceMode()) yield return h;
        uint guid = 0;
        foreach (var h in Approach(npc, BladePlaces.At(npc).Name, g => guid = g)) yield return h;
        var before = item == 0 ? 0 : CountHeld(item);
        var copy = item == 0 ? 0 : InPack(item).FirstOrDefault();
        if (item != 0 && copy == 0) Stop("blade:missing-item", $"need {item} for {npc}");
        var act = item == 0 ? S.Actions.Use(guid, ActSource) : S.Actions.Give(guid, copy, 1, ActSource);
        yield return act;
        Log($"whispering-blade: npc={npc} item={item}: {Describe(act)}");
        if (landing != 0)
        {
            bool Landed() => S.State.Self.Travel == SelfTravel.Present && S.State.Self.Position?.CellId >> 16 == landing;
            foreach (var h in Until(Landed, PortalSeconds)) yield return h;
            if (!Landed()) Stop("blade:teleport", $"expected {landing:X4} after {npc}");
        }
        if (stamp is not null)
            foreach (var h in CheckFlag(stamp)) yield return h;
        if (item != 0 && !returned)
        {
            foreach (var h in Until(() => CountHeld(item) < before, AfterSeconds)) yield return h;
            if (CountHeld(item) >= before) Stop("blade:give", $"{npc} did not take {item}");
        }
        else if (stamp is null && landing == 0 && act.Outcome?.Kind != ActionOutcomeKind.Confirmed)
            Stop("blade:talk", Describe(act));
    }

    private IEnumerable<ActionHandle?> Fetch(uint item) =>
        Sequence(Visit(item), PickUpFloor(BladeStep(QuestStepKind.PickUp, 0, item)));

    private IEnumerable<ActionHandle?> Boss(uint target, uint loot)
    {
        if (Have(loot)) yield break;
        QuestDrop = loot;
        foreach (var h in Visit(target)) yield return h;
        if (!Have(loot))
            foreach (var h in KillAndLoot(BladeStep(QuestStepKind.Kill, target, loot))) yield return h;
        QuestDrop = null;
        if (!Have(loot)) Stop("blade:loot", $"missing {loot} from {target}");
    }

    private IEnumerable<ActionHandle?> ApplyKey(uint target, uint key, uint result = 0)
    {
        foreach (var h in Visit(target)) yield return h;
        var step = BladeStep(QuestStepKind.Use, target, key);
        if (result != 0) step = step with { Expect = new(null, null, new(result, $"result {result}")) };
        foreach (var h in UseStep(step, S.State.Chat.Total)) yield return h;
    }
}
