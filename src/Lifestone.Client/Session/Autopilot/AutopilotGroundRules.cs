using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>Who would send her to a ground, for <see cref="AutopilotGroundRules"/>.</summary>
public enum GroundTaker
{
    /// <summary>The ladder: a rung, an alternate, the move-on, a trophy job's rung.</summary>
    Ladder,

    /// <summary>The rating's own switch (<c>--rating-in-play=on</c>): a hunt order she gives herself.</summary>
    Rating,

    /// <summary>A hunt order from the keyboard or the MCP, a kill task or a trial named at launch.</summary>
    Order,
}

/// <summary>Who would start a quest, a kill task or a trophy turn-in, for <see cref="AutopilotGroundRules.QuestRefusal"/>.</summary>
public enum QuestTaker
{
    /// <summary>She by herself: a ladder errand, a trophy turn-in, a kill task's arm, the Atlan wand of the finish goals.</summary>
    Self,

    /// <summary>An order: a menu row, the chat, the MCP or the steer desk, <c>--autopilot-task quest:KEY</c> or <c>--autopilot-start-quest</c>.</summary>
    Order,
}

/// <summary>
/// The one answer to "may she go there?" from a character's settings file (docs/session.md section 220): the word of each ground in <c>[Grounds]</c> against who would send her, the bands its grounds' level
/// ranges make laid over the committed ladder's rungs, and the <c>[Settings]</c> words in play. Built once at the autopilot's start; its values are immutable. <c>--autopilot-hold-grounds</c>, which it replaces, wins for the run when given.
/// </summary>
public sealed class AutopilotGroundRules
{
    private readonly Ladder _committed;
    private readonly IReadOnlySet<string> _catalog;
    private readonly IReadOnlySet<string>? _holdOverride;
    private readonly IReadOnlyDictionary<string, AutopilotQuestUse> _questDefaults;

    private AutopilotGroundRules(string file, AutopilotSettings settings, Ladder committed, IReadOnlySet<string> catalog, IReadOnlySet<string>? holdOverride, Mage.CharacterPolicy policy, string? questOverride)
    {
        File = file;
        Settings = settings;
        Policy = policy;
        var cheatFree = policy.CheatFree;
        Restock = settings.Restock == AutopilotRestock.Grant && cheatFree ? AutopilotRestock.Trip : settings.Restock;
        SalvageWants = settings.SalvageWants.Where(w => w.Value is not null).ToDictionary(w => w.Key, w => w.Value!);
        _committed = committed;
        _catalog = catalog;
        _holdOverride = holdOverride;
        _questDefaults = AutopilotSettingsFile.QuestDefaults(policy.Role).ToDictionary(q => q.Key, q => q.Value, StringComparer.Ordinal);
        var notes = new List<string>();
        Ladder = Banded(committed, settings, catalog, notes).WithPlanCastChance(settings.PlanCastChance); // her plan cast chance, the settings file's
        if (holdOverride is not null)
        {
            notes.Add($"{AutopilotOptions.HoldGroundsOption}={string.Join(",", holdOverride.Order(StringComparer.Ordinal))} overrides the settings file {file} for the ladder this run: the ladder holds the grounds it names, and no others");
        }

        if (questOverride is not null)
        {
            notes.Add($"{AutopilotOptions.LadderQuestsOption}={questOverride} overrides the settings file {file} for her own quest picks this run: the option decides which ladder errands, trophy turn-ins and kill tasks she runs by herself; an order still reads the file's off");
        }

        if (GatesIgnored)
        {
            notes.Add(GatesIgnoredLine(file));
        }

        if (settings.Restock == AutopilotRestock.Grant && cheatFree)
        {
            notes.Add(AutopilotRestockRule.GrantRefusedLine(file));
        }
        else if (settings.Restock != AutopilotRestock.Trip)
        {
            notes.Add(settings.Restock == AutopilotRestock.Grant
                ? $"restock = grant in {file}: a supply line under its trip line is topped up in place by the server mod's item verb (check, ask, check; one recovery; then a stop by name), never by a town trip"
                : $"restock = stop in {file}: a supply line under its trip line ends the run by name ({AutopilotRestockRule.StopPrefix}<line>) in place of a town trip");
        }

        Notes = notes.AsReadOnly();
        LadderHeld = [.. LadderGrounds(committed).Concat(LadderGrounds(Ladder)).Distinct(StringComparer.Ordinal).Where(g => Refusal(g, GroundTaker.Ladder) is not null && (holdOverride is null || catalog.Contains(g)))];
    }

