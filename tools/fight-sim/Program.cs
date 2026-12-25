// The fight simulator (docs/fight-sim.md): ACE's own combat code, run offline in memory on real server objects.
//
// What it does: boots just enough of ACE (95ef426d, the build in server\runtime\ace\ of the main checkout) to build a creature from its world-database weenie (WorldObjectFactory.CreateNewWorldObject, as a generator does) and
// the character from her saved shard rows (the constructor a login uses), then calls the server's own functions on them: SpellProjectile.CalculateDamage for a spell's strike (the resist roll included),
// DamageEvent.CalculateDamage for a physical attack, the monster loop's own choices (GetNextAttackType, GetCombatManeuver) and the dats' animation lengths for the timing. A number it prints is therefore the server's, not a
// re-telling of a formula. Where the simulator has to re-express a sequence (the order of a monster's attacks, a kill's casts), the code cites the ACE file it follows.
//
// What it never does: write to any database (the world and shard are read through ACE's own reads; no SaveChanges, no PropertyManager.Initialize, no GuidManager.Initialize: AceOffline.cs), open a socket or a listener,
// enter an object into a world or a landblock, or save an object. The character's session is muted (AceOffline.MutedSession). The dats are opened read-only, so it runs beside the live server.
//
// How to run it: pwsh -File tools\fight-sim.ps1 <command> ... (the script builds it when stale and sets the CLAUDE.md dotnet variables). Commands: Usage below.

using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Lifestone.FightSim;

