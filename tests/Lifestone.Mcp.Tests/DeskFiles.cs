using Lifestone.Mcp.Run;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The tests' side of the desk's files. A file just moved into the inbox can be held for a moment by another process on the machine
/// (a scanner opening new files), so the tests read and remove it the way the server reads the desk's files: shared, and tried again
/// on a sharing violation, with the server's own tries and pause (<see cref="RunFolder.ReadTries"/>, <see cref="RunFolder.ReadRetryMilliseconds"/>).
/// Any other failure, and the last try's, is thrown.
/// </summary>
internal static class DeskFiles
{
    /// <summary>A file's bytes, read shared.</summary>
    public static async Task<byte[]> ReadAsync(string path, CancellationToken cancel)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var copy = new MemoryStream();
                await stream.CopyToAsync(copy, cancel);
                return copy.ToArray();
            }
            catch (IOException) when (attempt < RunFolder.ReadTries && File.Exists(path))
            {
                await Task.Delay(RunFolder.ReadRetryMilliseconds, cancel);
            }
        }
    }

    /// <summary>Removes a file the test has answered.</summary>
    public static async Task DeleteAsync(string path, CancellationToken cancel)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Delete(path);
                return;
            }
            catch (IOException) when (attempt < RunFolder.ReadTries)
            {
                await Task.Delay(RunFolder.ReadRetryMilliseconds, cancel);
            }
        }
    }
}