    /// <summary>The one line of a host with no store for the file (the headless host): it reads none, and the committed ladder and the command line decide, as before.</summary>
    public const string NoStoreLine = "autopilot settings: this host has no store for the character's settings file, so none is read: the committed ladder and the command line decide where she hunts, as before";

    /// <summary>
    /// The start line of <c>gates = ignore</c>: which entry reads it skips, and what stays. Fights' survival is never touched: the retreat, the losing race, the emergency heal and the way out stay as they are (the owner,
    /// 2026-12-01: keep retreats).
    /// </summary>
    /// <param name="file">The settings file's name.</param>
    public static string GatesIgnoredLine(string file) =>
        $"gates = ignore in {file}: the entry gates are off: the rungs' gates (skills, buff lines) and a gate read shut at the way out to a trial's, a kill task's or her own switch's ground hold nothing; the entry portal's level limits are not read before she sets off (the rung's outdoor fallback, an alternate's, a trial's, a kill task's and an order's portal check); the rating takes a ground whatever its survive verdict and its portal's limits. a ground's approach checks and the vitae burn are read and logged only (in place of the removed --autopilot-rung-holds=report). What stays: a ground's never word, a crossing given up by a race lost on every route, and every retreat, losing race, emergency heal and way out in a fight; the server still enforces a portal's limits on the way in";

    /// <summary>True when the file says <c>gates = ignore</c> (<see cref="GatesIgnoredLine"/>).</summary>
    public bool GatesIgnored => Settings.Gates == AutopilotGates.Ignore;

    private int _gatesTold;

    /// <summary>True the first time it is asked in the process: the run that asks it says <c>gates = ignore</c> on the screen once (<see cref="AutopilotPlain.GatesIgnored"/>).</summary>
    internal bool TellGatesOnce() => GatesIgnored && Interlocked.Exchange(ref _gatesTold, 1) == 0;

    /// <summary>The <c>restock</c> word in play: the file's, save <c>grant</c> for a cheat-free character, which is <c>trip</c> (<see cref="AutopilotRestockRule.GrantRefusedLine"/>).</summary>
    public AutopilotRestock Restock { get; }

    /// <summary>The materials of <c>[Salvage]</c> not set to <c>off</c>, by ACE's material id.</summary>
    public IReadOnlyDictionary<uint, Quartermaster.SalvageWant> SalvageWants { get; }

    /// <summary>The settings file's name, for the lines.</summary>
    public string File { get; }

    /// <summary>How the character plays, as the file said when the run started (<see cref="Mage.CharacterPolicy.Of"/>): a line changed in play (the steer desk) does not change it until her next start.</summary>
    public Mage.CharacterPolicy Policy { get; }

    /// <summary>The file's values.</summary>
    public AutopilotSettings Settings { get; }

    /// <summary>The committed ladder with the bands of the file's ground ranges laid over its rungs' grounds (<see cref="Over"/>) and the file's <c>plan_cast_chance</c>; the committed ladder itself when neither changes it.</summary>
    public Ladder Ladder { get; }

    /// <summary>What the file asks that is not done, and what overrides it: each logged at WARN once at the start.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>The start's line, logged once: each quest of the catalog this character is not given, with the reason (<see cref="QuestCatalog.NotFor"/>). Null when none is left out.</summary>
    public string? QuestsLeftOut => QuestCatalog.NotFor(Policy.Role) is { Count: > 0 } left
        ? $"quests left out for {Policy.Role.Title}, whoever asks for them: {string.Join("; ", left.Select(n => $"{n.Quest.Key}: {n.Why}"))}"
        : null;

