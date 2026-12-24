namespace Lifestone.Client.Session.Vitals;

/// <summary>A press of Stamina to Mana Self as numbers (<see cref="PullRestSpells"/>): what it nets, the stamina it takes and its seconds. A net of 0 or less: none nets, or none lands at the mana held.</summary>
/// <param name="Net">The give (ACE's transfer from the stamina, cut at the missing mana, <see cref="Mage.BuffStatMods.Transfer"/>) less the press's expected cost (<see cref="Casting.ManaConversionModel.ExpectedCost"/>).</param>
/// <param name="Taken">The stamina it takes.</param>
/// <param name="Seconds">Its seconds (measured in the fight, else the ladder's <c>cast_seconds_self</c>).</param>
public readonly record struct PressMeans(double Net, uint Taken, double Seconds);

/// <summary>Revitalize Self at the level the fight's refill would cast (<see cref="PullRestSpells"/>). A mean of 0: none is known, payable with the bolt in hand, or the refill is off or set aside.</summary>
/// <param name="Mean">Its mean roll (ACE rolls an integer in [Boost, Boost + Variance], <see cref="Mage.BuffStatMods.Revitalize"/>), cut at her maximum stamina.</param>
/// <param name="Top">Its top roll (<see cref="Mage.BoostRow.Max"/>).</param>
/// <param name="Cost">Its expected mana on her Mana Conversion.</param>
/// <param name="Seconds">Its seconds (measured in the fight, else the ladder's <c>cast_seconds_self</c>; NaN: not known).</param>
public readonly record struct RefillMeans(double Mean, uint Top, double Cost, double Seconds);

/// <summary>What <see cref="PullRestSpells.Decide"/> reads: every number live from her book, her vitals and the ground's rule.</summary>
public readonly record struct PullRestSpellInput
{
    /// <summary>Her mana now.</summary>
    public uint Mana { get; init; }

    /// <summary>Her maximum mana.</summary>
    public uint ManaMax { get; init; }

    /// <summary>Her stamina now.</summary>
    public uint Stamina { get; init; }

    /// <summary>Her maximum stamina.</summary>
    public uint StaminaMax { get; init; }

    /// <summary>The price of the pending heal, otherwise the rest's own mana target.</summary>
    public uint ManaNeed { get; init; }

    /// <summary>The ground's stamina line in points (0: none): a press that took her under it would only start a rest for stamina.</summary>
    public uint StaminaFloor { get; init; }

    /// <summary>The planned rest's stamina target (0: none), which a press without a refill must leave available.</summary>
    public uint StaminaTarget { get; init; }

    /// <summary>The press that nets the most from the stamina and the mana held.</summary>
    public PressMeans Now { get; init; }

    /// <summary>The press the standing rest makes, from the stamina at <see cref="PressShare"/> (<see cref="PullRestRule.PressStaminaShare"/>): its seconds and the stamina's worth in mana.</summary>
    public PressMeans AtShare { get; init; }

    /// <summary>Revitalize Self as the fight's refill would cast it after the press now (its mana with the press's net in it).</summary>
    public RefillMeans Refill { get; init; }

    /// <summary>Revitalize Self payable at the mana held (the round's first cast when the press now falls short).</summary>
    public RefillMeans RefillNow { get; init; }

    /// <summary>The stamina a second of the rest's standing wait in peace (measured from the rest's own stretches, else ACE's regeneration on her).</summary>
    public double RestStaminaPerSecond { get; init; }

    /// <summary>The mana a second at rest (the rest's measured rate, else its seed).</summary>
    public double RestManaPerSecond { get; init; }

    /// <summary>The stamina share at which the standing rest presses (<see cref="PullRestRule.PressStaminaShare"/>).</summary>
    public double PressShare { get; init; }
}

/// <summary>What the rest point casts (<see cref="PullRestSpells.Decide"/>).</summary>
public enum PullRestSpellMove : byte
{
    /// <summary>No spell beats the rest: the rest as before (it waits to the press share, presses, and goes on to its targets).</summary>
    None,

    /// <summary>Stamina to Mana Self now, the level that nets the most at the stamina held: no wait for the share.</summary>
    Press,

    /// <summary>Revitalize Self first (its whole roll fits the stamina missing), the press after it from the fuller bar.</summary>
    Revitalize,
}

/// <summary>The decision and the seconds each means would take.</summary>
/// <param name="Move">The move.</param>
/// <param name="SpellSeconds">By spells: the move's own seconds plus the stamina the rest would wait for given back by Revitalize Self (NaN: no spell route).</param>
/// <param name="RestSeconds">By the standing rest: the stamina to the share by the regeneration standing in peace, then its press.</param>
/// <param name="RegenSeconds">By the regeneration alone, for the mana short.</param>
/// <param name="WaitFor">The stamina the standing rest waits for before its press (to the share).</param>
/// <param name="Why">The reason (a literal: the log's key).</param>
public readonly record struct PullRestSpellPlan(PullRestSpellMove Move, double SpellSeconds, double RestSeconds, double RegenSeconds, uint WaitFor, string Why);

