using System.Globalization;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// What a fight did, counted from the session bus (M3 3.1 s0; plan section 4.7; spec section 5.4, "Combat lines"): the
/// casts the scenario sent, the spell-damage lines the server wrote for the player's own casts and for what hit the
/// player, the player's own blows (0x01B1, 0x01B3), the kills (GameEvent 0x01AD <see cref="PlayerKilledSomething"/>), the melee hits taken (0x01B2) and evades
/// (0x01B4), and the experience gained (the 0x02CF total-experience delta). <see cref="Start"/> subscribes and takes the
/// baselines; <see cref="Dispose"/> unsubscribes.
/// </summary>
/// <remarks>
/// <para><b>The server's lines.</b> ACE writes a spell projectile's damage in <c>SpellProjectile.cs</c> (vendor-eval,
/// lines 810-845), through <c>GameMessageSystemChat</c> with <c>ChatMessageType.Magic</c> (0x07, ACE.Entity
/// <c>ChatMessageType.cs</c> line 98); the reducer keeps that value in <see cref="ChatLine.ChatType"/> (F7E0
/// <c>OnServerMessage</c>) and publishes <see cref="ChatReceived"/>. The forms, each with the optional prefixes
/// "Critical hit! ", "Overpower! " and "Sneak Attack! " (in that order) and the optional suffixes the server appends after
/// the full stop:
/// "You &lt;verb&gt; &lt;target&gt; for &lt;n&gt; points with &lt;spell&gt;." (dealt), "With &lt;spell&gt; you drain &lt;n&gt; points of
/// &lt;vital&gt; from &lt;target&gt;." (dealt, stamina or mana: counted in <see cref="DrainDealt"/>, not in
/// <see cref="DamageDealt"/>; M6 14: of health, a landed Harm Other, <c>WorldObject_Magic.cs</c> 548: health taken is damage, counted in
/// <see cref="DamageDealt"/> and <see cref="HarmDealt"/>), "&lt;source&gt; &lt;verbs&gt; you for &lt;n&gt; points with &lt;spell&gt;." (taken) and
/// "&lt;source&gt; casts &lt;spell&gt; and drains &lt;n&gt; points of your &lt;vital&gt;." (taken, <see cref="DrainTaken"/>). A
/// Magic line of any other shape (a resist, a cast notice, a buff expiry) is counted in <see cref="UnparsedMagicLines"/>
/// and otherwise ignored, never guessed.</para>
/// <para><b>The killing blow has no line.</b> When a projectile kills, ACE calls <c>OnDeath</c> instead of writing the
/// damage line (<c>SpellProjectile.cs</c> 857-861), so <see cref="DamageDealt"/> is the damage of the blows that did not
/// kill; the kill itself is the 0x01AD notice. A blow that kills sends no 0x01B1 either (<c>Player.DamageTarget</c>, Player_Combat.cs:157 @95ef426d): <see cref="SwingKills"/> counts those. <see cref="DamageTaken"/> adds the melee damage of the 0x01B2 notices to
/// the spell damage taken (<see cref="SpellDamageTaken"/>); <see cref="HitsTaken"/> counts the 0x01B2 notices only.</para>
/// <para><b>Parser.</b> A hand parser over spans (no Regex, no allocation per line): it finds " points with " (or
/// " points of "), reads the digits before it, and checks the words around them. A kill's text is kept as the string the
/// event already holds.</para>
/// </remarks>
public sealed class FightTally : IDisposable
{
    /// <summary>ACE's <c>ChatMessageType.Magic</c> (ACE.Entity <c>ChatMessageType.cs</c> line 98).</summary>
    public const uint MagicChatType = ChatTypeIds.Magic;

    private const string CritPrefix = "Critical hit! ";
    private const string OverpowerPrefix = "Overpower! ";
    private const string SneakPrefix = "Sneak Attack! ";
    private const string PointsWith = " points with ";

    private readonly List<IDisposable> _subscriptions = [];
    private IGameSessionView? _view;
    private string? _targetName;
    private long _xpBaseline;
    private bool _xpBaselinePending;

    /// <summary>The casts the scenario sent (<see cref="NoteCast"/>).</summary>
    public int Casts { get; private set; }

    /// <summary>The casts that ended without a projectile or without a damage line (<see cref="NoteMiss"/>).</summary>
    public int Misses { get; private set; }

