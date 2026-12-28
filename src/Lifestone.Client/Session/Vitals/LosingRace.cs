using System.Globalization;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// M6 14 the losing race (live 2026-11-15 04:13:27 UTC, <c>cache/m6/14/live/ladder25</c>: the climber, level 69 and 206 health, died on the Tusker Holding's approach while the travel vitals guard cast Drain Health Other I eight times in a
/// row at about 6 health a second against 10 to 20 coming in, and nothing took her home): the seconds Lifestone Recall needs to take her out of a fight, from ACE and the live casts.
/// </summary>
public static class RecallWayOut
{
    /// <summary>
    /// Lifestone Recall's cast, from the send to the server's end of the cast: the median of the 135 live casts of <c>cache/m6/14/live</c> (the Action API's <c>ms=</c> on <c>CastSpell spell=1635</c>, 2026-11-13 to 2026-11-15 UTC: the least
    /// 2.441 s, the median 2.449 s, the most 3.392 s). A measure, not a guess; the cast's gestures are ACE's (<c>SpellFormula.WindupGestures</c>, the spell's scarabs).
    /// </summary>
    public const double CastSeconds = 2.45;

    /// <summary>
    /// ACE's delay between the recall's effect and the teleport: <c>HandleCastSpell_PortalRecall</c> queues <c>DoPreTeleportHide</c>, <c>AddDelaySeconds(2.0f)</c>, then <c>TeleToPosition</c> (@95ef426d
    /// <c>WorldObjects/WorldObject_Magic.cs:1141-1145</c>); the creatures go on hitting her until she is in portal space. Live the teleport came 1.03 s after the client saw the cast end (13:03:19.77 to 13:03:20.80 UTC on 2026-11-14), so
    /// the cast plus the delay is about a second on the safe side.
    /// </summary>
    public const double AceDelaySeconds = 2.0;

    /// <summary>The seconds from the recall's send to the teleport: <see cref="CastSeconds"/> plus <see cref="AceDelaySeconds"/>.</summary>
    public const double Seconds = CastSeconds + AceDelaySeconds;

    /// <summary>The seconds the way home of <paramref name="role"/> takes from the order to the teleport: her cast and the server's delay, or the whole motion of /lifestone.</summary>
    public static double SecondsOf(CharacterRole role) => role.HomeByCommand ? RemedyTimes.Lifestone : Seconds;

    /// <summary>
    /// The health the way out needs: the incoming over its seconds and one largest hit, the way out's margin. The one home of the sum that the race's line (<see cref="LosingRace"/>), the retreat lines and the approach check
    /// (<see cref="FightLines"/>, <see cref="ApproachCheck"/>) read against her health. For a way out by /lifestone it is the reserve a fight is chosen and fought on; what the motion itself takes is <see cref="Takes"/>.
    /// </summary>
    /// <param name="perSecond">The damage a second on her.</param>
    /// <param name="largestHit">The largest single hit that can land.</param>
    /// <param name="seconds">The way out's seconds: <see cref="Seconds"/> unless a cast in flight holds her hands first.</param>
    /// <param name="his">His stamina, for a role that swings: at none they hit him harder.</param>
    public static double Need(double perSecond, double largestHit, double seconds = Seconds, RaceStamina? his = null) =>
        (his?.WayOutLoss(Math.Max(0, perSecond), Math.Max(0, seconds)) ?? (Math.Max(0, perSecond) * Math.Max(0, seconds))) + Math.Max(0, largestHit);

    /// <summary>
    /// The health /lifestone takes of him with creatures on him. The command puts him in peace mode and then binds his hands for its whole motion (<c>Player.HandleActionTeleToLifestone</c>, Player_Location.cs:132-195 @95ef426d),
    /// so its seconds are at <see cref="BlowsInPeace"/>, and the margin is a largest hit of those.
    /// </summary>
    /// <param name="lossPerSecond">The loss a second as he stands now.</param>
    /// <param name="largestHit">The largest hit as he stands now.</param>
    /// <param name="busySeconds">The seconds before the command can go.</param>
    /// <param name="inPeace">What the creatures on him do to him in peace mode.</param>
    public static double Takes(double lossPerSecond, double largestHit, double busySeconds, in BlowsInPeace inPeace) =>
        MotionLoss(lossPerSecond, busySeconds, inPeace.PerSecond) + LargestOf(largestHit, in inPeace);

    /// <summary>
    /// The health at or under which he goes home by /lifestone from a fight he will not live through: what it takes with no stamina left, as his is often gone by then, one more heal's seconds with their spread before it, and a
    /// second largest hit. A lower line is jumped over: one hit, or the last of his stamina, and his health no longer pays for the motion.
    /// </summary>
    /// <param name="lossPerSecond">The loss a second as he stands now.</param>
    /// <param name="largestHit">The largest hit as he stands now.</param>
    /// <param name="busySeconds">The seconds before the command can go.</param>
    /// <param name="nextCastSeconds">The seconds of the heal he would take next.</param>
    /// <param name="inPeace">What the creatures on him do to him in peace mode.</param>
    public static double GoesHomeAt(double lossPerSecond, double largestHit, double busySeconds, double nextCastSeconds, in BlowsInPeace inPeace) =>
        MotionLoss(lossPerSecond, Math.Max(0, busySeconds) + Math.Max(0, nextCastSeconds) + SpreadSeconds, inPeace.AtNone) + (2 * LargestOf(largestHit, in inPeace));

    private static double MotionLoss(double lossPerSecond, double before, double inPeace) => (Math.Max(0, lossPerSecond) * Math.Max(0, before)) + (Math.Max(Math.Max(0, lossPerSecond), inPeace) * RemedyTimes.Lifestone);

    private static double LargestOf(double largestHit, in BlowsInPeace inPeace) => Math.Max(Math.Max(0, largestHit), inPeace.LargestHit);

    /// <summary>The way out in words, for the lines that use it.</summary>
    public static string Words => string.Create(CultureInfo.InvariantCulture, $"{Seconds:0.##} s (Lifestone Recall's cast {CastSeconds:0.##} s, the live median, and ACE's recall delay {AceDelaySeconds:0.#} s)");

    /// <summary><see cref="Words"/> for the way home the race was read on.</summary>
    /// <param name="command">It is /lifestone (<see cref="LosingRaceInput.WayOutBinds"/>).</param>
    public static string WordsOf(bool command) => command ? string.Create(CultureInfo.InvariantCulture, $"{RemedyTimes.Lifestone:0.##} s (the motion of /lifestone, which holds the hands to its end)") : Words;

    /// <summary>The slowest of the same 135 live recall casts less their median (<see cref="CastSeconds"/>): 3.392 s less 2.449 s, to the next tenth. The leave line's margin keeps it for a slow cast.</summary>
    public const double SpreadSeconds = 1.0;

    /// <summary>
    /// The health at or under which she is out of time (<see cref="LosingRaceAnswer.OutOfTime"/>): the loss over her next cast and the way out, and a margin of a slow recall's <see cref="SpreadSeconds"/> of the loss. While no heal
    /// keeps up, a hit cannot be healed back, so the margin is the largest hit when that is more. The one home of "one more cast still leaves her time to get out".
    /// </summary>
    /// <param name="perSecond">The loss a second.</param>
    /// <param name="largestHit">The largest single hit that can land.</param>
    /// <param name="nextCastSeconds">The seconds of the cast she would start next.</param>
    /// <param name="wayOutSeconds">Her time to get out.</param>
    /// <param name="healKeepsUp">The heal she can sustain holds the loss.</param>
    /// <param name="his">See <see cref="Need"/>.</param>
    public static double LeaveLine(double perSecond, double largestHit, double nextCastSeconds, double wayOutSeconds, bool healKeepsUp, RaceStamina? his = null) =>
        Need(perSecond, Math.Max(healKeepsUp ? 0 : largestHit, Math.Max(0, perSecond) * SpreadSeconds), Math.Max(0, wayOutSeconds) + Math.Max(0, nextCastSeconds), his);