    /// <summary>The grounds the committed or ranged ladder names (a rung's own ground or a live alternate) that the ladder may not take: held for the process (<see cref="NoteHolds"/>).</summary>
    public IReadOnlyList<string> LadderHeld { get; }

    /// <summary>The rules of <paramref name="settings"/> over <paramref name="committed"/>.</summary>
    /// <param name="file">The file's name.</param>
    /// <param name="settings">The file's values.</param>
    /// <param name="committed">The committed ladder of the character's role (<see cref="LadderLoader.For(Mage.CharacterRole)"/>).</param>
    /// <param name="catalog">The keys of every ground with a profile (<see cref="GroundCatalog.All"/>).</param>
    /// <param name="holdOverride"><c>--autopilot-hold-grounds</c>'s grounds when it was given, else null.</param>
    /// <param name="policy">How the character plays: its <see cref="Mage.CharacterPolicy.CheatFree"/> refuses <c>restock = grant</c>. Null: the file's own (<see cref="Mage.CharacterPolicy.Of"/>).</param>
    /// <param name="questOverride"><c>--autopilot-ladder-quests</c>'s value when it was given, else null: it decides her own quest picks for the run (<see cref="AutopilotOptions.QuestsByFile"/>), and a note says so.</param>
    public static AutopilotGroundRules Of(string file, AutopilotSettings settings, Ladder committed, IEnumerable<string> catalog, IEnumerable<string>? holdOverride = null, Mage.CharacterPolicy? policy = null, string? questOverride = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(committed);
        ArgumentNullException.ThrowIfNull(catalog);
        return new AutopilotGroundRules(file, settings, committed, catalog.ToHashSet(StringComparer.Ordinal), holdOverride?.ToHashSet(StringComparer.Ordinal), policy ?? Mage.CharacterPolicy.Of(settings), questOverride);
    }

    /// <summary>The rules of the character's role's ladder and the ground catalog.</summary>
    /// <param name="file">The file's name.</param>
    /// <param name="settings">The file's values.</param>
    /// <param name="holdOverride"><c>--autopilot-hold-grounds</c>'s grounds when it was given, else null.</param>
    /// <param name="policy">How the character plays: its <see cref="Mage.CharacterPolicy.CheatFree"/> refuses <c>restock = grant</c>. Null: the file's own (<see cref="Mage.CharacterPolicy.Of"/>).</param>
    /// <param name="questOverride"><c>--autopilot-ladder-quests</c>'s value when it was given, else null.</param>
    public static AutopilotGroundRules Of(string file, AutopilotSettings settings, IEnumerable<string>? holdOverride = null, Mage.CharacterPolicy? policy = null, string? questOverride = null) =>
        Of(file, settings, LadderLoader.For((policy ?? Mage.CharacterPolicy.Of(settings)).Role), GroundCatalog.All.Select(g => g.Key), holdOverride, policy, questOverride);

    /// <summary>
    /// The quest's word in force at <paramref name="level"/>: the file's (levels are <c>auto</c> there, <c>command</c> elsewhere), or today's word for a quest the file does not name (<see cref="AutopilotSettingsFile.QuestDefaults(Mage.CharacterRole)"/>);
    /// null for a key the file does not hold (a quest of the ladder's first rungs, or none of the catalog), which its own rules decide.
    /// </summary>
    /// <param name="quest">The quest's key.</param>
    /// <param name="level">Her level.</param>
    public AutopilotQuestUse? QuestUse(string quest, int level) =>
        quest is not null && _questDefaults.TryGetValue(quest, out var first) ? Settings.QuestUseAt(quest, level) ?? first : null;

