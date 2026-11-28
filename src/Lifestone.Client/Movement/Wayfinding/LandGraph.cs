using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// The world's land as a whole for the live walks: the world routes file a host loads at its start from <c>--autopilot-land-graph</c> (docs/wayfinding.md, "The land graph"), which every leg's planner then reads
/// (<see cref="Session.Scenarios.Journey.JourneyLegPlanner.Land"/>). A missing file or one of another tile version is refused by name; the run does not start without the graph it was asked to walk by.
/// </summary>
public static class LandGraph
{
    /// <summary>The option that names the file.</summary>
    public const string Option = "--autopilot-land-graph";

    private static WorldRoutes? _routes;

    /// <summary>The graph the host supplied; null: none, and a walk knows only the attached tiles.</summary>
    public static WorldRoutes? Routes => Volatile.Read(ref _routes);

    /// <summary>The file the option names, the last one given (<see cref="AutopilotHostOptions.LandGraphFile"/>); null without the option.</summary>
    /// <param name="arguments">The parsed arguments.</param>
    /// <exception cref="InvalidDataException">The option is given with no path.</exception>
    public static string? Given(IEnumerable<CommandLineArgument> arguments)
    {
        var host = AutopilotHostOptions.FromArguments(arguments.Where(a => a.Name == Option));
        return host.Errors.Count > 0 ? throw new InvalidDataException(host.Errors[0]) : host.LandGraphFile;
    }

    /// <summary>Reads the file the host opened; <paramref name="file"/> is null when there is no file at <paramref name="path"/>.</summary>
    /// <param name="path">The path as given, for the refusal.</param>
    /// <param name="file">The file, read from the start; null: not there.</param>
    /// <exception cref="InvalidDataException">No file, another format, or another tile version (<see cref="NavMap.TileVersion"/>), each named.</exception>
    public static WorldRoutes Load(string path, Stream? file)
    {
        if (file is null)
        {
            throw new InvalidDataException($"{Option}: no file '{path}': build it with the world walk's graph verb (docs/world-walk.md), which writes world-routes.bin");
        }

        try
        {
            return WorldRoutes.Load(file);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException)
        {
            throw new InvalidDataException($"{Option}: '{path}': {e.Message}", e);
        }
    }

    /// <summary>Sets the graph every later leg plans with; the hosts call it once at their start.</summary>
    /// <param name="routes">The graph, or null for none.</param>
    public static void Supply(WorldRoutes? routes) => Volatile.Write(ref _routes, routes);
}