internal static class Program
{
    private const string Usage = """
        fight-sim: ACE's own combat code, offline. Every number is the server's.

          her      [--her NAME] [--power P]              her sheet as last saved: skills, vitals, enchantments, what she wields, her attack spells; for one who swings, the weapon, the shield and every swing
          cast     SPELL|ID [--her NAME]                 one of her spells: its cast as the server times it, piece by piece, and its chance to succeed
          creature NAME|WCID                             a creature as the server builds it: health, defences, resistances, attacks, spells, experience
          matchup  NAME|WCID [--her NAME] [--casts N] [--seconds S] [--cast-overhead S] [--at-once N] [--healed-fights N] [--power P]
                                                         her spells on it (or his swings, by height and power), its attacks on her, the race between them, the fight with her heals
          matchup  --pack "WCID x N,WCID x N,..." [--her NAME] [--healed-fights N]
                                                         a mixed pack on her at once, with her heals and with bolts only
          rank     [--her NAME] [--min-level A] [--max-level B] [--top N] [--casts N] [--seconds S] [--cast-overhead S] [--out FILE]
                                                         every creature the world database places, by experience for her fighting time
          bestiary [--check] [--columns] [--weenie A,B]  the tracked creature tables, written again from the world database under cache/fight-sim/bestiary/
          kills    --wcid-list FILE --kills-file FILE [--her NAME] [--casts N] [--seconds S] [--healed]
                                                         her kill time, experience, cast range and death chances (1 to 6 at once) against each creature of the list, for the dungeon maps' spot ranking
          packs    --pack-list FILE --packs-file FILE [--her NAME] [--healed] [--packs-reuse]
                                                         her chance of dying against each mixed pack of the list (236x3,22589x2), for the dungeon maps' spot ranking
          elements                                       the bolt lines --element and --in-hand name: each element, its line's name and its spell ids (the client's SpellPlan.BoltLineNames, WarSpellData.BoltLineIds)
          sheet    [--her NAME] [--sheet-file FILE]      her sheet as JSON (level, attributes, vitals, skills, spells, what she wields, her enchantments without their time left): what dungeon-fit keys its cache by;
                                                         then her save, the rows she was restored from, so --her-sheet can fight on the file
          sheet    --live-round-trip --her-sheet FILE --sheet-file SNAPSHOT --pack "A x N,..."   verify the sprint recorder against a saved build
          sheet    --round-trip --sheet-file FILE --pack "A x N,..." [--her NAME] [--save-dump FILE]
                                                         the proof: the sheet written, her built from it and written again (identical text), and the pack fought by both hers from one seed (identical report)
          grow     --build FILE [--build-level N] [--her NAME]
                                                         a build (its six starting attributes) grown to a level by the climber's own rules on the base character, stat by stat beside the base as saved
          rate-check --run-dir DIR [--ace-kinds N] [--noise-kinds N] [--kinds A,B] [--no-grounds] [--grounds-parts] [--rank-level N] [--maps DIR] [--threads N] [--live-run DIR --live-sheet FILE] [--report FILE]
                                                         the client's closed-form rating beside ACE's functions, a dungeon-fit run's kills, packs and fit, and a live run's log (docs/rating.md, "Accuracy"); writes one report
          trivial-history [--climb-logs FILE,FILE] [--sheets DIR,FILE] [--report FILE]
                                                         every walk's fight of the climbs' logs, what it cost her and what the trivial judge says of it on the sheet nearest her level, and the table of cutoffs (docs/rating.md, "The trivial cutoff's history")
          climb-check [--climb-logs FILE,FILE] [--sheets DIR,FILE] [--report FILE]
                                                         L4: the climbs' hunting-ground kills by kind and ground beside the rating and the simulator's kills.json on the sheet nearest her level (docs/rating.md, "Accuracy")

          Holding a melee weapon and no caster, a character swings: her, matchup, rank, kills and packs then give the swings and no bolts, with no option to ask for it (docs/fight-sim.md, "The swing"). A swordsman's fights
          have no heals in them (TODO(fight-sim-swing-heals)): his death chances are those of a man who never heals.

          --build FILE        every command: fight as the build of FILE grown to --build-level (default: the base's level) on the base character, in memory (docs/dungeon-fit.md, "A build at any level")
          --build-buffs self|base|bot
                              with --build: her buffs as she casts them herself at the build's skills (self, the default), the base's as saved (base, the buff bot's included), or the round
                              the build's kind asks the buff bot for, with her own lines the round does not hold (bot)

          --her NAME          the character (default: the character that logged in last)
          --her-sheet FILE    every command: her built from a sheet file's save (fight-sim sheet wrote it) instead of the shard: her rows through ACE's own restore, checked against the figures the file records
          --save-dump FILE    every command: her read from a shard backup (mariadb-dump, server\runtime\backups\*.sql) instead of the shard; the file is read, never run
          --casts N           sampled casts of each of her spells, or strikes that land of each swing (default 20000)
          --seconds S         simulated seconds of the creature attacking her, split into separate fights over 20 spawns, each its own roll of wielded treasure (default 60000: 1000 fights)
          --fight-seconds S   how long each of those fights runs; each starts with the creature fresh, its mana full (default 60)
          --seed N            another draw of every sample (ACE's rolls on each creature and in each run of fights are seeded, so one seed gives the same figures in every run; default 0)
          --with "A;B"        matchup, rank: also try these spells as if she knew them (named exactly, separated by semicolons): what a scroll would buy; a bolt joins the bolt table, and a Stamina to Mana Self, Drain Health Other, Heal Self or Drain Stamina Other level joins the fight with her heals (marked *)
          --wield "A;0xID;wcid:N"
                              every command: as if she held these (a caster, a melee weapon, a shield), in order: one of her items by name or 0x id, or wcid:N made fresh from the world weenie; what ACE refuses it beside
                              comes off first; the option may be given more than once (in memory only; its spells cast by ACE, the old one's taken off)
          --power P           a character who swings: a swing at this power too, 0 to 1, beside 0.32, 0.65 and 1.00 (docs/fight-sim.md, "The swing")
          --wear "A;0xID;wcid:N"
                              every command: as if she wore these pieces (armour, clothing, jewellery), in order: one of her items by name or 0x id, or wcid:N made fresh from the world weenie; each worn piece ACE refuses
                              it over comes off first, its spells are cast when it has mana and she meets its activation requirement; one line a piece says what went on and came off (in memory only)
          --bars "health=H,stamina=S,mana=M"
                              every command: her maximum vitals set to these (any of the three), by her vital ranks in memory, so ACE itself reads the new maximum: a saved character stood in for a climber whose bars a live log gives (her skills and attributes stay hers)
          --enchant "A;B"     every command: these spells (named exactly, separated by semicolons) stood on her as her own enchantments, in memory only, each in place of whatever of its category is on her: a line's levels compared (the bot's VII against her VI); on a build, after its own buffs
          --set "Focus=250,War Magic=420,Life Magic.base=300,health=300,level=80"
                              every command: her attributes, skills (ACE's names, spaces allowed), vitals and level set to these, by her ranks in memory (a skill she lacks is trained in memory);
                              a figure is the one ACE reads now, her enchantments in, and Name.base=N the one before them: a what-if sheet for "what could she run with these" (docs/dungeon-fit.md)
          --peace             every command: as if she stood in peace mode, where ACE counts no shield and none of a weapon's bonuses: what hits her over the way home by command, which puts her in it and holds her there
          --behind            every command: what attacks her stands behind her, where ACE counts no shield; with several on one who fights back to no wall, some do
          --healed            kills, packs: the death figure the spot ranking reads is the share of fights not won with her heals (dead, out of mana or stalled; InFight.cs, the client's own rules), not the bolts-only race;
                              the bolts-only figure is kept beside it, and the file's death_bar is rank's healed bar (1 in 100); for one who swings it changes nothing, and the file says so
          --packs-reuse       packs: keep the rows an existing --packs-file holds and fight only the packs it lacks (dungeon-fit's rounds)
          --quests "A;B"      kills, sheet: treat these quests as held, so a portal they gate lets her through (beside the ones she holds and cannot solve again: ACE's Portal.cs check)
          --sheet-file FILE   sheet: the JSON file to write
          --explain           show ACE's working for the creature's attacks, and their spread by body part; for one who swings, his strikes' too, and how many landed at each size
          --cast-overhead S   seconds the client's fight loop adds to each cast, measured from a live log (default 0: the server's own minimum)
          --distance M        matchup, rank, kills: the target's distance at her first cast at it, metres (default 0: contact): her last bolt's flight and the opener decider's distance (docs/fight-sim.md, "The kill")
          --hands-wait S      matchup, rank, kills: the client's wait for her hands before her first cast at a creature, seconds (default 0)
          --send-wait S       matchup, rank, kills: the rest of the seconds from the client's try at her first cast to the server's turn order coming back, past the hands wait (default 0)
          --turn-degrees D    matchup, rank, kills: the angle she turns through before her first cast at a creature (default 0): ACE's turn delay (Player.GetRotateDelay) before its windup
          --switch-degrees D  matchup, rank, kills, packs: in a fight of several, the angle she turns through when a cast goes at another creature than the one she faces (a target switch, a drain at another) (default 0)
          --contact-spans "S,S,..."
                              matchup: the seconds from the creature's first damage line on her to its death in each of her live kills one at a time (Dora's measure, live_dmg_s): the creature's attacks
                              are read over spans of these lengths, each from the first damage line of a sampled fight, as the measure reads the live log (docs/fight-sim.md, "Damage on her as the measure reads it")
          --start-health N, --start-stamina N, --start-mana N
                              matchup: her vitals at the first cast of the fights with her heals (default her maxima): a pull's start as a live log gives it (docs/fight-sim.md, "With her heals")
          --starts "H/S/M,..."
                              matchup: her health, stamina and mana at the first cast of each fight with her heals in turn, one start a pull as a live log gives them (in place of --start-health and its two)
          --at-once N         matchup: a row of the fight with her heals for N on her at once, beside one to six (a ground's pack size)
          --healed-fights N   matchup and rank: fights of each pack with her heals (default: matchup 2000, rank 300)
          --element E         matchup: her bolt is the highest level of this element's bolt line under the client's cap (fire, cold, acid, electric, pierce, bludgeon, slash), as the fight casts a ground's one line
          --in-hand E         matchup, rank, kills, packs: the line the fight holds when a creature is begun (an element as --element names it): a tie between lines goes to it, as the client's line in hand
                              (CastElement.BestOn's current); without it a tie goes to fire, the line a fight with no ground plan starts on
          --trace             matchup: every cast, hit taken and vital of the first fight with her heals of each pack
          --pack "A x N,..."  matchup: the creatures on her at once, each a weenie class id (or an exact name) and how many, e.g. "11x3,22510x2,236x1"
          --check             bestiary: compare each written table with the tracked one: identical, or the weenie classes and fields that differ (exit code 1)
          --columns           bestiary: list every table's columns with their source and default, and write nothing
          --weenie A,B        bestiary: for each weenie class named, its weenie type, whether each table has a row for it and what the columns read of it; writes nothing
        """;