    /// <summary>
    /// Why <paramref name="taker"/> may not start <paramref name="quest"/> at <paramref name="level"/>, by name, or null when it may: <c>off</c> refuses both her own pick and an order (<c>settings:off: ...</c>); <c>command</c>,
    /// and a level outside the quest's levels, refuses her own pick (<c>settings:command: ...</c>); <c>auto</c> refuses no one, and the quest's own rules (its band, its gate, its timer) still decide; <c>once</c> is <c>auto</c>
    /// until the quest was completed and <c>command</c> after (<c>settings:once: ...</c>). A quest the character is not given is refused whoever asks, whatever word the file has for it (<see cref="QuestCatalog.WhyNotFor"/>), and
    /// its own pick is refused a quest that fetches for nothing it runs (<see cref="QuestCatalog.NoUseFor"/>). Any other key the file does not hold is not the file's to refuse.
    /// </summary>
    /// <param name="quest">The quest's key.</param>
    /// <param name="taker">Who would start it.</param>
    /// <param name="level">Her level.</param>
    /// <param name="completions">How many times the quest was completed: <c>once</c> refuses her own pick from the first on. 0 when unknown.</param>
    public string? QuestRefusal(string quest, QuestTaker taker, int level, int completions = 0)
    {
        ArgumentNullException.ThrowIfNull(quest);
        if (QuestCatalog.WhyNotFor(quest, Policy.Role) is { } notHers)
        {
            return notHers;
        }

        return QuestUse(quest, level) switch
        {
            AutopilotQuestUse.Off => $"{QuestOffToken}: {quest} is off in {File}: nothing runs it, not even an order",
            AutopilotQuestUse.Once when taker == QuestTaker.Self && completions > 0 => string.Create(CultureInfo.InvariantCulture, $"{QuestOnceToken}: {quest} is once in {File} and was completed {completions} time(s): only an order from the keyboard or the MCP runs it again"),
            AutopilotQuestUse.Command when taker == QuestTaker.Self => Settings.QuestLevelsOf(quest) is { } levels
                ? string.Create(CultureInfo.InvariantCulture, $"{QuestCommandToken}: {quest} is {levels} in {File}, so at level {level} it is command: only an order from the keyboard or the MCP runs it")
                : $"{QuestCommandToken}: {quest} is command in {File}: only an order from the keyboard or the MCP runs it",
            _ => taker == QuestTaker.Self ? QuestCatalog.NoUseFor(quest, Policy.Role) : null,
        };
    }

    /// <summary>The token of a quest the file says is <c>off</c>: the menu's refusal and the start of every refusal line.</summary>
    public const string QuestOffToken = "settings:off";

    /// <summary>The token of a quest she may not pick by herself: <c>command</c>, or outside its levels.</summary>
    public const string QuestCommandToken = "settings:command";

    /// <summary>The token of a quest the file says is <c>once</c> and which was completed: only an order runs it again.</summary>
    public const string QuestOnceToken = "settings:once";

    /// <summary>The ground's word in the file (<see cref="AutopilotSettings.GroundUse"/>).</summary>
    /// <param name="ground">The ground's key.</param>
    public AutopilotGroundUse Use(string ground) => Settings.GroundUse(ground);

