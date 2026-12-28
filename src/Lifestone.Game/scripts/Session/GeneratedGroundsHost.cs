using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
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
    internal static Func<IReadOnlyList<GeneratedGroundFiles>>? Read { get; private set; }

    /// <summary>Loads explicitly supplied folders or the character’s ready grounds on disk.</summary>
    /// <param name="arguments">The game's user arguments.</param>
    public static void Supply(IEnumerable<string> arguments)
    {
        var parsed = CommandLineArgument.ParseAll(arguments).ToArray();
        var given = parsed.Where(a => a.Name == GeneratedGrounds.Option).Select(a => a.Value).LastOrDefault();
        var character = parsed.LastOrDefault(a => a.Name == "--autopilot-climber").Value?.Trim() ?? AutopilotOptions.LadderCharacter;
        var local = Godot.ProjectSettings.GlobalizePath("user://grounds");
        var ready = Path.GetFullPath(Path.Combine(Godot.ProjectSettings.GlobalizePath("res://"), "..", "..", "cache", "auto-ground", "ready"));
        Read = () => GeneratedGrounds.Discover(given, character, [local, ready], Directory.Exists,
            Directory.EnumerateDirectories, path => File.Exists(path) ? File.ReadAllText(path) : null);
        var files = Read();
        if (files.Count == 0 && string.IsNullOrWhiteSpace(given))
        {
            return;
        }

        GeneratedGrounds.Supply(files);
        var refused = GeneratedGrounds.Refused;
        Log.Info(LogCategory, $"autopilot: generated grounds and places from '{given}': {files.Count} read, {files.Count - refused.Count} taken ({GeneratedGrounds.Places.Count} of them places){(refused.Count == 0 ? string.Empty : "; refused: " + string.Join("; ", refused.Select(r => r.Key + ": " + r.Value)))}");
    }
}