    private static string _aceDir = string.Empty;

    private static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            Console.WriteLine(Usage);
            return args.Length == 0 ? 2 : 0;
        }

        try
        {
            var options = Options.Parse(args);
            _aceDir = options.AceDir ?? (Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "LifestoneAceDir")?.Value ?? string.Empty);
            if (!File.Exists(Path.Combine(_aceDir, "ACE.Server.dll")))
            {
                Console.Error.WriteLine($"no ACE.Server.dll in '{_aceDir}': pass --ace <folder of the ACE build>");
                return 2;
            }

            // ACE and its dependencies (EF Core, MySqlConnector, log4net, ...) load from the ACE folder, never copied here.
            AssemblyLoadContext.Default.Resolving += (context, name) =>
            {
                var path = Path.Combine(_aceDir, name.Name + ".dll");
                return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
            };
            return Run(options);
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }
    }

    // Kept out of Main so that no ACE type is touched before the resolver is in place.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(Options options)
    {
        if (options.Command == "elements")
        {
            Console.Write(WarCap.Vocabulary());
            return 0;
        }

        AceOffline.Boot(_aceDir);
        AceRandom.Start(options.Seed);
        if (options.HerSheet is not null && options.SaveDump is not null)
        {
            throw new ArgumentException("--her-sheet and --save-dump are two sources of her; give one");
        }

        Saves.SheetFile = options.HerSheet;
        Saves.DumpFile = options.SaveDump;
        return options.Command switch
        {
            "her" => Commands.Her(options),
            "creature" => Commands.Creature(options),
            "cast" => Commands.Cast(options),
            "matchup" => options.Pack is null ? Commands.Matchup(options) : Commands.MatchupPack(options),
            "rank" => Commands.Rank(options),
            "bestiary" => BestiaryWorld.Run(options),
            "kills" => Kills.Run(options),
            "packs" => Packs.Run(options),
            "sheet" => Sheet.Run(options),
            "grow" => Build.Run(options),
            "rate-check" => RateCheck.Run(options),
            "trivial-history" => RateCheckClimb.History(options),
            "climb-check" => RateCheckClimb.Climb(options),
            _ => throw new ArgumentException($"unknown command '{options.Command}'\n{Usage}"),
        };
    }
}