    /// <summary>The picks the clear-line rule skipped: a tusker whose line from the caster the sweep found blocked (M3 4.2 P4).</summary>
    public int BlockedPicks { get; private set; }

    /// <summary>The confirmed bolts that exploded on the world with no damage line (M3 4.2 P4).</summary>
    public int WallHits { get; private set; }

    /// <summary>The sum of the points in the player's own spell-damage lines, and of his blows (<see cref="SwingDamageDealt"/>).</summary>
    public long DamageDealt { get; private set; }

    /// <summary>How many spell-damage lines the player's casts produced. Blows are not among them.</summary>
    public int DamageLinesDealt { get; private set; }

    /// <summary>The points his blows did: the sum of the 0x01B1 notices. Also in <see cref="DamageDealt"/>.</summary>
    public long SwingDamageDealt { get; private set; }

    /// <summary>His blows that landed (0x01B1).</summary>
    public int SwingHits { get; private set; }

    /// <summary>His blows the target evaded (0x01B3).</summary>
    public int SwingEvades { get; private set; }

    /// <summary>The <see cref="Kills"/> that came while he was swinging: the blow that kills sends no 0x01B1, so a fight of one blow has no damage.</summary>
    public int SwingKills { get; private set; }

    /// <summary>True when he did anything to anyone: damage, or a kill by a blow.</summary>
    public bool DealtAnything => DamageDealt > 0 || SwingKills > 0;

    /// <summary>How many of those lines were critical hits ("Critical hit! ").</summary>
    public int CriticalsDealt { get; private set; }

    /// <summary>The points of stamina and mana the player's casts drained (not damage).</summary>
    public long DrainDealt { get; private set; }

    /// <summary>
    /// M6 14 (<c>m6-life-through</c>): the points of health the player's Harm Other casts took, the sum of the lines "With &lt;spell&gt; you drain &lt;n&gt; points of health from &lt;target&gt;." (ACE writes it for the
    /// killing cast too, <c>WorldObject_Magic.cs</c> 548 before 600 @95ef426d). Also in <see cref="DamageDealt"/>; not in <see cref="DamageLinesDealt"/>, which counts the bolts' hits.
    /// </summary>
    public long HarmDealt { get; private set; }

    /// <summary>M6 14: how many such lines arrived.</summary>
    public int HarmLinesDealt { get; private set; }

    /// <summary>Spell damage taken plus the melee damage of the 0x01B2 notices.</summary>
    public long DamageTaken { get; private set; }

    /// <summary>The spell damage taken: the sum of the lines "&lt;source&gt; &lt;verbs&gt; you for &lt;n&gt; points with &lt;spell&gt;.".</summary>
    public long SpellDamageTaken { get; private set; }

    /// <summary>The points of stamina and mana drained from the player by a spell.</summary>
    public long DrainTaken { get; private set; }

    /// <summary>How many GameEvent 0x01B2 DefenderNotification arrived (an attack landed on the player).</summary>
    public int HitsTaken { get; private set; }

    /// <summary>The biggest single hit taken: the largest damage of a GameEvent 0x01B2 notice or a spell-damage line against the player (M5 7 F16, <c>hit_max=</c>; 0 before any).</summary>
    public long HitMax { get; private set; }

    /// <summary>The casts whose target died or left the world during the wind-up (M5 7 F28, <c>target_died_mid_cast=</c>); not misses.</summary>
    public int TargetDiedMidCast { get; private set; }

    /// <summary>Called for each 0x01B2 notice with the notice (M5 7 F16: the fight logs every hit's amount); null for none. Set once by the owner of the tally.</summary>
    public Action<CombatEvent>? HitNotice { get; set; }

    /// <summary>
    /// M5 7 P7b (D139 i): called for each 0x01AD KillerNotification with its text, after the counts (the loot step queues the corpse of every creature the player killed, not only the target's); null for none. Set once by the owner of the tally.
    /// </summary>
    public Action<string>? KillNotice { get; set; }

    /// <summary>How many GameEvent 0x01B4 EvasionDefenderNotification arrived (the player evaded an attack).</summary>
    public int Evades { get; private set; }

    /// <summary>How many GameEvent 0x01AD KillerNotification arrived.</summary>
    public int Kills { get; private set; }

