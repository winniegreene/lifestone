using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.World;
using Lifestone.Data.World;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>What <see cref="BuffBotRule"/> reads of one line of a profile: the bot's spell on the player, and the seconds it has left.</summary>
/// <param name="Line">The profile's line.</param>
/// <param name="Up">The bot's spell is in the player's enchantments.</param>
/// <param name="RemainingSeconds">The seconds it has left (0 when not up).</param>
public readonly record struct BuffBotLineRead(BuffBotLine Line, bool Up, double RemainingSeconds);

/// <summary>
/// M6 item 14 (m6-plan.md section 3.1, D124-D127): the rules of the stop at the buff bot with no session in them. A line is the bot's when the bot's own spell (<see cref="BuffBotWire"/>: the Other spell of the line at level VII)
/// is in the player's enchantments; the bot's spells last an hour.
/// </summary>
public static class BuffBotRule
{
    /// <summary>
    /// The seconds a bot's line must have left for the stop to count it as just cast (of the spell's 3600). The tuskers' 19 casts took 28 s from the word live (2026-11-12 00:49 UTC: 2 s to the first, 1.5 s a cast); the 28 of
    /// <c>all</c> are about 42 s at that pace (not yet seen live), and a whole answer's allowance (<see cref="AnswerSeconds"/>: 254 s for 28 lines) still leaves the first line over this.
    /// It is the hour less the run's re-buff margin (what a recast could win back), so it follows both.
    /// </summary>
    /// <param name="rebuffMarginSeconds">The run's re-buff margin.</param>
    public static double FreshSecondsFor(double rebuffMarginSeconds) => HourSeconds - rebuffMarginSeconds;

    /// <summary>The seconds a bot's cast lasts in full: the hour that <see cref="FreshSecondsFor"/> and <see cref="RenewUnderSeconds"/> are of (the spell's 3600).</summary>
    public const double HourSeconds = 3600;

    /// <summary>
    /// The seconds under which a line at home sends her to the bot again: 45 minutes. Whenever she is home with a line under it, the visit renews the hour.
    /// </summary>
    public const double RenewUnderSeconds = 2700;

    /// <summary>
    /// The seconds under which a line in the field sends her home for the bot: 7 minutes, the lull a trip waits for and the recall. Live 2026-11-11 18:42 UTC, the Cave: no supply trip came for an hour (120 potions in the
    /// pack), the bot's lines lapsed in the field, her own level IV pass took their place in a ground she had entered on the bot's level VII, and she died ten minutes later. No trip "comes anyway": this one is asked.
    /// </summary>
    public const double TripUnderSeconds = 420;

    /// <summary>
    /// The seconds under which the trip for the bot no longer waits for a lull: 4 minutes. Live 2026-11-12 11:01 to 11:09 UTC, the Cave at 258 kills an hour: the trip was due and waited seven and a half minutes for a
    /// pause that never came, the bot's nineteen lines lapsed at 11:08, the hits went from 1 to 8 up to 14, 16 and a critical 25, and she died at 11:09:13. Under this she leaves by Lifestone Recall with the tuskers on her,
    /// while the bot's armour still stands and a recall's few seconds cost her nothing.
    /// </summary>
    public const double TripUrgentUnderSeconds = 240;