/// <summary>The command line.</summary>
internal sealed record Options
{
    public string Command { get; init; } = string.Empty;
    public string? Subject { get; init; }
    public string? Her { get; init; }
    public int Casts { get; init; } = 20000;
    /// <summary>The seconds of the creature's attack sample, <see cref="Fights"/> fights over <see cref="Blows.Spawns"/> spawns; the size is measured in docs/fight-sim.md, "The samples".</summary>
    public double Seconds { get; init; } = 60000;
    public double FightSeconds { get; init; } = 60;

    /// <summary>How many separate fights the creature's attacks are sampled over.</summary>
    public int Fights => Math.Max(1, (int)Math.Round(Seconds / FightSeconds));
    public double CastOverhead { get; init; }

    /// <summary>matchup, rank, kills: the target's distance at her first cast, metres (<see cref="KillEnds.Distance"/>).</summary>
    public double Distance { get; init; }

    /// <summary>matchup, rank, kills: the client's hands wait before her first cast, seconds (<see cref="KillEnds.HandsWait"/>).</summary>
    public double HandsWait { get; init; }

    /// <summary>matchup, rank, kills: the rest of the try to the turn order, seconds (<see cref="KillEnds.SendWait"/>).</summary>
    public double SendWait { get; init; }

    /// <summary>matchup, rank, kills: the angle she turns through before her first cast, degrees (<see cref="KillEnds.TurnDegrees"/>).</summary>
    public double TurnDegrees { get; init; }

    /// <summary>matchup, rank, kills, packs: the angle she turns through at a cast at another creature in a fight, degrees (<see cref="KillEnds.SwitchDegrees"/>).</summary>
    public double SwitchDegrees { get; init; }

    /// <summary>matchup: the live spans, seconds, from a creature's first damage line on her to its death (<see cref="BlowReport.AsMeasured"/>); empty when not given.</summary>
    public IReadOnlyList<double> ContactSpans { get; init; } = [];