    /// <summary>
    /// True when her health is low enough for a lost race to send her home (<see cref="LosingRace.Decide"/>): at most one largest hit and the loss over the way out, the longest heal cast seeded
    /// (<see cref="MeasuredHeals.DrainSecondsSeed"/>, <see cref="MeasuredHeals.SelfSecondsSeed"/>) and the slow recall's spread.
    /// </summary>
    /// <param name="health">Her health now.</param>
    /// <param name="lossPerSecond">The loss a second: the larger of the measured and the modelled (<see cref="LosingRace.Loss"/>).</param>
    /// <param name="largestHit">The largest single hit that can land.</param>
    /// <param name="busySeconds">The seconds of the cast in flight.</param>
    /// <param name="wayOutSeconds">The seconds the way out takes (<see cref="SecondsOf"/>).</param>
    public static bool MayMatter(double health, double lossPerSecond, double largestHit, double busySeconds, double wayOutSeconds = Seconds) =>
        lossPerSecond > 0 && health <= Math.Max(0, largestHit) + (lossPerSecond * (wayOutSeconds + Math.Max(0, busySeconds) + Math.Max(MeasuredHeals.DrainSecondsSeed[^1], MeasuredHeals.SelfSecondsSeed[^1]) + SpreadSeconds));
}

/// <summary>One attacker on her, for the kills about to land (<see cref="LosingRace.Decide"/>).</summary>
/// <param name="Guid">Its guid.</param>
/// <param name="Name">Its name.</param>
/// <param name="HealthLeft">Its health left in the one picture.</param>
/// <param name="InFlight">The damage her projectiles in flight are expected to deal it (<see cref="Mage.ProjectilesInFlight.DamageOn"/>).</param>
/// <param name="PerCast">The damage one more cast of hers is expected to deal it: her damage a second on it times one bolt's seconds; 0 when not read.</param>
/// <param name="IncomingPerSecond">Its share of the incoming: its kind's rate over the ones of the kind on her.</param>
public readonly record struct RaceAttacker(uint Guid, string Name, double HealthLeft, double InFlight, double PerCast, double IncomingPerSecond);

/// <summary>What <see cref="LosingRace.Decide"/> reads at one moment: her side and the kill side.</summary>
/// <param name="Health">Her health now.</param>
/// <param name="IncomingPerSecond">The damage a second the hostile watch measures, the dead attackers' share taken out (<see cref="Autopilot.HostileWatch.LivingShare"/>).</param>
/// <param name="BiggestHit">The largest hit measured while the attack lasts (a critical can land in the way out).</param>
/// <param name="HealPerSecond">The health a second the best heal she could cast gives her, measured where it can be (<see cref="MeasuredHeals"/>): its landing chance times its heal over its cast seconds.</param>
/// <param name="NextCastSeconds">The seconds of the heal she would cast next: the way out starts after it.</param>
/// <param name="WayOutSeconds">The seconds the way out needs: <see cref="RecallWayOut.Seconds"/>, and <see cref="LosingRaceInput.BusySeconds"/> before it while a cast is in flight.</param>
public readonly record struct LosingRaceInput(uint Health, double IncomingPerSecond, double BiggestHit, double HealPerSecond, double NextCastSeconds, double WayOutSeconds)
{
    /// <summary>Her health's measured change a second over the last seconds, heals and drains in it (<see cref="HealthTrend"/>), or null when not measured: the two rates decide then.</summary>
    public double? TrendPerSecond { get; init; }

    /// <summary>
    /// The damage a second measured before the dead attackers' share was taken out: the plain mean of every hit of the last <see cref="RecentHits.AverageSeconds"/> (for the words). The incoming is over it only by the derived rate
    /// of a kind heard under that window (<c>AutopilotVitalsGuard.IncomingNow</c>), and the words say so.
    /// </summary>
    public double IncomingAllPerSecond { get; init; } = double.NaN;

    /// <summary>The attackers on her (alive, heard attacking, standing within reach).</summary>
    public int Attackers { get; init; }

    /// <summary>Their known remaining health together (<see cref="KnownTargetHealth"/>), or null when one's health is not known (the kill side cannot be counted on).</summary>
    public double? AttackersHealth { get; init; }

    /// <summary>Her measured damage a second (<see cref="KillRate"/>), or null when not measured.</summary>
    public double? KillPerSecond { get; init; }

    /// <summary>Why the kill side is not read, or null.</summary>
    public string? KillUnknown { get; init; }

    /// <summary>The incoming kind by kind, in words (the measured, the derived while new, the living), or null.</summary>
    public string? IncomingWhy { get; init; }

    /// <summary>The kill side attacker by attacker, in words (the health left, the bolts' landing share and ACE's resist roll, the seconds), or null.</summary>
    public string? KillDetail { get; init; }

    /// <summary>
    /// M6 the race against the kills (docs/session.md section 140): false when her mana pays no heal now (the guard's pick found no Heal Self and no drain her mana covers, or the way out's reserve refuses the heal it would cast). The heal
    /// she can sustain then counts nothing: the net loss is the whole incoming, and the race is read as before this rule (the kills against the seconds her health gives at the full incoming).
    /// </summary>
    public bool HealPaid { get; init; } = true;

    /// <summary>Why no heal is paid, in the words of the race; null for a mage's, her mana.</summary>
    public string? NoHealWhy { get; init; }

    /// <summary>
    /// M6 the race against the kills: one bolt's seconds (the mean of her War Magic casts measured over <see cref="KillRate.WindowSeconds"/>, else the fight's derived bolt, <see cref="KillRate.DerivedBoltSeconds"/>), or NaN when not read:
    /// a held race then heals before it lets a bolt go.
    /// </summary>
    public double BoltSeconds { get; init; } = double.NaN;

    /// <summary>
    /// The damage a second of the hits landing now (<see cref="RecentHits"/>' read). With the measured loss it says how low she must be before the race is judged lost (<see cref="RecallWayOut.MayMatter"/>); NaN when not read: the
    /// incoming stands in.
    /// </summary>
    public double HitsPerSecond { get; init; } = double.NaN;

    /// <summary>His stamina and what the attackers cost it, for a role that swings; null for one that casts its attack.</summary>
    public RaceStamina? Stamina { get; init; }

    /// <summary>Expected immediate health from a reliable, selected Heal Self with the recall mana left over.</summary>
    public double RecoverableHealth { get; init; }

    /// <summary>A reliable self heal remains affordable with recall reserved even when a drain is the current pick.</summary>
    public bool SelfHealAvailable { get; init; }

    /// <summary>The attackers on her one by one, for the kills about to land (the owner's ruling of 2026-11-24); empty when not read.</summary>
    public ReadOnlyMemory<RaceAttacker> Each { get; init; }

    /// <summary>The way out is the /lifestone command (<see cref="CharacterRole.HomeByCommand"/>): nothing can be done in its motion, and no hit ends it (<c>Player.HandleActionTeleToLifestone</c>, Player_Location.cs:135-195 @95ef426d).</summary>
    public bool WayOutBinds { get; init; }

    /// <summary>What the attackers do to him in the motion of /lifestone; nothing for a role that casts its attack.</summary>
    public BlowsInPeace InPeace => Attackers > 0 && Stamina is { } his ? his.OnHim.InPeace : default;

    /// <summary>The way out's own seconds, with nothing in flight before it.</summary>
    public double WayOutAlone => WayOutBinds ? RemedyTimes.Lifestone : RecallWayOut.Seconds;

    /// <summary>
    /// What his health lost in the last seconds was the work of attackers that are dead, with none left alive on him: it goes on no longer, and a way out that binds the hands takes him from the rest that heals him. A loss with no
    /// attacker's hit in it (a floor that burns) is still a loss.
    /// </summary>
    public bool LossIsOver => WayOutBinds && !Engaged && IncomingAllPerSecond > 0;

    /// <summary>Something is on him or strikes him. One that has missed him for a whole window measures no loss, and still costs him in peace mode.</summary>
    public bool Engaged => Attackers > 0 || IncomingPerSecond > 0;

    /// <summary>
    /// The seconds her hands stay on a cast in flight before the recall can be cast (<see cref="Actions.ActionApi.CastHandsNow"/>), already in <see cref="WayOutSeconds"/>; 0 with none. ACE gives a non-PK player no way to cancel a cast
    /// once sent (<c>Player.DoCastSpell_Inner</c>, Player_Magic.cs @95ef426d).
    /// </summary>
    public double BusySeconds { get; init; }

    /// <summary>Target of an already sent tracking bolt while the magic lane is occupied. No damage is credited here.</summary>
    public uint CommittedBoltTarget { get; init; }

    /// <summary>The cast in flight and where its seconds came from, for the words; null with none.</summary>
    public string? BusyWhy { get; init; }

    /// <summary>
    /// The health the cast in flight gives her when it lands, when it is one of her heals (Heal Self, a health drain); 0 with none, or when the cast in flight heals nothing. The race is then read at its landing
    /// (<see cref="LosingRace.Decide"/>; docs/session.md section 140).
    /// </summary>
    public double HealInFlight { get; init; }
}

