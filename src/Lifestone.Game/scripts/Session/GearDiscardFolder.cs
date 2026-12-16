using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Game.Sessions;

/// <summary>
/// The gear keep's discard lists in <c>gear-discards.log</c> and the full record of her pieces in <c>gear-ledger.json</c>, beside the session's <c>lifestone.log</c> (docs/rating.md, "The gear keep"): the host writes them, as the client does no file I/O. The first list of a process moves
/// the last run's file to <c>gear-discards.1.log</c>, as the log itself rolls.
/// </summary>
/// <param name="directory">The log folder.</param>
internal sealed class GearDiscardFolder(string directory) : IGearDiscardFiles
{
    private readonly object _gate = new();
    private bool _started;

    /// <inheritdoc/>
    public string Append(string text)
    {
        lock (_gate)
        {
            System.IO.Directory.CreateDirectory(directory);
            var path = System.IO.Path.Combine(directory, "gear-discards.log");
            if (!_started && System.IO.File.Exists(path))
            {
                System.IO.File.Move(path, System.IO.Path.Combine(directory, "gear-discards.1.log"), overwrite: true);
            }

            _started = true;
            System.IO.File.AppendAllText(path, text);
            return path;
        }
    }

    /// <inheritdoc/>
    public string? WriteLedger(string json)
    {
        lock (_gate)
        {
            System.IO.Directory.CreateDirectory(directory);
            var path = System.IO.Path.Combine(directory, GearLedger.FileName);
            var next = path + ".tmp";
            System.IO.File.WriteAllText(next, json);
            System.IO.File.Move(next, path, overwrite: true); // a reader never sees half a record
            return path;
        }
    }
}