    /// <summary>matchup: her health at the start of the fights with her heals (null: her maximum).</summary>
    public uint? StartHealth { get; init; }

    /// <summary>matchup: her stamina at the start of the fights with her heals (null: her maximum).</summary>
    public uint? StartStamina { get; init; }

    /// <summary>matchup: her mana at the start of the fights with her heals (null: her maximum).</summary>
    public uint? StartMana { get; init; }

    /// <summary>matchup: her vitals at the start of each fight with her heals in turn (<see cref="HerFight.Starts"/>); empty: every fight from the three above.</summary>
    public IReadOnlyList<(uint Health, uint Stamina, uint Mana)> Starts { get; init; } = [];

    /// <summary>A power to swing at beside the three always tried (<see cref="Swings.Powers"/>), 0 to 1.</summary>
    public float? Power { get; init; }

    /// <summary>The kill's ends and the fight's turns.</summary>
    public KillEnds Ends => new() { Distance = Distance, HandsWait = HandsWait, SendWait = SendWait, TurnDegrees = TurnDegrees, SwitchDegrees = SwitchDegrees };
    public int MinLevel { get; init; }
    public int MaxLevel { get; init; } = int.MaxValue;
    public int Top { get; init; } = 40;
    public string? Out { get; init; }
    public string? AceDir { get; init; }
    public bool Explain { get; init; }

    /// <summary>bestiary: compare the written tables with the tracked ones.</summary>
    public bool Check { get; init; }

    /// <summary>bestiary: build every creature of the arms table this many times with ACE and compare what each holds with the table's chances (<see cref="BestiaryWorld.ArmsCheck"/>).</summary>
    public int? ArmsCheck { get; init; }

    /// <summary>bestiary: list the columns and write nothing.</summary>
    public bool Columns { get; init; }

    /// <summary>bestiary: the weenie classes to describe, separated by commas; writes nothing.</summary>
    public string? Weenie { get; init; }

    /// <summary>Spells to try that need not be in her book, by name, separated by semicolons.</summary>
    public string? With { get; init; }

    /// <summary>M7 maps, kills: the file of weenie class ids to evaluate, one a line (the maps run's wcids.txt).</summary>
    public string? WcidList { get; init; }

    /// <summary>M7 maps, kills: the JSON file to write (named apart from --out, which the PowerShell wrapper cannot pass).</summary>
    public string? KillsFile { get; init; }

    /// <summary>M7 maps, packs: the file of packs to judge, one a line (the spots verb's packs.txt).</summary>
    public string? PackList { get; init; }

    /// <summary>M7 maps, packs: the JSON file to write.</summary>
    public string? PacksFile { get; init; }

    /// <summary>What to put in her hands before the command runs, separated by semicolons: a caster, a melee weapon or a shield she carries by name or object id (0x...), or wcid:N made fresh (<see cref="Wield.Swap"/>).</summary>
    public string? Wield { get; init; }

    /// <summary>Armour, clothing and jewellery to put on her before the command runs, separated by semicolons: a name or 0x id of her items, or wcid:N made fresh (<see cref="Wear.PutOn(ACE.Server.WorldObjects.Player, string)"/>).</summary>
    public string? Wear { get; init; }

    /// <summary>Her maximum vitals as a stand-in, "health=H,stamina=S,mana=M" (any of the three), set by her vital ranks in memory (<see cref="World.SetBars"/>).</summary>
    public string? Bars { get; init; }

    /// <summary>Her sheet as a stand-in, "Name=N,..." (<see cref="World.SetSheet"/>).</summary>
    public string? Set { get; init; }

    /// <summary>kills, packs: the death figure is the healed fights' share not won (docs/dungeon-fit.md).</summary>
    public bool Healed { get; init; }

    /// <summary>packs: keep an existing file's rows and fight only the packs it lacks.</summary>
    public bool PacksReuse { get; init; }

    /// <summary>sheet: the JSON file to write.</summary>
    public string? SheetFile { get; init; }

    /// <summary>Every command: build her from this sheet file's save instead of the shard (<see cref="Saves"/>).</summary>
    public string? HerSheet { get; init; }

    /// <summary>Every command: read her from this shard backup instead of the shard (<see cref="Saves"/>).</summary>
    public string? SaveDump { get; init; }