    /// <summary>
    /// Why <paramref name="taker"/> may not send her to <paramref name="ground"/>, by name (<c>settings:&lt;word&gt;: ...</c>, or the overriding option's), or null when it may. <c>never</c> refuses everyone;
    /// <c>command</c> refuses the ladder and the rating's own switch; <c>auto</c> refuses no one. A key with no profile is not the file's to refuse: its own rules refuse it. <c>--autopilot-hold-grounds</c>, when given, decides for the ladder.
    /// A level range is <c>auto</c> for the ladder, which puts the ground only where its range and the rungs say (<see cref="Ladder"/>), and for the rating at <paramref name="level"/> between its levels; outside them the rating
    /// is refused as <c>command</c> refuses it. With no level the range is <c>auto</c>.
    /// </summary>
    /// <param name="ground">The ground's key.</param>
    /// <param name="taker">Who would send her.</param>
    /// <param name="level">Her level, for a range; null: not known.</param>
    public string? Refusal(string ground, GroundTaker taker, int? level = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        if (taker == GroundTaker.Ladder && _holdOverride is not null)
        {
            return _holdOverride.Contains(ground) ? $"held for the session by {AutopilotOptions.HoldGroundsOption} (named at launch), which overrides the settings file {File}" : null;
        }

        if (!_catalog.Contains(ground))
        {
            return taker == GroundTaker.Rating ? $"settings:unknown: {ground} is not an available hunting ground" : null;
        }

        if (taker == GroundTaker.Rating && level is { } at && Settings.RangeOf(ground) is { } range && !range.Holds(at))
        {
            return string.Create(CultureInfo.InvariantCulture, $"settings:command: {ground} is {range} in {File}, so at level {at} it is command: only a hunt order from the keyboard or the MCP sends her there");
        }

        return Use(ground) switch
        {
            AutopilotGroundUse.Never => $"settings:never: {ground} is never in {File}: nothing sends her there",
            AutopilotGroundUse.Command when taker != GroundTaker.Order => $"settings:command: {ground} is command in {File}: only a hunt order from the keyboard or the MCP sends her there",
            _ => null,
        };
    }

    /// <summary>The ladder this ask reads: <see cref="Ladder"/> over the committed ladder it was built on; any other ladder (a test's own) as it is.</summary>
    /// <param name="ladder">The ladder the caller holds.</param>
    public Ladder Over(Ladder ladder) => ReferenceEquals(ladder, _committed) ? Ladder : ladder;

    /// <summary>
    /// Notes each of <see cref="LadderHeld"/> in <paramref name="holds"/> as held for the process (<see cref="ApproachHolds.NoteLaunch"/>), as a ground named by <c>--autopilot-hold-grounds</c> is: every check and way out of
    /// the ladder then holds it by name and hunts the rung's next allowed alternate or the rung below. Under that option's override its own grounds are noted already. Returns the grounds noted now.
    /// </summary>
    /// <param name="holds">The process's holds (<see cref="AutopilotOptions.ApproachHolds"/>).</param>
    public IReadOnlyList<string> NoteHolds(ApproachHolds holds)
    {
        ArgumentNullException.ThrowIfNull(holds);
        if (_holdOverride is not null)
        {
            return [];
        }

        var noted = new List<string>();
        foreach (var ground in LadderHeld)
        {
            if (holds.LaunchHeldOf(ground) is null)
            {
                holds.NoteLaunch(ground, Refusal(ground, GroundTaker.Ladder)!);
                noted.Add(ground);
            }
        }

        return noted;
    }

    /// <summary>A rung's own ground and its live alternates, in order.</summary>
    private static IEnumerable<string> LiveGrounds(LadderRung rung) =>
        rung.GroundKey is null || rung.Pending ? [] : new[] { rung.GroundKey }.Concat(rung.Alternates.Where(a => !a.Pending).Select(a => a.GroundKey)).Distinct(StringComparer.Ordinal);

    private static IEnumerable<string> LadderGrounds(Ladder ladder) => ladder.Rungs.Where(r => r.Kind == LadderRungKind.Ground).SelectMany(LiveGrounds);

    /// <summary>
    /// The committed ladder with the grounds of each good band the ranges make (<see cref="AutopilotSettings.Ladder"/>) over the ground rungs it holds whole: the first ground the rung's own, the rest its alternates in order.
    /// The rung keeps its key, band, move-on, bolt plan and target margin, and its gate is its new own ground's (<see cref="Grounds.Ladder.Gates"/>). A quest rung keeps its quests and a pending rung its pending ground. A band
    /// is refused by name, and the committed rungs stand for its levels, when it names a ground the catalog does not hold or when it cuts a rung (its first level is not a rung's first, or its last not a rung's last nor past
    /// the ladder's top): a rung's key and holds are the whole rung's. One cut is no refusal: the highest band ending inside a rung whose own grounds it names in the rung's order (as a file whose ranges end at 80 does), which
    /// leaves that rung as it is.
    /// </summary>
    private static Ladder Banded(Ladder committed, AutopilotSettings settings, IReadOnlySet<string> catalog, List<string> notes)
    {
        var good = new List<AutopilotLadderBand>();
        foreach (var band in settings.Ladder)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"the ground ranges at levels {band.From}-{band.To} ({string.Join(", ", band.Grounds)})");
            if (band.Grounds.FirstOrDefault(g => !catalog.Contains(g)) is { } unknown)
            {
                notes.Add($"{name} refused: no hunting ground '{unknown}', so the committed ladder's rungs stand for its levels");
                continue;
            }

