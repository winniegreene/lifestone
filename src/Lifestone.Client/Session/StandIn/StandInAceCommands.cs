namespace Lifestone.Client.Session.StandIn;

/// <summary>
/// The command words of ACE's handler table (ACEmulator/ACE@95ef426d, the <c>[CommandHandler]</c> attributes under <c>Source/ACE.Server</c>, plus the server mod's
/// <see cref="Lifestone.ServerTools.ToolsWire.Command"/>), by the access level that may run them. The stand-in's answer to a Talk "@word" reads it (<see cref="StandInWorld"/>), and
/// <c>StandInAceCommandsTests</c> compares it with ACE's source when the checkout has it.
/// </summary>
internal static class StandInAceCommands
{
    /// <summary>The words a Player account may run: ACE runs the handler (or answers its parameter-count lines). The server mod's word is not here: the stand-in answers it.</summary>
    internal static IReadOnlySet<string> Player { get; } = new HashSet<string>(
    [
        "acecommands", "acehelp", "aceversion", "castmeter", "config", "debugcast", "fixbusy", "fixcast", "house-select", "myquests", "objsend", "passwd", "pop", "reportbug",
    ],
    StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The words of the Advocate, Sentinel, Envoy, Developer and Admin levels. For a Player account <c>CommandManager.GetCommandHandler</c> returns NotAuthorized, and
    /// <c>GameActionTalk.Handle</c> answers nothing. Two keys with a blank in them ("magic god", "rares dump") are left out: the first word of a line never matches them.
    /// </summary>
    internal static IReadOnlySet<string> Staff { get; } = new HashSet<string>(
    [
        "accountcreate", "accountget", "addallspells", "addalltitles", "addenc", "additemspell", "addspell", "addtitle", "adminhouse", "adminui", "adminvision", "allstats", "animation",
        "attackable", "auditobjectmaint", "ban", "banlist", "barbershop", "barrier-test", "bestow", "boot", "bornagain", "buff", "bumpvelocity", "cancel-shutdown", "castspell",
        "cell-export", "chatdump", "check-collision", "ci", "ciaetheria", "ciloot", "cirand", "cisalvage", "clearcache", "clearphysicscaches", "cloak", "cm", "comps", "contract",
        "copychar", "crack", "create", "createcreature", "createinst", "createliveops", "createnamed", "currency", "damagehistory", "database-shard-cache-npbrt",
        "database-shard-cache-pbrt", "databaseperftest", "databasequeueinfo", "deaf", "deathxp", "debugboard", "debugchess", "debugdamage", "debugemote", "debugmove", "debugspell",
        "debugspellbook", "delete", "deletecharacter", "delevel", "destructionqueue", "de_n", "de_s", "direct_emote_name", "direct_emote_select", "dispel", "dist", "draw", "dumpattackers",
        "dungeonname", "echo", "echoflags", "effect", "enable-aetheria", "equiptest", "event", "exit", "export-json", "export-json-folders", "export-sql", "export-sql-folders", "faction",
        "fast", "fellow-dist", "fellow-info", "fellowbuff", "fetchbool", "fetchdouble", "fetchlong", "fetchstring", "finger", "fix-allegiances", "fix-biota-emote-delay", "fix-gear-plating",
        "fix-shortcut-bars", "fix-spell-bars", "food", "forcegc", "forcegc2", "forcelogoff", "forcelogout", "freeze", "fumble", "gag", "gamecast", "gamecastemote", "gamecastlocal",
        "gamecastlocalemote", "gcstatus", "generate-classnames", "generatordump", "getallspellformula", "getenchantments", "getinfo", "getproperty", "getspellformula", "givemana", "god",
        "gps", "grantitemxp", "grantluminance", "grantxp", "harmself", "heal", "highres-export", "home", "housekeep", "idlist", "image-export", "import-json", "import-sql",
        "import-sql-folders", "inv", "knownobjs", "knownplayers", "landblockperformance", "landblockstats", "language-export", "lbgroupstats", "lbinterval", "lbthresh", "limbo", "listcb",
        "listplayers", "listpositions", "loadalllandblocks", "location", "lootgen", "lostest", "makeiou", "mod", "modifyattr", "modifybool", "modifydouble", "modifylong",
        "modifypropertydesc", "modifyskill", "modifystring", "modifyvital", "monsterspell", "morph", "movement", "MoveTo", "movetome", "mrt", "myiid", "myloc", "myserver", "netstats",
        "neversaydie", "nudge", "pk", "pktimer", "playsound", "portal-export", "portalstorm", "portal_bypass", "propertydump", "pscript", "purchase-house", "qst", "queryplugin",
        "querypluginlist", "radar", "raise", "readdat", "recordcast", "regen", "reload-landblock", "reload-loot-tables", "reloadsysmsg", "remove", "remove-vitae", "removeenc", "removeinst",
        "removeitemspell", "removespell", "rename", "repeat", "requirecomps", "resist-info", "resyncproperties", "retaliatetargets", "rip", "rotate", "rotate-x", "rotate-y", "rotate-z",
        "run", "safecomps", "save", "save-now", "serverlist", "serverperformance", "serverstatus", "set-accountaccess", "set-accountpassword", "set-characteraccess",
        "set-shutdown-interval", "setadvclass", "setcoin", "setglobalenviron", "sethealth", "setlbenviron", "setposition", "setproperty", "setpurchasetime", "setvital", "show-allegiances",
        "show-wielded-treasure", "showprops", "showsession", "showstats", "showtier", "showvelocity", "shutdown", "slow", "smite", "snoop", "spendallxp", "spendxp", "splits", "sticky",
        "stop-now", "stormnumstormed", "stormthresh", "targetloc", "tele", "teleallto", "teledist", "teledungeon", "teleloc", "telepoi", "telereturn", "teleto", "teletome", "teletype",
        "telexyz", "testaim", "testdeathitems", "testlootgen", "testlootgencorpse", "tiermobs", "time", "trainskill", "trophies", "trywield", "turnto", "unban", "unfreeze", "ungag",
        "ungod", "unlock", "userlimit", "usewith", "vendordump", "verify-armor-levels", "verify-attributes", "verify-beneficial-enchantments", "verify-clothing-wield-level",
        "verify-heritage-augs", "verify-legendary-wield-level", "verify-max-augs", "verify-melee-rares", "verify-player-data", "verify-shield-rating", "verify-skill-credits",
        "verify-skills", "verify-vitals", "verify-xp", "version", "visibleobjs", "visibleplayers", "visibletargets", "vloc2loc", "watchmen", "wave-export", "we", "weapons", "whoami",
        "world",
    ],
    StringComparer.OrdinalIgnoreCase);
}