    /// <summary>sheet: write the sheet, build her from it, and prove both her and a fight the same (<see cref="Sheet"/>).</summary>
    public bool RoundTrip { get; init; }
    public bool LiveRoundTrip { get; init; }

    /// <summary>kills, sheet: quests to treat as held, separated by semicolons (<see cref="World.PortalQuests"/>).</summary>
    public string? Quests { get; init; }

    /// <summary>dungeon-fit: a build file (<see cref="Lifestone.Client.Session.Mage.CharacterBuild"/>) grown to <see cref="BuildLevel"/> on the base character (<see cref="Build.Apply"/>), for every command.</summary>
    public string? Build { get; init; }

    /// <summary>dungeon-fit: the level the build is grown to (null: the base's level).</summary>
    public int? BuildLevel { get; init; }

    /// <summary>dungeon-fit: what stands on the build (<see cref="Lifestone.FightSim.Build.Buffs"/>).</summary>
    public Lifestone.FightSim.Build.Buffs BuildBuffs { get; init; }

    /// <summary>She stands in peace mode (<see cref="AceOffline.StandInPeace"/>).</summary>
    public bool Peace { get; init; }

    /// <summary>What attacks her stands behind her (<see cref="Blows.FromBehind"/>).</summary>
    public bool Behind { get; init; }

    /// <summary>Spells to stand on her as enchantments, by name, separated by semicolons: each replaces whatever of its category is on her (<see cref="World.SetEnchantments"/>).</summary>
    public string? Enchant { get; init; }

    /// <summary>matchup: a pack size to add to the fight with her heals, beside one to six (0: none).</summary>
    public int AtOnce { get; init; }

    /// <summary>matchup and rank: the fights of each pack with her heals (null: the command's default).</summary>
    public int? HealedFights { get; init; }

    /// <summary>Mixed into every seed (<see cref="AceRandom"/>): 0 is the figures every run gives; another value is another draw of the same samples.</summary>
    public int Seed { get; init; }

    /// <summary>matchup: every step of the first fight with her heals of each pack, printed.</summary>
    public bool Trace { get; init; }

    /// <summary>matchup: the element whose bolt line she casts (a key of <c>SpellPlan.BoltLineNames</c>), as the fight casts a ground's one line; null: the war pick over every family under the cap.</summary>
    public string? Element { get; init; }

    /// <summary>matchup, rank, kills, packs: the element of the line the fight holds when a creature is begun (the vocabulary of <see cref="Element"/>), which wins a tie between lines as the client's line in hand does; null: none.</summary>
    public string? InHand { get; init; }

    /// <summary>matchup: a mixed pack, "WCID x N" entries separated by commas (<see cref="Commands.ParsePack"/>).</summary>
    public string? Pack { get; init; }

    /// <summary>rate-check: the dungeon-fit run's folder whose sheet, kills, packs and fit the rating is set beside.</summary>
    public string? RunDir { get; init; }

    /// <summary>rate-check: the report to write (default: cache/rating/check-UTC.md of the main checkout).</summary>
    public string? Report { get; init; }

    /// <summary>rate-check: how many kinds are sampled through ACE (null: <see cref="RateCheck.DefaultAceKinds"/>).</summary>
    public int? AceKinds { get; init; }

    /// <summary>rate-check: how many of those are sampled again from the next seed (null: <see cref="RateCheck.DefaultNoiseKinds"/>).</summary>
    public int? NoiseKinds { get; init; }

    /// <summary>rate-check: weenie classes to sample through ACE beside the spread ones.</summary>
    public IReadOnlyList<uint>? Kinds { get; init; }

    /// <summary>rate-check: leave the grounds (L3) out.</summary>
    public bool NoGrounds { get; init; }

    /// <summary>rate-check: rank the grounds again with one of the simulator's numbers at a time in the rating's place, and write every dungeon's two sides beside the report.</summary>
    public bool GroundsParts { get; init; }

    /// <summary>rate-check: the level folder of the run to set the grounds beside (null: its newest).</summary>
    public int? RankLevel { get; init; }

    /// <summary>rate-check: the dungeon maps' folder (null: the one the run's manifest names).</summary>
    public string? Maps { get; init; }

    /// <summary>rate-check: the threads the grounds are ranked on.</summary>
    public int? Threads { get; init; }