            var first = committed.Rungs.FirstOrDefault(r => r.Band.Holds(band.From));
            var last = band.To >= committed.TopLevel ? committed.Rungs[^1] : committed.Rungs.FirstOrDefault(r => r.Band.Holds(band.To));
            // A cap: the file's highest band may end inside a rung whose grounds it names as the rung does. It changes nothing there, and the rung stands whole for the levels past it.
            var cap = first is not null && first.Band.From == band.From && last is not null && last.Band.To != band.To && settings.Ladder.All(b => b.From <= band.To)
                && LiveGrounds(last).SequenceEqual(band.Grounds, StringComparer.Ordinal);
            if (!cap && (first is null || first.Band.From != band.From || last is null || (band.To < committed.TopLevel && last.Band.To != band.To)))
            {
                var cut = first is not null && first.Band.From != band.From ? first : last;
                var what = cut is null ? string.Create(CultureInfo.InvariantCulture, $"it starts past the ladder's top {committed.TopLevel}")
                    : string.Create(CultureInfo.InvariantCulture, $"it cuts the rung {cut.Key} (levels {cut.Band.From}-{cut.Band.To})");
                notes.Add($"{name} refused: {what}; the levels where the same grounds' ranges hold start at a rung's first level and end at a rung's last, since a rung is keyed and held whole; the committed rungs stand for those levels");
                continue;
            }

            // An early window for the next primary is evaluated by Ahead,
            // with its own gate and target margin. Treating it as an ordinary
            // alternate here would also give it the easier ground's gate.
            var next = committed.Rungs.FirstOrDefault(r => r.Band.From == band.To + 1)?.GroundKey;
            good.Add(next is not null && band.Grounds.Skip(1).Contains(next, StringComparer.Ordinal)
                && settings.Ladder.Any(b => b.From == band.To + 1 && b.Grounds[0] == next)
                ? band with { Grounds = [.. band.Grounds.Where(g => g != next)] }
                : band);
        }

        var changed = false;
        var rungs = new List<LadderRung>(committed.Rungs.Count);
        foreach (var rung in committed.Rungs)
        {
            var band = good.FirstOrDefault(b => b.Holds(rung.Band.From));
            if (band is null || rung.Kind != LadderRungKind.Ground || rung.Pending || LiveGrounds(rung).SequenceEqual(band.Grounds, StringComparer.Ordinal))
            {
                rungs.Add(rung);
                continue;
            }

            changed = true;
            rungs.Add(rung with
            {
                GroundKey = band.Grounds[0],
                Landblock = LandblockOf(committed, band.Grounds[0]),
                Alternates = [.. band.Grounds.Skip(1).Select(g => new LadderAlternate(g, LandblockOf(committed, g), false, null))],
            });
        }

        return changed ? committed.WithRungs(rungs.AsReadOnly()) : committed;
    }

    // The landblock the committed ladder gives a ground (a rung's own, else an alternate's); null when it names none, as an outdoor ground over several has.
    private static ushort? LandblockOf(Ladder ladder, string ground) =>
        ladder.Rungs.FirstOrDefault(r => string.Equals(r.GroundKey, ground, StringComparison.Ordinal))?.Landblock
        ?? ladder.Rungs.SelectMany(r => r.Alternates).FirstOrDefault(a => string.Equals(a.GroundKey, ground, StringComparison.Ordinal))?.Landblock;
}