/// <summary>What <see cref="LosingRace.Decide"/> answers.</summary>
/// <param name="Losing">Her health is falling (measured; with no trend measured, the two rates say so) and the heal she can sustain is under the incoming: every heal only slows the loss.</param>
/// <param name="Lost">
/// She does not kill what is on her first (<see cref="LosingRaceAnswer.KillsFirst"/>), and either her health is falling and she is out of time (<see cref="LosingRaceAnswer.OutOfTime"/>), or she is losing and the kills take longer than
/// her health lasts above the way out's need at the net loss: she leaves now.
/// </param>
/// <param name="SecondsLeft">The seconds her health lasts at the incoming rate with no heal, after one largest hit.</param>
/// <param name="SecondsNeeded">The seconds the next heal's cast and the way out need.</param>
/// <param name="Need">The health the way out needs: the incoming over its seconds and one largest hit.</param>
public readonly record struct LosingRaceAnswer(bool Losing, bool Lost, double SecondsLeft, double SecondsNeeded, double Need)
{
    /// <summary>Her health is falling (measured), or, with no trend measured, the heal is under the incoming.</summary>
    public bool Falling { get; init; }

    /// <summary>The heal she can sustain holds the incoming.</summary>
    public bool HealHolds { get; init; }

    /// <summary>The seconds she needs to kill what is on her at her measured damage a second (infinity when not read).</summary>
    public double KillSeconds { get; init; } = double.PositiveInfinity;

    /// <summary>The seconds her health gives at the full incoming once she stops healing, before it reaches the way out's need.</summary>
    public double LiveSeconds { get; init; }

    /// <summary>She kills what is on her before her health reaches the way out's need at the full incoming (no heal at all): she fights on.</summary>
    public bool KillsFirst { get; init; }

    /// <summary>M6 the race against the kills: the net loss a second, the incoming less the heal she can sustain (the whole incoming when her mana pays no heal, <see cref="LosingRaceInput.HealPaid"/>).</summary>
    public double NetLossPerSecond { get; init; }

    /// <summary>M6 the race against the kills: the seconds her health lasts above the way out's need at the net loss (infinity when nothing is lost).</summary>
    public double NetSeconds { get; init; } = double.PositiveInfinity;

    /// <summary>M6 the race against the kills: she kills what is on her within <see cref="NetSeconds"/>.</summary>
    public bool OutlastsKills { get; init; }

    /// <summary>
    /// Her health is at or under <see cref="LeaveLine"/>: one more cast would leave her no time to get out. Falling and not killing first, she leaves, whatever heal she could sustain. With a heal that keeps up and no time left for
    /// the way out itself, it is false: the heal is then all she has.
    /// </summary>
    public bool OutOfTime { get; init; }

    /// <summary>The health that line stands at (<see cref="RecallWayOut.LeaveLine"/>).</summary>
    public double LeaveLine { get; init; }

    /// <summary>
    /// M6 the race against the kills: losing, not killing first at the full incoming, but outlasting the kills at the net loss and not out of time: the race is held, and she fights back and keeps healing (M5 D88); the leave does not fire.
    /// </summary>
    public bool Held { get; init; }

    /// <summary>
    /// M6 the race against the kills: one more bolt still leaves her the next heal above the way out's need at the full incoming (<see cref="LiveSeconds"/> covers <see cref="LosingRaceInput.BoltSeconds"/> and the next heal's cast). A held
    /// race lets the bolt go when it fits and heals first when it does not.
    /// </summary>
    public bool BoltFits { get; init; }

    /// <summary>
    /// The kills about to land (the owner's ruling of 2026-11-24): the attackers whose health left is covered by her projectiles in flight and the casts she can finish before her health reaches the way out's need at the full
    /// incoming. 0 when none were counted. With some, the race was read again on the survivors, and this answer is that read unless it was lost too.
    /// </summary>
    public int NearKills { get; init; }

    /// <summary>The kills about to land in words with their numbers, or null when none were counted.</summary>
    public string? NearWords { get; init; }

    /// <summary>
    /// The race reads lost ahead (<see cref="LosingRace.Forecast"/>), but by the damage that has landed her health is still high (<see cref="RecallWayOut.MayMatter"/>): she stays and fights, and <see cref="Held"/> says so.
    /// </summary>
    public bool NotYet { get; init; }

    /// <summary>The race is lost and the way out is no answer: the motion of /lifestone (<see cref="LosingRaceInput.WayOutBinds"/>) takes more than the health left (<see cref="WayOutTakes"/>). Fighting on is the better chance.</summary>
    public bool NoWayOut { get; init; }

    /// <summary>The health the motion of /lifestone takes (<see cref="RecallWayOut.Takes"/>); NaN for a way out that does not bind the hands.</summary>
    public double WayOutTakes { get; init; } = double.NaN;

    /// <summary>The health at or under which he goes home by /lifestone from a fight he will not live through (<see cref="RecallWayOut.GoesHomeAt"/>); NaN for a way out that does not bind the hands.</summary>
    public double GoesHomeAt { get; init; } = double.NaN;

    /// <summary>With the heals he has he lives to the last kill as the fight goes on average (<see cref="StaminaWalk.FallsAt"/>), whatever a way out would need. Read only for one that binds the hands.</summary>
    public bool LivesToTheEnd { get; init; }

    /// <summary>He stays, for he lives through it: his heals hold, or he lives to the last kill. Read only for a way out that binds the hands.</summary>
    public bool LivesThrough { get; init; }

    /// <summary>Recheck a possible finishing hit while recall cannot start. This grants no extra cast.</summary>
    public bool AwaitingBolt { get; init; }

    /// <summary>Spend this decision on the affordable direct heal, never a fresh attack.</summary>
    public bool HealFirst { get; init; }

    /// <summary>Losing, but she kills first, or the race is held and the next bolt fits: the guard lets the fight go on rather than heal.</summary>
    public bool FightsOn => Losing && (KillsFirst || (Held && BoltFits));

    /// <summary>The seconds until his stamina is gone (<see cref="LosingRaceInput.Stamina"/>); infinity when it lasts to the last kill or is not counted.</summary>
    public double StaminaSeconds { get; init; } = double.PositiveInfinity;

    /// <summary>The casts of the spell that gives him stamina which let him live to the last kill, or bring him nearest to it (<see cref="StaminaWalk.Casts"/>); 0 where he needs none, or none helps.</summary>
    public int StaminaCasts { get; init; }

    /// <summary>Her health when the heal in flight lands, the health this answer was read at (<see cref="LosingRaceInput.HealInFlight"/>); NaN when it was read now.</summary>
    public double LandingHealth { get; init; } = double.NaN;
}

