using System.Globalization;
using Lifestone.Data.Terrain;

namespace Lifestone.WorldWalk;

/// <summary>The world walk's command line (registered in OptionCatalog.WorldWalk.cs).</summary>
internal sealed record WorldWalkOptions
{
    /// <summary>The most walking threads there are: the owner's Light mode.</summary>
    public const int MaxThreads = 4;

    public string Verb { get; private init; } = string.Empty;

    public string Out { get; private init; } = string.Empty;

    public string? Other { get; private init; }

    public string? CensusRun { get; private init; }

    public string? GraphRun { get; private init; }

    public string? WalksRun { get; private init; }

    public string? OracleRun { get; private init; }

    public int Threads { get; private init; } = MaxThreads;

    public int Seed { get; private init; } = 1;

    public int Sample { get; private init; } = 100;

    public IReadOnlyList<LandblockCoord>? Landblocks { get; private init; }

    public string? DatDir { get; private init; }

    public string? WorldSql { get; private init; }

    /// <summary>M7 maps, spots: the fight simulator's kills file (<c>fight-sim kills</c>).</summary>
    public string? Kills { get; private init; }

    /// <summary>M7 maps, spots: the fight simulator's packs file (<c>fight-sim packs</c>), or null to judge every mixed pack by the share rule.</summary>
    public string? Packs { get; private init; }

    /// <summary>spots: <c>--rating-sheet=FILE</c>, her <c>sheet.json</c>: her numbers come from the rating (<see cref="SpotRated"/>) in place of <see cref="Kills"/> and <see cref="Packs"/>; needs <see cref="DatDir"/>.</summary>
    public string? RatingSheet { get; private init; }

    /// <summary>The character sheet used to simulate the healed fights, for live recovery and pull rules.</summary>
    public string? SessionSheet { get; private init; }

    /// <summary>spots with <see cref="RatingSheet"/>: <c>--rated-kills-out=FILE</c>, where her rated numbers are written in the kills file's shape, for dungeon-fit's report.</summary>
    public string? RatedKillsOut { get; private init; }

    /// <summary>
    /// spots with <see cref="RatingSheet"/>: <c>--death-bar=P</c>, the death chance at or under which a pack is one she survives. The default is the simulator's healed bar, one fight in 100 not won
    /// (<c>tools/fight-sim/Kills.cs</c>, <c>HealedBar</c>), so a rated ranking and a simulated one are judged alike.
    /// </summary>
    public double DeathBar { get; private init; } = 0.01;

    /// <summary>spots: <c>--pack-reach=line|rooms</c>, which woken or called creatures a pack counts (<see cref="Lifestone.Client.Session.Grounds.Maps.PackReachRule"/>); line by default.</summary>
    public Lifestone.Client.Session.Grounds.Maps.PackReachRule PackReach { get; private init; } = Lifestone.Client.Session.Grounds.Maps.PackReachRule.Line;

    /// <summary>dungeon-fit, spots: the folder the ranking goes to, the maps run left as it is (null: each map is written back with its spots, as before).</summary>
    public string? SpotsOut { get; private init; }

    /// <summary><c>--tours-out=DIR</c>, for tours: where each ground's picture goes.</summary>
    public string? ToursOut { get; private init; }

    /// <summary><c>--tours-ground=PATH</c>, for tours: the generated grounds to draw in place of the catalogue's (a profile file, a ground's folder, or a folder of them).</summary>
    public string? ToursGround { get; private init; }

    /// <summary>dungeon-fit, spots with <see cref="SpotsOut"/>: the pictures of this many best open dungeons.</summary>
    public int SvgTop { get; private init; } = 25;

    /// <summary>dungeon-fit, spots: the level to rank her at in place of the kills file's (null: the file's).</summary>
    public int? Level { get; private init; }

    /// <summary>dungeon-fit, spots: the quests whose portals let her through, in place of the kills file's (null: the file's).</summary>
    public IReadOnlySet<string>? Quests { get; private init; }

    /// <summary>dungeon-fit, spots: <c>--pace=STAND,PAUSE,SHARE</c>, the seconds a kill between kills where she stands, the pause before each walk of a round, and her speed on a walk as a share of her run, in place of the live measure (<c>SpotPace.MeasuredLive</c>); <c>--pace=0,0,1</c> for none.</summary>
    public Lifestone.Client.Session.Grounds.Maps.SpotPace? Pace { get; private init; }

