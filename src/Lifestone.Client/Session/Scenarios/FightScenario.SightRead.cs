using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 sprint (<c>m6-sight-one-read</c>; docs/session.md section 127). The sight check (<see cref="SightDropsWalk"/>) dropped a tour leg for a creature in range with a clear line, and the pick in the next frame
/// (<see cref="Choose"/>) read that creature's line again and found it blocked, so the tour walked on: a stop and a restart, 24, 15, 2 and 1 chains in runs 6, 9, 10 and 11 (run 6, 2026-11-19 22:26:28.454 UTC: the sight saw
/// 0x800022DA clear, and 16 ms later the pick logged <c>blocked: no clear line to 0x800022DA (pick 1)</c> and walked a new leg; the same 0.5 s later, three times). The two reads are one pure sweep
/// (<see cref="GameFightWalk.ClearLine"/>) over inputs either frame may change: her position is the server's last word on it (<see cref="Contracts.SelfState.Position"/>: ACE answers each MoveToState and AutonomousPosition
/// it applies with an UpdatePosition, <c>Player.UpdatePlayerPosition</c>, Player_Tick.cs 506-516 @95ef426d), and a creature's place is its drawn body, the server's report or a movement order's place
/// (<see cref="Contracts.LivePositions"/>). Which input moved in those chains is not in the logs (neither read writes its ends). Now one read decides both: the sight's verdicts (the creature it found clear, and the nearer ones it read blocked) are the pick's for the fight step right after the drop; the
/// pick reads afresh only a creature the sight did not read. The sight also takes the pick's own exclusion of a kill still in its grace, so it drops no walk for a creature the pick would leave out. A pick that runs
/// later (a stance hold, a loot step or a buff refresh came first) reads afresh: the world has moved on.
/// </summary>
public sealed partial class FightScenario
{
    private uint _sightSaw;
    private long _sightSawStep = -1;
    private long _fightSteps;
    private readonly List<uint> _sightBlocked = [];

    /// <summary>The picks the sight's own read decided (<c>m6-sight-one-read</c>; report-only count).</summary>
    public int SightPicks { get; private set; }

    /// <summary>The creature the sight dropped the walk for in the fight step just before this one, or 0 (none, or an older one); the read is spent either way. <paramref name="unused"/>: this pick takes no line from it (an attacker was chosen, or the tour leaves the storey and the pick's filter is not the sight's).</summary>
    private uint TakeSightRead(bool unused)
    {
        var saw = _sightSaw != 0 && _sightSawStep == _fightSteps - 1 && !unused ? _sightSaw : 0u;
        (_sightSaw, _sightSawStep) = (0, -1);
        return saw;
    }

    /// <summary>True when the sight's read (<paramref name="sightSaw"/> not 0) holds a verdict on <paramref name="guid"/>'s line: <paramref name="clear"/> for the creature it found clear, false for one it read blocked.</summary>
    private bool SightReadSays(uint sightSaw, uint guid, out bool clear)
    {
        clear = sightSaw != 0 && guid == sightSaw;
        return clear || (sightSaw != 0 && _sightBlocked.Contains(guid));
    }

    /// <summary>The pick took the sight's creature on the sight's own read: counted and logged (a line a pick, once a drop).</summary>
    private void NoteSightPick(uint guid)
    {
        SightPicks++;
        _log.Info(LogCategory, $"sight: the pick takes 0x{guid:X8} on the sight's own read of its line, the read the walk was dropped on (one read decides both; sight picks {SightPicks}; m6-sight-one-read)");
    }
}