    /// <summary>The lines of <paramref name="profile"/> as the registry holds them at <paramref name="now"/>.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="qualities">The player's qualities.</param>
    /// <param name="now">The session clock.</param>
    /// <param name="reads">The list to fill (cleared first).</param>
    public static void Read(BuffBotProfile profile, PlayerQualities qualities, double now, List<BuffBotLineRead> reads)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(qualities);
        ArgumentNullException.ThrowIfNull(reads);
        reads.Clear();
        foreach (var line in profile.Lines)
        {
            var left = -1.0;
            foreach (var entry in qualities.ActiveEnchantments)
            {
                if (entry.SpellId == line.SpellId)
                {
                    left = Math.Max(left, entry.RemainingSeconds(now));
                }
            }

            reads.Add(new BuffBotLineRead(line, left >= 0, Math.Max(0, left)));
        }
    }

    /// <summary>The lines of <paramref name="reads"/> with at least <paramref name="seconds"/> left.</summary>
    /// <param name="reads">The lines read.</param>
    /// <param name="seconds">The seconds a line must have left.</param>
    public static int CountWith(IReadOnlyList<BuffBotLineRead> reads, double seconds)
    {
        var count = 0;
        foreach (var read in reads)
        {
            if (read.Up && read.RemainingSeconds >= seconds)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>The fewest seconds any line has left (0 when a line is not up).</summary>
    /// <param name="reads">The lines read.</param>
    public static double MinRemaining(IReadOnlyList<BuffBotLineRead> reads)
    {
        var least = double.PositiveInfinity;
        foreach (var read in reads)
        {
            least = Math.Min(least, read.Up ? read.RemainingSeconds : 0);
        }

        return reads.Count == 0 ? 0 : least;
    }

    /// <summary>True when the stop at the bot is due at home: a line of the profile is not up, or has under <see cref="RenewUnderSeconds"/> left.</summary>
    /// <param name="reads">The lines read.</param>
    public static bool Due(IReadOnlyList<BuffBotLineRead> reads) => reads.Count > 0 && MinRemaining(reads) < RenewUnderSeconds;

    /// <summary>The seconds one answer of <paramref name="profile"/> may take before the stop reads what landed: each cast's wind-up and follow-through with room to spare, and a margin.</summary>
    /// <param name="profile">The profile.</param>
    public static double AnswerSeconds(BuffBotProfile profile) => (profile?.Lines.Count ?? 0) * BuffBotStation.CastSeconds + BuffBotStation.MarginSeconds;

    /// <summary>The token of the stop's no-scarab failure: none in the pack after the stop for them, which a try again at once cannot change.</summary>
    public const string NoScarabToken = "no-scarab";

    /// <summary>The stop's failure token (<c>no-scarab</c>, <c>absent</c>, <c>lines-missing</c>...) from its failure text (<c>stage: buff-bot: token: words</c>), or <c>failed</c> when none is named.</summary>
    /// <param name="failure">The stop's failure, or null.</param>
    public static string FailureToken(string? failure)
    {
        const string Key = "buff-bot: ";
        var at = failure?.IndexOf(Key, StringComparison.Ordinal) ?? -1;
        if (at < 0)
        {
            return "failed";
        }

        var rest = failure![(at + Key.Length)..];
        var end = rest.IndexOf(':', StringComparison.Ordinal);
        return end <= 0 ? "failed" : rest[..end];
    }

    /// <summary>True when the stop failed <see cref="NoScarabToken"/>.</summary>
    /// <param name="failure">The stop's failure, or null.</param>
    public static bool NoScarab(string? failure) => string.Equals(FailureToken(failure), NoScarabToken, StringComparison.Ordinal);

    /// <summary>D138: true when a character of <paramref name="level"/> pays the bot's fee (a credit a round from <see cref="BuffBotWire.FeeLevel"/>); under it a round is free and no credit is asked for.</summary>
    /// <param name="level">Her level.</param>
    public static bool Pays(int level) => level >= BuffBotWire.FeeLevel;

    /// <summary>The metres from its post (<see cref="BuffBotWire.X"/>, <see cref="BuffBotWire.Y"/>) within which the bot stands at its post.</summary>
    public const double PostMetres = 3;

    /// <summary>
    /// D138: the seconds the stop waits for a bot away at the shop (a fallback, by name: in normal play she is done within the ten seconds the bot waits after a round before it leaves, so she never sees it away; this is
    /// for a stop that comes while it is out, about 156 m each way and a trade).
    /// </summary>
    public const double AwaySeconds = 360;

    /// <summary>
    /// D138 (the owner, 2026-11-14): the seconds the bot waits after a round's done line before it leaves for tapers, which give the customer time to finish (the mod's <c>BuffBotRules.LeaveDelaySeconds</c>). The stop ends as
    /// soon as every line is up, and its one more look after a done line with a line missing is <see cref="BuffBotStation.CastSeconds"/>, under this.
    /// </summary>
    public const double LeaveSeconds = 10;

    /// <summary>The metres from its post past which the bot, on its own landblock, is away (walking to the shop or back).</summary>
    public const double AwayMetres = 8;

    /// <summary>The most rest the stop allows the bot on one answer, in seconds (its mana from empty is about 35 minutes at its rate).</summary>
    public const double MaxRestSeconds = 2400;

    /// <summary>
    /// M6 item 17 R5 (D141): the bot she stops at. The real Koji first: a player of the bot's name on its landblock (his id is the database's, not a static one, so he is found by his name and the player bit, which keeps the
    /// stand-in of the same name out); else the stand-in by its static id (<see cref="BuffBotWire.Guid"/>). True with the bot's id, and whether it is the real one.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="guid">The bot's id.</param>
    /// <param name="real">True for the real bot.</param>
    public static bool FindBot(GameState state, out uint guid, out bool real)
    {
        ArgumentNullException.ThrowIfNull(state);
        foreach (var o in state.Objects.All)
        {
            if (!o.IsSelf && (o.DescriptionFlags & WorldObjectTable.PlayerFlag) != 0 && string.Equals(o.Name, BuffBotWire.Name, StringComparison.Ordinal) && o.Position is { } at && at.CellId >> 16 == BuffBotWire.Landblock)
            {
                (guid, real) = (o.Guid, true);
                return true;
            }
        }

        real = false;
        guid = state.Objects.TryGet(BuffBotWire.Guid, out var standIn) && standIn.Position is not null ? BuffBotWire.Guid : 0;
        return guid != 0;
    }

    /// <summary>
    /// M6 item 17 (the owner's rulings of 2026-11-22: the real bot asks for tapers under its restock line, she buys it some, and she gives more: she is in town and buys them back at once): the tapers she hands the bot of
    /// <paramref name="want"/>. At a town visit's stop (<paramref name="buyBack"/>: the visit's second resupply buys her taper line back to its keep before she leaves) the whole ask, down to her line's stop line, so she can still cast;
    /// at any other stop what she holds over the line's clear count (<see cref="LogisticsCounters.ClearOf"/>: halfway from its trip line to its keep), so her own next trip is no nearer. None on a ground whose stock holds no taper line.
    /// </summary>
    /// <param name="line">Her ground's Prismatic Taper stock line, or null.</param>
    /// <param name="held">The tapers she holds.</param>
    /// <param name="want">The bot's ask.</param>
    /// <param name="buyBack">True at a town visit's stop, which buys her line back at once.</param>
    public static int TapersToSpare(StockLine? line, int held, int want, bool buyBack = false) =>
        line is null || want <= 0 ? 0 : Math.Max(0, Math.Min(want, held - (buyBack ? line.StopUnder : LogisticsCounters.ClearOf(line))));

    /// <summary>The tapers a stop's verdict says she gave the real bot (<c>tapers_given=</c>), 0 when none or at the stand-in.</summary>
    /// <param name="verdict">The stop's verdict fields.</param>
    public static int TapersGivenIn(string? verdict)
    {
        const string Key = " tapers_given=";
        var at = verdict?.IndexOf(Key, StringComparison.Ordinal) ?? -1;
        if (at < 0)
        {
            return 0;
        }

        var rest = verdict![(at + Key.Length)..];
        var end = rest.IndexOf(' ', StringComparison.Ordinal);
        return int.TryParse(end < 0 ? rest : rest[..end], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    /// <summary>The metres from the bot's place to its post, in the landblock's plane.</summary>
    /// <param name="at">The bot's place.</param>
    public static double PostOff(CellFrame at) => Math.Sqrt(Math.Pow(at.Origin.X - BuffBotWire.X, 2) + Math.Pow(at.Origin.Y - BuffBotWire.Y, 2));

    /// <summary>True when the bot's place <paramref name="at"/> is its post (Holtburg's landblock, within <see cref="PostMetres"/>).</summary>
    /// <param name="at">The bot's place.</param>
    public static bool AtPost(CellFrame at) => at.CellId >> 16 == BuffBotWire.Landblock && PostOff(at) <= PostMetres;

    /// <summary>True when the bot stands on its own landblock more than <see cref="AwayMetres"/> from its post (a bot elsewhere, as a test's, is judged by its words alone).</summary>
    /// <param name="at">The bot's place.</param>
    public static bool Away(CellFrame at) => at.CellId >> 16 == BuffBotWire.Landblock && PostOff(at) > AwayMetres;

    /// <summary>The bot's lines since <paramref name="mark"/> (<see cref="ChatLog.Total"/> before the act): its tells to her and its says, by its id or its name.</summary>
    /// <param name="chat">The chat.</param>
    /// <param name="mark">The mark.</param>
    public static IEnumerable<string> BotSaid(ChatLog chat, long mark) =>
        QuestReads.Since(chat, mark)
            .Where(l => (l.Kind is ChatKind.Tell or ChatKind.Speech or ChatKind.RangedSpeech) && (l.SenderGuid == BuffBotWire.Guid || string.Equals(l.Sender, BuffBotWire.Name, StringComparison.Ordinal)))
            .Select(l => l.Text ?? string.Empty);

    /// <summary>The last credit count the bot told since <paramref name="mark"/> (<see cref="BuffBotWire.Credits"/>), or null.</summary>
    /// <param name="chat">The chat.</param>
    /// <param name="mark">The mark.</param>
    public static int? CreditsSince(ChatLog chat, long mark)
    {
        int? last = null;
        foreach (var text in BotSaid(chat, mark))
        {
            if (BuffBotWire.TryReadCredits(text, out var n))
            {
                last = n;
            }
        }

        return last;
    }

    /// <summary>The seconds of rest the bot told since <paramref name="mark"/> (<see cref="BuffBotWire.Rest"/>), summed.</summary>
    /// <param name="chat">The chat.</param>
    /// <param name="mark">The mark.</param>
    public static int RestSince(ChatLog chat, long mark) => BotSaid(chat, mark).Sum(t => BuffBotWire.TryReadRest(t, out var s) ? s : 0);

    /// <summary>True when a line of the bot since <paramref name="mark"/> holds <paramref name="text"/>.</summary>
    /// <param name="chat">The chat.</param>
    /// <param name="mark">The mark.</param>
    /// <param name="text">The text.</param>
    public static bool SaidSince(ChatLog chat, long mark, string text) => BotSaid(chat, mark).Any(t => t.Contains(text, StringComparison.Ordinal));

    /// <summary>True when the bot said since <paramref name="mark"/> that it is away or leaving for tapers (<see cref="BuffBotWire.AwayAnnouncement"/>, <see cref="BuffBotWire.AwayTell"/>) and not yet that it is back.</summary>
    /// <param name="chat">The chat.</param>
    /// <param name="mark">The mark.</param>
    public static bool AwaySince(ChatLog chat, long mark)
    {
        var away = false;
        foreach (var text in BotSaid(chat, mark))
        {
            if (text.Contains(BuffBotWire.AwayAnnouncement, StringComparison.Ordinal) || text.Contains(BuffBotWire.AwayTell, StringComparison.Ordinal))
            {
                away = true;
            }
            else if (text.Contains(BuffBotWire.BackAnnouncement, StringComparison.Ordinal))
            {
                away = false;
            }
        }

        return away;
    }
}

/// <summary>
/// <c>buff-bot</c> (M6 item 14, slice S2; m6-plan.md section 3.1, D124-D127): the stop at the buff bot by Holtburg's lifestone. Check, act, check (M5 D141):
/// <list type="number">
/// <item>before: the bot stands in view (<see cref="BuffBotWire.Guid"/>; the mod places it within two seconds of her arrival in Holtburg); the profile's lines as her enchantments hold them, one line;</item>
/// <item>the walk to within <see cref="BuffBotWire.ReachMetres"/> of it (the journey's travel seam, an object goal);</item>
/// <item>D138, from <see cref="BuffBotWire.FeeLevel"/> (her level as she knows it; under it a round is free and this step is skipped): the credit count, asked by <see cref="BuffBotWire.CreditWord"/> and read from the bot's
/// <see cref="BuffBotWire.Credits"/>; with none, one <see cref="BuffBotWire.FeeName"/> handed to it by the player's give (ACE takes one of a stack), its give line read and then a count of one or more. With none and under the
/// fee line's trip line, the stop for them comes first (<c>FeeStop</c>, <see cref="BuffBotFee"/>; <c>fee_stop= fee_bought=</c> on the verdict). Named failures:
/// <c>no-scarab</c> (none in the pack after the fee stop, which it names), <c>give-refused</c> (ACE's refusal), <c>no-credit-after-give</c>, <c>credit-unread</c>;</item>
/// <item>after the fee, nearer than <see cref="BackOffNearMetres"/> (the give walked her to the bot): a step back to 4 to 5 m before the word (<c>BackOff</c>, <c>back_off=</c> on the verdict);</item>
/// <item>the word, told to the bot by its id (<c>TalkDirect</c>: ACE sends a tell by name to players only), confirmed by the server's echo;</item>
/// <item>each line read as it lands (the bot's spell id in her enchantments with <see cref="BuffBotRule.FreshSecondsFor"/> left), until every line is up, the bot tells its last line, or the answer's time is up (lengthened by every
/// rest the bot tells, <see cref="BuffBotWire.Rest"/>); the stop ends as soon as every line is up, so she is done before the ten seconds the bot waits after a round;</item>
/// <item>after: every line of the profile up with most of its hour. One named recovery for a free round, <c>recovery=tell-again</c> (a talk that went unanswered); a paid round is never told again (a second round would take a
/// second credit). Then the station fails by name and the autopilot's own pass casts what she can (loud, never a silent wait).</item>
/// </list>
/// The profile is the word's (<see cref="BuffBotWire.ProfileOf"/>): the lines counted, the answer's time and the last line waited for are that profile's, so the stop is done only when every line of the word told is up.
/// A bot that answers the word with its help line (<see cref="BuffBotWire.HelpStart"/>: a server mod that does not know the word) fails the stop at once, <c>word-unknown</c>, with no second tell; one that answers
/// <see cref="BuffBotWire.NeedCredit"/> fails <c>no-credit</c>, one that stops short <c>bot-out-of</c>; one that stops out of reach is walked back to and told again (<c>recovery=walk-back</c>, at most
/// <see cref="ReachTries"/>), then fails <c>out-of-reach</c>.
/// <para><b>The bot away (a fallback, D138).</b> Under 100 tapers the bot leaves for the shop ten seconds after a round; in normal play she is gone by then. A stop that finds it off its post, or is told
/// <see cref="BuffBotWire.AwayTell"/>, waits up to <see cref="BuffBotRule.AwaySeconds"/> for it to stand at its post again (<c>recovery=wait-away</c>), then goes on; else it fails <c>bot-away</c>.</para>
/// The verdict: <c>bot= word= lines= landed= told= recoveries= s= min_left_s= fee= credits= gave= ok=</c>; at the real bot (M6 item 17 R5) <c>bot_kind=real banked= back=</c> come before <c>ok=</c>, so a stand-in's line is as it was.
/// <para><b>The real bot (M6 item 17 R5).</b> The stop finds the real Koji first (<see cref="BuffBotRule.FindBot"/>: a player of the bot's name on its landblock), else the stand-in; it tells the real one by name and talks
/// directly to the stand-in, and walks to and gives to the one it found. After the round, at the real bot only, the bank (<see cref="BankBook"/>): her book set to its <c>held</c> list, the pieces the bank takes given and their numbers
/// read, then the pieces that would light (and those her book lacks) asked back, one free slot each. Nothing in the bank fails the stop: its buffs are done.</para>
/// </summary>
/// <param name="word">The profile's word (null or blank: the key of the run's profile, <see cref="JourneyFacts.BuffBotProfile"/>, which is <c>all</c> unless the option names another; a profile by ground is <c>TODO(m6-buffbot-profiles)</c>).</param>
/// <param name="whenBotOn">True: the stop applies only while the run's bot is on (<see cref="WhenBotOn"/>), else it steps aside by name.</param>
/// <param name="buyBack">M6 item 17: true at a town visit's stop, whose second resupply buys her taper line back at once: she hands the real bot its whole ask (<see cref="BuffBotRule.TapersToSpare"/>).</param>
/// <param name="bankOnly">True for a stop with no word told and no credit paid, the bank alone: past the self-buff cut-over, and the town visit's bank touch.</param>
/// <param name="beforeSale">True when a vendor follows this stop on the same visit (the town visit's bank touch, docs/rating.md, "The gear keep", "The visit"): every banked piece the gear keep does not hold is asked back for the sale.</param>
public sealed class BuffBotStation(string? word = null, bool whenBotOn = false, bool buyBack = false, bool bankOnly = false, bool beforeSale = false) : IStation
{
    /// <summary>The station's name.</summary>
    public const string StationName = "buff-bot";

    /// <summary>The spec argument naming the word.</summary>
    public const string WordArgument = "word";

    /// <summary>M6 sprint (owner ruling 2026-11-19: the bot first, right after the Academy): the spec argument that makes the stop apply only while the run's bot is on (<see cref="JourneyFacts.BuffBotOn"/>).</summary>
    public const string WhenArgument = "when";

    /// <summary>The <see cref="WhenArgument"/> value: the stop applies only while the bot is on.</summary>
    public const string WhenBotOn = "bot-on";

    /// <summary>Seconds for the bot to be in view (the mod looks every two seconds, and the object's description follows).</summary>
    public const double FindSeconds = 15;

    /// <summary>Seconds for the server's echo of the talk.</summary>
    public const double TellSeconds = 10;

    /// <summary>The seconds one cast of the bot may take (ACE's wind-up at speed 2 and follow-through at speed 1: three to four seconds live for a level VII formula; Lifestone's allowance).</summary>
    public const double CastSeconds = 8;

    /// <summary>M6 item 17 R5: the seconds a give-back may take past its tell (the bot's give walks it to her; ACE gives the walk 15 s, Player_Move.cs 16 @95ef426d).</summary>
    public const double GiveBackSeconds = 20;

    /// <summary>
    /// The most seconds the set's swap waits for the pieces the bot gave back to be read in her packs (name, coverage and type, <see cref="ArmourSetSwap.FetchedGuid"/>). Lifestone's own bound: live, a give line and the
    /// piece's arrival came within the same second (try 5 r1, 11:05:55.463 and 11:05:56.530 UTC).
    /// </summary>
    public const double SetArrivalSeconds = 10;

    /// <summary>
    /// ACE's <c>WeenieErrorWithString._IsTooBusyToAcceptGifts</c> (0x1E): the receiving player is busy (<c>target.IsBusy</c>, Player_Inventory.cs 3303-3306 @95ef426d; ACE sets it through a cast's end, a pickup and a use,
    /// Player_Magic.cs 947, Player_Inventory.cs 762, Player_Use.cs 275), so the give is tried again.
    /// </summary>
    public const uint TooBusyToAcceptGifts = 0x1E;

    /// <summary>
    /// ACE's <c>WeenieError.YoureTooBusy</c> (0x1D): the giver is busy (<c>IsBusy</c>, Player_Inventory.cs HandleActionGiveObjectRequest 3192-3196 @95ef426d), as she is through the end of her last cast when her pass beside
    /// the round ends just before the bank (Player_Magic.cs 947). The give is tried again, as one the bot was too busy for.
    /// </summary>
    public const uint YoureTooBusy = WeenieErrorText.YoureTooBusy;

    /// <summary>The wait before a give the bot was too busy for is tried again (Lifestone's pacing; ACE names no length for the busy state).</summary>
    public const double BusyRetrySeconds = 2;

    /// <summary>The tries of one give the bot is too busy for.</summary>
    public const int BusyTries = 4;

    /// <summary>The margin on one answer, in seconds.</summary>
    public const double MarginSeconds = 30;

    /// <summary>
    /// How near she stands to the bot for its round, in metres: far enough back that the camera behind her shows the bot clear of her body (Lifestone's framing; docs/autopilot-rules.md). Every line of every profile reaches
    /// 64 m from the bot: each spell's range constant is 5 and its mod 0.25 (the SpellTable, <c>BuffBotStandDatTests</c>), the bot's Creature Enchantment and Life Magic are init 10 plus 226 ranks (a read-only SELECT of
    /// <c>biota_properties_skill</c>), and ACE reaches constant + skill × mod (Player_Magic.cs 490-505 @95ef426d).
    /// </summary>
    public const double StandMetres = 10;

    /// <summary>How far to the left of the bot she faces, in degrees, so that the camera behind her shows it to the right of her body rather than behind her head (Lifestone's framing).</summary>
    public const double FaceOffsetDegrees = 20;

    /// <summary>The heading error she stops turning at, in degrees (Lifestone's).</summary>
    public const double FaceToleranceDegrees = 5;

    /// <summary>The seconds a turn to face the bot may take; past them the turn is given up by name and the stop goes on.</summary>
    public const double FaceSeconds = 6;

    /// <summary>
    /// The near edge of her stand for the round once she has given the bot its fee, in metres: the owner's ruling of 2026-11-23 is 4 to 5 m (docs/autopilot-rules.md). ACE's give walks the giver to the receiver first
    /// (Player_Inventory.cs HandleActionGiveObjectRequest 3238, CreateMoveToChain in Player_Move.cs 37-65: the receiver's use radius, 0.6 m when it has none), so she stands about 1 m from him after it. The round's spells
    /// reach far past the far edge (<see cref="StandMetres"/>).
    /// </summary>
    public const double BackOffNearMetres = 4;

    /// <summary>The far edge of her stand after the fee, in metres (<see cref="BackOffNearMetres"/>; the owner's ruling of 2026-11-23). The step releases its key at the middle of the two.</summary>
    public const double BackOffFarMetres = 5;

    /// <summary>
    /// The seconds one step back may hold its key: Lifestone's allowance, three times the 1.9 s the 3.9 m from ACE's 0.6 m give radius to the middle of the stand takes at a backward walk's 2.03 m/s
    /// (MotionInterp.cs WalkAnimSpeed 3.12 m/s times BackwardsFactor 0.65, lines 26, 32 and 406).
    /// </summary>
    public const double BackOffSeconds = 6;

    /// <summary>
    /// M6 14 bot reach (live 2026-11-17 04:55:00, ladder52: the bot stopped the round at its twelfth line with <see cref="BuffBotWire.OutOfReach"/>; the server's mod read her 75 m off while her own client stood 4.7 m from it,
    /// so the Armor Self and Bludgeon Protection lines never landed and every gate read shut): the walks back to the bot after a round it stopped out of reach. Each is check, act, check: her distance to the bot as the
    /// client reads it, a fresh walk to within <see cref="BuffBotWire.ReachMetres"/> (it moves her, so the server reads her place anew), the credit read again on a paid round (the stopped round returned it), and the word
    /// told again; a round stopped out of reach once more after the last fails <c>out-of-reach</c> by name.
    /// </summary>
    public const int ReachTries = 2;

    /// <inheritdoc />
    public string Name => StationName;

    /// <inheritdoc />
    public StationNeeds Needs { get; } = new(StationWhere.Holtburg);

    /// <summary>The word the spec names, or null: the run's own (<see cref="WordFor"/>).</summary>
    public string? Word { get; } = string.IsNullOrWhiteSpace(word) ? null : word.Trim();

    /// <summary>The word told on a run with <paramref name="facts"/>: the spec's, else the key of the run's profile (<see cref="JourneyFacts.BuffBotProfile"/>).</summary>
    /// <param name="facts">The run's facts.</param>
    public string WordFor(JourneyFacts facts) => Word ?? (facts ?? throw new ArgumentNullException(nameof(facts))).BuffBotProfile.Key;

    /// <inheritdoc />
    public IStationRun Start(JourneyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return whenBotOn && context.Facts.BuffBotOn?.Invoke() != true ? new OffRun(context) : new Run(context, WordFor(context.Facts), buyBack, bankOnly, beforeSale);
    }

    /// <summary>The stop of a start-up whose run has the bot off (<see cref="WhenBotOn"/>): nothing is walked or told; the line says why.</summary>
    private sealed class OffRun(JourneyContext context) : TravelLeg(StationName, context)
    {
        public override string VerdictFields() => "bot=off ok=yes " + base.VerdictFields();

        protected override IEnumerable<ActionHandle?> Body()
        {
            Log("bot first: the buff bot is off for this run (--autopilot-buff-bot): no stop (m6-bot-first)");
            yield break;
        }
    }

    /// <remarks>
    /// The station's own times are named in full here (<c>BuffBotStation.FindSeconds</c>, <c>BuffBotStation.CastSeconds</c>): <see cref="TravelLeg"/> has constants of the same names (12 s and 15 s), and a bare
    /// name inside this class is the base class's, not the station's.
    /// </remarks>
    /// <summary>Whether the bot stop runs the wear pick before she leaves (<see cref="ResupplyOptions.Wear"/>): when a piece the bot gave back this stop is still in her packs, unworn.</summary>
    /// <param name="held">The pieces given back this stop still in her packs and not worn.</param>
    /// <param name="given">The items given back this stop.</param>
    /// <param name="why">The reason, for the log.</param>
    internal static bool WearAfterBankDue(int held, int given, out string why)
    {
        why = held > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{held} of the {given} item(s) given back this stop are in her packs, unworn, and the trip's gear phase judged none of them: the wear pick runs before she leaves")
            : string.Create(CultureInfo.InvariantCulture, $"none of the {given} item(s) given back this stop is in her packs unworn (given to the bot again, or put on): no wear pick");
        return held > 0;
    }

    private sealed class Run(JourneyContext context, string word, bool buyBack, bool bankOnly, bool beforeSale) : TravelLeg(StationName, context)
    {
        private readonly List<BuffBotLineRead> _reads = [];
        private readonly HashSet<uint> _landed = [];
        private int _lines;
        private int _told;
        private int _recoveries;
        private double _started;
        private double _minLeft;
        private bool _ok;
        private bool _pays;
        private int? _credits;
        private int _gave;
        private uint _bot;
        private bool _real;
        private int _banked;
        private int _backs;
        private readonly HashSet<uint> _backGuids = [];
        private int _armourBanked;
        private bool _bankFull;
        private int _armourBack;
        private int _keptBanked;
        private int _salvageBanked;
        private int _tapersGiven;
        private long _roundMark;
        private IStationRun? _beside;
        private ScenarioStatus _besideStatus = ScenarioStatus.Running;
        private string? _besideWord; // null: no owner of her pass asked (no beside= field); else none, running, ok, failed or cut
        private string? _besideFields;
        private bool _besideTold;
        private string? _feeStop; // null: no stop for the fee's scarabs was asked; else bought, failed, held-back, none, no-owner or given-up
        private string? _feeStopWhy;
        private int _feeBought;
        private string? _backOff; // null: no step back was needed; else ok, recovered, given-up or unread

        public override string VerdictFields() =>
            string.Create(CultureInfo.InvariantCulture, $"bot={(_bot == 0 ? BuffBotWire.Guid : _bot):X8} word={word} lines={_lines} landed={_landed.Count} told={_told} recoveries={_recoveries} s={(S is null ? 0 : S.Clock.Now - _started):0} min_left_s={_minLeft:0} fee={(_pays ? "paid" : "free")} credits={(_credits is { } n ? n.ToString(CultureInfo.InvariantCulture) : "-")} gave={_gave}{(_besideWord is null ? string.Empty : " beside=" + _besideWord)}{(_feeStop is null ? string.Empty : $" fee_stop={_feeStop} fee_bought={_feeBought}")}{(_backOff is null ? string.Empty : " back_off=" + _backOff)}{(_real ? $" bot_kind=real banked={_banked} back={_backs} tapers_given={_tapersGiven}" : string.Empty)} ok={(_ok ? "yes" : "no")}")
            + (Failure is null ? string.Empty : " why=" + Failure.Replace(' ', '_'));

        protected override IEnumerable<ActionHandle?> Body()
        {
            _started = S.Clock.Now;
            var profile = BuffBotWire.ProfileOf(word);
            Require(profile is not null, $"buff-bot: no-profile: the bot knows no word '{word}' (its words: {string.Join(", ", BuffBotWire.Profiles.SelectMany(p => p.Words))}; a profile by ground is TODO(m6-buffbot-profiles))");
            _lines = profile!.Lines.Count;

            Stage = "find";
            foreach (var h in Until(() => BotAt() is not null, BuffBotStation.FindSeconds))
            {
                yield return h;
            }

            var at = BotAt();
            Require(at is not null, $"buff-bot: absent: {BuffBotWire.Name} (the real bot, a player of that name on landblock 0x{BuffBotWire.Landblock:X4}, or the stand-in 0x{BuffBotWire.Guid:X8}) is not in view within {BuffBotStation.FindSeconds:0} s of {Where()}: the real bot stands there while its own client runs (--scenario=bot-run); the stand-in is retired (LIFESTONE_BUFF_BOT=on at the server's start places it again)");
            BuffBotRule.Read(profile, S.State.Self.Qualities, S.Clock.Now, _reads);
            var level = S.State.Self.Qualities.Level;
            _pays = BuffBotRule.Pays(level);
            Log(string.Create(CultureInfo.InvariantCulture, $"check before: {BuffBotWire.Name} stands in cell 0x{at!.Value.CellId:X8} ({at.Value.Origin.X:0.#}, {at.Value.Origin.Y:0.#}); the profile '{profile.Key}' has {_lines} lines, {BuffBotRule.CountWith(_reads, 1)} of them up, the least {BuffBotRule.MinRemaining(_reads):0} s left; level {level}: {(_pays ? $"a round costs a credit (the fee from level {BuffBotWire.FeeLevel}), {Held()} {BuffBotWire.FeeName}(s) in the pack" : $"a round is free (under level {BuffBotWire.FeeLevel})")}"));

            // D138, a fallback: the bot off its post is at the shop for tapers (in normal play she is gone before it leaves).
            if (BuffBotRule.Away(at.Value))
            {
                foreach (var h in WaitAway(S.State.Chat.Total, string.Create(CultureInfo.InvariantCulture, $"the bot stands {BuffBotRule.PostOff(at.Value):0} m off its post")))
                {
                    yield return h;
                }

                at = BotAt() ?? at;
            }

            Stage = "walk";
            foreach (var h in Go(new TravelRequest(Destination("buff-bot", at!.Value.CellId, at.Value.Origin), TravelPurpose.Vendor, _bot, BuffBotStation.StandMetres), "to the buff bot"))
            {
                yield return h;
            }

            if (_pays && !bankOnly)
            {
                foreach (var h in Credit())
                {
                    yield return h;
                }

                foreach (var h in BackOff())
                {
                    yield return h;
                }
            }

            foreach (var h in FaceTheBot())
            {
                yield return h;
            }

            if (bankOnly)
            {
                // no buff asked and no credit paid: the bank alone
                Log(beforeSale
                    ? "bank only: the bank touch before the sale: no word is told and no credit paid; the pieces the gear keep lets go come back for this visit's sale, and the outfit's for its equip pass"
                    : "bank only: she buffs herself, so no word is told and no credit paid; the bank gives back the armour set's pieces he holds");
                _ok = true;
                if (_real)
                {
                    foreach (var h in Bank())
                    {
                        yield return h;
                    }
                }

                yield break;
            }

            var awayWaits = 0;
            var reachWalks = 0;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (attempt == 1)
                {
                    _recoveries++;
                    Log(string.Create(CultureInfo.InvariantCulture, $"recovery=tell-again: {_landed.Count} of {_lines} lines landed within {BuffBotRule.AnswerSeconds(profile):0} s of the word; the word went unanswered, so it is told once more (a free round)"));
                }

                Stage = "tell";
                var mark = ChatMark;
                var said = S.State.Chat.Total;
                _roundMark = said;
                var talk = Talk(word);
                _told++;
                foreach (var h in Until(() => talk.IsCompleted, BuffBotStation.TellSeconds))
                {
                    BesideStep();
                    yield return h;
                }

                foreach (var h in BesideFails(talk.Outcome is not { Kind: ActionOutcomeKind.Confirmed }, "the word told again was not echoed"))
                {
                    yield return h;
                }

                Require(talk.Outcome is { Kind: ActionOutcomeKind.Confirmed }, $"buff-bot: tell-refused: the word '{word}' told to 0x{_bot:X8} was not echoed by the server ({Describe(talk)})");
                Log($"told '{word}': the server echoed it; the bot's answer is read line by line");
                BesideBegin(profile);

                // The answer's time, lengthened by every rest the bot tells (its mana) and once by a busy line (another teller's round runs first).
                Stage = "buffs";
                var done = BuffBotWire.Done(profile);
                var told = S.Clock.Now;
                var rest = 0;
                double Allowance() => BuffBotRule.AnswerSeconds(profile) + BuffBotRule.RestSince(S.State.Chat, said) + (BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.Busy) ? BuffBotRule.AnswerSeconds(profile) : 0);
                bool Stopped() => TextSince(mark, BuffBotWire.HelpStart) || BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.NeedCredit) || BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.OutOfStart)
                    || BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.OutOfReach) || BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.AwayTell);
                foreach (var h in Until(() => Landed(profile) == _lines || TextSince(mark, done) || Stopped() || S.Clock.Now - told >= Allowance(), BuffBotRule.AnswerSeconds(profile) + BuffBotRule.MaxRestSeconds))
                {
                    if (BuffBotRule.RestSince(S.State.Chat, said) is var r && r != rest)
                    {
                        rest = r;
                        Log(string.Create(CultureInfo.InvariantCulture, $"the bot rests for its mana: {r} s told in all; the answer's time is now {Allowance():0} s"));
                    }

                    BesideStep();
                    yield return h;
                }

                var stoppedShort = TextSince(mark, BuffBotWire.HelpStart) || BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.NeedCredit) || BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.OutOfStart)
                    || (BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.OutOfReach) && reachWalks >= BuffBotStation.ReachTries);
                foreach (var h in BesideFails(stoppedShort, "the round stopped short"))
                {
                    yield return h;
                }

                // The bot answers a word it does not know with its help line and casts nothing (a server mod installed before the word was added): by name, at once, and no second tell that would wait the whole answer's time again.
                Require(!TextSince(mark, BuffBotWire.HelpStart), $"buff-bot: word-unknown: the bot answered the word '{word}' with its help line and casts nothing: the server mod installed does not know the word (the line lists the words it knows; install the mod of this build, or name one of its words with --autopilot-buff-bot-word)");
                Require(!BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.NeedCredit), $"buff-bot: no-credit: the bot answered the word '{word}' with \"{BuffBotWire.NeedCredit}\" and casts nothing (level {level}; the count read before the word was {(_credits is { } c ? c.ToString(CultureInfo.InvariantCulture) : "not asked")})");
                Require(!BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.OutOfStart), $"buff-bot: bot-out-of: the bot stopped the round short ({BuffBotRule.BotSaid(S.State.Chat, said).FirstOrDefault(t => t.StartsWith(BuffBotWire.OutOfStart, StringComparison.Ordinal))}); {_landed.Count} of {_lines} lines landed and the credit was returned");
                if (BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.OutOfReach))
                {
                    // M6 14 bot reach: check, act, check: walk back to the bot (a fresh move, so the server reads her place anew), read the credit the stopped round returned, tell the word again; at most ReachTries.
                    Require(reachWalks < BuffBotStation.ReachTries, $"buff-bot: out-of-reach: the bot stopped the round short: \"{BuffBotWire.OutOfReach}\" ({_landed.Count} of {_lines} lines landed; {reachWalks} walk(s) back to it, the most is {BuffBotStation.ReachTries}: BuffBotStation.ReachTries)");
                    reachWalks++;
                    _recoveries++;
                    foreach (var h in BesideEnd("the walk back to the bot waits for it: no walk starts mid-cast"))
                    {
                        yield return h;
                    }

                    var bot = BotAt();
                    if (bot is null)
                    {
                        BesideEnded(roundLanded: false);
                    }

                    Require(bot is not null, $"buff-bot: out-of-reach: the bot stopped the round short and is no longer in view ({_landed.Count} of {_lines} lines landed)");
                    Log(string.Create(CultureInfo.InvariantCulture, $"recovery=walk-back {reachWalks} of {BuffBotStation.ReachTries}: check before: the bot stopped the round with \"{BuffBotWire.OutOfReach}\" after {Landed(profile)} of {_lines} lines; her client reads her {BotMetres(bot!.Value)} from it (the bot's reach rule is the server's: its spell's range from where the server reads her); act: a walk to within {BuffBotWire.ReachMetres:0} m, {(_pays ? "her credit read again, " : string.Empty)}the word told again"));
                    Stage = "walk";
                    foreach (var h in Go(new TravelRequest(Destination("buff-bot", bot.Value.CellId, bot.Value.Origin), TravelPurpose.Vendor, _bot, BuffBotWire.ReachMetres), "back to the buff bot"))
                    {
                        yield return h;
                    }

                    Log(string.Create(CultureInfo.InvariantCulture, $"recovery=walk-back {reachWalks} of {BuffBotStation.ReachTries}: check after: her client reads her {(BotAt() is { } now ? BotMetres(now) : "unseen")} from the bot"));
                    if (_pays)
                    {
                        foreach (var h in Credit())
                        {
                            yield return h;
                        }

                        foreach (var h in BackOff())
                        {
                            yield return h;
                        }
                    }

                    foreach (var h in FaceTheBot())
                    {
                        yield return h;
                    }

                    attempt--; // the walk back's tell is its own, not the free round's tell-again
                    continue;
                }

                if (BuffBotRule.SaidSince(S.State.Chat, said, BuffBotWire.AwayTell) && Landed(profile) < _lines)
                {
                    // The bot was leaving for tapers when the word came (a fallback): it keeps the word and answers it when it is back.
                    foreach (var h in BesideFails(awayWaits > 0, "the bot was away a second time"))
                    {
                        yield return h;
                    }

                    Require(awayWaits++ == 0, $"buff-bot: bot-away: the bot was away for tapers a second time when told '{word}'");
                    foreach (var h in WaitAway(said, "the bot answered the word with \"" + BuffBotWire.AwayTell + "\""))
                    {
                        yield return h;
                    }

                    var back = S.Clock.Now;
                    foreach (var h in Until(() => Landed(profile) == _lines || TextSince(mark, done) || S.Clock.Now - back >= Allowance(), BuffBotRule.AnswerSeconds(profile) + BuffBotRule.MaxRestSeconds))
                    {
                        BesideStep();
                        yield return h;
                    }
                }

                if (Landed(profile) == _lines)
                {
                    break; // done at once: she is on her way within the ten seconds the bot waits after a round
                }

                // The bot said it was done, or the time is up, with a line missing: one more look after the last cast's own time (within the bot's ten seconds), then the recovery or the failure.
                foreach (var h in Until(() => Landed(profile) == _lines, BuffBotStation.CastSeconds))
                {
                    BesideStep();
                    yield return h;
                }

                if (Landed(profile) == _lines)
                {
                    break;
                }

                if (_pays)
                {
                    Log("no second tell on a paid round: a second word would take a second credit; the lines missing are her own pass's");
                    break;
                }
            }

            // The owner, 2026-11-22: the stop ends when the round and her own pass beside it have both ended; then the bank, as before.
            foreach (var h in BesideEnd("the round ended"))
            {
                yield return h;
            }

            BuffBotRule.Read(profile, S.State.Self.Qualities, S.Clock.Now, _reads);
            _minLeft = BuffBotRule.MinRemaining(_reads);
            var freshSeconds = FreshSeconds();
            var fresh = BuffBotRule.CountWith(_reads, freshSeconds);
            var missing = string.Join(", ", _reads.Where(r => !r.Up || r.RemainingSeconds < freshSeconds).Select(r => r.Line.Line));
            Log(string.Create(CultureInfo.InvariantCulture, $"check after: {fresh} of {_lines} lines are up with at least {freshSeconds:0} s left, the least {_minLeft:0} s{(missing.Length == 0 ? string.Empty : "; missing: " + missing)}"));
            BesideEnded(fresh == _lines);
            Require(fresh == _lines, $"buff-bot: lines-missing: {fresh} of {_lines} lines landed after {_told} tell(s): {missing}");
            _ok = true;

            // M6 item 17 R5: the bank, at the real bot only (ACE destroys an item given to an NPC, so the stand-in holds nothing); the buffs are done, so nothing in it fails the stop.
            if (_real)
            {
                foreach (var h in Bank())
                {
                    yield return h;
                }
            }
        }

        /// <summary>
        /// M6 item 17 R5 (D141, D144; <see cref="BankBook"/>): check, act, check. Her book set to the bot's <c>held</c> list; each piece the bank takes (<see cref="BankBook.Deposits"/>) given, its number read from the bot's
        /// banked line (a refusal by its name); then, one free main-pack slot each, the pieces her book lacks and those that would light now asked back (<c>giveback n</c>) and read from its gave-back line.
        /// </summary>
        private IEnumerable<ActionHandle?> Bank()
        {
            var c = CultureInfo.InvariantCulture;
            if (!S.State.Policy.BanksWithBuffBot)
            {
                Log("bank: not asked: " + S.State.Self.Name + " never banks with the bot (the owner, 2026-12-10: his reset drops only the climber's pieces)");
                yield break;
            }

            var book = BankBook.Shared;
            Stage = "bank";
            var asked = S.State.Chat.Total;
            var held = Talk(BuffBotBankWire.Say(new BuffBotBankCommand(BuffBotBankAsk.Held)));
            var most = BankHeldWait.MostWaits(book.Pieces.Count);
            var waits = 0;
            while (true)
            {
                var before = HeldLines(asked);
                foreach (var h in Until(() => held.IsCompleted && HeldAnswered(asked), BuffBotStation.TellSeconds))
                {
                    yield return h;
                }

                waits++;
                if (!BankHeldWait.WaitAgain(HeldAnswered(asked), before, HeldLines(asked), waits, most))
                {
                    break;
                }

                Log(string.Create(c, $"bank: the bot's '{BuffBotBankWire.HeldWord}' list is still coming: {HeldLines(asked)} piece line(s) after {waits} wait(s) of {BuffBotStation.TellSeconds:0} s; waiting again (at most {most})"));
            }

            if (!HeldAnswered(asked))
            {
                Log(string.Create(c, $"bank: the bot told no '{BuffBotBankWire.HeldWord}' list end within {waits} wait(s) of {BuffBotStation.TellSeconds:0} s ({HeldLines(asked)} piece line(s) seen; {Describe(held)}): no bank this stop"));
                yield break;
            }

            ReadRoom(asked);
            var list = new List<(int Number, string Name)>();
            var inscribed = 0;
            foreach (var text in BuffBotRule.BotSaid(S.State.Chat, asked))
            {
                if (BankInscription.TryReadHeld(text, out var n, out var name, out var inscription))
                {
                    list.Add((n, name));
                    inscribed += inscription.Length > 0 ? 1 : 0;
                }
            }

            var unknown = book.Sync(list, Log);
            Log(string.Create(c, $"bank: check before: the bot holds {list.Count} piece(s) of hers ({inscribed} inscribed), her book {book.Pieces.Count}; main pack {PackView.MainPackFree(S.State)} free; the bot's main pack {RoomText()}"));

            // Live, 2026-11-22 (sprint 15): the 26 pieces given back at 06:51 for her empty book had no appraisal until a resupply read them at 09:56, so the stops of 07:53 and 09:01 judged none of them. Every piece the
            // rule judges is read first.
            foreach (var h in Appraise(AllHeld()))
            {
                yield return h;
            }

            // --gear-keep (docs/rating.md, "The gear keep"): the room plan runs here, between the held list and the gives, on the bot's free slots as read
            var keepMode = OutfitScoreDesk.For(S.State).KeepMode;
            var keepMemory = GearKeepMemory.For(S.State);
            var keepPlan = keepMode == GearJudgeMode.Off ? null : keepMemory.Plan;
            if (keepMode != GearJudgeMode.Off && keepPlan is null)
            {
                Log("gear-keep: no keep yet this session (no town visit's outfit search has planned one): the bank moves no gear at this stop");
            }

            var keepActs = keepMode == GearJudgeMode.On && keepPlan is { Report: false };
            GearKeepRoom? room = null;
            if (keepPlan is not null)
            {
                var kept = BankBook.Deposits(S.State, id => S.Spell(id)?.Name, keepActs ? Log : static _ => { }, keepPlan, keepMemory.Released); // in report nothing moves, so nothing is named
                room = GearKeep.Room(keepPlan, book.Pieces, kept, BotBankRoom.Shared.Free, BotBankRoom.Shared.Capacity, beforeSale, VillaRoom(), keepMemory.Released);
                foreach (var line in room.Lines)
                {
                    Log(line);
                }

                if (room.Discards.Count > 0)
                {
                    var path = GearDiscardStore.Append(GearKeep.DiscardList(keepPlan, room, S.Clock.Time.GetUtcNow()));
                    Log(path is null
                        ? string.Create(c, $"gear-keep: the discard list of this stop ({room.Discards.Count} piece(s)) is not written: this host keeps no log folder")
                        : string.Create(c, $"gear-keep: the discard list of this stop ({room.Discards.Count} piece(s){(keepPlan.Report ? ", would" : string.Empty)}) is in {path}"));
                }
            }

            var unknownBack = new HashSet<uint>();
            if (keepActs)
            {
                // the asks first, so the room they free takes this stop's deposits; then the gives; then the asks her packs had no slot for, into the slots the gives freed
                var keepAsks = room!.AskBack.Where(a => !a.Piece.ReadAgain).Select(a => a.Piece.Number).ToHashSet(); // a piece weighed with no protections is not the sale's on that judgment: it is read again first
                var wears = ArmourSetMemory.For(S.State).Plan.At(ArmourPlace.Koji).Select(p => p.BankNumber).ToHashSet();
                // last, the armour pieces her book holds no protections for: they come back to be read again, and the sale holds them for the next visit's keep as it holds any piece no search has weighed
                var again = book.Pieces.Where(p => p.ReadAgain).OrderBy(p => p.Number).Select(p => (p.Number, Why: BankBook.ReadAgainWhy)).ToList();
                var rereads = again.Select(x => x.Number).ToHashSet();
                var first = unknown.Select(n => (Number: n, Why: "her book lacks it")).Concat(book.AskBacks(S.State, room).Select(x => (x.Piece.Number, x.Why))).DistinctBy(x => x.Number)
                    .OrderBy(x => wears.Contains(x.Number) ? 0 : 1).Concat(again).DistinctBy(x => x.Number) // the pieces she puts on first: her packs may have a slot for only some of the asks
                    .Select(x => rereads.Contains(x.Number) && !wears.Contains(x.Number) ? (x.Number, Why: BankBook.ReadAgainWhy) : x).ToList();
                foreach (var h in AskAll(first, unknown, unknownBack, keepAsks, room.Trimmed.Select(b => b.Number).ToHashSet(), rereads)) { yield return h; }

                foreach (var guid in room.ToSale)
                {
                    keepMemory.Released.Add(guid); // ranked under everything banked: the sale takes it
                }

                keepMemory.ToVilla.UnionWith(room.ToVilla);
                var keptBefore = _keptBanked;
                foreach (var h in GiveAll(room.Offer)) { yield return h; }

                var waiting = first.Where(a => book.Find(a.Number) is not null).ToList();
                if (waiting.Count > 0 && _banked > 0 && PackView.ReceiveRoom(S.State) > 0)
                {
                    Log(string.Create(c, $"bank: {waiting.Count} ask(s) waited on a free slot in her packs; this stop's {_banked} deposit(s) freed {PackView.ReceiveRoom(S.State)}: asked again"));
                    foreach (var h in AskAll(waiting, unknown, unknownBack, keepAsks, room.Trimmed.Select(b => b.Number).ToHashSet())) { yield return h; }
                }

                if (_keptBanked > keptBefore)
                {
                    ArmourSetMemory.For(S.State).Say(Autopilot.AutopilotPlain.GearKept(_keptBanked - keptBefore, keepPlan!.Ground, BuffBotWire.Name));
                }
            }
            else
            {
                // no keep acts (none planned yet this session, or the option is off or in report): no armour, clothing or jewellery moves either way; the casters' own rule and the set's pieces do
                Log("bank: no gear keep acts at this stop: no armour, clothing or jewellery is banked or asked back but the set's pieces; a town visit's keep decides them");
                foreach (var h in GiveAll(BankBook.Deposits(S.State, id => S.Spell(id)?.Name, Log)))
                {
                    yield return h;
                }

                var asks = unknown.Select(n => (Number: n, Why: "her book lacks it")).Concat(book.AskBacks(S.State).Select(x => (x.Piece.Number, x.Why))).DistinctBy(x => x.Number).ToList();
                foreach (var h in AskAll(asks, unknown, unknownBack, null)) { yield return h; }
            }

            // The pieces her book lacked are judged in this stop, once they are read (live, 2026-11-22: given back at 06:51, they rode with her until 10:01). Those asked back because they would light now are not: they
            // came back for the wear pick of the next visit.
            if (unknownBack.Count > 0)
            {
                foreach (var h in Appraise(unknownBack))
                {
                    yield return h;
                }

                var again = BankBook.Deposits(S.State, id => S.Spell(id)?.Name, Log, keepActs ? keepPlan : null, keepMemory.Released).Where(d => unknownBack.Contains(d.Guid)).ToList();
                Log(string.Create(c, $"bank: the {unknownBack.Count} item(s) given back for her book judged again: {again.Count} go back to the bot"));
                foreach (var h in GiveAll(again))
                {
                    yield return h;
                }
            }

            if (_salvageBanked > 0)
            {
                ArmourSetMemory.For(S.State).Say(Autopilot.AutopilotPlain.SalvageBanked(_salvageBanked, BuffBotWire.Name));
            }

            Log(string.Create(c, $"bank: check after: {_banked} banked, {_backs} given back this stop; her book {book.Pieces.Count}; main pack {PackView.MainPackFree(S.State)} free; the bot's main pack {RoomText()}"));
            var armour = ArmourSetMemory.For(S.State);
            armour.Note(ArmourStoreEventKind.Banked, _armourBanked);
            armour.Note(ArmourStoreEventKind.FetchedFromBot, _armourBack);
            foreach (var h in ArmourSetAfterBank(armour)) { yield return h; }

            foreach (var h in WearAfterBank()) { yield return h; }

            foreach (var h in Supply())
            {
                yield return h;
            }
        }

        /// <summary>
        /// Each ask (<c>giveback n</c>), one free pack slot each, read from the bot's gave-back line. A give lands in any pack with a free slot: ACE's <c>Player.GiveObjectToPlayer</c> asks <c>Container.CanAddToInventory</c>,
        /// which counts the side packs (<c>Container.cs</c> 411-420, <c>GetFreeInventorySlots</c>), so the room read is <see cref="PackView.ReceiveRoom"/>. A piece the gear keep asked back (<paramref name="keepAsks"/>) is no longer held: the guids it comes back under join the keep's
        /// let-go, so the sale takes it; one let go for the fill target (<paramref name="trims"/>) joins <see cref="GearKeepMemory.Trimmed"/> too, for the sale's sentence.
        /// </summary>
        private IEnumerable<ActionHandle?> AskAll(List<(int Number, string Why)> asks, List<int> unknown, HashSet<uint> unknownBack, HashSet<int>? keepAsks, HashSet<int>? trims = null, HashSet<int>? rereads = null)
        {
            var c = CultureInfo.InvariantCulture;
            var book = BankBook.Shared;
            var wears = ArmourSetMemory.For(S.State).Plan.At(ArmourPlace.Koji).Select(p => p.BankNumber).ToHashSet();
            var waits = 0;
            string? waitsWhy = null;
            foreach (var (number, why) in asks)
            {
                if (PackView.ReceiveRoom(S.State) <= 0)
                {
                    Log(string.Create(c, $"bank: #{number} not asked back ({why}): her packs have no free slot"));
                    break;
                }

                // a piece that comes back only for the sale leaves her packs some slots and her burden under a line; one she puts on needs a slot alone
                var load = LootContext.Of(S.State);
                if ((keepAsks?.Contains(number) == true || rereads?.Contains(number) == true) && !wears.Contains(number)
                    && !GearKeep.TakesBack(PackView.ReceiveRoom(S.State), S.State.Self.Inventory.Burden is null ? null : load.Burden, load.Capacity, book.Find(number)?.Burden ?? 0, out var stop))
                {
                    waits++;
                    waitsWhy ??= stop;
                    continue;
                }

                var mark = S.State.Chat.Total;
                var before = AllHeld();
                var bookGuid = book.Find(number)?.Guid;
                var ask = Talk(BuffBotBankWire.Say(new BuffBotBankCommand(BuffBotBankAsk.GiveBack, number)));
                foreach (var h in Until(() => ask.IsCompleted && Returned(mark, number) is not null, BuffBotStation.TellSeconds + BuffBotStation.GiveBackSeconds))
                {
                    yield return h;
                }

                switch (Returned(mark, number))
                {
                    case true:
                        BotBankRoom.Shared.Left(S.Clock.Now);
                        _armourBack += ArmourSetMemory.For(S.State).Plan.At(ArmourPlace.Koji).Any(p => p.BankNumber == number) ? 1 : 0;
                        book.Remove(number);
                        _backs++;
                        var arrived = AllHeld().Except(before).ToList();
                        _backGuids.UnionWith(arrived);
                        if (unknown.Contains(number))
                        {
                            unknownBack.UnionWith(arrived);
                        }

                        if (keepAsks?.Contains(number) == true)
                        {
                            var memory = GearKeepMemory.For(S.State);
                            var gone = bookGuid is { } g ? arrived.Append(g).ToList() : arrived;
                            memory.Released.UnionWith(gone);
                            if (trims?.Contains(number) == true)
                            {
                                memory.Trimmed.UnionWith(gone);
                            }
                        }

                        Log(string.Create(c, $"bank: #{number} given back ({why}); check after: {arrived.Count} new item(s) in her pack"));
                        break;
                    case false:
                        book.Remove(number);
                        Log(string.Create(c, $"bank: the bot holds no #{number} for her ({why}): dropped from her book"));
                        break;
                    default:
                        Log(string.Create(c, $"bank: #{number} not given back within {BuffBotStation.TellSeconds + BuffBotStation.GiveBackSeconds:0} s ({why}; {Describe(ask)}): it stays in her book"));
                        break;
                }
            }

            if (waits > 0)
            {
                Log(string.Create(c, $"bank: {waits} piece(s) the sale is to have stay with the bot for a later visit: {waitsWhy}"));
            }
        }

        /// <summary>
        /// True when a storage trip can take gear on this trip: she owns a house this file knows, its walk is established (<see cref="StorageTripStation.WalkEstablished"/>), and a chest of it is unread this session or holds
        /// fewer than <see cref="VillaFacts.ChestItems"/> items as last seen.
        /// </summary>
        private bool VillaRoom()
        {
            if (S.State.HouseStatus != HouseOwnership.Owned || S.State.House is not { } owned || VillaFacts.HouseAt(owned.Position.CellId >> 16) is not { } house || !StorageTripStation.WalkEstablished(house))
            {
                return false;
            }

            var memory = VillaChestMemory.For(S.State);
            return house.Chests.Any(ch => !memory.Read(ch.Guid) || memory.Holding(ch.Guid).Count < VillaFacts.ChestItems);
        }

        /// <summary>
        /// The armour set the wardrobe wants (docs/session.md section 65, "The cantrip set"), once its pieces from the bot are back: when none waits in the villa and every piece is on her or in her packs, she puts it on here
        /// (<see cref="ArmourSetSwap"/>, check, act, check). A set with villa pieces is put on by the villa's storage trip; nothing here fails the stop.
        /// </summary>
        private IEnumerable<ActionHandle?> ArmourSetAfterBank(ArmourSetMemory armour)
        {
            var plan = armour.Plan;
            if (!plan.Wanted || plan.At(ArmourPlace.Koji).Count() == 0 || plan.At(ArmourPlace.Villa).Any())
            {
                yield break;
            }

            // Try 5 r1 (cache/m6/sprint/run-fresh-r1/step3-levelup.log, 2026-11-26 11:05:56.530 to .542 UTC): the swap read her packs 12 ms after the Qafiya's give line, before the piece could be read as a set piece, and was
            // refused armour-set-piece-away with the piece in her pack. Every piece from the bot is waited for, bounded and named, before the swap's own check.
            var fromBot = plan.At(ArmourPlace.Koji).ToList();
            var since = S.Clock.Now;
            foreach (var h in Until(() => ArmourSetSwap.AwayFromBot(S.State, fromBot).Count == 0, BuffBotStation.SetArrivalSeconds))
            {
                yield return h;
            }

            var away = ArmourSetSwap.AwayFromBot(S.State, fromBot);
            Log(away.Count == 0
                ? string.Create(CultureInfo.InvariantCulture, $"bank: armour set: check before: the {fromBot.Count} piece(s) from the bot are read in her packs after {S.Clock.Now - since:0.0} s")
                : string.Create(CultureInfo.InvariantCulture, $"bank: armour set: check before: {away.Count} of the {fromBot.Count} piece(s) from the bot not read in her packs after {BuffBotStation.SetArrivalSeconds:0} s ({string.Join(", ", away)}): the swap's check names it"));

            var result = new ArmourSwapResult();
            foreach (var h in ArmourSetSwap.Run(S, plan, Log, Describe, result)) { yield return h; }

            armour.Note(result.Worn ? ArmourStoreEventKind.SetWorn : ArmourStoreEventKind.SwapFailed, result.Worn ? (plan.Ground is null ? plan.Pieces.Count : result.Put) : result.Tried ? 1 : 0, result.Worn ? plan.Dark.Count : 0); // the outfit search's sentence counts the pieces put on
            Log("bank: armour set: " + (result.Worn ? "worn" : "not worn") + ": " + result.Why);
            if (result.Worn || result.Stale)
            {
                armour.Plan = ArmourSetPlan.None;
            }
        }

        /// <summary>
        /// The wear pick after the bank (check, act, check): a piece the bot gave back may beat what she wears (one asked back because its activation is met now lights only now), and the trip's gear phase ran before this
        /// stop, so nothing else would judge it before she leaves. Check before: the pieces given back this stop still in her packs (<see cref="BuffBotStation.WearAfterBankDue"/>). Act: the resupply station's wear pick alone
        /// (<see cref="ResupplyOptions.Wear"/>), the trip's own judges. Check after: which of them she wears, and what she wears.
        /// </summary>
        private IEnumerable<ActionHandle?> WearAfterBank()
        {
            var c = CultureInfo.InvariantCulture;
            var inventory = S.State.Self.Inventory;
            var held = _backGuids.Where(g => inventory.Contains(g) && inventory.Find(g).Kind != InventoryPlaceKind.Equipped).ToList();
            if (!BuffBotStation.WearAfterBankDue(held.Count, _backGuids.Count, out var why))
            {
                if (_backGuids.Count > 0)
                {
                    Log("bank: wear pick: " + why);
                }

                yield break;
            }

            var before = SelfEquipJudge.Worn(S.State).Select(w => w.Guid).ToHashSet();
            Log(string.Create(c, $"bank: wear pick: check before: {why} ({string.Join(", ", held.Select(PieceName))}); she wears {before.Count} piece(s)"));
            var run = new ResupplyStation(new ResupplyOptions(Wear: true)).Start(Context);
            var status = run.Step(S, S.Clock.Now);
            while (status == ScenarioStatus.Running)
            {
                yield return null;
                status = run.Step(S, S.Clock.Now);
            }

            var after = SelfEquipJudge.Worn(S.State).Select(w => w.Guid).ToHashSet();
            var on = held.Where(after.Contains).ToList();
            Log(string.Create(c, $"bank: wear pick: check after: the pick ended {status} ({run.VerdictFields()}); {on.Count} of the {held.Count} piece(s) given back now worn{(on.Count == 0 ? string.Empty : " (" + string.Join(", ", on.Select(PieceName)) + ")")}; she wears {after.Count} piece(s), {after.Except(before).Count()} put on, {before.Except(after).Count()} taken off"));
        }

        private string PieceName(uint guid) => S.State.Objects.TryGet(guid, out var o) && o is not null ? string.Create(CultureInfo.InvariantCulture, $"'{o.Name}' 0x{guid:X8}") : string.Create(CultureInfo.InvariantCulture, $"0x{guid:X8}");

        /// <summary>Reads each of <paramref name="guids"/> that her bank rule judges and the session holds no appraisal of (a wearable or a caster, not worn): one Identify each, as a player's appraisal.</summary>
        private IEnumerable<ActionHandle?> Appraise(IEnumerable<uint> guids)
        {
            var read = 0;
            foreach (var g in guids.ToList())
            {
                if (!S.State.Objects.TryGet(g, out var o) || o is null || !(KeepAsideRule.NeedsAppraisal(o.ItemType) || SalvageGoals.For(S.State).StoresBag(o)) || o.Weenie.WielderId is > 0 || S.TryGetAppraisal(g, out _))
                {
                    continue;
                }

                var appraise = S.Actions.Identify(g, ActionSource.Automation);
                yield return appraise;
                read++;
            }

            if (read > 0)
            {
                Log(string.Create(CultureInfo.InvariantCulture, $"bank: appraised {read} piece(s) she held unread, before the rule judges them"));
            }
        }

        /// <summary>The fillers the sale keeps as the bank stands now (<see cref="ArmourStore.FillerKeeps"/>): read anew for each judgement, for a filler given changes its guid to her book's.</summary>
        /// <summary>
        /// Each deposit inscribed (<see cref="BankInscription.Write"/>: check, act, check; a piece it cannot inscribe is given as it is), then given and its number read from the bot's banked line. A give ACE refuses because the bot is busy (<see cref="TooBusyToAcceptGifts"/>) or she is (<see cref="YoureTooBusy"/>) is tried again after <see cref="BusyRetrySeconds"/>, up to
        /// <see cref="BusyTries"/> tries (live, 2026-11-22 10:01: four of 25 gives were refused so and waited 16 minutes for the next stop).
        /// </summary>
        private IEnumerable<ActionHandle?> GiveAll(IEnumerable<BankDeposit> deposits)
        {
            var c = CultureInfo.InvariantCulture;
            var book = BankBook.Shared;
            var room = BotBankRoom.Shared;
            var planned = deposits.ToList();
            var plan = _bankFull ? new BankRoomPlan([], planned.Count) : room.Plan(planned);
            if (plan.Waiting > 0)
            {
                Log(string.Create(c, $"bank: the bot's main pack {RoomText()}{(_bankFull ? " (a refusal this stop)" : string.Empty)}: {plan.Waiting} deposit(s) wait{(room.RefusedFull.Count > 0 ? $", {room.RefusedFull.Count} of them refused for a full pack" : string.Empty)}"));
            }

            for (var i = 0; i < plan.Offer.Count; i++)
            {
                var d = plan.Offer[i];
                if (!S.State.Objects.TryGet(d.Guid, out var o) || o is null || BankBook.Record(S.State, d.Guid, 0, d.Kind) is not { } record)
                {
                    Log(string.Create(c, $"bank: 0x{d.Guid:X8} is no longer read whole: not given"));
                    continue;
                }

                var inscription = new BankInscription.Outcome();
                foreach (var h in BankInscription.Write(S, d.Guid, BankInscription.For(S.State, d.Guid, id => S.Spell(id)?.Name, S.MaterialName, Log), Log, inscription))
                {
                    yield return h;
                }

                long mark = 0;
                ActionHandle give = null!;
                for (var attempt = 1; ; attempt++)
                {
                    mark = S.State.Chat.Total;
                    give = S.Actions.Give(_bot, d.Guid, o.Weenie.StackSize is { } st and > 0 ? st : 1, ActionSource.Automation);
                    yield return give;
                    if (attempt >= BusyTries || give.Outcome is not { Kind: ActionOutcomeKind.ServerError, Code: TooBusyToAcceptGifts or YoureTooBusy } busy)
                    {
                        break;
                    }

                    Log(string.Create(c, $"bank: {(busy.Code == YoureTooBusy ? "she was too busy to give" : "the bot was too busy to accept")} '{o.Name}' 0x{d.Guid:X8} (try {attempt} of {BusyTries}): tried again in {BusyRetrySeconds:0} s"));
                    foreach (var h in Until(() => false, BusyRetrySeconds))
                    {
                        yield return h;
                    }
                }

                foreach (var h in Until(() => Deposited(mark, out _, out _, out _), BuffBotStation.TellSeconds))
                {
                    yield return h;
                }

                if (Deposited(mark, out var number, out var refused, out var fullCapacity) && number > 0)
                {
                    book.Add(record with { Number = number });
                    _banked++;
                    _armourBanked += d.Kind is BankedKind.Armour or BankedKind.Filler ? 1 : 0;
                    _keptBanked += d.Kind == BankedKind.Kept ? 1 : 0;
                    _salvageBanked += d.Kind == BankedKind.Salvage ? 1 : 0;
                    Log(string.Create(c, $"bank: gave '{o.Name}' 0x{d.Guid:X8} ({d.Kind}: {d.Why}): banked as #{number} ({inscription.Kind}{(inscription.ReadBack is { } label ? $" '{label}'" : string.Empty)}); check after: {(S.State.Objects.TryGet(d.Guid, out _) && AllHeld().Contains(d.Guid) ? "still in her pack (the update may lag)" : "out of her pack")}"));
                }
                else
                {
                    Log(string.Create(c, $"bank: '{o.Name}' 0x{d.Guid:X8} not banked: {refused ?? $"no banked line within {BuffBotStation.TellSeconds:0} s ({Describe(give)})"}"));
                    if (fullCapacity > 0)
                    {
                        // A full main pack refuses every piece alike (BotBankClerk.Deposit), so the rest of the stop offers none.
                        room.RefusedForFull(d.Guid, fullCapacity, S.Clock.Now);
                        _bankFull = true;
                        var left = plan.Offer.Count - i - 1 + plan.Waiting;
                        if (left > 0)
                        {
                            Log(string.Create(c, $"bank: the bot's main pack {RoomText()}: {left} deposit(s) wait"));
                        }

                        yield break;
                    }
                }
            }
        }

        /// <summary>The bot's room from its <c>held</c> answer since <paramref name="mark"/>: the end line names it; the line for none names none, so what was read is forgotten.</summary>
        private void ReadRoom(long mark)
        {
            foreach (var t in BuffBotRule.BotSaid(S.State.Chat, mark))
            {
                if (BuffBotBankWire.TryReadHeldEnd(t, out _, out var free, out var capacity))
                {
                    BotBankRoom.Shared.Read(free, capacity, S.Clock.Now);
                    return;
                }

                if (string.Equals(t, BuffBotBankWire.HeldNone, StringComparison.Ordinal))
                {
                    BotBankRoom.Shared.Forget();
                    return;
                }
            }
        }

        /// <summary>The bot's room as last read, for the log.</summary>
        private string RoomText()
        {
            var room = BotBankRoom.Shared;
            return room.Free is { } free
                ? string.Create(CultureInfo.InvariantCulture, $"has {free} of {room.Capacity} slots free (read {S.Clock.Now - room.ReadAt:0} s ago)")
                : "is not read";
        }

        /// <summary>
        /// M6 item 17 (the owner's ruling of 2026-11-22): check, act, check. The bot's ask read since the round's word (<see cref="BuffBotWire.TryReadTapersWanted"/>); the tapers she can spare (<see cref="BuffBotRule.TapersToSpare"/>) handed
        /// over from her largest stack; its thanks read (<see cref="BuffBotWire.TryReadTapersThanks"/>). Nothing here fails the stop.
        /// </summary>
        private IEnumerable<ActionHandle?> Supply()
        {
            var c = CultureInfo.InvariantCulture;
            var want = 0;
            foreach (var text in BuffBotRule.BotSaid(S.State.Chat, _roundMark))
            {
                if (BuffBotWire.TryReadTapersWanted(text, out _, out var w))
                {
                    want = w;
                }
            }

            if (want <= 0)
            {
                yield break;
            }

            var line = Quartermaster.TripDesk.For(S.State).Standing(Context.Dungeon) is { TaperIndex: >= 0, TaperRuleNow: not Mage.TaperRule.Ground } counters
                ? counters.LineAt(counters.TaperIndex) // the session's line: the taper ruling's while it stands (TaperRuling)
                : Context.Dungeon.Supplies.Stock.FirstOrDefault(l => l.Wcid == BuffBotWire.TaperWcid);
            var held = GearInventory.CountOf(S.State, [], BuffBotWire.TaperWcid);
            var spare = BuffBotRule.TapersToSpare(line, held, want, buyBack);
            if (spare <= 0)
            {
                Log(string.Create(c, $"supply: the bot asks for {want} {BuffBotWire.TaperName}; she holds {held} and her own line keeps {(line is null ? "none on this ground" : buyBack ? $"its stop line {line.StopUnder}" : LogisticsCounters.ClearOf(line).ToString(c) + $" clear of its trip line {line.TripUnder}")}: none to spare this stop (her town visits buy it back to its keep {line?.Keep ?? 0})"));
                yield break;
            }

            var all = new List<uint>();
            GearInventory.Collect(S.State, all);
            var stack = all.Select(g => S.State.Objects.TryGet(g, out var o) ? o : null).Where(o => o is not null && o.Weenie.WeenieClassId == BuffBotWire.TaperWcid)
                .OrderByDescending(o => o!.Weenie.StackSize ?? 1).FirstOrDefault();
            if (stack is null)
            {
                yield break;
            }

            var amount = Math.Min(spare, stack.Weenie.StackSize is { } n and > 0 ? n : 1);
            var mark = S.State.Chat.Total;
            var give = S.Actions.Give(_bot, stack.Guid, amount, ActionSource.Automation);
            yield return give;
            foreach (var h in Until(() => Thanked(mark, out _, out _), BuffBotStation.TellSeconds))
            {
                yield return h;
            }

            if (Thanked(mark, out var given, out var botHolds))
            {
                _tapersGiven += given;
                Log(string.Create(c, $"supply: gave the bot {given} {BuffBotWire.TaperName} of its ask of {want} (she held {held}; {(buyBack ? $"the whole ask, down to her stop line {line!.StopUnder}: the visit buys her line back to {line.Keep} now" : $"her line's clear count {LogisticsCounters.ClearOf(line!)}")}); it holds {botHolds}; she holds {GearInventory.CountOf(S.State, [], BuffBotWire.TaperWcid)}"));
            }
            else
            {
                Log(string.Create(c, $"supply: {amount} {BuffBotWire.TaperName} given ({Describe(give)}) and no thanks read within {BuffBotStation.TellSeconds:0} s"));
            }
        }

        /// <summary>The bot's thanks for tapers since <paramref name="mark"/>.</summary>
        private bool Thanked(long mark, out int given, out int held)
        {
            (given, held) = (0, 0);
            foreach (var text in BuffBotRule.BotSaid(S.State.Chat, mark))
            {
                if (BuffBotWire.TryReadTapersThanks(text, out given, out held))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True once the bot's <c>held</c> answer is read whole since <paramref name="mark"/> (its end line, or its line for none).</summary>
        private int HeldLines(long mark) => BuffBotRule.BotSaid(S.State.Chat, mark).Count(t => BankInscription.TryReadHeld(t, out _, out _, out _));

        private bool HeldAnswered(long mark) =>
            BuffBotRule.BotSaid(S.State.Chat, mark).Any(t => BuffBotBankWire.TryReadHeldEnd(t, out _) || string.Equals(t, BuffBotBankWire.HeldNone, StringComparison.Ordinal));

        /// <summary>
        /// The bot's answer to a give since <paramref name="mark"/>: true with its number when it banked it (the room it names read into <see cref="BotBankRoom.Shared"/>), true with the refusal when it handed it back
        /// (<paramref name="fullCapacity"/> the slots it names when the reason is a full main pack, else 0), else false.
        /// </summary>
        private bool Deposited(long mark, out int number, out string? refused, out int fullCapacity)
        {
            (number, refused, fullCapacity) = (0, null, 0);
            foreach (var t in BuffBotRule.BotSaid(S.State.Chat, mark))
            {
                if (BuffBotBankWire.TryReadBanked(t, out number, out _, out _, out var free, out var capacity))
                {
                    BotBankRoom.Shared.Read(free, capacity, S.Clock.Now);
                    return true;
                }

                if (BuffBotBankWire.TryReadRefused(t, out _, out fullCapacity))
                {
                    refused = t;
                    return true;
                }
            }

            return false;
        }

        /// <summary>The bot's answer to a give-back of <paramref name="number"/> since <paramref name="mark"/>: true when given back, false when it holds no such piece of hers, null when it kept it or has not answered.</summary>
        private bool? Returned(long mark, int number)
        {
            foreach (var t in BuffBotRule.BotSaid(S.State.Chat, mark))
            {
                if (BuffBotBankWire.TryReadGaveBack(t, out var n, out _, out _) && n == number)
                {
                    return true;
                }

                if (string.Equals(t, BuffBotBankWire.NoSuch(number), StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return null;
        }

        private HashSet<uint> AllHeld()
        {
            var all = new List<uint>();
            GearInventory.Collect(S.State, all);
            return [.. all];
        }

        /// <summary>A line to the bot: told by name to the real one (it hears tells), talked directly to the stand-in (its emote sets hear a direct talk).</summary>
        private ActionHandle Talk(string text) =>
            _real ? S.Actions.Tell(BuffBotWire.Name, text, ActionSource.Automation) : S.Actions.TalkDirect(BuffBotWire.Guid, text, ActionSource.Automation);

        /// <summary>
        /// D138, check, act, check: the credit count asked (<see cref="BuffBotWire.CreditWord"/>) and read; with none, one <see cref="BuffBotWire.FeeName"/> given by the player's give, ACE's give line read (a refusal by its
        /// name), then a count of one or more, and the pack one scarab lighter.
        /// </summary>
        private IEnumerable<ActionHandle?> Credit()
        {
            var c = CultureInfo.InvariantCulture;
            Stage = "credit";
            for (var ask = 0; ask < 2; ask++)
            {
                var asked = S.State.Chat.Total;
                var talk = Talk(BuffBotWire.CreditWord);
                foreach (var h in Until(() => talk.IsCompleted, BuffBotStation.TellSeconds))
                {
                    yield return h;
                }

                Require(talk.Outcome is { Kind: ActionOutcomeKind.Confirmed }, $"buff-bot: tell-refused: '{BuffBotWire.CreditWord}' told to 0x{_bot:X8} was not echoed by the server ({Describe(talk)})");
                foreach (var h in Until(() => BuffBotRule.CreditsSince(S.State.Chat, asked) is not null || BuffBotRule.AwaySince(S.State.Chat, asked), BuffBotStation.TellSeconds))
                {
                    yield return h;
                }

                if (ask == 0 && BuffBotRule.CreditsSince(S.State.Chat, asked) is null && BuffBotRule.AwaySince(S.State.Chat, asked))
                {
                    foreach (var h in WaitAway(asked, $"the bot answered '{BuffBotWire.CreditWord}' with \"{BuffBotWire.AwayTell}\""))
                    {
                        yield return h;
                    }

                    continue; // its return answers the kept ask; it is asked once more all the same, the read is the newest
                }

                _credits = BuffBotRule.CreditsSince(S.State.Chat, asked);
                break;
            }

            Require(_credits is not null, $"buff-bot: credit-unread: the bot told no count within {BuffBotStation.TellSeconds:0} s of '{BuffBotWire.CreditWord}' (\"{BuffBotWire.Credits(1)}\" is its line)");
            if (_credits >= 1)
            {
                Log(string.Create(c, $"credit: the bot holds {_credits} credit(s) of hers: no give"));
                yield break;
            }

            Stage = "give";
            var held = Held();
            if (Context.Dungeon.TownStock.FirstOrDefault(l => l.Wcid == BuffBotWire.FeeWcid) is { } feeLine && held < feeLine.TripUnder)
            {
                foreach (var h in FeeStop(feeLine, held))
                {
                    yield return h;
                }

                Stage = "give";
                held = Held();
            }

            var scarab = ScarabInPack();
            Require(scarab != 0, $"buff-bot: no-scarab: level {S.State.Self.Qualities.Level} pays a credit a round from {BuffBotWire.FeeLevel}, the bot holds none of hers and the pack holds no {BuffBotWire.FeeName} ({BuffBotWire.FeeWcid}); {FeeStopWords()}: the stop fails, and her own pass casts the bot's lines she knows before the trip goes on (m6-bot-fail-own-pass)");
            var given = S.State.Chat.Total;
            var give = S.Actions.Give(_bot, scarab, 1, ActionSource.Automation);
            yield return give;
            Log(string.Create(c, $"give: one {BuffBotWire.FeeName} (0x{scarab:X8}, {held} held) to {BuffBotWire.Name}: {Describe(give)}"));
            foreach (var h in Until(() => QuestReads.Give(S.State.Chat, given, BuffBotWire.Name) is not null || BuffBotRule.CreditsSince(S.State.Chat, given) is not null, BuffBotStation.TellSeconds))
            {
                yield return h;
            }

            var line = QuestReads.Give(S.State.Chat, given, BuffBotWire.Name);
            Require(line is null || line.Accepted, $"buff-bot: give-refused: {BuffBotWire.Name} did not take the {BuffBotWire.FeeName}: {line?.Outcome} ({line?.Text})");
            foreach (var h in Until(() => BuffBotRule.CreditsSince(S.State.Chat, given) is not null, BuffBotStation.TellSeconds))
            {
                yield return h;
            }

            _credits = BuffBotRule.CreditsSince(S.State.Chat, given);
            _gave++;
            Require(_credits is >= 1, $"buff-bot: no-credit-after-give: the {BuffBotWire.FeeName} was given ({(line is null ? "no give line" : line.Text)}) and {(_credits is null ? $"the bot told no count within {BuffBotStation.TellSeconds:0} s" : $"the count told is {_credits}")}");
            var after = Held();
            if (after == held - 1)
            {
                Log(string.Create(c, $"check after: the give took one {BuffBotWire.FeeName} ({held} -> {after} in the pack); the bot tells {_credits} credit(s)"));
            }
            else
            {
                Log(string.Create(c, $"check after: the bot tells {_credits} credit(s), but the pack held {held} {BuffBotWire.FeeName}(s) before the give and {after} after it, not one fewer (the pack's update may lag the bot's tell)"));
            }
        }

        /// <summary>D138, the fallback: the bot is away at the shop; wait, by name, for it to stand at its post again (its back line, or seen off its post and then on it), up to <see cref="BuffBotRule.AwaySeconds"/>.</summary>
        /// <param name="since">The chat mark from which its lines are read.</param>
        /// <param name="why">What showed it away.</param>
        private IEnumerable<ActionHandle?> WaitAway(long since, string why)
        {
            var stage = Stage;
            Stage = "away";
            _recoveries++;
            var waited = S.Clock.Now;
            Log(string.Create(CultureInfo.InvariantCulture, $"recovery=wait-away: {why}: the bot is away for tapers (a fallback: in normal play she is done before it leaves); waiting up to {BuffBotRule.AwaySeconds:0} s for it at its post"));
            var wasOff = false;
            bool Back()
            {
                if (BuffBotRule.SaidSince(S.State.Chat, since, BuffBotWire.BackAnnouncement))
                {
                    return true;
                }

                if (BotAt() is not { } b || b.CellId >> 16 != BuffBotWire.Landblock)
                {
                    return false;
                }

                wasOff |= BuffBotRule.Away(b);
                return wasOff && BuffBotRule.AtPost(b);
            }

            foreach (var h in Until(Back, BuffBotRule.AwaySeconds))
            {
                BesideStep();
                yield return h;
            }

            foreach (var h in BesideFails(!Back(), "the bot is not back at its post"))
            {
                yield return h;
            }

            Require(Back(), $"buff-bot: bot-away: {why}, and it is not back at its post within {BuffBotRule.AwaySeconds:0} s");
            Log(string.Create(CultureInfo.InvariantCulture, $"the bot is back at its post after {S.Clock.Now - waited:0} s"));
            Stage = stage;
        }

        /// <summary>
        /// The stop for the fee's scarabs (<see cref="BuffBotFee"/>; docs/session.md section 69): check, act, check. Before: the bot holds no credit of hers and she holds under the fee line's trip line. Act: the stop
        /// for them at the line's archmage, made by its owner through <see cref="IBotStopOwner.FeeStop"/> (the buy-trip's fee mode by the Town Network, on the HUD). After: the ware held again, then the walk back to the bot. A stop that
        /// buys nothing is remembered (<see cref="JourneyFacts.TownStockFailed"/>), and after <see cref="JourneyFacts.TownStockTries"/> the stop is set aside for one buff cycle (docs/session.md section 213.4); the give then names it.
        /// </summary>
        private IEnumerable<ActionHandle?> FeeStop(TownStockLine line, int held)
        {
            var c = CultureInfo.InvariantCulture;
            if (Context.Facts.TownStockGivenUp(line.Wcid) is { } given)
            {
                (_feeStop, _feeStopWhy) = ("given-up", "the stop for them is set aside: " + given);
                Log($"fee stop: none: {_feeStopWhy}");
                yield break;
            }

            if (Context.Facts.BotStopOwner is not { } owner)
            {
                (_feeStop, _feeStopWhy) = ("no-owner", "no owner makes the stop for them on this run (no autopilot)");
                Log($"fee stop: none: {_feeStopWhy}");
                yield break;
            }

            Log(string.Create(c, $"fee stop: check before: the bot holds no credit of hers and she holds {held} {line.Name}, under the trip line {line.TripUnder}: the stop for them at {line.Vendor.Name} in {line.Town} first, then back to the bot"));
            var run = owner.FeeStop(S, new FeeStopAsk(held, line.TripUnder, line.Name, line.Town));
            if (run is null)
            {
                (_feeStop, _feeStopWhy) = ("none", "the owner made no stop for them (its line says why)");
                yield break;
            }

            Stage = "fee-stop";
            Context.Facts.TownStockStopBegins();
            var status = run.Step(S, S.Clock.Now);
            while (status == ScenarioStatus.Running)
            {
                yield return null;
                status = run.Step(S, S.Clock.Now);
            }

            var ok = status == ScenarioStatus.Succeeded && run.Ok;
            var fields = run.VerdictFields();
            (run as IDisposable)?.Dispose();
            owner.FeeStopEnded(S, ok, fields);
            var after = Held();
            var left = !fields.Contains(" left=no", StringComparison.Ordinal); // the buy-trip's fee mode says whether she left for the seller
            _feeBought = Math.Max(0, after - held);
            _feeStop = _feeBought > 0 ? "bought" : left ? "failed" : "held-back";
            if (_feeBought == 0 && left)
            {
                _feeStopWhy = "the stop for them bought none (" + (run.Failure ?? JourneyVerdict.Token(fields)) + ")";
                Context.Facts.TownStockFailed(line.Wcid, "fee-stop: " + (run.Failure ?? "nothing bought"), line.Name); // a stop made and failed counts toward giving the ware up
            }
            else if (_feeBought == 0)
            {
                _feeStopWhy = "the stop for them was held back before she left (" + (run.Failure ?? JourneyVerdict.Token(fields)) + "), as a way out's is for the purse or the pack: no failed stop is counted";
            }

            Log(string.Create(c, $"fee stop: check after: {line.Name} {held} -> {after} held ({fields})"));
            if (!left)
            {
                yield break; // she never left the bot
            }

            Stage = "find";
            foreach (var h in Until(() => BotAt() is not null, BuffBotStation.FindSeconds))
            {
                yield return h;
            }

            var back = BotAt();
            Require(back is not null, $"buff-bot: absent: {BuffBotWire.Name} is not in view within {BuffBotStation.FindSeconds:0} s of {Where()} after the stop for the fee's {line.Name}");
            Stage = "walk";
            foreach (var h in Go(new TravelRequest(Destination("buff-bot", back!.Value.CellId, back.Value.Origin), TravelPurpose.Vendor, _bot, BuffBotStation.StandMetres), "back to the buff bot after the fee stop"))
            {
                yield return h;
            }

            foreach (var h in FaceTheBot())
            {
                yield return h;
            }
        }

        /// <summary>The fee stop in words, for a give with no scarab.</summary>
        private string FeeStopWords() => _feeStop switch
        {
            null => "no stop for them was due (the ground's town stock holds no fee line, or she held its trip line)",
            "bought" => string.Create(CultureInfo.InvariantCulture, $"the stop for them bought {_feeBought}"),
            _ => _feeStopWhy ?? "the stop for them bought none",
        };

        /// <summary>The fee's ware held in the pack (every stack).</summary>
        private int Held() => GearInventory.CountOf(S.State, [], BuffBotWire.FeeWcid);

        /// <summary>A stack of the fee's ware in the pack, or 0.</summary>
        private uint ScarabInPack()
        {
            var all = new List<uint>();
            GearInventory.Collect(S.State, all);
            return all.FirstOrDefault(g => S.State.Objects.TryGet(g, out var o) && o.Weenie.WeenieClassId == BuffBotWire.FeeWcid);
        }

        /// <summary>The bot's place when its object is in view with a position.</summary>
        /// <remarks>M6 item 17 R5: the first look finds the bot (<see cref="BuffBotRule.FindBot"/>: the real one first); every look after follows that one, so a stop never switches bots in its middle.</remarks>
        private CellFrame? BotAt()
        {
            if (_bot == 0)
            {
                if (!BuffBotRule.FindBot(S.State, out var found, out var real))
                {
                    return null;
                }

                (_bot, _real) = (found, real);
                Log(string.Create(CultureInfo.InvariantCulture, $"the bot: {(real ? "the real " + BuffBotWire.Name + ", a player" : "the stand-in")} (0x{found:X8}); it is told by {(real ? "tell, by name" : "a direct talk")}"));
            }

            return S.State.Objects.TryGet(_bot, out var bot) && bot.Position is { } at ? at : null;
        }

        /// <summary>
        /// The owner's ruling of 2026-11-23: after the fee's give, which walks her to the bot, she steps back to stand <see cref="BuffBotStation.BackOffNearMetres"/> to <see cref="BuffBotStation.BackOffFarMetres"/> from him before the
        /// word, so no round runs while she moves. Check, act, check: her distance as her client moves her body; nearer than the stand, she faces him and holds the walk-back key (as a player's) until the middle of the stand or
        /// <see cref="BuffBotStation.BackOffSeconds"/>; her distance read after. One named recovery, <c>recovery=back-off-again</c>: one more hold, forward when she went past the far edge. Then the step is given up by name and the
        /// stop goes on where she stands, as a turn given up does: the round's spells reach her from there.
        /// </summary>
        private IEnumerable<ActionHandle?> BackOff()
        {
            var c = CultureInfo.InvariantCulture;
            var near = BuffBotStation.BackOffNearMetres;
            var far = BuffBotStation.BackOffFarMetres;
            var middle = (near + far) / 2;
            if (BodyMetres() is not { } first)
            {
                _backOff = "unread";
                Log("back off: check before: her place or the bot's is unread: she stays as she stands");
                yield break;
            }

            if (first >= near)
            {
                Log(string.Create(c, $"back off: check before: she stands {first:0.0} m from the bot, not nearer than {near:0} m: no step"));
                yield break;
            }

            var stage = Stage;
            Stage = "back-off";
            Log(string.Create(c, $"back off: check before: she stands {first:0.0} m from the bot after the give (ACE walks a giver to the receiver); act: she steps back to {near:0} to {far:0} m from him (the owner's ruling), at most {BuffBotStation.BackOffSeconds:0} s"));
            foreach (var h in FaceTheBot())
            {
                yield return h;
            }

            for (var attempt = 0; attempt < 2; attempt++)
            {
                var from = BodyMetres() ?? first;
                if (attempt == 1)
                {
                    _recoveries++;
                    Log(string.Create(c, $"recovery=back-off-again: she stands {from:0.0} m from the bot, outside {near:0} to {far:0} m: one more step {(from > far ? "forward" : "back")}"));
                }

                var back = from < middle;
                var key = back ? Lifestone.Data.Animation.MotionCommands.WalkBackwards : Lifestone.Data.Animation.MotionCommands.WalkForward;
                var started = S.Clock.Now;
                _ = S.Actions.Move.Command(key, true, ActionSource.Automation);
                while (S.Clock.Now - started < BuffBotStation.BackOffSeconds && BodyMetres() is { } now && (back ? now < middle : now > middle))
                {
                    yield return null;
                }

                _ = S.Actions.Move.Command(key, false, ActionSource.Automation);
                var after = BodyMetres();
                Log(string.Create(c, $"back off: check after: she stands {(after is { } a ? a.ToString("0.0", c) + " m" : "unread")} from the bot after {S.Clock.Now - started:0.0} s of the {(back ? "walk-back" : "walk-forward")} key"));
                if (after is { } d && d >= near && d <= far)
                {
                    _backOff = attempt == 0 ? "ok" : "recovered";
                    Stage = stage;
                    yield break;
                }
            }

            _backOff = "given-up";
            Log(string.Create(c, $"WARNING: back off: given up: she stands {(BodyMetres() is { } last ? last.ToString("0.0", c) + " m" : "unread")} from the bot after one step and its recovery; the stop goes on where she stands, the round's spells reach her there (m6-bot-backoff)"));
            Stage = stage;
        }

        /// <summary>Her distance to the bot in metres, from her body as her client moves it (<see cref="MoveIntents.BodyPosition"/>, else the server's last echo), or null when either place is unread.</summary>
        private double? BodyMetres() =>
            BotAt() is { } bot && (S.Actions.Move.BodyPosition ?? S.State.Self.Position) is { } me ? me.ToGlobal().DistanceTo(bot.ToGlobal()) : null;

        /// <summary>
        /// Check, act, check: she turns her body (the turn keys, as a player's) to face <see cref="BuffBotStation.FaceOffsetDegrees"/> to the left of the bot, so the camera behind her shows it beside her. Her heading is
        /// retail's (<c>Frame::get_heading</c>, <see cref="Lifestone.Data.Motion.PositionFrames.Heading"/>) of her body as her client moves it (<see cref="MoveIntents.BodyPosition"/>, else the server's last echo), the
        /// bearing retail's <c>get_heading</c> of the way to the bot (<see cref="AcCoordinates.HeadingOf"/>). The key is released within <see cref="BuffBotStation.FaceToleranceDegrees"/> of the heading or as soon as she has
        /// passed it, never turned back, so a late read cannot swing her to and fro. A turn not done within <see cref="BuffBotStation.FaceSeconds"/> is released and named; the stop goes on either way.
        /// </summary>
        private IEnumerable<ActionHandle?> FaceTheBot()
        {
            var c = CultureInfo.InvariantCulture;
            if (Error() is not { } first)
            {
                Log("face the bot: check before: her place or the bot's is unread: she stays as she stands");
                yield break;
            }

            Log(string.Create(c, $"face the bot: check before: she stands {(BodyMetres() is { } m ? m.ToString("0.0", c) + " m" : "unseen")} from it and faces {first:0} degrees off the heading {BuffBotStation.FaceOffsetDegrees:0} degrees left of it (the tolerance {BuffBotStation.FaceToleranceDegrees:0})"));
            if (Math.Abs(first) <= BuffBotStation.FaceToleranceDegrees)
            {
                yield break;
            }

            var started = S.Clock.Now;
            var key = first > 0 ? Lifestone.Data.Animation.MotionCommands.TurnRight : Lifestone.Data.Animation.MotionCommands.TurnLeft; // a positive error is clockwise, as a compass heading turns
            _ = S.Actions.Move.Command(key, true, ActionSource.Automation);
            var error = first;
            while (S.Clock.Now - started < BuffBotStation.FaceSeconds && Error() is { } now && Math.Abs(now) > BuffBotStation.FaceToleranceDegrees && Math.Sign(now) == Math.Sign(first))
            {
                error = now;
                yield return null;
            }

            _ = S.Actions.Move.Command(key, false, ActionSource.Automation);

            var after = Error() ?? error;
            Log(Math.Abs(after) <= BuffBotStation.FaceToleranceDegrees
                ? string.Create(c, $"face the bot: check after: {after:0} degrees off after {S.Clock.Now - started:0.0} s of turning")
                : Math.Sign(after) != Math.Sign(first)
                    ? string.Create(c, $"face the bot: check after: {after:0} degrees off after {S.Clock.Now - started:0.0} s: she passed the heading, and is not turned back")
                    : string.Create(c, $"face the bot: check after: still {after:0} degrees off after {S.Clock.Now - started:0.0} s (the most is {BuffBotStation.FaceSeconds:0}): the turn is given up and the stop goes on"));

            double? Error()
            {
                if (BotAt() is not { } bot || (S.Actions.Move.BodyPosition ?? S.State.Self.Position) is not { } me)
                {
                    return null;
                }

                var to = bot.ToGlobal();
                var from = me.ToGlobal();
                var want = AcCoordinates.HeadingOf(to.X - from.X, to.Y - from.Y) - BuffBotStation.FaceOffsetDegrees;
                var have = Lifestone.Data.Motion.PositionFrames.Heading(me.Orientation);
                var e = (want - have) % 360.0;
                return e > 180 ? e - 360 : e <= -180 ? e + 360 : e;
            }
        }

        /// <summary>M6 14 bot reach: her distance to the bot at <paramref name="bot"/> as her client reads it, in words ("unplaced" when her own place is unknown).</summary>
        private string BotMetres(CellFrame bot) =>
            S.State.Self.Position is { } me ? string.Create(CultureInfo.InvariantCulture, $"{me.ToGlobal().DistanceTo(bot.ToGlobal()):0.0} m") : "unplaced";

        /// <summary>Counts the profile's lines whose spell is up fresh, logging each the first time it is seen.</summary>
        private double FreshSeconds() => BuffBotRule.FreshSecondsFor(Context.Facts.Buff.RebuffMarginSeconds);

        private int Landed(BuffBotProfile profile)
        {
            BuffBotRule.Read(profile, S.State.Self.Qualities, S.Clock.Now, _reads);
            foreach (var read in _reads)
            {
                if (read.Up && read.RemainingSeconds >= FreshSeconds() && _landed.Add(read.Line.SpellId))
                {
                    Log(string.Create(CultureInfo.InvariantCulture, $"landed {_landed.Count} of {_lines}: {read.Line.Spell} ({read.Line.SpellId}) over {read.Line.Line}, {read.RemainingSeconds:0} s left"));
                }
            }

            return _landed.Count;
        }

        /// <summary>
        /// The owner's ruling that she casts her own buffs while the bot casts (docs/autopilot-rules.md): her own pass beside the round, asked of its owner once the bot has the word (<see cref="IPassBesideBot.Begin"/>, which reads what
        /// is due and logs its check before). She stands where she is: the pass's spells are on herself and her worn pieces, and ACE adds the bot's enchantment to her whether she casts or not (WorldObject_Magic.cs
        /// CreateEnchantment 373-406 @95ef426d: no check of the target's state); the bot's mod reads only her distance, its components and its mana for each cast (BuffBotBody.CastNext).
        /// </summary>
        private void BesideBegin(BuffBotProfile profile)
        {
            if (_besideWord is not null || Context.Facts.PassBesideBot is not { } owner)
            {
                return;
            }

            _beside = owner.Begin(S, profile);
            _besideWord = _beside is null ? "none" : "running";
            Log(_beside is null
                ? "her own pass beside the round: its owner names nothing of hers to cast now (the line above says why); the stop waits for the round alone (m6-pass-beside-bot)"
                : $"her own pass beside the round: it runs now, where she stands; the {_lines} lines of '{profile.Key}' are the round's, never the pass's (m6-pass-beside-bot)");
        }

        /// <summary>One frame of the pass beside the round, while it runs; its end is logged once with its verdict.</summary>
        private void BesideStep()
        {
            if (_beside is null || _besideStatus != ScenarioStatus.Running)
            {
                return;
            }

            _besideStatus = _beside.Step(S, Now);
            if (_besideStatus == ScenarioStatus.Running)
            {
                return;
            }

            var ok = _besideStatus == ScenarioStatus.Succeeded && _beside.Ok;
            _besideWord = ok ? "ok" : "failed";
            _besideFields = BesideFields();
            (_beside as IDisposable)?.Dispose();
            Log($"her own pass beside the round ended {_besideStatus} ok={(ok ? "yes" : "no")}{(ok ? string.Empty : " why=" + JourneyVerdict.Token(_beside.Failure ?? "failed"))}: {_besideFields}");
        }

        /// <summary>Check, act, check: the pass beside the round runs to its end before <paramref name="why"/>, at most <see cref="IPassBesideBot.LimitSeconds"/>, the limit its owner gives; one that runs on past it is cut by name.</summary>
        private IEnumerable<ActionHandle?> BesideEnd(string why)
        {
            if (_beside is null || _besideStatus != ScenarioStatus.Running)
            {
                yield break;
            }

            var limit = Context.Facts.PassBesideBot?.LimitSeconds ?? 0;
            var from = S.Clock.Now;
            Log(string.Create(CultureInfo.InvariantCulture, $"her own pass beside the round: {why}: it runs to its end first, at most {limit:0} s (the buff station's limit)"));
            while (_besideStatus == ScenarioStatus.Running && S.Clock.Now - from < limit)
            {
                yield return null;
                BesideStep();
            }

            if (_besideStatus == ScenarioStatus.Running)
            {
                _besideStatus = ScenarioStatus.Failed;
                _besideWord = "cut";
                _besideFields = BesideFields();
                (_beside as IDisposable)?.Dispose();
                Log(string.Create(CultureInfo.InvariantCulture, $"WARNING: her own pass beside the round did not end within {limit:0} s ({_besideFields}): it is cut here, and the pass after the stop casts what it left (m6-pass-beside-bot)"));
            }
        }

        /// <summary>Before a failure by name: the pass beside the round ends first (no stop is left mid-cast) and its owner is told the round did not land; nothing when <paramref name="failing"/> is false.</summary>
        private IEnumerable<ActionHandle?> BesideFails(bool failing, string why)
        {
            if (!failing)
            {
                yield break;
            }

            foreach (var h in BesideEnd(why))
            {
                yield return h;
            }

            BesideEnded(roundLanded: false);
        }

        /// <summary>The check after, told once to the pass's owner: how the pass and the round ended.</summary>
        private void BesideEnded(bool roundLanded)
        {
            if (_besideTold || _beside is null || Context.Facts.PassBesideBot is not { } owner)
            {
                return;
            }

            _besideTold = true;
            owner.Ended(S, _besideWord == "ok", roundLanded, _besideFields ?? BesideFields());
        }


        private string BesideFields()
        {
            try
            {
                return _beside?.VerdictFields() ?? string.Empty;
            }
            catch (InvalidOperationException e)
            {
                return "fields_why=" + JourneyVerdict.Token(e.Message);
            }
        }

        private string Where() => S.State.Self.Position is { } p ? string.Create(CultureInfo.InvariantCulture, $"cell 0x{p.CellId:X8} ({p.Origin.X:0.#}, {p.Origin.Y:0.#})") : "an unknown place";
    }
}