    /// <summary>dungeon-fit, spots: <c>--route=FILE</c>, a route's leg list to check in place of the ranking (<c>SpotRouteRun</c>, docs/dungeon-fit.md, "Routes").</summary>
    public string? Route { get; private init; }

    /// <summary>dungeon-fit, spots with <see cref="Route"/>: the folder the route's report goes to.</summary>
    public string? RouteOut { get; private init; }

    /// <summary>dungeon-fit, spots: her Lockpick as ACE reads it, or null when untrained; the doors of the ranking and of a route open to it.</summary>
    public int? Lockpick { get; private init; }

    /// <summary>dungeon-fit, spots: the pick's LockpickMod (default 0: a Plain pick, weenie 513).</summary>
    public int PickBonus { get; private init; }

    /// <summary>dungeon-fit, spots: her tries at one lock (default 20: a Plain pick's uses, weenie 513 Structure).</summary>
    public int LockTries { get; private init; } = 20;

    /// <summary>dungeon-fit, spots with <see cref="Route"/>: the travel file (<c>travel-routes.json</c>) a leg may name its way in from.</summary>
    public string? TravelFile { get; private init; }

    /// <summary>dungeon-fit, spots: her sheet (<c>sheet.json</c>, the simulator's <c>her</c>): the keys she holds, and, with <see cref="Route"/>, what a trap plate's cost to her reads (her Magic Defense, vitals and buffs).</summary>
    public string? Sheet { get; private init; }

    public string? Trace { get; private init; }

    public string? Routes { get; private init; }

    public bool IgnoreClimb { get; private init; }

    public bool PredictiveSteering { get; private init; }

    /// <summary><c>--pilot=on|off</c> (default on): the room legs are piloted by the ghost of the walker's body (docs/wayfinding.md, "The ghost pilot").</summary>
    public bool Pilot { get; private init; } = true;

    public string? TraceLeg { get; private init; }

