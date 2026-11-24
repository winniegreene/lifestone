using System.Diagnostics;
using System.Globalization;
using ACE.Entity;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Entity.Actions;
using ACE.Server.Entity.Chess;
using ACE.Server.Managers;
using ACE.Server.Mods;
using ACE.Server.Network.GameEvent.Events;

namespace Lifestone.ServerMod;

/// <summary>
/// Fills ACE's two chess gaps (<see cref="ChessEndRules"/> holds the why and the flag): a mated side's game ends, and a finished game leaves the game mode. ACE's public API only, no patching.
/// </summary>
/// <remarks>
/// <para>A zero-delay <see cref="DelayAction"/> that arms itself again each pass, as <see cref="ArrivalGuard"/> does, so it runs in the world loop's <c>DelayManager</c> stage, before the landblocks' tick that runs each
/// board's <c>ChessMatch.Update</c> (the board's <c>Heartbeat</c>, WorldObjects/Game.cs:285-291). Each pass looks at the online players' matches: a settled position (<see cref="ChessEndRules.Settled"/>, a player or
/// ACE's AI to move) is tested once with ACE's own full mate test (<c>ChessLogic.InCheckmate(color, true)</c>), and a mate calls ACE's own <c>ChessMatch.Finish</c> for the other colour, which sends GameOver, counts
/// the game and the ranks and removes the pieces. A player who left a game with its count up gets GameOver(0, -2) <see cref="ChessEndRules.ExitDelaySeconds"/> later.</para>
/// <para>Runs on the world thread. An exception would take the world loop down, so it is caught, logged and ends the guard.</para>
/// </remarks>
internal sealed class ChessEndGuard
{
    private readonly ChessEndRules rules = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private volatile bool stopped;

    private ChessEndGuard()
    {
    }

    /// <summary>Starts the guard unless <see cref="ChessEndRules.EnvironmentVariable"/> turns it off; one line says which. Null when off.</summary>
    public static ChessEndGuard? Start()
    {
        var value = Environment.GetEnvironmentVariable(ChessEndRules.EnvironmentVariable);
        if (!ChessEndRules.IsOn(value))
        {
            ModManager.Log($"{ModLog.ChessEnd}off ({ChessEndRules.EnvironmentVariable}={ChessEndRules.Off}): ACE's chess never ends a game on a player's mate and never leaves the game mode", ModManager.LogLevel.Warn);
            return null;
        }

        var guard = new ChessEndGuard();
        ModManager.Log($"{ModLog.ChessEnd}on: a mated player's game ends, and a finished game leaves the game mode {ChessEndRules.ExitDelaySeconds.ToString(CultureInfo.InvariantCulture)} s later ({ChessEndRules.EnvironmentVariable}={ChessEndRules.Off} restores ACE's)");
        guard.Arm();
        return guard;
    }

    /// <summary>Stops arming; the pass in flight is the last.</summary>
    public void Stop() => stopped = true;

    private void Arm() => WorldManager.DelayManager.EnqueueAction(new Pass(this));

    private void Step()
    {
        try
        {
            if (PlayerManager.GetOnlineCount() > 0)
            {
                Look();
            }

            if (!stopped)
            {
                Arm();
            }
        }
        catch (Exception e)
        {
            stopped = true;
            ModManager.Log($"{ModLog.ChessEnd}failed and stopped, so ACE's own chess stands: {e}", ModManager.LogLevel.Error);
        }
    }

    private void Look()
    {
        var now = clock.Elapsed.TotalSeconds;
        var online = PlayerManager.GetAllOnline();
        var boards = new HashSet<uint>();
        foreach (var player in online)
        {
            var guid = player.Guid.Full;
            var games = player.GetProperty(PropertyInt.ChessTotalGames) ?? 0;
            if (player.ChessMatch is not { } match)
            {
                if (rules.OutOfGame(guid, games, now))
                {
                    ModManager.Log(string.Create(CultureInfo.InvariantCulture, $"{ModLog.ChessEnd}{player.Name}'s game ended with a result: the game mode ends in {ChessEndRules.ExitDelaySeconds} s"));
                }

                continue;
            }

            var board = match.ChessBoard.Guid.Full;
            rules.InGame(guid, board, games);
            if (boards.Add(board))
            {
                EndOnMate(match, board);
            }
        }

        foreach (var (who, board) in rules.Due(now))
        {
            if (PlayerManager.GetOnlinePlayer(who) is { ChessMatch: null } player)
            {
                player.Session.Network.EnqueueSend(new GameEventGameOver(player.Session, new ObjectGuid(0), ChessEndRules.EndGameWinner));
                ModManager.Log(string.Create(CultureInfo.InvariantCulture, $"{ModLog.ChessEnd}{player.Name}: GameOver(0, {ChessEndRules.EndGameWinner}) after the game on 0x{board:X8}"));
            }
        }

        rules.Keep(online.Select(p => p.Guid.Full).ToList(), boards);
    }

    private void EndOnMate(ChessMatch match, uint board)
    {
        var turn = match.Logic.Turn;
        var side = match.Sides[(int)turn];
        if (side is null)
        {
            return;
        }

        var settled = ChessEndRules.Settled(side.IsAi(), Phase(match), match.WaitingForMotion, match.Actions.Count);
        if (!rules.ShouldTest(board, match.Log.Count, match.State == ChessState.InProgress, settled))
        {
            return;
        }

        if (!match.Logic.InCheckmate(turn, true))
        {
            return;
        }

        var winner = ChessEndRules.Winner((int)turn);
        ModManager.Log(string.Create(CultureInfo.InvariantCulture, $"{ModLog.ChessEnd}{turn} is mated on 0x{board:X8} after {match.Log.Count} moves: the game ends, winner {winner}"));
        match.Finish(winner);
    }

    private static ChessEndRules.AiPhase Phase(ChessMatch match) => match.AiState switch
    {
        ChessAiState.None => ChessEndRules.AiPhase.Idle,
        ChessAiState.WaitingToStart => ChessEndRules.AiPhase.ToStart,
        ChessAiState.WaitingForFinish => match.AiFuture?.Result == ChessMoveResult.NoMoveResult ? ChessEndRules.AiPhase.NoMove : ChessEndRules.AiPhase.Moved,
        _ => ChessEndRules.AiPhase.Working,
    };

    /// <summary>One pass: a zero-delay action in the DelayManager stage, between the ActionQueue stage and the landblocks' tick.</summary>
    private sealed class Pass(ChessEndGuard guard) : DelayAction(0)
    {
        public override Tuple<IActor, IAction> Act()
        {
            guard.Step();
            return base.Act();
        }
    }
}