    /// <summary>
    /// How many of the <see cref="Kills"/> named the scenario's target (<see cref="SetTarget"/>): the 0x01AD text contains the target's name (ACE's death messages all name the creature, for example "You flatten
    /// Tusker Slave's body with the force of your assault!"). Report-only: the verdict reads <see cref="Kills"/> (DoD 8 judges <c>kills &gt;= 1</c>); this says whether those kills were the target's (review 3.1-R7).
    /// </summary>
    public int TargetKills { get; private set; }

    /// <summary>True when the last 0x01AD named the target (false before any kill, and for a kill that named someone else or when no target name was set).</summary>
    public bool LastKillNamedTarget { get; private set; }

    /// <summary>The last 0x01AD text ("You flatten X's body with the force of your assault!" and the like), or null.</summary>
    public string? LastKillText { get; private set; }

    /// <summary>The experience gained since <see cref="Start"/> (or <see cref="Reset"/>): the total-experience delta from the baseline.</summary>
    public long XpGained { get; private set; }

    /// <summary>How many Magic-typed lines matched no spell-damage form (counted, never guessed).</summary>
    public int UnparsedMagicLines { get; private set; }

    /// <summary>
    /// How many resist lines arrived: ACE's "X resists your spell" and "You resist the spell cast by X" (<c>WorldObject_Magic.cs</c> 192 and 199, Magic lines). Report-only: no verdict reads it; a resist is
    /// neither damage nor an unparsed line.
    /// </summary>
    public int Resists { get; private set; }

    /// <summary>True between <see cref="Start"/> and <see cref="Dispose"/>.</summary>
    public bool Running => _view is not null;

    /// <summary>Subscribes to the bus and takes the experience baseline; calling it again re-subscribes.</summary>
    /// <param name="view">The session.</param>
    public void Start(IGameSessionView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        Dispose();
        _view = view;
        _subscriptions.Add(view.Events.Subscribe<ChatReceived>(OnChat));
        _subscriptions.Add(view.Events.Subscribe<PlayerKilledSomething>(OnKill));
        _subscriptions.Add(view.Events.Subscribe<CombatEvent>(OnCombat));
        _subscriptions.Add(view.Events.Subscribe<QualitiesChanged>(OnQualities));
        TakeBaseline();
    }