/// <summary>
/// M6 rest dance (docs/session.md section 211; run 15, <c>cache/m6/sprint/run15/step3-levelup.log</c> 12:59:40 to 13:00:24 UTC: Qwinnie at level 73 lay 8.9 s for the press share, pressed Meditative Trance once for 301 in 3.2 s, and lay 31.7 s more, though
/// Robustification gives 150 stamina in a cast; 14 rests, 472 s in the run): at a pull's rest point, with no attacker, the mana short of the need is restored by the fastest means, in seconds, read from her live book and vitals. The owner's
/// M5 D88: mana may run nearly empty, stamina is kept near full by Stamina to Mana then Revitalize Self, and she never waits for mana where she can dance. Pure.
/// <list type="bullet">
/// <item><b>The stamina's means.</b> The rest waits until the stamina reaches the press share (<see cref="PullRestRule.PressStaminaShare"/>) at its measured standing rate; Revitalize Self gives its mean roll in its seconds. When Revitalize Self is
/// payable, gives the stamina faster than the wait, and the stamina it gives presses for more mana than it costs (the share press's mana a point of stamina, ACE's transfer), the press does not wait for the share: the stamina it takes comes back
/// by the fight's own refill (<c>FightScenario.BoltNeedsMana</c>'s whole-roll Revitalize Self, M6 stamina dance b, its no-overheal check). With no refill available, a single press below the share can still beat the wait if it covers the whole mana need and leaves the planned stamina target intact.</item>
/// <item><b>The press now</b> nets the most at the stamina held; it is made when it covers the need. When it falls short and Revitalize Self's whole roll fits the stamina missing, Revitalize Self first and the press from the fuller bar after it
/// (the round's order of the walk dance, <c>Journey.StaminaDance.Next</c>); else the press now, and the rest point decides again.</item>
/// <item><b>The ground's stamina line</b> is never crossed: a press or a round that would take her under it would only start a rest for stamina (the fullness bar of the low grounds, M6 7 AN), so there the rest stands.</item>
/// </list>
/// </summary>
public static class PullRestSpells
{
    /// <summary>The mana is at the need: nothing to restore.</summary>
    public const string AtTheNeed = "the mana is at the need";

    /// <summary>No press lands now or at the share: the rest regenerates the mana.</summary>
    public const string NoPress = "no press of Stamina to Mana Self lands now (none known or payable, the dance set aside, or the mana short of a landing): the rest";

    /// <summary>No refill is available for a round and one immediate press does not beat the rest.</summary>
    public const string NoRefill = "no Revitalize Self is available for a round (the roll may not fit, the spell may be unavailable, or the mana short)";

    /// <summary>Revitalize Self's seconds are not known (<c>TODO(m6-rest-dance-seconds)</c>).</summary>
    public const string SecondsUnknown = "TODO(m6-rest-dance-seconds): Revitalize Self's seconds are not known (no cast measured, the ladder's cast_seconds_self empty): the rest as before";

    /// <summary>Revitalize Self gives no more stamina a second than the standing wait.</summary>
    public const string RefillNoFaster = "Revitalize Self gives the stamina back no faster than the rest";

    /// <summary>Revitalize Self costs more mana than its stamina presses for.</summary>
    public const string RefillDoesNotPay = "a Revitalize Self costs more mana than the stamina it gives presses for";

    public const string ReadyPress = "the stamina is already at the press share and one press covers the need without a refill";

    /// <summary>One press from below the share covers the need sooner than waiting.</summary>
    public const string SinglePress = "one press covers the need sooner than waiting and leaves enough stamina without a refill";

    /// <summary>The press now covers the need.</summary>
    public const string PressCovers = "the press now covers the need, and Revitalize Self gives back the stamina it takes faster than the standing wait";

    /// <summary>The round: Revitalize Self first.</summary>
    public const string RefillFirst = "the press now falls short of the need and Revitalize Self's whole roll fits the stamina missing: Revitalize Self first, the press from the fuller bar after it";

    /// <summary>The press now, short of the need.</summary>
    public const string PressShort = "the press now falls short of the need and no Revitalize Self fits whole: the press now, and the rest point decides again";

    /// <summary>Nothing keeps the ground's stamina line.</summary>
    public const string NoMoveKeepsFloor = "no press nets now over the ground's stamina line and no round of Revitalize Self and a press keeps it";