/// <summary>
/// M6 14 the losing race (the owner's survival layer, 2026-11-09: keeping her alive is one layer above walks and fights; check, act, check; the lead, 2026-11-15: fight the way there and kill everything that attacks, a recall is for a fight
/// she cannot win): pure, from measured and known data, both sides of the fight.
/// <list type="bullet">
/// <item><b>Her side</b>: her health's measured trend (<see cref="LosingRaceInput.TrendPerSecond"/>): rising or level is not losing, whatever the two rates say (live 06:04:07 UTC: 166 of 206 and rising, recalled on 15.7 against 16.2).
/// Falling, the heal she can sustain (<see cref="LosingRaceInput.HealPerSecond"/>) against the incoming of the attackers still alive: a heal that holds it is not losing either. With no trend measured, the rates decide alone.</item>
/// <item><b>The kill side</b>: the attackers' known remaining health over her measured damage a second, against the seconds her health gives at the full incoming once she stops healing before it reaches the way out's need (the incoming
/// over <see cref="LosingRaceInput.WayOutSeconds"/> and a largest hit). Killing first, she fights on (<see cref="LosingRaceAnswer.FightsOn"/>); an attacker whose health is not known, or her damage not measured, is no kill she can count on.</item>
/// <item><b>The race against the kills</b> (M6, docs/session.md section 140; the owner, 2026-11-21: she recalled at 143 of 254 on a deficit of 0.4 a second, live run 12 20:49:29 UTC): killing first at the full incoming is not the only way to
/// hold. The race is held (<see cref="LosingRaceAnswer.Held"/>) when the kills take no longer than her health lasts above the same line, the way out's need (the incoming over <see cref="LosingRaceInput.WayOutSeconds"/> and one
/// largest hit, the way out's margin), at the net loss: the incoming less the heal she can sustain (<see cref="LosingRaceAnswer.NetSeconds"/>). Held, she fights back and keeps healing (M5 D88): a bolt goes while one more bolt still leaves
/// the next heal above the line at the full incoming (<see cref="LosingRaceAnswer.BoltFits"/>), else the heal first. Her mana paying no heal (<see cref="LosingRaceInput.HealPaid"/>) makes the net loss the whole incoming.</item>
/// <item><b>Leave now against can she win</b>: <see cref="Forecast"/> reads the race to its end at any health; <see cref="Decide"/>, the leave, calls it lost only under <see cref="RecallWayOut.MayMatter"/>'s figure, worked from the damage that has landed.</item>
/// <item><b>Lost</b> when she does not kill first and either she is falling and out of time (<see cref="RecallWayOut.LeaveLine"/>: one more cast would leave her no time to get out, whatever heal she could sustain, as the heal she could
/// cast is not the heal she is casting), or she is losing and the kills outlast her health at the net loss too. Live 06:17:07 to 06:17:11.9 UTC: 122 to 50 over one resisted drain and the retry's second. The net loss assumes her heals
/// keep pace beside her bolts; a held race is read again at every pick, and the time she spends bolting is at the full incoming, so a race held at one pick can be lost at the next.</item>
/// <item><b>A way home that binds the hands</b> (<see cref="LosingRaceInput.WayOutBinds"/>, /lifestone): <see cref="Decide"/> keeps him in a fight he lives through and lets him fell the one that is about to fall; from any other he
/// goes while his health still pays for the motion with all of them on him (<see cref="RecallWayOut.GoesHomeAt"/>), and once it no longer does he fights on (docs/hazzard.md).</item>
/// </list>
/// The caller hands over to the leave (the survival layer's, or the autopilot's retreat by Lifestone Recall) only while the recall is paid; the guard heals on otherwise, and says so.
/// </summary>
public static class LosingRace
{
    /// <summary>
    /// Leave now? The one answer for a hunt and a walk (the owner, 2026-12-17: one rule, she stays and fights): <see cref="Forecast"/>'s read, not lost while her health is over <see cref="RecallWayOut.MayMatter"/>'s figure, worked
    /// from what has landed (the hits now, or the measured loss). The expected damage of a creature that has hardly struck does not send her home.
    /// </summary>
    /// <param name="i">The inputs.</param>
    public static LosingRaceAnswer Decide(in LosingRaceInput i)
    {
        var a = Forecast(in i);
        var loss = Loss(double.IsNaN(i.HitsPerSecond) ? i.IncomingPerSecond : i.HitsPerSecond, i.TrendPerSecond);
        if (i.WayOutBinds)
        {
            return ByCommand(in i, in a, loss);
        }

        // ACE cannot start recall until the current cast releases her hands. A finisher's
        // damage can be unknown and its target may already have vanished from Each.
        // Keep reevaluating while locked, without assuming a hit or queuing another bolt.
        // Leave immediately if the remaining lock itself threatens survival.
        var pressure = Loss(i.IncomingPerSecond, i.TrendPerSecond);
        if (a.Lost && i.CommittedBoltTarget != 0 && i.BusySeconds > 0 && i.HealPaid &&
            i.WayOutSeconds >= RecallWayOut.Seconds + i.BusySeconds && i.HealInFlight == 0 &&
            (i.RecoverableHealth > 0 || i.SelfHealAvailable) &&
            i.Health > i.BiggestHit + pressure * (i.BusySeconds + RecallWayOut.SpreadSeconds))
        {
            return a with { Lost = false, NotYet = true, AwaitingBolt = true, BoltFits = false };
        }
        // At the Crag a Pillar died before the cast even freed her hands. Do not latch a recall
        // during that interval if even a miss leaves the full escape, largest hit and a second
        // of incoming covered. Check afresh every tick. Never advance the speculative forecast.
        if (a.Lost && i.CommittedBoltTarget != 0 && i.BusySeconds > 0 && i.WayOutSeconds >= RecallWayOut.Seconds + i.BusySeconds
            && i.HealInFlight == 0 && i.HealPaid && a.LiveSeconds > 1)
        {
            foreach (var attacker in i.Each.Span)
            {
                if (attacker.Guid == i.CommittedBoltTarget && attacker.IncomingPerSecond > 0
                    && attacker.HealthLeft > 0 && attacker.HealthLeft <= attacker.PerCast && attacker.InFlight == 0)
                {
                    return a with { Lost = false, NotYet = true, AwaitingBolt = true };
                }
            }
        }

        // Two almost simultaneous hits can open the short-interval gate while most of the
        // forecast is still inferred. If a direct heal beats the full loss over its cast and
        // leaves the entire escape margin, take that heal and measure again before a recall.
        // At 165/291 the Crag's two Wisps were already beatable at the net loss.
        // A heal queued behind recoil was still one frame short of showing as in flight.
        // When we know the remaining kill time, budget this cast as well as those kills.
        var canFinish = double.IsFinite(a.KillSeconds) && a.NetSeconds > a.KillSeconds + i.NextCastSeconds &&
            i.Health > i.BiggestHit + pressure * (i.BusySeconds + i.NextCastSeconds + RecallWayOut.SpreadSeconds);
        if (a.Lost && i.HealPaid && i.RecoverableHealth > 0 && i.HealInFlight == 0 && i.NextCastSeconds > 0 &&
            i.IncomingAllPerSecond > 0 && i.TrendPerSecond.HasValue &&
            (Loss(i.IncomingAllPerSecond, i.TrendPerSecond) < i.HealPerSecond || canFinish) &&
            i.IncomingPerSecond > i.HealPerSecond && a.LiveSeconds > RecallWayOut.SpreadSeconds &&
            i.RecoverableHealth > pressure * i.NextCastSeconds &&
            i.Health + i.RecoverableHealth > a.LeaveLine)
        {
            return a with { Lost = false, NotYet = true, Held = true, BoltFits = false, HealFirst = true };
        }

        return !a.Lost || RecallWayOut.MayMatter(i.Health, loss, i.BiggestHit, i.BusySeconds, i.WayOutAlone) ? a : NotYet(in a);
    }