    /// <summary>Unsubscribes; the counters stay readable.</summary>
    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();
        _view = null;
    }

    /// <summary>The scenario chose a target: the name a 0x01AD must contain to count in <see cref="TargetKills"/> (null or empty: no kill counts toward the target, TODO(m3-fight-target-name)).</summary>
    /// <param name="name">The target's name from its CreateObject.</param>
    public void SetTarget(string? name) => _targetName = name;

    /// <summary>The scenario sent a cast.</summary>
    public void NoteCast() => Casts++;

    /// <summary>A cast ended without a projectile, or a projectile ended without a damage line.</summary>
    public void NoteMiss() => Misses++;

    /// <summary>M5 7 F28: a cast's target died or left during the wind-up (0x042C on a dead target): not a miss, counted apart (<c>target_died_mid_cast=</c>).</summary>
    public void NoteTargetDiedMidCast() => TargetDiedMidCast++;

    /// <summary>The clear-line rule skipped a blocked tusker.</summary>
    public void NoteBlockedPick() => BlockedPicks++;

    /// <summary>A bolt exploded with no damage line (a wall hit).</summary>
    public void NoteWallHit() => WallHits++;

    /// <summary>Zeroes every counter and takes the experience baseline again (the subscriptions stay).</summary>
    public void Reset()
    {
        Casts = 0;
        Misses = 0;
        BlockedPicks = 0;
        WallHits = 0;
        DamageDealt = 0;
        DamageLinesDealt = 0;
        SwingDamageDealt = 0;
        SwingHits = 0;
        SwingEvades = 0;
        SwingKills = 0;
        CriticalsDealt = 0;
        DrainDealt = 0;
        HarmDealt = 0;
        HarmLinesDealt = 0;
        DamageTaken = 0;
        HitMax = 0;
        TargetDiedMidCast = 0;
        SpellDamageTaken = 0;
        DrainTaken = 0;
        HitsTaken = 0;
        Evades = 0;
        Kills = 0;
        TargetKills = 0;
        LastKillNamedTarget = false;
        LastKillText = null;
        XpGained = 0;
        UnparsedMagicLines = 0;
        Resists = 0;
        TakeBaseline();
    }

    /// <summary>
    /// Classifies one Magic line and reports what it carries (the parser the bus handler calls, public so the tests pin
    /// each form). Allocates nothing.
    /// </summary>
    /// <param name="text">The line.</param>
    /// <param name="amount">The points, or 0.</param>
    /// <param name="critical">True when the line carries the "Critical hit! " prefix.</param>
    /// <returns>Which form it is.</returns>
    public static MagicLineKind Classify(ReadOnlySpan<char> text, out long amount, out bool critical)
    {
        amount = 0;
        critical = false;
        while (true)
        {
            if (text.StartsWith(CritPrefix, StringComparison.Ordinal))
            {
                critical = true;
                text = text[CritPrefix.Length..];
            }
            else if (text.StartsWith(OverpowerPrefix, StringComparison.Ordinal))
            {
                text = text[OverpowerPrefix.Length..];
            }
            else if (text.StartsWith(SneakPrefix, StringComparison.Ordinal))
            {
                text = text[SneakPrefix.Length..];
            }
            else
            {
                break;
            }
        }

        // "<target> resists your spell" and "You resist the spell cast by <source>" (no prefixes, no full stop)
        if ((text.EndsWith(" resists your spell", StringComparison.Ordinal) && text.Length > " resists your spell".Length)
            || (text.StartsWith("You resist the spell cast by ", StringComparison.Ordinal) && text.Length > "You resist the spell cast by ".Length))
        {
            return MagicLineKind.Resist;
        }

        // "With <spell> you drain <n> points of <vital> from <target>."
        if (text.StartsWith("With ", StringComparison.Ordinal))
        {
            return TryAmountAfter(text, " you drain ", " points of ", out amount) && HasFullStop(text) ? MagicLineKind.DrainDealt : MagicLineKind.Unparsed;
        }

        // "<source> casts <spell> and drains <n> points of your <vital>."
        if (text.Contains(" casts ", StringComparison.Ordinal))
        {
            return TryAmountAfter(text, " and drains ", " points of your ", out amount) && HasFullStop(text) ? MagicLineKind.DrainTaken : MagicLineKind.Unparsed;
        }

        var at = text.IndexOf(PointsWith, StringComparison.Ordinal);
        if (at <= 0 || !HasFullStop(text[(at + PointsWith.Length)..]) || !TryDigitsBefore(text, at, out amount, out var digitsStart))
        {
            return MagicLineKind.Unparsed;
        }

        var head = text[..digitsStart];

        // "You <verb> <target> for <n> points with <spell>."
        if (text.StartsWith("You ", StringComparison.Ordinal))
        {
            return head.EndsWith(" for ", StringComparison.Ordinal) && head.Length > "You  for ".Length ? MagicLineKind.DamageDealt : MagicLineKind.Unparsed;
        }

        // "<source> <verbs> you for <n> points with <spell>."
        return head.EndsWith(" you for ", StringComparison.Ordinal) && head.Length > " you for ".Length ? MagicLineKind.DamageTaken : MagicLineKind.Unparsed;
    }

    /// <summary>
    /// M6 14 the losing race: ACE's line of a drain cast on her by another, from her side: "You lose &lt;n&gt; points of health due to &lt;source&gt; casting &lt;spell&gt; on you" (<c>WorldObject_Magic.cs:844</c> @95ef426d, the target's
    /// message of a transfer spell). False for the stamina and mana forms and every other line. Allocates only the source's name.
    /// </summary>
    /// <param name="text">The Magic-typed line.</param>
    /// <param name="source">The caster's name.</param>
    /// <param name="amount">The health lost.</param>
    public static bool TryHealthLoss(string text, out string source, out long amount)
    {
        const string lead = "You lose ";
        const string mid = " points of health due to ";
        const string tail = " casting ";
        (source, amount) = (string.Empty, 0);
        if (text is null || !text.StartsWith(lead, StringComparison.Ordinal))
        {
            return false;
        }

        var at = text.IndexOf(mid, StringComparison.Ordinal);
        var end = at < 0 ? -1 : text.IndexOf(tail, at + mid.Length, StringComparison.Ordinal);
        if (at <= lead.Length || end <= at + mid.Length || !long.TryParse(text.AsSpan(lead.Length, at - lead.Length), NumberStyles.None, CultureInfo.InvariantCulture, out amount))
        {
            amount = 0;
            return false;
        }

        source = text[(at + mid.Length)..end];
        return true;
    }

    /// <summary>
    /// M6 14 the walk's line (live ladder51 2026-11-17 03:48:21.594 UTC: "Dark Wisp cast Exhaustion Other II on you", nine seconds before the walk's watch first heard the Wisps): ACE's line of an enchantment another cast on her,
    /// "&lt;caster&gt; cast &lt;spell&gt; on you[, refreshing ...]" (<c>WorldObject_Magic.cs:466</c> @95ef426d). ACE writes it for a beneficial spell as well (a buff from another), so it is not by itself an attack: the walk's watch
    /// counts it only toward the attack timeline of a kind it hears attacking. False for "You cast ..." and every other line. Allocates only the caster's name.
    /// </summary>
    /// <param name="text">The Magic-typed line.</param>
    /// <param name="caster">The caster's name.</param>
    public static bool TryCastOnYou(string text, out string caster)
    {
        const string cast = " cast ";
        const string onYou = " on you";
        caster = string.Empty;
        if (text is null || text.StartsWith("You ", StringComparison.Ordinal))
        {
            return false;
        }

        var at = text.IndexOf(cast, StringComparison.Ordinal);
        var on = at <= 0 ? -1 : text.IndexOf(onYou, at + cast.Length, StringComparison.Ordinal);
        if (on <= at + cast.Length || (on + onYou.Length < text.Length && text[on + onYou.Length] != ','))
        {
            return false;
        }

        caster = text[..at];
        return true;
    }

    /// <summary>
    /// M6 14 (<c>m6-life-through</c>): reads ACE's line of a landed Harm Other, "With &lt;spell&gt; you drain &lt;n&gt; points of health from &lt;target&gt;." (<c>WorldObject_Magic.cs</c> 548 @95ef426d: a Boost spell with a
    /// negative amount on another creature; the vital is "health" in lower case). False for the stamina and mana forms and for every other line. Allocates nothing.
    /// </summary>
    /// <param name="text">The line.</param>
    /// <param name="amount">The points of health taken.</param>
    /// <param name="spell">The spell's name.</param>
    /// <param name="target">The target's name.</param>
    public static bool TryHarmDealt(ReadOnlySpan<char> text, out long amount, out ReadOnlySpan<char> spell, out ReadOnlySpan<char> target)
    {
        const string with = "With ";
        const string lead = " you drain ";
        const string trail = " points of health from ";
        amount = 0;
        spell = default;
        target = default;
        if (!text.StartsWith(with, StringComparison.Ordinal))
        {
            return false;
        }

        var at = text.IndexOf(lead, StringComparison.Ordinal);
        if (at <= with.Length)
        {
            return false;
        }

        var rest = text[(at + lead.Length)..];
        var end = rest.IndexOf(trail, StringComparison.OrdinalIgnoreCase); // ACE @95ef426d writes "health"; a server that writes "Health" is read as well
        if (end <= 0 || !long.TryParse(rest[..end], NumberStyles.None, CultureInfo.InvariantCulture, out amount))
        {
            amount = 0;
            return false;
        }

        var name = rest[(end + trail.Length)..];
        if (name.Length < 2 || name[^1] != '.')
        {
            amount = 0;
            return false;
        }

        spell = text[with.Length..at];
        target = name[..^1];
        return true;
    }

    /// <summary>
    /// One of the player's own damage lines with its spell and target, for the records that keep them: a <see cref="MagicLineKind.DamageDealt"/> line read by <see cref="Classify"/>, or a landed Harm Other
    /// (<see cref="TryHarmDealt"/>, never a critical: ACE writes that line with no prefix). ACE's dealt form is
    /// <c>$"{critMsg}{overpowerMsg}{sneakMsg}You {verb} {target.Name} for {amount} points with {Spell.Name}.{critProt}"</c> (<c>SpellProjectile.cs</c> 814 @95ef426d), the verb one word of <c>Strings.GetAttackVerb</c>
    /// and <c>critProt</c> empty or <see cref="CritAvoidedSuffix"/>. False for every other line, and for a dealt line whose spell or target cannot be read exactly.
    /// </summary>
    /// <param name="text">A Magic-typed line of the server's.</param>
    /// <param name="amount">The points.</param>
    /// <param name="critical">True with the "Critical hit! " prefix.</param>
    /// <param name="spell">The spell's name.</param>
    /// <param name="target">The target's name.</param>
    public static bool TryOwnHit(string text, out long amount, out bool critical, out string spell, out string target)
    {
        (spell, target) = (string.Empty, string.Empty);
        ArgumentNullException.ThrowIfNull(text);
        switch (Classify(text, out amount, out critical))
        {
            case MagicLineKind.DrainDealt when TryHarmDealt(text, out var harmed, out var harmSpell, out var harmTarget):
                (amount, critical, spell, target) = (harmed, false, harmSpell.ToString(), harmTarget.ToString());
                return true;
            case MagicLineKind.DamageDealt:
                break;
            default:
                return false;
        }

        var body = text.AsSpan();
        foreach (var prefix in (ReadOnlySpan<string>)[CritPrefix, OverpowerPrefix, SneakPrefix])
        {
            if (body.StartsWith(prefix, StringComparison.Ordinal))
            {
                body = body[prefix.Length..]; // ACE's order: critical, overpower, sneak attack
            }
        }

        if (body.EndsWith(CritAvoidedSuffix, StringComparison.Ordinal))
        {
            body = body[..^CritAvoidedSuffix.Length];
        }

        var verbEnd = body.Length > 4 ? body[4..].IndexOf(' ') : -1;
        var with = body.IndexOf(PointsWith, StringComparison.Ordinal);
        if (verbEnd <= 0 || with <= 0 || body.Length < with + PointsWith.Length + 2 || body[^1] != '.' || !TryDigitsBefore(body, with, out _, out var digits))
        {
            return false;
        }

        var head = body[..digits];
        var from = 4 + verbEnd + 1;
        if (!head.EndsWith(" for ", StringComparison.Ordinal) || head.Length - " for ".Length <= from)
        {
            return false;
        }

        target = head[from..^" for ".Length].ToString();
        spell = body[(with + PointsWith.Length)..^1].ToString();
        return true;
    }

    /// <summary>The spell named for a void tick, whose line names none.</summary>
    public const string PeriodicNether = "periodic nether damage";

    /// <summary>The name given to a bleed tick, whose line names no spell.</summary>
    public const string PeriodicHealth = "periodic health damage";

    /// <summary>ACE's chat type of the bleed tick (<c>ChatMessageType.CombatSelf</c>, ACE.Entity <c>ChatMessageType.cs</c> line 232).</summary>
    public const uint CombatSelfChatType = 0x16;

    /// <summary>
    /// A damage-over-time tick of hers, as <c>Monster_Combat.cs</c> <c>TakeDamageOverTime_NotifySource</c> @95ef426d writes it (only with ACE's <c>show_dot_messages</c> on; retail and this server's default send none):
    /// "You &lt;verb&gt; &lt;target&gt; for &lt;n&gt; points of periodic nether damage!" (Magic), "With Surge of Affliction you &lt;verb&gt; &lt;n&gt; points of health from &lt;target&gt;!" (Magic) and
    /// "You bleed &lt;target&gt; for &lt;n&gt; points of periodic health damage!" (CombatSelf). <paramref name="spell"/> is the name the line gives, or <see cref="PeriodicNether"/> and <see cref="PeriodicHealth"/>.
    /// </summary>
    /// <param name="text">The line.</param>
    /// <param name="amount">The points.</param>
    /// <param name="spell">The spell, or what the tick is.</param>
    /// <param name="target">The target's name.</param>
    public static bool TryPeriodicHit(string text, out long amount, out string spell, out string target)
    {
        ArgumentNullException.ThrowIfNull(text);
        (amount, spell, target) = (0, string.Empty, string.Empty);
        const string nether = " points of periodic nether damage!";
        const string bleed = " points of periodic health damage!";
        const string surge = "With Surge of Affliction you ";
        if (text.StartsWith(surge, StringComparison.Ordinal))
        {
            var rest = text.AsSpan(surge.Length);
            var verb = rest.IndexOf(' ');
            var from = rest.IndexOf(" points of health from ", StringComparison.Ordinal);
            if (verb <= 0 || from <= verb + 1 || !text.EndsWith('!') || !long.TryParse(rest[(verb + 1)..from], NumberStyles.None, CultureInfo.InvariantCulture, out amount))
            {
                amount = 0;
                return false;
            }

            var name = rest[(from + " points of health from ".Length)..^1];
            (spell, target) = ("Surge of Affliction", name.ToString());
            return name.Length > 0;
        }

        var tail = text.EndsWith(nether, StringComparison.Ordinal) ? nether : text.EndsWith(bleed, StringComparison.Ordinal) ? bleed : null;
        if (tail is null || !text.StartsWith("You ", StringComparison.Ordinal))
        {
            return false;
        }

        var body = text.AsSpan(0, text.Length - tail.Length);
        var verbEnd = body[4..].IndexOf(' ');
        if (verbEnd <= 0 || !TryDigitsBefore(body, body.Length, out amount, out var digits) || !body[..digits].EndsWith(" for ", StringComparison.Ordinal))
        {
            amount = 0;
            return false;
        }

        var from2 = 4 + verbEnd + 1;
        var end = digits - " for ".Length;
        if (end <= from2)
        {
            amount = 0;
            return false;
        }

        (spell, target) = (tail == nether ? PeriodicNether : PeriodicHealth, body[from2..end].ToString());
        return true;
    }

    /// <summary>
    /// The creature a transfer of hers drained health from: "You gain &lt;n&gt; points of health due to casting &lt;spell&gt; on &lt;target&gt;" (<c>WorldObject_Magic.cs</c> 853 @95ef426d). The amount is what she gained,
    /// not what it lost, so it is no damage count; it is a damage line on the creature all the same.
    /// </summary>
    /// <param name="text">A Magic-typed line.</param>
    /// <param name="spell">The spell.</param>
    /// <param name="target">The target's name.</param>
    public static bool TryHealthDrainedFrom(string text, out string spell, out string target)
    {
        ArgumentNullException.ThrowIfNull(text);
        (spell, target) = (string.Empty, string.Empty);
        const string lead = "You gain ";
        const string mid = " points of health due to casting ";
        const string on = " on ";
        var at = text.StartsWith(lead, StringComparison.Ordinal) ? text.IndexOf(mid, StringComparison.Ordinal) : -1;
        var onAt = at < 0 ? -1 : text.LastIndexOf(on, StringComparison.Ordinal);
        if (at <= lead.Length || onAt <= at + mid.Length || onAt + on.Length >= text.Length)
        {
            return false;
        }

        (spell, target) = (text[(at + mid.Length)..onAt], text[(onAt + on.Length)..]);
        return true;
    }

    /// <summary>ACE's <c>critProt</c> on the attacker's line when the defender's augmentation avoided the critical hit (<c>SpellProjectile.cs</c> 812 @95ef426d).</summary>
    public const string CritAvoidedSuffix = " Your critical hit was avoided with their augmentation!";

    private static bool HasFullStop(ReadOnlySpan<char> text) => text.IndexOf('.') >= 0;

    /// <summary>The digits that follow <paramref name="lead"/> and are followed by <paramref name="trail"/>.</summary>
    private static bool TryAmountAfter(ReadOnlySpan<char> text, string lead, string trail, out long amount)
    {
        amount = 0;
        var at = text.IndexOf(lead, StringComparison.Ordinal);
        if (at < 0)
        {
            return false;
        }

        var rest = text[(at + lead.Length)..];
        var end = rest.IndexOf(trail, StringComparison.Ordinal);
        return end > 0 && long.TryParse(rest[..end], NumberStyles.None, CultureInfo.InvariantCulture, out amount);
    }

    /// <summary>The run of digits that ends just before <paramref name="end"/>.</summary>
    private static bool TryDigitsBefore(ReadOnlySpan<char> text, int end, out long amount, out int start)
    {
        start = end;
        while (start > 0 && char.IsAsciiDigit(text[start - 1]))
        {
            start--;
        }

        amount = 0;
        return start < end && long.TryParse(text[start..end], NumberStyles.None, CultureInfo.InvariantCulture, out amount);
    }

    private void TakeBaseline()
    {
        if (_view is null)
        {
            return;
        }

        var q = _view.State.Self.Qualities;
        if (q.TryGetInt64(PlayerQualities.TotalExperienceProperty, out var total))
        {
            _xpBaseline = total;
            _xpBaselinePending = false;
        }
        else
        {
            // The description has not arrived: the first total-experience value we see is the baseline.
            _xpBaseline = 0;
            _xpBaselinePending = true;
        }

        XpGained = 0;
    }

    private void OnChat(in ChatReceived e)
    {
        if (e.Line.ChatType != MagicChatType || e.Line.Kind != ChatKind.System)
        {
            return; // the server's own lines only: the client's composed notices ("<spell> has expired.") are not the server's
        }

        switch (Classify(e.Line.Text, out var amount, out var critical))
        {
            case MagicLineKind.DamageDealt:
                DamageDealt += amount;
                DamageLinesDealt++;
                if (critical)
                {
                    CriticalsDealt++;
                }

                break;
            case MagicLineKind.DrainDealt:
                if (TryHarmDealt(e.Line.Text, out var harmed, out _, out _))
                {
                    // M6 14 (m6-life-through): health taken by Harm Other is damage: the fight's win reads damage_dealt, and a kill by Harm Other has this line where a bolt's kill has none.
                    DamageDealt += harmed;
                    HarmDealt += harmed;
                    HarmLinesDealt++;
                }
                else
                {
                    DrainDealt += amount;
                }

                break;
            case MagicLineKind.DamageTaken:
                SpellDamageTaken += amount;
                DamageTaken += amount;
                HitMax = Math.Max(HitMax, amount);
                break;
            case MagicLineKind.DrainTaken:
                DrainTaken += amount;
                break;
            case MagicLineKind.Resist:
                Resists++;
                break;
            default:
                UnparsedMagicLines++;
                break;
        }
    }

    private void OnKill(in PlayerKilledSomething e)
    {
        Kills++;
        if (_view?.Attack is { Active: true, Swings: > 0 })
        {
            SwingKills++;
        }

        LastKillText = e.Text;
        LastKillNamedTarget = !string.IsNullOrEmpty(_targetName) && e.Text is not null && e.Text.Contains(_targetName, StringComparison.OrdinalIgnoreCase);
        if (LastKillNamedTarget)
        {
            TargetKills++;
        }

        KillNotice?.Invoke(e.Text ?? string.Empty);
    }

    private void OnCombat(in CombatEvent e)
    {
        switch (e.Kind)
        {
            case CombatEventKind.AttackLanded:
                SwingHits++;
                SwingDamageDealt += e.Damage;
                DamageDealt += e.Damage;
                break;
            case CombatEventKind.AttackEvaded:
                SwingEvades++;
                break;
            case CombatEventKind.DefenseHit:
                HitsTaken++;
                DamageTaken += e.Damage;
                HitMax = Math.Max(HitMax, e.Damage);
                HitNotice?.Invoke(e);
                break;
            case CombatEventKind.DefenseEvaded:
                Evades++;
                break;
        }
    }

    private void OnQualities(in QualitiesChanged e)
    {
        if (_view is null || (e.Change != QualityChange.Description && !(e.Change == QualityChange.Int64 && e.Key == PlayerQualities.TotalExperienceProperty)))
        {
            return;
        }

        if (!_view.State.Self.Qualities.TryGetInt64(PlayerQualities.TotalExperienceProperty, out var total))
        {
            return;
        }

        if (_xpBaselinePending)
        {
            _xpBaseline = total;
            _xpBaselinePending = false;
        }

        XpGained = total - _xpBaseline;
    }
}

/// <summary>Which spell-damage form a Magic-typed line is (<see cref="FightTally.Classify"/>).</summary>
public enum MagicLineKind
{
    /// <summary>Not one of the four forms: counted in <see cref="FightTally.UnparsedMagicLines"/>.</summary>
    Unparsed,

    /// <summary>"You &lt;verb&gt; &lt;target&gt; for &lt;n&gt; points with &lt;spell&gt;.".</summary>
    DamageDealt,

    /// <summary>"With &lt;spell&gt; you drain &lt;n&gt; points of &lt;vital&gt; from &lt;target&gt;.".</summary>
    DrainDealt,

    /// <summary>"&lt;source&gt; &lt;verbs&gt; you for &lt;n&gt; points with &lt;spell&gt;.".</summary>
    DamageTaken,

    /// <summary>"&lt;source&gt; casts &lt;spell&gt; and drains &lt;n&gt; points of your &lt;vital&gt;.".</summary>
    DrainTaken,

    /// <summary>"&lt;target&gt; resists your spell" or "You resist the spell cast by &lt;source&gt;" (counted in <see cref="FightTally.Resists"/>, report-only).</summary>
    Resist,
}
