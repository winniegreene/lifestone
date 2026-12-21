namespace Lifestone.Client.Options;

public static partial class OptionCatalog
{
    /// <summary>
    /// The world walk's options (docs/world-walk.md; parsed by src/Lifestone.WorldWalk/WorldWalkOptions.cs). Its first argument is the verb: census, pilot, graph, walks, oracle, detour, rooms, long, places, moves, map or compare.
    /// </summary>
    public static OptionGroup WorldWalk() => new("World walk", "dotnet Lifestone.WorldWalk.dll census|pilot|graph|walks|oracle|detour|rooms|long|places|moves|map|compare",
    [
        new("--out", "DIR", "The run's folder. Required. A run resumes from what the folder already holds, so a crash or restart loses only the landblocks in progress. Its contents derive from the dats: keep it under cache/."),
        new("--threads", "N", "Walking threads, 1 to 4 (default 4). Four is the owner's Light mode, and there is no heavier one."),
        new("--pick-seed", "N", "The seed that picks the pilot's sample (default 1). The same seed picks the same landblocks."),
        new("--sample", "N", "How many landblocks the pilot takes, spread over every kind (default 100)."),
        new("--landblocks", "XXYY,XXYY", "Instead of a sample, exactly these landblocks (hexadecimal)."),
        new("--other", "DIR", "For compare: the second run's folder. Compares the two runs' verdicts, leaving out timing. For detour: the walks run to read."),
        new("--census", "DIR", "For map, rooms and moves: the census run's folder."),
        new("--walks", "DIR", "For map: the walks run's folder, for the Walks view (optional)."),
        new("--oracle", "DIR", "For map: the oracle run's folder, for the Physics view (optional)."),
        new("--graph", "DIR", "For walks, oracle, long and moves: the graph run's folder (required). For map: the same (optional)."),
        new("--routes", "FILE", "For long and walks: the world routes file a graph run wrote (world-routes.bin). Without it a walk knows only the tiles attached round it."),
        new("--trace", "FILE", "Writes every walk's full log to this file. For one landblock on one thread: it is large and slow."),
        new("--world-sql", "ZIP", "For places: the pinned world data's zip (required). It is read directly; nothing goes near a database."),
        new("--packs", "FILE", "For spots (M7 dungeon maps): the fight simulator's packs file (fight-sim packs over the packs.txt a spots run wrote): each mixed pack's own death chance, read in place of the share rule. Optional."),
        new("--kills", "FILE", "For spots (M7 dungeon maps, docs/dungeon-maps.md): the fight simulator's kills file for the character the maps are ranked for (fight-sim kills). Required."),
        new("--spots-out", "DIR", "For spots (docs/dungeon-fit.md): write the ranking (spots.json, best-spots.json, packs.txt and the best open dungeons' pictures) to this folder and leave the maps run's files as they are, so one maps run serves every character. Optional."),
        new("--tours-out", "DIR", "For tours (docs/dungeon-maps.md, \"The walk on the picture\"): where each dungeon ground's picture goes, its walk drawn over its map; --out is the maps run's folder, read only, and --kills gives her Run and Jump for the jumps. Keep it under cache/. Required without --tours-ground."),
        new("--tours-ground", "PATH", "For tours (docs/dungeon-maps.md, \"The walk on the picture\"): draw generated grounds in place of the catalogue's: a profile file, one ground's folder, or a folder of them (the layout --autopilot-grounds-dir reads, written by tools/auto-ground.ps1). Each picture goes beside its profile as <ground key>.svg, or to --tours-out when that is given, and draws the tour cells the pack rule cut from <ground key>.cuts.json."),
        new("--rating-sheet", "FILE", "For spots (docs/rating.md, \"The ground rating\"): her sheet.json; her numbers come from the rating in place of --kills and --packs. Needs --dat-dir."),
        new("--rated-kills-out", "FILE", "For spots with --rating-sheet: write her rated numbers in the kills file's shape, for dungeon-fit's report."),
        new("--session-sheet", "FILE", "For spots with healed --kills and --dat-dir, use the same sheet.json for live recovery, target choice and pull safety."),
        new("--death-bar", "P", "For spots with --rating-sheet: the death chance, above 0 and under 1, at or under which a pack is one she survives (default 0.01, the simulator's healed bar, tools/fight-sim/Kills.cs HealedBar)."),
        new("--pack-reach", "line|rooms", "For spots: which woken or called creatures a pack counts (default line, a straight sweep to her clear; rooms counts any the map's rooms join to hers within 96 m, which over-counts the live peak, F-1196). Every spot's reason prints both."),
        new("--svg-top", "N", "For spots with --spots-out: draw the pictures of the N best dungeons open to her, by their best spot's experience an hour (default 25; 0: none)."),
        new("--quests", "A;B", "For spots (docs/dungeon-fit.md): the quests whose portals let her through, in place of the kills file's list (an empty value: none). Optional."),
        new("--level", "N","For spots (docs/dungeon-fit.md): rank as if she were this level, which opens or shuts the portals' level limits; her fight numbers do not read it (ACE reads a killer's level only for the rare-drop rule, Creature_Death.cs:593-601). Default: the kills file's level."),
        new("--pace", "STAND,PAUSE,SHARE", "For spots (docs/dungeon-fit.md, \"Between kills\"): the seconds a kill she spends between kills where she stands, the pause in seconds before each walk of a round, and her speed on a walk as a share of her run speed, in place of the live measure (SpotPace.MeasuredLive). 0,0,1: none."),
        new("--route", "FILE", "For spots (docs/dungeon-fit.md, \"Routes\"): check a quest's legs from this leg list in place of the ranking: the way there, the map walk to each goal with its doors, and the fights."),
        new("--route-out", "DIR", "For spots with --route: write the route report (route.md) to this folder."),
        new("--sheet", "FILE", "For spots with --route: her sheet (sheet.json, the fight simulator's), which a trap plate's cost to her reads: her Magic Defense, vitals and buffs."),
        new("--lockpick", "N|untrained", "For spots with --route: judge locked doors at this Lockpick skill, as ACE reads it (a what-if; default untrained, which ACE refuses a try)."),
        new("--pick-bonus", "N", "For spots with --route: the held lockpick's bonus added to her skill (ACE Lock.cs GetEffectiveLockpickSkill; default 0, a Plain Lockpick)."),
        new("--lock-tries", "N", "For spots with --route: the tries one pick gives at a lock, 1 or more (default the Plain Lockpick's 20 uses; every try takes one, ACE ConsumeUnlocker)."),
        new("--travel-file", "FILE", "For spots with --route: the travel routes file whose places the way there may walk through (default none: the placed portals alone)."),
        new("--ignore-climb", "on|off", "on: keep running while tools/climb.ps1 runs (default off: pause for it). Live gates, smoke, soak, slice-check gates and loopback tests always pause the walk."),
        new("--predictive", "on|off", "For rooms: steer the dungeon legs predictively (NavRunnerOptions.PredictiveSteering; default off: the ordinary steering, the world walk's measure)."),
        new("--trace-leg", "FROM-TO", "For rooms: trace this room leg step by step (the cells' low words in hex, as the results name them) to leg-<landblock>-FROM-TO.txt in the run's folder, walked where the run walks it. One landblock, one thread."),
    ], OptionScenes.WorldWalk);
}
