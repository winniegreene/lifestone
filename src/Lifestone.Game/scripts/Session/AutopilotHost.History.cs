using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Threading;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Hosting;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

public sealed partial class AutopilotHost
{
    private bool _historyStarted;
    private SprintHistory? _history;
    private HistoryWriter? _historyWriter;

    private void TickHistory(IGameSessionView session)
    {
        try
        {
            if (!_historyStarted)
            {
                _historyStarted = true;
                if (Environment.GetEnvironmentVariable("LIFESTONE_SPRINT_HISTORY") is { Length: > 0 } root &&
                    Guid.TryParseExact(Environment.GetEnvironmentVariable("LIFESTONE_SPRINT_ID"), "N", out var id))
                {
                    _historyWriter = new HistoryWriter(root);
                    _history = new SprintHistory(id.ToString("N"), _steerClientStarted.ToUnixTimeMilliseconds(), SteerBuild, _historyWriter.Submit);
                }
            }

            _history?.Tick(session, _logic, _selection?.LatestReport, _steerTimers(), _desk?.CurrentOverlay, _steerPriorFrameMs);
        }
        catch (Exception e) when (LegFaultGuard.Guards(e))
        {
            Log.Error(LogCategory, $"sprint history: sample failed, play continues: {e.Message}");
        }
    }

    private void CloseHistory()
    {
        _history?.Close("shutdown");
        _historyWriter?.Dispose();
        _history = null;
        _historyWriter = null;
    }

    // One bounded writer. The game never waits for a slow disk during play.
    private sealed class HistoryWriter : IDisposable
    {
        private readonly BlockingCollection<SprintRecord> _records = new(2048);
        private readonly Thread _thread;
        private readonly string _root;
        private int _dropped;

        public HistoryWriter(string root)
        {
            _root = root;
            _thread = new Thread(Work) { IsBackground = true, Name = "Sprint history", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        public void Submit(SprintRecord row)
        {
            if (!_records.TryAdd(row))
            {
                Interlocked.Increment(ref _dropped);
            }
        }

        private void Work()
        {
            foreach (var row in _records.GetConsumingEnumerable())
            {
                try
                {
                    var folder = Path.Combine(_root, row.Guid.ToString("X8", CultureInfo.InvariantCulture));
                    var json = row.Encode();
                    Directory.CreateDirectory(folder);
                    var stem = string.Create(CultureInfo.InvariantCulture, $"{row.Boot}-{row.Seq:D8}");
                    if (row.Kind == "snapshot")
                    {
                        var path = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"level-{row.Level:D3}"), $"client-{stem}.json");
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        File.WriteAllText(path + ".tmp", json);
                        File.Move(path + ".tmp", path);
                    }
                    else
                    {
                        File.AppendAllText(Path.Combine(folder, "events.ndjson"), json + "\n");
                    }
                }
                catch (Exception e) when (LegFaultGuard.Guards(e))
                {
                    Interlocked.Increment(ref _dropped);
                    Log.Error(LogCategory, $"sprint history: record {row.Seq} failed: {e.Message}");
                }
            }
        }

        public void Dispose()
        {
            _records.CompleteAdding();
            var drained = _thread.Join(TimeSpan.FromSeconds(3));
            if (!drained || _dropped != 0)
            {
                Log.Error(LogCategory, $"sprint history: dropped={_dropped} queued={_records.Count} drained={drained}");
            }

            if (drained)
            {
                _records.Dispose();
            }
        }
    }
}