    /// <summary>rate-check: a live run's folder (its game-logs\lifestone.log), for L5.</summary>
    public string? LiveRun { get; init; }

    /// <summary>rate-check: the sheet file of the character of <see cref="LiveRun"/>.</summary>
    public string? LiveSheet { get; init; }

    /// <summary>trivial-history, climb-check: the climbs' game logs, separated by commas; a * in a folder or file name is allowed (null: the sprint runs' and Dora's under the main checkout's cache).</summary>
    public string? ClimbLogs { get; init; }

    /// <summary>trivial-history, climb-check: sheet files, or folders searched for sheet.json and *.sheet.json, separated by commas (null: the dungeon-fit runs' and cache/rating's).</summary>
    public string? Sheets { get; init; }

    /// <summary>An element of the bolt lines' vocabulary, or a refusal naming the option and the vocabulary (<see cref="WarCap.LineOf"/>).</summary>
    private static double NotNegative(string option, double value) => value >= 0 && double.IsFinite(value) ? value : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{option} takes a figure of 0 or more, not {value}"));

    private static double[] Spans(string option, string spans)
    {
        var parsed = spans.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        return parsed.Length > 0 && parsed.All(v => v > 0 && double.IsFinite(v)) ? parsed : throw new ArgumentException($"{option} takes one or more seconds above 0, separated by commas, not '{spans}'");
    }

    private static string KnownElement(string option, string element)
    {
        try
        {
            return WarCap.LineOf(element).Count > 0 ? element : throw new ArgumentException($"{option} {element}: its bolt line holds no spell");
        }
        catch (ArgumentException e) when (!e.Message.StartsWith(option, StringComparison.Ordinal))
        {
            throw new ArgumentException($"{option}: {e.Message}", e);
        }
    }

