using System.Numerics;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    // See menhir-research.json. The NPC keeps the field bits across journeys.
    internal const string Menhir = "menhir-research";
    private uint _earnedKey;
    private int _litRings;
    private uint ResearchStone => _quest.Steps[1].Expect.Item!.Wcid!.Value;

    private IEnumerable<ActionHandle?> ResearchStep(QuestStep step, int index, long mark)
    {
        if (S.State.Self.Qualities.Level < _quest.Level!.Min)
            Stop("menhir:level", $"Cara requires level {_quest.Level.Min}");

        if (index < 2 && CountHeld(ResearchStone) > 0)
        {
            _read = "resume=stone-held";
            yield break;
        }

        // ACE assigns one bit per field in WCID order (emote action 106).
        // Read once before travel. If unread, the stone itself also reports duplicates.
        var field = step.Kind == QuestStepKind.Go ? _quest.Steps[index + 1] : step;
        if (field.Kind == QuestStepKind.Use)
        {
            if (index == 2 && CountHeld(ResearchStone) > 0)
            {
                var rings = S.Tools.HasQuest("MenhirResearchRingsComplete", ActionSource.Host);
                yield return rings;
                if (rings.Result is { Completions: >= 0 and < 1048576 } read) _litRings = read.Completions;
                Log($"menhir: field bits=0x{_litRings:X5} ({Describe(rings)})");
            }

            if (BitOperations.PopCount((uint)_litRings) >= 15)
                Stop("menhir:higher-tier", "At least fifteen rings are lit. Preserve the higher reward.");
            if ((_litRings & RingBit(field)) != 0 || BitOperations.PopCount((uint)_litRings) >= 10)
            {
                _read = $"skip={field.Place!.Name} rings={BitOperations.PopCount((uint)_litRings)}";
                yield break;
            }
        }

        switch (step.Kind)
        {
            case QuestStepKind.Go:
                foreach (var h in ResearchHome()) yield return h;
                foreach (var h in Go(step)) yield return h;
                break;
            case QuestStepKind.Talk:
                foreach (var h in TalkStep(step, index, mark)) yield return h;
                break;
            case QuestStepKind.Use:
                foreach (var h in SampleField(step)) yield return h;
                break;
            case QuestStepKind.Give:
                foreach (var h in OfferStone(step)) yield return h;
                break;
            case QuestStepKind.Confirm:
                var reward = _quest.Done.Item!.Wcid!.Value;
                var before = InPack(reward).ToHashSet();
                foreach (var h in ConfirmStep(step)) yield return h;
                bool Paid() => CountHeld(ResearchStone) == 0 && InPack(reward).Any(g => !before.Contains(g))
                    && QuestReads.Replied(S.State.Chat, mark, DoneReply);
                foreach (var h in Until(Paid, AfterSeconds)) yield return h;
                if (!Paid()) Stop("menhir:reward", $"No confirmed exchange of the stone for a new Golden Key{Said(mark)}");
                _earnedKey = NewRewardKey(before, InPack(reward));
                _read = $"accepted=yes stone=returned key=0x{_earnedKey:X8}";
                break;
            default:
                Stop("menhir:step", step.What);
                break;
        }
    }

    private static int RingBit(QuestStep field) => 1 << (int)(field.Target!.Wcid!.Value - 80200);

    private IEnumerable<ActionHandle?> ResearchHome() => RecallHomeByCommand("menhir");

    private IEnumerable<ActionHandle?> RecallHomeByCommand(string errand)
    {
        var home = Context.Dungeon.Home.LifestoneCell >> 16;
        if (Here().CellId >> 16 == home) yield break;
        if (Context.Facts.BoundAt is { } bound && bound.CellId >> 16 != home)
            Stop($"{errand}:binding", "The character is bound away from the home lifestone.");
        foreach (var h in PeaceMode()) yield return h;
        var started = S.Clock.Now;
        while (true)
        {
            var recall = S.Actions.RecallLifestone(ActionSource.Automation);
            yield return recall;
            Log($"{errand}: return home by /lifestone: {Describe(recall)}");
            if (recall.Outcome is not { Code: AttackTrackerBase.TooBusyCode } || S.Clock.Now - started >= RecallBusySeconds) break;
            var wait = S.Clock.Now;
            foreach (var h in Until(() => S.Clock.Now - wait >= 1, 1.5)) yield return h;
        }

        bool Arrived() => S.State.Self.Travel == SelfTravel.Present && S.State.Self.Position?.CellId >> 16 == home;
        foreach (var h in Until(Arrived, PortalSeconds)) yield return h;
        if (!Arrived()) Stop($"{errand}:home", "Lifestone recall did not return home");
    }

    internal static (uint Cell, Vector3 Point) AunApproach(Lifestone.Data.Dat.DatSet dats)
    {
        const uint cell = 0x9EE6001D;
        return (cell, new Vector3(84, 108, HeadlessBody.TerrainZ(dats, cell, 84, 108)));
    }

    private IEnumerable<ActionHandle?> SampleField(QuestStep step)
    {
        var field = step.Place!;
        var point = field.Point!.Value;
        LastPlace = field;
        // The ring can be a solid obstacle. Leave room to stop on the ground.
        double? InRange()
        {
            var here = Here();
            var distance = Vector3.Distance(here.Origin, point);
            return here.CellId >> 16 == field.Cell >> 16 && distance <= 3 ? distance : null;
        }

        if (step.Target!.Wcid == 80217 && Context.Dats is { } dats)
        {
            // Approach the Aun settlement south of the Crystal Golems on the ridge at 9EE7.
            var detour = AunApproach(dats);
            var south = new TravelRequest(Destination("South of the ridge", detour.Cell, detour.Point), TravelPurpose.Cell, Range: 3);
            foreach (var h in WalkWithRecovery(south, "South of the ridge")) yield return h;
        }

        var walk = new TravelRequest(Destination(field.Name, field.Cell, point), TravelPurpose.Cell, Range: 2);
        foreach (var h in WalkWithRecovery(walk, step.What, InRange)) yield return h;
        foreach (var h in PeaceMode()) yield return h;
        // ACE Landblock.EmitSignal checks the current landblock and HearLocalSignalsRadius.
        var mark = S.State.Chat.Total;
        bool Duplicate() => QuestReads.Replied(S.State.Chat, mark, "This signature has already been lit.");
        bool Lit() => Replied(step.Expect, mark) && QuestReads.Replied(S.State.Chat, mark, "rings have been lit.");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            // UseDone can precede an airborne refusal (0x04EB) on uneven terrain.
            var settle = S.Clock.Now;
            foreach (var h in Until(() => S.Clock.Now - settle >= 1.25, 2)) yield return h;
            if (Duplicate() || Lit()) break;
            var stone = InPack(ResearchStone).FirstOrDefault();
            if (stone == 0 || InRange() is null)
                Stop("menhir:range", $"Stone 0x{stone:X8}, body {Here()}, field {field}");
            if (attempt != 0)
            {
                Recoveries++;
                Log($"recovery=use-again: no signature at {field.Name}");
            }

            var use = S.Actions.Use(stone, ActSource);
            yield return use;
            foreach (var h in Until(() => Duplicate() || Lit(), AfterSeconds)) yield return h;
            Log($"menhir: {step.What}: {Describe(use)}{Said(mark)}");
            if (Duplicate() || Lit()) break;
        }

        if (!Duplicate() && !Lit()) Stop("menhir:no-signature", step.What);
        _litRings |= RingBit(step);
        _read = $"field={field.Name} credit={(Duplicate() ? "previous" : "new")}";
    }

    private IEnumerable<ActionHandle?> OfferStone(QuestStep step)
    {
        uint cara = 0;
        foreach (var h in Approach(step.Target!, g => cara = g)) yield return h;
        var stone = InPack(ResearchStone).FirstOrDefault();
        if (stone == 0) Stop("menhir:no-stone", step.What);
        var mark = S.State.Chat.Total;
        var give = S.Actions.Give(cara, stone, 1, ActSource);
        yield return give;
        bool Offered() => S.State.PendingConfirmations.Any(q => q.Text.Equals(step.Expect.Reply, StringComparison.Ordinal));
        foreach (var h in Until(Offered, AfterSeconds)) yield return h;
        Log($"menhir: Cara checks the stone: {Describe(give)}{Said(mark)}");
        if (!Offered()) Stop("menhir:wrong-reward", "Cara did not offer the ten-field reward. No answer sent.");
        _read = "offer=ten";
    }
}