    /// <summary>The decision (the class's summary has the order).</summary>
    /// <param name="f">The facts.</param>
    public static PullRestSpellPlan Decide(in PullRestSpellInput f)
    {
        var missing = f.ManaNeed > f.Mana ? f.ManaNeed - f.Mana : 0u;
        var share = (uint)Math.Ceiling(f.PressShare * f.StaminaMax);
        var waitFor = share > f.Stamina ? share - f.Stamina : 0u;
        var rest = f.RestStaminaPerSecond > 0 ? (waitFor / f.RestStaminaPerSecond) + f.AtShare.Seconds : double.PositiveInfinity;
        var regen = missing == 0 ? 0 : f.RestManaPerSecond > 0 ? missing / f.RestManaPerSecond : double.PositiveInfinity;
        if (missing == 0)
        {
            return None(AtTheNeed);
        }

        if (f.Now.Net <= 0 && f.AtShare.Net <= 0)
        {
            return None(NoPress);
        }

        // The standing rest would already press at this share for a mana deficit.
        // A health-only rest never does, even when a single press pays for the heal.
        var pressKeeps = f.Now.Net > 0 && f.Now.Taken <= f.Stamina && f.Stamina - f.Now.Taken >= f.StaminaFloor;
        var pressCovers = pressKeeps && f.Now.Net >= missing && f.ManaNeed <= f.ManaMax;
        if (waitFor == 0 && pressCovers)
        {
            return new(PullRestSpellMove.Press, f.Now.Seconds, rest, regen, waitFor, ReadyPress);
        }

        var r = f.Refill;
        if (r.Mean <= 0)
        {
            if (pressCovers && f.Stamina - f.Now.Taken >= f.StaminaTarget && f.Now.Seconds > 0 && f.Now.Seconds < regen && (f.AtShare.Net < missing || f.Now.Seconds < rest))
            {
                return new(PullRestSpellMove.Press, f.Now.Seconds, rest, regen, waitFor, SinglePress);
            }

            return None(NoRefill);
        }

        if (!(r.Seconds > 0) || double.IsInfinity(r.Seconds))
        {
            return None(SecondsUnknown);
        }

        var refillRate = r.Mean / r.Seconds;
        var bySpell = waitFor / refillRate; // the stamina the rest would wait for, given back by Revitalize Self
        if (refillRate <= f.RestStaminaPerSecond)
        {
            return new(PullRestSpellMove.None, bySpell + f.Now.Seconds, rest, regen, waitFor, RefillNoFaster);
        }

        var worth = WorthAPoint(in f); // the mana a point of stamina presses for
        if (worth * r.Mean <= r.Cost)
        {
            return new(PullRestSpellMove.None, bySpell + f.Now.Seconds, rest, regen, waitFor, RefillDoesNotPay);
        }

        if (pressKeeps && f.Now.Net >= missing)
        {
            return new(PullRestSpellMove.Press, f.Now.Seconds + bySpell, rest, regen, waitFor, PressCovers);
        }

        var n = f.RefillNow;
        if (n.Mean > 0 && n.Seconds > 0 && f.AtShare.Net > 0 && f.StaminaMax >= f.Stamina && n.Top <= f.StaminaMax - f.Stamina && n.Mean / n.Seconds > f.RestStaminaPerSecond && worth * n.Mean > n.Cost)
        {
            var after = Math.Min(f.StaminaMax, f.Stamina + n.Mean);
            var taken = share > 0 ? after * f.AtShare.Taken / share : 0; // the transfer takes its row's proportion of the stamina held (ACE HandleCastSpell_Transfer): the share press's own
            if (after - taken >= f.StaminaFloor)
            {
                return new(PullRestSpellMove.Revitalize, n.Seconds + f.AtShare.Seconds, rest, regen, waitFor, RefillFirst);
            }
        }

        if (pressKeeps)
        {
            return new(PullRestSpellMove.Press, f.Now.Seconds + bySpell, rest, regen, waitFor, PressShort);
        }

        return None(NoMoveKeepsFloor);

        PullRestSpellPlan None(string why) => new(PullRestSpellMove.None, double.NaN, rest, regen, waitFor, why);
    }

    /// <summary>The mana a point of stamina presses for: the share press's (a press from a near full bar, the rest's own), else the press now's; 0 when neither nets.</summary>
    /// <param name="f">The facts.</param>
    public static double WorthAPoint(in PullRestSpellInput f) =>
        f.AtShare.Net > 0 && f.AtShare.Taken > 0 ? f.AtShare.Net / f.AtShare.Taken : f.Now.Net > 0 && f.Now.Taken > 0 ? f.Now.Net / f.Now.Taken : 0;
}