    private static LosingRaceAnswer NotYet(in LosingRaceAnswer a) => a with { Lost = false, NotYet = true, Held = a.Losing && !a.KillsFirst };

    /// <summary>
    /// The leave of one whose way out is /lifestone. Nothing heals him in its motion and his shield is down in it, so he stays in every fight he lives through, and in one he does not once his health no longer pays for the motion
    /// (<see cref="RecallWayOut.Takes"/>). Between the two he goes, at <see cref="RecallWayOut.GoesHomeAt"/>. docs/hazzard.md, "The way home is the /lifestone command".
    /// </summary>
    private static LosingRaceAnswer ByCommand(in LosingRaceInput i, in LosingRaceAnswer a, double loss)
    {
        if (a.HealHolds || a.LivesToTheEnd)
        {
            return a with { Lost = false, OutOfTime = false, Held = a.Losing && !a.KillsFirst, LivesThrough = true };
        }

        if (a is { NearKills: > 0, Lost: false }) // he fells the next one first: the motion costs less with fewer on him, and the race is asked again then
        {
            return NotYet(in a);
        }

        var health = double.IsNaN(a.LandingHealth) ? i.Health : a.LandingHealth;
        return health <= a.WayOutTakes ? a with { Lost = false, NoWayOut = true, Held = false }
            : loss > 0 && health <= a.GoesHomeAt ? a with { Lost = true, Held = false }
            : NotYet(in a);
    }

    /// <summary>
    /// Can she win this? The race read to its end, at any health: for the choices made before a fight (the creatures she stands for, the group she pulls, the rating's verdict). Never a reason to leave on its own: <see cref="Decide"/> is.
    /// With one of her heals in flight (<see cref="LosingRaceInput.HealInFlight"/>) it is read at that heal's landing (<see cref="AtLanding"/>): the recall cannot start before her hands are free of
    /// it, so a leave decided now starts no sooner than one decided when it lands, and a heal that does not land is read at its end, when it is known.
    /// </summary>
    /// <param name="i">The inputs.</param>
    public static LosingRaceAnswer Forecast(in LosingRaceInput i)
    {
        if (AtLanding(in i) is { } landing)
        {
            return DecideNow(in landing) with { LandingHealth = landing.Health };
        }

        return DecideNow(in i);
    }

    /// <summary>
    /// The inputs as they stand when the heal in flight lands, or null when no heal of hers is in flight or she cannot reach its landing (after a largest hit, the incoming takes her health before her hands are free).
    /// At the landing her health is what the incoming leaves over the busy seconds plus the heal's health; the way out is the recall's alone, as no cast holds her hands; the out-of-time line is then read from there (docs/session.md section 140).
    /// </summary>
    /// <param name="i">The inputs.</param>
    public static LosingRaceInput? AtLanding(in LosingRaceInput i)
    {
        var incoming = Loss(i.IncomingPerSecond, i.TrendPerSecond);
        var busy = Math.Max(0, i.BusySeconds);
        if (!(i.HealInFlight > 0) || !(busy > 0) || incoming <= 0 || i.Health - Math.Max(0, i.BiggestHit) <= incoming * busy)
        {
            return null;
        }

        var health = (uint)Math.Floor(i.Health - (incoming * busy) + i.HealInFlight);
        return i with { Health = health, WayOutSeconds = Math.Max(0, i.WayOutSeconds - busy), BusySeconds = 0, BusyWhy = null, HealInFlight = 0 };
    }

    private static LosingRaceAnswer DecideNow(in LosingRaceInput i)
    {
        var a = Read(in i);
        if (!a.Lost || a.LivesToTheEnd || i.Each.IsEmpty)
        {
            return a;
        }

        // The owner's ruling of 2026-11-24 (live 00:57:21.137 UTC: lost at 133 of 266 while her Crushing Shame flew at a wasp with 57 left; it died 0.07 s later): the kills about to land are counted. Their attackers' share
        // leaves the incoming, and the race is read again on the survivors at her health after the casts they take. The hard lines (the recall's reserve, the health floor) are not read here and do not move.
        var near = NearKills(in i, a.LiveSeconds, out var share, out var health, out var casts, out var words);
        if (near == 0)
        {
            return a;
        }

        var incoming = Loss(i.IncomingPerSecond, i.TrendPerSecond);
        var spent = casts * Math.Max(0, i.BoltSeconds);
        var left = (uint)Math.Max(0, Math.Floor(i.Health - (incoming * spent))); // the casts she spends on them are at the full incoming
        var survivors = Math.Max(0, incoming - share);
        var after = i with
        {
            Health = left,
            IncomingPerSecond = survivors,
            IncomingAllPerSecond = double.NaN,
            TrendPerSecond = null, // her trend counts the attackers about to die: the survivors' incoming is the modelled share
            Attackers = Math.Max(0, i.Attackers - near),
            AttackersHealth = i.AttackersHealth is { } all ? Math.Max(0, all - health) : null,
            Stamina = i.Stamina?.After(spent, i.AttackersHealth is { } whole and > 0 ? Math.Max(0, whole - health) / whole : 1, Math.Max(0, i.Attackers - near) / (double)Math.Max(1, i.Attackers)),
            Each = default,
        };
        var b = Read(in after);
        var then = b.Lost ? "still lost on the survivors" : "the race is not lost";
        var said = string.Create(CultureInfo.InvariantCulture, $"{words}; the incoming drops to the survivors' {survivors:0.#}/s (of {incoming:0.#}/s) at health {left} after {casts} more cast(s) ({spent:0.0} s): {Verdict(in b)}: {then}");
        return (b.Lost ? a : b) with { NearKills = near, NearWords = said, WayOutTakes = a.WayOutTakes, GoesHomeAt = a.GoesHomeAt }; // a way home begun now has them all on him
    }

