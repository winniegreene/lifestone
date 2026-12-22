using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

public sealed partial class AutopilotScenario
{
    internal GroundPick? EarlierTrip { get; set; }
    private static readonly FightStopReason CollectTrophy = new("collect-trophy");
    private int _earlierVisitLevel;
    private sealed record Collection(string Ground, uint Item, int Count, double Until, long StartXp, long Award, double NextRate);
    private Collection? _collection;

    // Convert XP to seconds at the next hunt's rate. A cap of one award keeps
    // respawns from extending an unlucky pursuit indefinitely.
    internal static double ApproachCredit(long earned, long award, double nextRate) =>
        Math.Clamp(earned, 0, award) * 3600.0 / nextRate;

    // Only the time of the ordinary logistics trip changes. A fresh check at home
    // decides which ground wins, even if the award changed the character's level.
    private FightStopReason? EarlierSupplyVisit(IGameSessionView session)
    {
        if (!_options.EarlySupplyVisit || _order is not null || !AutomaticHunt() || !InGround() || _questTripActive)
        {
            return null;
        }

        if (_collection is { } collecting && collecting.Ground == _ground.Key)
        {
            var earned = session.State.Self.Qualities.TotalExperience - collecting.StartXp;
            var deadline = collecting.Until + ApproachCredit(earned, collecting.Award, collecting.NextRate);
            if (_clock < deadline && TrophyInput() is { } input && input.Held(collecting.Item) < collecting.Count)
            {
                return null;
            }

            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture,
                $"rating-switch: trophy pursuit ended, earned={earned} deadline_reached={_clock >= deadline}"));
            ClearCollection();
        }
        else
        {
            var level = session.State.Self.Qualities.Level;
            if (EarlierTrip is not { Best: { XpPerHour: { } rate } } pick || _earlierVisitLevel >= level
                || !RatedSwitch.JustOpened(pick, level, _ground.Key))
            {
                return null;
            }

            _earlierVisitLevel = level;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture,
                $"rating-switch: advancing the supply visit from {_ground.Key} at level {level}: {pick.Best.Key} just opened, gain={pick.Gain:P0}"));
            if (BeforeLeaving(session, rate) is { } target)
            {
                _collection = target;
                _context.Facts.CollectBeforeLeaving = target.Ground;
                return CollectTrophy;
            }
        }

        _tripCadence = true;
        CallTrip(session, "rating-switch", "a newly accessible hunt cleared the switching margin");
        return FightStopReason.LogisticsTrip;
    }

    private void ClearCollection()
    {
        _collection = null;
        _context.Facts.CollectBeforeLeaving = null;
    }

    private Collection? BeforeLeaving(IGameSessionView session, double nextRate)
    {
        if (!double.IsFinite(nextRate) || nextRate <= 0 || !_options.TrophyDescent || !_options.LadderQuests
            || _trophyTripTried || _ground.TrophyRoute is not { } lower
            || TrophyInput() is not { KnowsLifestoneRecall: true } input || input.GroundKey != _ground.Key
            || !UrgentRecallRead(session).Payable)
        {
            return null;
        }

        var wanted = AutopilotQuestRule.Want(input);
        foreach (var (quest, hunt) in AutopilotQuestRule.Trophies(input.GroundKey, input.Quests))
        {
            if (hunt.Item?.Wcid is not { } item || !wanted.Contains(item) || !Picks(input.Level).Allows(quest.Key)
                || AsideNow(quest.Key) || quest.Experience is not { Kind: QuestExperienceKind.Fixed, Amount: > 0 } award)
            {
                continue;
            }

            var carriers = AutopilotQuestRule.Carriers(input.GroundKey, input.Quests, [item]);
            // Charge one whole trip for the hand-in. Start with the base reward alone.
            var seconds = (award.Amount.Value * 3600.0 / nextRate) - TripMeanSeconds;
            if (seconds > 0 && carriers.Any(c => lower.Respawn.Slots.Any(slot =>
                slot.Wcid == c.Creature && !_ground.IsWalkable(slot.Cell) && lower.IsWalkable(slot.Cell))))
            {
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture,
                    $"rating-switch: collecting {quest.Key} before departure, {seconds:0}s plus time earned on the approach"));
                return new Collection(_ground.Key, item, hunt.Count ?? 1, _clock + seconds,
                    session.State.Self.Qualities.TotalExperience, award.Amount.Value, nextRate);
            }
        }

        return null;
    }
}
