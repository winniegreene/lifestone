using System.Collections.Generic;
using System.IO;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Options;
using Lifestone.Game.Core;
using Lifestone.Game.Diagnostics;

namespace Lifestone.Game.Sessions;

/// <summary>
/// <c>--autopilot-land-graph</c> in the game (docs/wayfinding.md, "The land graph"): reads the world routes file and hands it to the client library, whose leg planners then walk by it. Called in <c>Main._Ready</c> before any
/// leg plans. A missing file or one of another tile version throws by name: a run asked to walk by the land graph does not start without it.
/// </summary>
public static class LandGraphHost
{
    private const string LogCategory = "autopilot";

    /// <summary>Reads the file the arguments name and supplies it; does nothing without the option.</summary>
    /// <param name="arguments">The game's user arguments.</param>
    public static void Supply(IEnumerable<string> arguments)
    {
        if (LandGraph.Given(CommandLineArgument.ParseAll(arguments)) is not { } given)
        {
            return;
        }

        var path = Path.GetFullPath(given);
        using var file = File.Exists(path) ? File.OpenRead(path) : null;
        var routes = LandGraph.Load(given, file);
        LandGraph.Supply(routes);
        Log.Info(LogCategory, $"autopilot: the land graph from '{given}': tile version {routes.TileVersion}, {routes.Components} components");
    }
}