    /// <summary>
    /// The kills about to land: the attackers of <see cref="LosingRaceInput.Each"/> whose health left is covered by her projectiles in flight and the casts that fit in <paramref name="window"/> (the seconds her health gives at the
    /// full incoming before the way out's need), the fewest casts first. A cast is one bolt's seconds (<see cref="LosingRaceInput.BoltSeconds"/>); none fits when they are not read.
    /// </summary>
    private static int NearKills(in LosingRaceInput i, double window, out double share, out double health, out int casts, out string words)
    {
        (share, health, casts, words) = (0, 0, 0, string.Empty);
        var each = i.Each.Span;
        var fit = double.IsNaN(i.BoltSeconds) || i.BoltSeconds <= 0 || !(window > 0) ? 0 : (int)Math.Min(1000, Math.Floor(window / i.BoltSeconds));
        Span<bool> taken = each.Length <= 64 ? stackalloc bool[each.Length] : new bool[each.Length];
        var c = CultureInfo.InvariantCulture;
        var said = new System.Text.StringBuilder();
        var near = 0;
        while (true)
        {
            var (best, need) = (-1, int.MaxValue);
            for (var k = 0; k < each.Length; k++)
            {
                if (taken[k] || !(each[k].HealthLeft > 0))
                {
                    continue;
                }

                var rest = each[k].HealthLeft - Math.Max(0, each[k].InFlight);
                var n = rest <= 0 ? 0 : each[k].PerCast > 0 ? Math.Ceiling(rest / each[k].PerCast) : double.PositiveInfinity;
                if (n <= fit - casts && n < need)
                {
                    (best, need) = (k, (int)n);
                }
            }

            if (best < 0)
            {
                break;
            }

            taken[best] = true;
            var e = each[best];
            (near, casts, share, health) = (near + 1, casts + need, share + Math.Max(0, e.IncomingPerSecond), health + e.HealthLeft);
            said.Append(said.Length == 0 ? string.Empty : ", ").Append(string.Create(c, $"'{e.Name}' 0x{e.Guid:X8} {e.HealthLeft:0} left against {e.InFlight:0} in flight and {need} more cast(s) of {e.PerCast:0} ({e.IncomingPerSecond:0.#}/s of the incoming)"));
        }

        if (near > 0)
        {
            words = string.Create(c, $"the kills about to land, in the {window:0.0} s above the line ({fit} cast(s) of {i.BoltSeconds:0.0} s fit): {said}");
        }

        return near;
    }

    /// <summary>
    /// The loss a second her health trend measures, heals in it, or 0 when it does not fall (<see cref="LosingRaceInput.TrendPerSecond"/>). A heal only adds health, so the incoming is at least this much: the race reads the larger of it and
    /// the modelled incoming, for the heal that holds, the net loss and the way out's need alike. Live 2026-12-10 08:38:38 UTC (Dora, the Olthoi Brood Hive): 154 of 264 falling 21 a second, read as held on a modelled 11.6 a second against a heal of 11.9;
    /// dead 3.2 s later.
    /// </summary>
    public static double MeasuredLoss(in LosingRaceInput i) => MeasuredLoss(TrendNow(in i));

    private static double? TrendNow(in LosingRaceInput i) => i.LossIsOver ? null : i.TrendPerSecond;

    /// <summary>The loss a second a health trend measures, or 0 when it does not fall or is not measured.</summary>
    /// <param name="trendPerSecond">Her health's change a second (<see cref="HealthTrend"/>), or null.</param>
    public static double MeasuredLoss(double? trendPerSecond) => trendPerSecond is { } t && t <= -HealthTrend.LeastChangePerSecond ? -t : 0;

    /// <summary>The loss every reader of the race acts on: the larger of the modelled incoming and the measured loss (<see cref="MeasuredLoss(double?)"/>).</summary>
    /// <param name="modelledPerSecond">The modelled incoming a second.</param>
    /// <param name="trendPerSecond">Her health's change a second, or null.</param>
    public static double Loss(double modelledPerSecond, double? trendPerSecond) => Math.Max(Math.Max(0, modelledPerSecond), MeasuredLoss(trendPerSecond));

    private static LosingRaceAnswer Read(in LosingRaceInput i)
    {
        var measured = MeasuredLoss(in i);
        var his = i.Attackers > 0 ? i.Stamina : null;
        var incoming = Loss(his is { Now: <= 0 } spent ? Math.Max(i.IncomingPerSecond, spent.OnHim.Incoming) : i.IncomingPerSecond, TrendNow(in i));
        var biggest = Math.Max(0, i.BiggestHit);
        var wayOut = Math.Max(0, i.WayOutSeconds);
        var next = Math.Max(0, i.NextCastSeconds);
        var needed = next + wayOut;
        var need = RecallWayOut.Need(incoming, biggest, wayOut, his);
        var struck = double.IsNaN(i.HitsPerSecond) ? incoming : Math.Max(incoming, i.HitsPerSecond); // the incoming of a kind no table knows climbs for its first seconds
        var (takes, goes) = i.WayOutBinds ? (RecallWayOut.Takes(struck, biggest, i.BusySeconds, i.InPeace), RecallWayOut.GoesHomeAt(struck, biggest, i.BusySeconds, next, i.InPeace)) : (double.NaN, double.NaN);
        var kill = i.Attackers > 0 && i.AttackersHealth is { } remaining && i.KillPerSecond is { } rate and > 0 ? remaining / rate : double.PositiveInfinity; // no attacker read is no kill to count on
        var bare = his?.Walk(i.Health, incoming, biggest, wayOut, 0, i.Attackers, kill);
        if (incoming <= 0 && bare?.LiveSeconds is null or double.PositiveInfinity)
        {
            return new LosingRaceAnswer(false, false, double.PositiveInfinity, needed, need) { HealHolds = true, LiveSeconds = double.PositiveInfinity, KillsFirst = true, OutlastsKills = true, WayOutTakes = takes, GoesHomeAt = goes };
        }

        var heal = i.HealPaid ? Math.Max(0, i.HealPerSecond) : 0; // M6 the race against the kills: a heal her mana cannot pay sustains nothing
        var healed = heal > 0 ? his?.Walk(i.Health, incoming, biggest, wayOut, heal, i.Attackers, kill) : bare;
        var holds = heal >= incoming && healed?.GoneAt is null or double.PositiveInfinity && (his?.Heals is null || healed is { LiveSeconds: double.PositiveInfinity }); // a stock that ends before the last of them falls does not hold him
        var falling = TrendNow(in i) is { } trend ? trend <= -HealthTrend.LeastChangePerSecond : !holds; // level (under one point over the trend's window) is not falling
        var losing = falling && !holds;
        var above = Math.Max(0, i.Health - need); // her health over the line: the way out's need, its largest hit the way out's margin
        var live = bare?.LiveSeconds ?? (above / incoming);
        var killsFirst = (bare?.KillSeconds ?? kill) <= live;
        var left = Math.Max(0, i.Health - biggest) / incoming;

        // M6 the race against the kills (docs/session.md section 140): the seconds her health lasts above the way out's need at the net loss, against the kills' seconds
        var net = incoming - heal;
        var lasts = healed?.LiveSeconds ?? (net > 0 ? above / net : double.PositiveInfinity);

        // The owner's ruling of 2026-11-22 (retreat on real danger only): with the kill side not read, a net loss alone is no lost race. She is held while, at the net loss, her health stays over the way out's line for longer than
        // the next heal and the way out need: read again at every pick, she leaves while the recall's seconds are still covered. Live, sprint 15 at 08:59:25: "the kill side not read (no attacker read on her)" made any loss lost.
        var outlasts = double.IsPositiveInfinity(kill) ? lasts >= needed : (healed?.KillSeconds ?? kill) <= lasts;

        // live 2026-12-10 09:52:34.887 UTC, Dora in the Olthoi Brood Hive: 112 of 261 falling 15.6 a second read as held on a heal of 18.1 she never cast; a 4.93 s cast went at 35.001 and she died 1.6 s short of the teleport
        var line = RecallWayOut.LeaveLine(incoming, biggest, next, wayOut, holds, his);
        var outOfTime = i.Health <= line && (!holds || i.Health >= incoming * wayOut);
        var held = losing && !killsFirst && outlasts && !outOfTime;
        var boltFits = !double.IsNaN(i.BoltSeconds) && live >= Math.Max(0, i.BoltSeconds) + next;
        var lives = i.WayOutBinds && (healed?.FallsAt ?? (net > 0 ? Math.Max(0, i.Health - biggest) / net : double.PositiveInfinity)) >= (healed?.KillSeconds ?? kill);
        return new LosingRaceAnswer(losing, (losing || (falling && outOfTime)) && !killsFirst && !held, left, needed, need)
        {
            OutOfTime = outOfTime,
            LeaveLine = line,
            Falling = falling,
            HealHolds = holds,
            KillSeconds = bare?.KillSeconds ?? kill,
            LivesToTheEnd = lives,
            WayOutTakes = takes,
            GoesHomeAt = goes,
            LiveSeconds = live,
            StaminaSeconds = healed?.GoneAt ?? double.PositiveInfinity,
            StaminaCasts = healed?.Casts ?? 0,
            KillsFirst = killsFirst,
            NetLossPerSecond = net,
            NetSeconds = lasts,
            OutlastsKills = outlasts,
            Held = held,
            BoltFits = boltFits,
        };
    }

