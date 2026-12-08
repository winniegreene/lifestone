using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// A creature with no clear line and no walk toward one is set aside (docs/session.md section 31, "The clear-line pick and the wall shots"). The pick skips a creature behind a wall and asks the walk for a leg; when the tour holds
/// instead, the same creature is picked and skipped again a second later. After <see cref="LinelessHoldsBeforeSetAside"/> such picks in a row it is out of the pick for <see cref="WallBlockSeconds"/>, logged by name.
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>The picks in a row that find a creature with no clear line and end in a hold before it is set aside (Lifestone's own bound).</summary>
    public const int LinelessHoldsBeforeSetAside = 3;

    private readonly Dictionary<uint, int> _linelessHolds = [];
    private readonly Dictionary<uint, double> _linelessUntil = [];
    private readonly List<uint> _blockedThisPick = [];
    private readonly List<uint> _linelessScratch = [];
    private readonly List<uint> _linelessDropped = [];

    /// <summary>The creatures set aside now for having no line and no walk toward one (guid to the clock they are let back at), for the tests.</summary>
    internal IReadOnlyDictionary<uint, double> LinelessSetAside => _linelessUntil;

    /// <summary>
    /// The walk answered the pick's ask (<paramref name="why"/>): a hold after a pick that found only creatures with no line counts one for each of them, and the count's bound sets them aside; anything else (a leg, a pick of
    /// another kind) ends every count.
    /// </summary>
    private void NoteLinelessHold(IGameSessionView session, double clock, string why, bool holding)
    {
        if (why != NoClearLine || !holding || _blockedThisPick.Count == 0)
        {
            _linelessHolds.Clear();
            return;
        }

        _linelessScratch.Clear();
        foreach (var guid in _blockedThisPick)
        {
            var count = _linelessHolds.GetValueOrDefault(guid) + 1;
            if (count < LinelessHoldsBeforeSetAside)
            {
                _linelessScratch.Add(guid);
                _linelessHolds[guid] = count;
                continue;
            }

            _linelessUntil[guid] = clock + WallBlockSeconds;
            var name = session.State.Objects.TryGet(guid, out var creature) ? creature.Name : "unknown";
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"set aside: 0x{guid:X8} ({name}) had no clear line in {count} picks in a row and the walk held each time (no leg toward a line): out of the pick for {WallBlockSeconds:0} s (m6-lineless-target)"));
        }

        if (_linelessHolds.Count > _linelessScratch.Count)
        {
            // a creature not in this pick's blocked set: its run of picks is broken
            foreach (var guid in _linelessHolds.Keys)
            {
                if (!_linelessScratch.Contains(guid))
                {
                    _linelessDropped.Add(guid);
                }
            }

            foreach (var guid in _linelessDropped)
            {
                _linelessHolds.Remove(guid);
            }

            _linelessDropped.Clear();
        }
    }

    /// <summary>Adds the creatures set aside to <see cref="_pickExcluded"/> and lets back the ones whose time is up or that are gone.</summary>
    private void ExcludeLineless(IGameSessionView session, double clock)
    {
        if (_linelessUntil.Count == 0)
        {
            return;
        }

        _linelessScratch.Clear();
        foreach (var (guid, until) in _linelessUntil)
        {
            if (clock >= until || TargetGone(session.State.Objects, guid))
            {
                _linelessScratch.Add(guid);
            }
            else
            {
                _pickExcluded.Add(guid);
            }
        }

        foreach (var guid in _linelessScratch)
        {
            _linelessUntil.Remove(guid);
            _log.Info(LogCategory, $"set aside: 0x{guid:X8} is back in the pick (its {WallBlockSeconds:0} s are up or it is gone) (m6-lineless-target)");
        }
    }
}