    public static Options Parse(string[] args)
    {
        var o = new Options { Command = args[0] };
        for (var i = 1; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
            int Int() => int.Parse(Next(), CultureInfo.InvariantCulture);
            double Double() => double.Parse(Next(), CultureInfo.InvariantCulture);
            o = args[i] switch
            {
                "--her" => o with { Her = Next() },
                "--casts" => o with { Casts = Int() },
                "--seconds" => o with { Seconds = Double() },
                "--fight-seconds" => o with { FightSeconds = Double() },
                "--seed" => o with { Seed = Int() },
                "--cast-overhead" => o with { CastOverhead = Double() },
                "--distance" => o with { Distance = NotNegative("--distance", Double()) },
                "--hands-wait" => o with { HandsWait = NotNegative("--hands-wait", Double()) },
                "--send-wait" => o with { SendWait = NotNegative("--send-wait", Double()) },
                "--turn-degrees" => o with { TurnDegrees = NotNegative("--turn-degrees", Double()) },
                "--switch-degrees" => o with { SwitchDegrees = NotNegative("--switch-degrees", Double()) },
                "--contact-spans" => o with { ContactSpans = Spans("--contact-spans", Next()) },
                "--power" => o with { Power = Double() is >= 0 and <= 1 and var power ? (float)power : throw new ArgumentException("--power takes the power bar's place, 0 to 1") },
                "--start-health" => o with { StartHealth = uint.Parse(Next(), CultureInfo.InvariantCulture) },
                "--start-stamina" => o with { StartStamina = uint.Parse(Next(), CultureInfo.InvariantCulture) },
                "--start-mana" => o with { StartMana = uint.Parse(Next(), CultureInfo.InvariantCulture) },
                "--starts" => o with { Starts = ParseStarts(Next()) },
                "--min-level" => o with { MinLevel = Int() },
                "--max-level" => o with { MaxLevel = Int() },
                "--top" => o with { Top = Int() },
                "--out" => o with { Out = Path.GetFullPath(Next()) },
                "--ace" => o with { AceDir = Path.GetFullPath(Next()) },
                "--explain" => o with { Explain = true },
                "--check" => o with { Check = true },
                "--columns" => o with { Columns = true },
                "--arms-check" => o with { ArmsCheck = Int() },
                "--weenie" => o with { Weenie = Next() },
                "--with" => o with { With = Next() },
                "--wield" => o with { Wield = o.Wield is null ? Next() : o.Wield + ";" + Next() },
                "--wear" => o with { Wear = Next() },
                "--bars" => o with { Bars = Next() },
                "--set" => o with { Set = Next() },
                "--peace" => o with { Peace = true },
                "--behind" => o with { Behind = true },
                "--healed" => o with { Healed = true },
                "--packs-reuse" => o with { PacksReuse = true },
                "--sheet-file" => o with { SheetFile = Path.GetFullPath(Next()) },
                "--her-sheet" => o with { HerSheet = Path.GetFullPath(Next()) },
                "--save-dump" => o with { SaveDump = Path.GetFullPath(Next()) },
                "--live-round-trip" => o with { LiveRoundTrip = true },
                "--round-trip" => o with { RoundTrip = true },
                "--build" => o with { Build = Path.GetFullPath(Next()) },
                "--build-level" => o with { BuildLevel = Int() },
                "--build-buffs" => o with { BuildBuffs = Next() switch { "self" => Lifestone.FightSim.Build.Buffs.Self, "base" => Lifestone.FightSim.Build.Buffs.Base, "bot" => Lifestone.FightSim.Build.Buffs.Bot, var v => throw new ArgumentException($"--build-buffs takes self, base or bot, not '{v}'") } },
                "--quests" => o with { Quests = Next() },
                "--enchant" => o with { Enchant = Next() },
                "--at-once" => o with { AtOnce = Int() },
                "--healed-fights" => o with { HealedFights = Int() },
                "--pack" => o with { Pack = Next() },
                "--run-dir" => o with { RunDir = Path.GetFullPath(Next()) },
                "--report" => o with { Report = Path.GetFullPath(Next()) },
                "--ace-kinds" => o with { AceKinds = Int() },
                "--noise-kinds" => o with { NoiseKinds = Int() },
                "--kinds" => o with { Kinds = [.. Next().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(k => uint.Parse(k, CultureInfo.InvariantCulture))] },
                "--no-grounds" => o with { NoGrounds = true },
                "--grounds-parts" => o with { GroundsParts = true },
                "--rank-level" => o with { RankLevel = Int() },
                "--maps" => o with { Maps = Path.GetFullPath(Next()) },
                "--threads" => o with { Threads = Int() },
                "--live-run" => o with { LiveRun = Path.GetFullPath(Next()) },
                "--live-sheet" => o with { LiveSheet = Path.GetFullPath(Next()) },
                "--climb-logs" => o with { ClimbLogs = Next() },
                "--sheets" => o with { Sheets = Next() },
                "--trace" => o with { Trace = true },
                "--element" => o with { Element = KnownElement("--element", Next()) },
                "--in-hand" => o with { InHand = KnownElement("--in-hand", Next()) },
                "--wcid-list" => o with { WcidList = Path.GetFullPath(Next()) },
                "--kills-file" => o with { KillsFile = Path.GetFullPath(Next()) },
                "--pack-list" => o with { PackList = Path.GetFullPath(Next()) },
                "--packs-file" => o with { PacksFile = Path.GetFullPath(Next()) },
                var a when a.StartsWith("--", StringComparison.Ordinal) => throw new ArgumentException($"unknown option {a}"),
                var a => o.Subject is null ? o with { Subject = a } : o with { Subject = o.Subject + " " + a },
            };
        }

        return o.Starts.Count > 0 && (o.StartHealth is not null || o.StartStamina is not null || o.StartMana is not null)
            ? throw new ArgumentException("--starts gives each fight's start; give it or --start-health, --start-stamina and --start-mana, not both")
            : o;
    }

    /// <summary>The starts of <c>--starts</c>: "H/S/M" entries separated by commas, each her health, stamina and mana.</summary>
    /// <param name="text">The entries.</param>
    public static IReadOnlyList<(uint Health, uint Stamina, uint Mana)> ParseStarts(string text)
    {
        var starts = new List<(uint, uint, uint)>();
        foreach (var entry in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split('/');
            if (parts.Length != 3 || !uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var health) || !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var stamina)
                || !uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var mana))
            {
                throw new ArgumentException($"--starts takes health/stamina/mana entries separated by commas, as \"200/300/250,180/300/90\", not '{entry}'");
            }

            starts.Add((health, stamina, mana));
        }

        return starts.Count > 0 ? starts : throw new ArgumentException("--starts names no start");
    }
}