    /// <summary>Parses the arguments.</summary>
    /// <returns>The options; a bad argument throws <see cref="ArgumentException"/> with its name.</returns>
    public static WorldWalkOptions Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0 || args[0] is not ("census" or "pilot" or "graph" or "walks" or "oracle" or "detour" or "rooms" or "long" or "places" or "moves" or "maps" or "spots" or "tours" or "map" or "compare"))
        {
            throw new ArgumentException("the first argument is the verb: census, pilot, graph, walks, oracle, detour, rooms, long, places, moves, maps, spots, tours, map or compare");
        }

        var o = new WorldWalkOptions { Verb = args[0] };
        foreach (var arg in args.Skip(1))
        {
            var eq = arg.IndexOf('=', StringComparison.Ordinal);
            var name = eq < 0 ? arg : arg[..eq];
            var value = eq < 0 ? string.Empty : arg[(eq + 1)..];
            switch (name)
            {
                case "--out":
                    o = o with { Out = value };
                    break;
                case "--other":
                    o = o with { Other = value };
                    break;
                case "--census":
                    o = o with { CensusRun = value };
                    break;
                case "--graph":
                    o = o with { GraphRun = value };
                    break;
                case "--walks":
                    o = o with { WalksRun = value };
                    break;
                case "--oracle":
                    o = o with { OracleRun = value };
                    break;
                case "--threads":
                    var threads = int.Parse(value, CultureInfo.InvariantCulture);
                    if (threads is < 1 or > MaxThreads)
                    {
                        throw new ArgumentException($"--threads is 1 to {MaxThreads}: the owner's Light mode has no heavier setting");
                    }

                    o = o with { Threads = threads };
                    break;
                case "--pick-seed":
                    o = o with { Seed = int.Parse(value, CultureInfo.InvariantCulture) };
                    break;
                case "--sample":
                    o = o with { Sample = int.Parse(value, CultureInfo.InvariantCulture) };
                    break;
                case "--landblocks":
                    o = o with { Landblocks = value.Split(',').Select(ParseLandblock).ToArray() };
                    break;
                case "--routes":
                    o = o with { Routes = value };
                    break;
                case "--trace":
                    o = o with { Trace = value };
                    break;
                case "--kills":
                    o = o with { Kills = value };
                    break;
                case "--packs":
                    o = o with { Packs = value };
                    break;
                case "--rating-sheet":
                    o = o with { RatingSheet = value };
                    break;
                case "--session-sheet":
                    o = o with { SessionSheet = value };
                    break;
                case "--rated-kills-out":
                    o = o with { RatedKillsOut = value };
                    break;
                case "--death-bar":
                    o = o with { DeathBar = double.Parse(value, CultureInfo.InvariantCulture) is var bar and > 0 and < 1 ? bar : throw new ArgumentException("--death-bar is more than 0 and less than 1") };
                    break;
                case "--pack-reach":
                    o = o with { PackReach = value switch { "line" => Lifestone.Client.Session.Grounds.Maps.PackReachRule.Line, "rooms" => Lifestone.Client.Session.Grounds.Maps.PackReachRule.Rooms, _ => throw new ArgumentException("--pack-reach is line or rooms") } };
                    break;
                case "--spots-out":
                    o = o with { SpotsOut = value };
                    break;
                case "--tours-out":
                    o = o with { ToursOut = value };
                    break;
                case "--tours-ground":
                    o = o with { ToursGround = value.Length > 0 ? value : throw new ArgumentException("--tours-ground needs a path (--tours-ground=PATH)") };
                    break;
                case "--svg-top":
                    o = o with { SvgTop = int.Parse(value, CultureInfo.InvariantCulture) };
                    break;
                case "--level":
                    o = o with { Level = int.Parse(value, CultureInfo.InvariantCulture) };
                    break;
                case "--quests":
                    o = o with { Quests = value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase) };
                    break;
                case "--pace":
                    var pace = value.Split(',');
                    if (pace.Length != 3 || !double.TryParse(pace[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var stand) || !double.TryParse(pace[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var pause)
                        || !double.TryParse(pace[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var share) || stand < 0 || pause < 0 || share <= 0 || share > 1)
                    {
                        throw new ArgumentException("--pace is STAND,PAUSE,SHARE: two numbers of seconds, 0 or more, and a share of her run speed, above 0 and at most 1");
                    }

                    o = o with { Pace = new Lifestone.Client.Session.Grounds.Maps.SpotPace(stand, pause, share) };
                    break;
                case "--route":
                    o = o with { Route = value };
                    break;
                case "--route-out":
                    o = o with { RouteOut = value };
                    break;
                case "--lockpick":
                    o = o with { Lockpick = value == "untrained" ? null : int.Parse(value, CultureInfo.InvariantCulture) };
                    break;
                case "--pick-bonus":
                    o = o with { PickBonus = int.Parse(value, CultureInfo.InvariantCulture) };
                    break;
                case "--lock-tries":
                    o = o with { LockTries = int.Parse(value, CultureInfo.InvariantCulture) is var tries and > 0 ? tries : throw new ArgumentException("--lock-tries is 1 or more") };
                    break;
                case "--travel-file":
                    o = o with { TravelFile = value };
                    break;
                case "--sheet":
                    o = o with { Sheet = value };
                    break;
                case "--world-sql":
                    o = o with { WorldSql = value };
                    break;
                case "--dat-dir":
                    o = o with { DatDir = value };
                    break;
                case "--ignore-climb":
                    o = o with { IgnoreClimb = value switch { "on" => true, "off" => false, _ => throw new ArgumentException("--ignore-climb is on or off") } };
                    break;
                case "--pilot":
                    o = o with { Pilot = value switch { "on" => true, "off" => false, _ => throw new ArgumentException("--pilot is on or off") } };
                    break;
                case "--predictive":
                    o = o with { PredictiveSteering = value switch { "on" => true, "off" => false, _ => throw new ArgumentException("--predictive is on or off") } };
                    break;
                case "--trace-leg":
                    o = o with { TraceLeg = value.Contains('-', StringComparison.Ordinal) ? value.ToUpperInvariant() : throw new ArgumentException("--trace-leg is FROM-TO, the cells' low words in hex (0109-0105)") };
                    break;
                default:
                    throw new ArgumentException($"unknown option {name}");
            }
        }

        return o.Out.Length == 0 ? throw new ArgumentException("--out=DIR is required") : o;
    }

    private static LandblockCoord ParseLandblock(string text)
    {
        var id = ushort.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new LandblockCoord((byte)(id >> 8), (byte)id);
    }
}
