using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The bot's lines as her own pass knows them (<see cref="IBotStopOwner.ReadBotLines"/>): those she holds a level of and whose level the pass's rule gives now, split by whether a buff of the line stands on her;
/// those she holds a level of with no level to cast now; and how many of the profile's lines her book holds no level of.
/// </summary>
/// <param name="Up">Her lines of the bot's profile with a buff of the line standing (hers or the bot's).</param>
/// <param name="Down">Her lines of the bot's profile with no buff of the line standing: what her own pass must cast.</param>
/// <param name="NoLevel">Lines she holds a level of whose level the pass's rule gives none now (the chance, the table): named, never counted down.</param>
/// <param name="NotHers">The profile's lines her book holds no level of.</param>
/// <param name="Unread">True when the lines cannot be read (a school's skill unread, the armour memory not seeded): nothing is judged.</param>
/// <param name="LeftAtLimit">Lines she knows that her last pass left at its mana limit, not due until that wait ends (M6 7 AN: never a stop): named, never counted down.</param>
public sealed record BotLinesRead(IReadOnlyList<string> Up, IReadOnlyList<string> Down, IReadOnlyList<string> NoLevel, int NotHers, bool Unread = false, IReadOnlyList<string>? LeftAtLimit = null)
{
    /// <summary>A read that holds nothing (no owner of her pass).</summary>
    public static BotLinesRead None { get; } = new([], [], [], 0, Unread: true);

    /// <summary>Her lines of the profile: up and down.</summary>
    public int Hers => Up.Count + Down.Count;

    /// <summary>The read in words, with every count and name.</summary>
    public string Words() =>
        Unread
            ? "her lines of the bot's could not be read (a school's skill unread, or the armour memory not seeded)"
            : string.Create(CultureInfo.InvariantCulture, $"{Up.Count} of the {Hers} lines of the bot's she knows are up{(Up.Count == 0 ? string.Empty : " (" + string.Join(", ", Up) + ")")}; down: {(Down.Count == 0 ? "none" : string.Join(", ", Down))}")
                + (NoLevel.Count == 0 ? string.Empty : "; known with no level to cast now: " + string.Join(", ", NoLevel))
                + (LeftAtLimit is not { Count: > 0 } left ? string.Empty : "; left at her pass's mana limit, not due until its wait ends: " + string.Join(", ", left))
                + string.Create(CultureInfo.InvariantCulture, $"; {NotHers} of its lines are not hers (her book holds no level)");
}

/// <summary>The stop for the fee's scarabs, as the bot's stop asks its owner for it (<see cref="IBotStopOwner.FeeStop"/>).</summary>
/// <param name="Held">The fee's ware held.</param>
/// <param name="TripUnder">The fee line's trip line.</param>
/// <param name="Ware">The ware's name.</param>
/// <param name="Town">The town the fee line buys it in.</param>
public sealed record FeeStopAsk(int Held, int TripUnder, string Ware, string Town);

/// <summary>
/// The autopilot's part in the stop at the buff bot that the stop cannot do alone (<see cref="JourneyFacts.BotStopOwner"/>; docs/session.md section 201): her own pass when the stop failed, the bot's lines as her pass
/// knows them, and the stop for the fee's scarabs, which the owner makes through its own station factory and shows on the HUD.
/// </summary>
public interface IBotStopOwner
{
    /// <summary>The seconds a pass after a failed stop may take, its vitals pass first included.</summary>
    double LimitSeconds { get; }

    /// <summary>Report a completed attempt before the visit reads coverage again.</summary>
    void ReportAttempt(IGameSessionView session, bool landed, bool retrying) { }

    /// <summary>Her whole home pass after the bot's stop failed, the bot's lines she knows among its lines; or null, with the reason logged, when nothing of hers is due.</summary>
    /// <param name="session">The session.</param>
    /// <param name="profile">The profile the stop asked for.</param>
    IStationRun? OwnPass(IGameSessionView session, BuffBotProfile profile);

    /// <summary>The profile's lines as her own pass knows them now (<see cref="BotLinesRead"/>).</summary>
    /// <param name="session">The session.</param>
    /// <param name="profile">The profile.</param>
    BotLinesRead ReadBotLines(IGameSessionView session, BuffBotProfile profile);

    /// <summary>
    /// Every line of her own pass as it reads them now, the armour lines on what she wears among them: the sheet her outfit is judged on (docs/rating.md, "The outfit search", "Her buffs up"). A read that holds nothing for an
    /// owner that keeps no pass of hers.
    /// </summary>
    /// <param name="session">The session.</param>
    BotLinesRead ReadOwnLines(IGameSessionView session) => new([], [], [], 0);

    /// <summary>Her whole home pass before her outfit is judged, where she stands; or null, with the reason logged, when nothing of hers is due or the owner makes none.</summary>
    /// <param name="session">The session.</param>
    IStationRun? OwnPassBeforeOutfit(IGameSessionView session) => null;

    /// <summary>The stop for the fee's scarabs, started; or null, with the reason logged, when the owner makes none here.</summary>
    /// <param name="session">The session.</param>
    /// <param name="ask">What the bot's stop read.</param>
    IStationRun? FeeStop(IGameSessionView session, FeeStopAsk ask);

    /// <summary>The fee's stop ended: its verdict, for the owner's check after.</summary>
    /// <param name="session">The session.</param>
    /// <param name="ok">True when it ended well.</param>
    /// <param name="fields">Its verdict fields.</param>
    void FeeStopEnded(IGameSessionView session, bool ok, string fields);
}