    /// <summary>
    /// The race's verdict in one word: <c>winning</c>, <c>holding</c>, <c>fights-on</c> (she kills first, or the race is held and the next bolt fits), <c>stays</c> (lost ahead, not judged yet: the heal goes first), <c>outlasts</c>
    /// (the race is held: the heal goes first), <c>losing</c> or <c>lost</c>.
    /// </summary>
    /// <param name="a">The answer.</param>
    public static string Verdict(in LosingRaceAnswer a) => a.Lost ? "lost" : a.NoWayOut ? "no-way-out" : a.AwaitingBolt ? "awaiting-bolt" : a.FightsOn ? "fights-on" : a.NotYet ? "stays" : a.Held ? "outlasts" : a.Losing ? "losing" : !a.Falling ? "winning" : "holding";

    /// <summary>The race in words with both sides' numbers, for the guard's and the retreat's lines.</summary>
    /// <param name="i">The inputs.</param>
    /// <param name="a">The answer for them.</param>
    public static string Words(in LosingRaceInput i, in LosingRaceAnswer a)
    {
        if (double.IsNaN(a.LandingHealth) || AtLanding(in i) is not { } at)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{Verdict(in a)}: {Body(in i, in a)}");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Verdict(in a)}: read at the landing of the heal in flight ({i.BusyWhy ?? "its length not said"}), {i.BusySeconds:0.##} s from now, as her hands cannot cast the recall before it: her health {i.Health} less {i.IncomingPerSecond * i.BusySeconds:0} at the incoming, and its {i.HealInFlight:0}, make {at.Health}; a heal that does not land is read at its end; {Body(in at, in a)}");
    }

    private static string Body(in LosingRaceInput i, in LosingRaceAnswer a)
    {
        var c = CultureInfo.InvariantCulture;
        var trend = i.TrendPerSecond is { } t
            ? t <= -HealthTrend.LeastChangePerSecond || t >= HealthTrend.LeastChangePerSecond
                ? string.Create(c, $"her health {i.Health} {(t < 0 ? "falls" : "rises")} {Math.Abs(t):0.#}/s over the last {HealthTrend.WindowSeconds:0} s")
                : string.Create(c, $"her health {i.Health} holds over the last {HealthTrend.WindowSeconds:0} s ({t:0.##}/s, under a point over the window)")
            : string.Create(c, $"her health {i.Health}, its trend not measured yet");
        var dead = double.IsNaN(i.IncomingAllPerSecond) || Math.Abs(i.IncomingAllPerSecond - i.IncomingPerSecond) < 0.05 ? string.Empty
            : i.IncomingAllPerSecond > i.IncomingPerSecond ? string.Create(c, $" ({i.IncomingAllPerSecond:0.#}/s with the dead attackers' hits)")
            : string.Create(c, $" (her hits measure {i.IncomingAllPerSecond:0.#}/s over the last {RecentHits.AverageSeconds:0} s; the rest is the derived rate of attackers heard under {RecentHits.AverageSeconds:0} s)");
        var measured = MeasuredLoss(in i);
        var over = measured > Math.Max(0, i.IncomingPerSecond)
            ? string.Create(c, $"; her measured loss of {measured:0.#}/s is over the modelled incoming, so the race reads it")
            : string.Empty;
        var heal = i.HealPaid
            ? string.Create(c, $"the heal she can sustain, {i.HealPerSecond:0.#}/s, {(a.HealHolds ? "holds" : i.HealPerSecond >= Loss(i.IncomingPerSecond, i.TrendPerSecond) ? double.IsPositiveInfinity(a.StaminaSeconds) ? "holds, while his kits and drinks last," : "holds, while his stamina lasts," : "is under")} the incoming {i.IncomingPerSecond:0.#}/s{dead}{(i.IncomingWhy is { } kinds ? " (" + kinds + ")" : string.Empty)}{over}")
            : i.NoHealWhy is { } none ? string.Create(c, $"{none}, against the incoming {i.IncomingPerSecond:0.#}/s{dead}{(i.IncomingWhy is { } kinds3 ? " (" + kinds3 + ")" : string.Empty)}{over}")
            : string.Create(c, $"her mana pays no heal (the heal she could sustain, {i.HealPerSecond:0.#}/s, counts nothing) against the incoming {i.IncomingPerSecond:0.#}/s{dead}{(i.IncomingWhy is { } kinds2 ? " (" + kinds2 + ")" : string.Empty)}");
        var killed = double.IsPositiveInfinity(a.KillSeconds) ? "never" : a.KillSeconds.ToString("0.0", c) + " s";
        var kill = i.KillUnknown is { } why
            ? $"the kill side not read ({why})"
            : string.Create(c, $"{i.Attackers} attacker(s) with {i.AttackersHealth:0} health left at her {i.KillPerSecond:0.#} damage a second: killed in {killed}{(string.IsNullOrEmpty(i.KillDetail) ? string.Empty : " (" + i.KillDetail + ")")}{StaminaWords(in i, in a)}");
        var live = double.IsPositiveInfinity(a.LiveSeconds) ? i.Stamina is null || i.IncomingPerSecond <= 0 ? "no incoming" : "time to the last kill" : string.Create(c, $"{a.LiveSeconds:0.0} s");
        var left = double.IsPositiveInfinity(a.SecondsLeft) ? "no incoming" : string.Create(c, $"{a.SecondsLeft:0.0} s");
        return string.Create(c, $"{trend}; {heal}; {kill}, against the {live} her health gives at the full incoming before the way out's need of {a.Need:0} (the incoming over the way out's {i.WayOutSeconds:0.##} s and a largest hit of {i.BiggestHit:0}){NetWords(in i, in a, killed)}; after a largest hit she lasts {left}, against the {a.SecondsNeeded:0.0} s the next heal ({i.NextCastSeconds:0.0} s) and the way out ({RecallWayOut.WordsOf(i.WayOutBinds)}{BusyWords(in i)}) need{(i.WayOutBinds ? ByCommandWords(in i, in a) : OutOfTimeWords(in i, in a))}{HeldWords(in i, in a)}{NotYetWords(in i, in a)}{(a.NearWords is { } near ? "; " + near : string.Empty)}");
    }

    /// <summary>His stamina's clause (empty when it is not counted).</summary>
    private static string StaminaWords(in LosingRaceInput i, in LosingRaceAnswer a) => i.Stamina is { } his && i.Attackers > 0
        ? string.Create(CultureInfo.InvariantCulture, $"{(i.HealPaid && his.Heals is { Uses: > 0 } pack ? string.Create(CultureInfo.InvariantCulture, $"; {pack.Uses:0} use(s) to heal with, of {pack.Gift:0.#} health in {pack.Seconds:0.0} s") : string.Empty)}; his {his.Now:0} stamina{(his.Drinks.Count > 0 ? string.Create(CultureInfo.InvariantCulture, $" with {his.Drinks.Count} drink(s) of {his.Drinks.Gift:0.#}") : string.Empty)} {(double.IsPositiveInfinity(a.StaminaSeconds) ? "lasts" : string.Create(CultureInfo.InvariantCulture, $"is gone after {a.StaminaSeconds:0.0} s, and from there no kit heals him and all of them would deal {his.OnHim.Incoming:0.##}/s"))}{(a.StaminaCasts > 0 ? string.Create(CultureInfo.InvariantCulture, $" with {a.StaminaCasts} cast(s) that turn his health into it, {his.Spell.Seconds:0.0} s each without his shield, and he falls {(a.LivesToTheEnd ? string.Empty : "further from the last kill ")}without them") : string.Empty)}: the swings take {his.OnHim.Kills:0.#}, the attacks on him {his.OnHim.PerSecond:0.##}/s, and {his.BackPerSecond:0.##}/s comes back")
        : string.Empty;

    /// <summary>The cast in flight's clause of the way out (empty with none).</summary>
    private static string BusyWords(in LosingRaceInput i) => i.BusySeconds > 0
        ? string.Create(CultureInfo.InvariantCulture, $", after a wait of {i.BusySeconds:0.##} s for the cast in flight ({i.BusyWhy ?? "its length not said"}), which ACE gives a non-PK player no way to cancel (Player_Magic.cs DoCastSpell_Inner)")
        : string.Empty;

    /// <summary>M6 the race against the kills: the net loss's clause, both times (empty when nothing is lost a second).</summary>
    private static string NetWords(in LosingRaceInput i, in LosingRaceAnswer a, string killed)
    {
        if (!a.Falling || a.HealHolds || double.IsPositiveInfinity(a.LiveSeconds))
        {
            return string.Empty;
        }

        var c = CultureInfo.InvariantCulture;
        var lasts = double.IsPositiveInfinity(a.NetSeconds) ? "with no end" : a.NetSeconds.ToString("0.0", c) + " s";
        var less = i.HealPaid ? "the incoming less the heal she can sustain" : "the whole incoming: " + (i.NoHealWhy ?? "her mana pays no heal");
        var verdict = double.IsPositiveInfinity(a.KillSeconds)
            ? a.OutlastsKills ? string.Create(c, $"the kills not read, she lasts over the next heal and the way out ({a.SecondsNeeded:0.0} s)") : string.Create(c, $"the kills not read, she lasts under the next heal and the way out ({a.SecondsNeeded:0.0} s)")
            : a.OutlastsKills ? "she outlasts the kills" : "the kills take longer";
        return string.Create(c, $"; at the net loss of {a.NetLossPerSecond:0.0#}/s ({less}) she lasts {lasts} above the line, and kills in {killed}: {verdict}");
    }

    /// <summary>What the motion of /lifestone takes of him, the health he goes at, and why he stays under it.</summary>
    private static string ByCommandWords(in LosingRaceInput i, in LosingRaceAnswer a)
    {
        var c = CultureInfo.InvariantCulture;
        var health = double.IsNaN(a.LandingHealth) ? i.Health : a.LandingHealth;
        var why = a.HealHolds ? "the heal keeps up" : a.LivesToTheEnd ? "on average he lives to the last kill" : a.NoWayOut ? "it takes more than he has" : a is { NearKills: > 0, Lost: false } ? "the next to fall goes first" : null;
        var peace = i.InPeace is { PerSecond: > 0 } blows ? string.Create(c, $" ({blows.PerSecond:0.##}/s in peace mode, {blows.AtNone:0.##}/s with no stamina, a largest hit of {blows.LargestHit:0})") : string.Empty;
        return health > a.GoesHomeAt ? string.Empty
            : string.Create(c, $"; the motion of /lifestone takes {a.WayOutTakes:0} of his health{peace}, so from a fight he will not live through he goes at {a.GoesHomeAt:0} or under{(why is null ? string.Empty : ": he stays: " + why)}");
    }

    /// <summary>The leave line in words (empty while her health is over it or is not falling).</summary>
    private static string OutOfTimeWords(in LosingRaceInput i, in LosingRaceAnswer a) => a.OutOfTime && a.Falling
        ? string.Create(CultureInfo.InvariantCulture, $"; out of time: her health {i.Health} is at or under {a.LeaveLine:0}, the loss of {Loss(i.IncomingPerSecond, i.TrendPerSecond):0.#}/s over the next cast ({i.NextCastSeconds:0.0} s) and the way out ({i.WayOutSeconds:0.0#} s) with a margin of {(a.HealHolds ? string.Empty : "the largest hit or ")}{RecallWayOut.SpreadSeconds:0.0} s of it: she leaves unless she kills first, whatever heal she could sustain")
        : string.Empty;

    /// <summary>Why a race that reads lost ahead is fought on (empty otherwise).</summary>
    private static string NotYetWords(in LosingRaceInput i, in LosingRaceAnswer a) => a.NotYet
        ? string.Create(CultureInfo.InvariantCulture, $"; she stays and fights: by what has landed, health {i.Health} is not low enough yet to judge this fight")
        : string.Empty;

    /// <summary>M6 the race against the kills: a held race's next move in words (empty when the race is not held).</summary>
    private static string HeldWords(in LosingRaceInput i, in LosingRaceAnswer a)
    {
        if (!a.Held || a.NotYet)
        {
            return string.Empty;
        }

        var c = CultureInfo.InvariantCulture;
        var bolt = double.IsNaN(i.BoltSeconds) ? "one more bolt (its seconds not read)" : string.Create(c, $"one more bolt ({i.BoltSeconds:0.0} s)");
        return a.BoltFits
            ? $"; held: {bolt} still leaves the next heal above the line at the full incoming, so the bolt goes (M5 D88)"
            : $"; held: {bolt} would not leave the next heal above the line at the full incoming, so the heal goes first";
    }
}
