using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Grounds;
using Lifestone.Game.Core;
using Lifestone.Game.Diagnostics;

namespace Lifestone.Game.Sessions;

/// <summary>
/// <c>--autopilot-grounds-dir</c> in the game (docs/session.md section 217.6): reads the generated grounds' files, one folder a ground (the profile, its proof and its travel overlay), and hands them to the client library, which
/// takes only those whose proof stands. Called first in <c>Main._Ready</c>, before anything reads the grounds. A folder that is not there, or grounds already read, throws: a run asked to hunt generated grounds does not
/// start without them.
/// </summary>
public static class GeneratedGroundsHost
{
    private const string LogCategory = "autopilot";

    /// <summary>Reads the folder the arguments name and supplies its grounds; does nothing without the option.</summary>
    /// <param name="arguments">The game's user arguments.</param>
    public static void Supply(IEnumerable<string> arguments)
    {
        var given = CommandLineArgument.ParseAll(arguments).Where(a => a.Name == GeneratedGrounds.Option).Select(a => a.Value).LastOrDefault();
        if (given is not { Length: > 0 })
        {
            return;
        }

        var folder = Path.GetFullPath(given.Trim());
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"{GeneratedGrounds.Option}: no folder '{given}'");
        }

        var files = new List<GeneratedGroundFiles>();
        foreach (var dir in Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal))
        {
            var key = Path.GetFileName(dir);
            string? Text(string extension) => Path.Combine(dir, key + extension) is var path && File.Exists(path) ? File.ReadAllText(path) : null;
            if (Text(".json") is { } profile)
            {
                files.Add(new GeneratedGroundFiles(key, profile, Text(".proof.json"), Text(".travel.json")));
            }
        }

        GeneratedGrounds.Supply(files);
        var refused = GeneratedGrounds.Refused;
        Log.Info(LogCategory, $"autopilot: generated grounds from '{given}': {files.Count} read, {files.Count - refused.Count} taken{(refused.Count == 0 ? string.Empty : "; refused: " + string.Join("; ", refused.Select(r => r.Key + ": " + r.Value)))}");
    }
}