namespace Lifestone.Client.Session.Vitals;

/// <summary>What creatures cost the stamina of one who swings, and what they are to him once it is gone.</summary>
/// <param name="Kills">The stamina the swings that kill them take.</param>
/// <param name="PerSecond">The stamina their attacks on him take a second.</param>
/// <param name="Incoming">The damage a second they deal him at none: ACE then reads his defence as 0 (<c>Creature.GetEffectiveDefenseSkill</c>).</param>
/// <param name="KillSeconds">The seconds he needs for them at none: ACE then reads his power as 0 (<c>Player_Melee.PowerLevel</c>).</param>
public readonly record struct StaminaCost(double Kills, double PerSecond, double Incoming, double KillSeconds)
{
    /// <summary>What they do to him while he stands in peace mode.</summary>
    public BlowsInPeace InPeace { get; init; }

    /// <summary>These and <paramref name="more"/> on him together.</summary>
    public StaminaCost Plus(in StaminaCost more) => new(Kills + more.Kills, PerSecond + more.PerSecond, Incoming + more.Incoming, KillSeconds + more.KillSeconds) { InPeace = InPeace.Plus(more.InPeace) };
}

/// <summary>The stamina drinks he holds.</summary>
/// <param name="Count">How many.</param>
/// <param name="Gift">What one gives back, on average.</param>
/// <param name="Seconds">The seconds of one, in which he neither swings nor heals.</param>
public readonly record struct StaminaDrinks(int Count, double Gift, double Seconds);

/// <summary>The healing kits and the health drinks he holds, as one stock.</summary>
/// <param name="Uses">The uses left in all of them.</param>
/// <param name="Gift">What one use gives back, on average, the uses that fail counted.</param>
/// <param name="Seconds">The seconds of one, in which he does not swing.</param>
/// <param name="From">The health at which he takes to them.</param>
public readonly record struct HealStock(double Uses, double Gift, double Seconds, double From);

/// <summary>A fight as his stamina lets it go (<see cref="RaceStamina.Walk"/>).</summary>
/// <param name="GoneAt">The seconds until his stamina and his drinks are gone; infinity when they last to the last kill.</param>
/// <param name="KillSeconds">The seconds until the last of them falls; infinity when he can count on no kill.</param>
/// <param name="LiveSeconds">The seconds his health lasts; infinity when it lasts to the last kill.</param>
public readonly record struct StaminaWalk(double GoneAt, double KillSeconds, double LiveSeconds)
{
    /// <summary>The seconds until his health is down to a largest hit when each of them hits him only while it stands, with no margin for bad luck and no thought of a way out; infinity when he lives to the last kill.</summary>
    public double FallsAt { get; init; } = double.PositiveInfinity;
}

/// <summary>
/// The stamina side of the losing race, for a role that swings: his swings and the attacks on him take it, and his heartbeat gives some back. At none the creatures still standing hit him undefended, his swings have no power
/// and a healing kit gives nothing. docs/hazzard.md, "How a hunt goes".
/// </summary>
/// <param name="Now">What he has.</param>
/// <param name="Most">The most he can have.</param>
/// <param name="BackPerSecond">What comes back a second in a fight.</param>
/// <param name="OnHim">All that are on him, together.</param>
public readonly record struct RaceStamina(double Now, double Most, double BackPerSecond, StaminaCost OnHim)
{
    /// <summary>The share of what a healing kit gives that it takes of his stamina (<c>Healer.GetHealAmount</c>).</summary>
    private const double KitShare = 1 / 5.0;

    /// <summary>What he can drink of it in the fight: one as the last of his stamina goes (<see cref="StaminaNeed"/>).</summary>
    public StaminaDrinks Drinks { get; init; }

    /// <summary>What he can heal with in the fight; null for a heal that no stock ends.</summary>
    public HealStock? Heals { get; init; }

    /// <summary>
    /// The fight walked kill by kill: they fall one after another, each after its share of the kills' seconds. His health lasts while it holds two things. All of them hitting him to the end leave him a largest hit: that is the
    /// margin for bad luck. And as they fall he keeps, at every moment, the health the way out needs from those that still stand. Each of the two is a fight of its own, with the heals it takes.
    /// </summary>
    /// <param name="health">His health.</param>
    /// <param name="incoming">The damage a second of all of them, with stamina.</param>
    /// <param name="largest">The largest hit that can land.</param>
    /// <param name="wayOut">The seconds of his way out.</param>
    /// <param name="heal">The health a second he can heal.</param>
    /// <param name="attackers">How many are on him.</param>
    /// <param name="killSeconds">The seconds he needs for them with stamina to spare; infinity when he can count on no kill.</param>
    public StaminaWalk Walk(double health, double incoming, double largest, double wayOut, double heal, int attackers, double killSeconds)
    {
        var course = Fight(health, incoming, largest, wayOut, heal, attackers, killSeconds, toTheEnd: false);
        var margin = Fight(health, incoming, largest, 0, heal, attackers, killSeconds, toTheEnd: true);
        var clocks = course.KillSeconds / margin.KillSeconds; // its heals take other seconds
        var falls = margin.LiveSeconds * (double.IsFinite(clocks) && clocks > 0 ? clocks : 1); // no ratio where a fight without stamina has no end
        return course with { LiveSeconds = Math.Min(course.LiveSeconds, falls) };
    }

    // The fight with each of them on him until it falls, or with all of them hitting him to the end
    private StaminaWalk Fight(double health, double incoming, double largest, double wayOut, double heal, int attackers, double killSeconds, bool toTheEnd)
    {
        var (count, kills, drinks) = (Math.Max(1, attackers), double.IsFinite(killSeconds), Drinks is { Gift: > 0 } held ? held.Count : 0);
        var (left, at, gone, live, falls) = (Now, 0.0, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var (now, stock) = (health, heal > 0 ? Heals : null);
        var uses = stock?.Uses ?? 0;
        for (var standing = count; standing > 0; standing--)
        {
            var share = (double)standing / count;
            var (struck, loss) = ((OnHim.PerSecond * share) - BackPerSecond, toTheEnd ? incoming : incoming * share);
            var rest = 1.0; // the part of this kill that is still to do
            while (rest > 0)
            {
                if (left <= 0 && drinks > 0)
                {
                    drinks--;
                    Pass(Drinks.Seconds, loss, HealStretch.None);
                    left = Math.Min(Most, Drinks.Gift - (struck * Drinks.Seconds));
                    continue;
                }

                if (left <= 0)
                {
                    gone = Math.Min(gone, at);
                    uses = 0;
                    Pass(kills ? OnHim.KillSeconds / count * rest : double.PositiveInfinity, Math.Max(incoming, OnHim.Incoming) * (toTheEnd ? 1 : share), HealStretch.None);
                    break;
                }

                var heals = stock is { } pack ? HealStretch.Of(in pack, uses, now, loss) : HealStretch.None with { Heal = heal };
                var drain = (struck * heals.Clock) + (kills ? OnHim.Kills / killSeconds : 0) + (Math.Min(heals.Heal, incoming * share) * heals.Clock * KitShare);
                var needs = kills ? killSeconds / count * rest : double.PositiveInfinity;
                var lasts = drain > 0 ? left / drain : double.PositiveInfinity;
                var go = Math.Min(Math.Min(needs, lasts), heals.Swings);
                Pass(go, loss, in heals);
                left = go < lasts ? Math.Min(Most, left - (double.IsFinite(go) ? drain * go : 0)) : 0;
                rest = go < needs ? rest - (kills ? go * count / killSeconds : 0) : 0;
            }

            if (!kills)
            {
                break;
            }
        }

        return new StaminaWalk(gone, kills ? at : double.PositiveInfinity, live) { FallsAt = falls };

        // so many seconds of his swings at this loss: when his health stops holding the way out and a largest hit, and when the hit alone
        void Pass(double seconds, double loss, in HealStretch heals)
        {
            var (net, clock) = (loss - heals.Heal, heals.Clock);
            live = Math.Min(live, Until(now - (loss * wayOut) - largest));
            falls = Math.Min(falls, Until(now - largest));
            if (double.IsFinite(seconds))
            {
                (now, uses) = (Math.Min(health, now - (net * seconds)), uses - (heals.Uses * seconds));
            }

            at += seconds * clock;

            double Until(double above) => above < 0 ? at : net > 0 && above / net < seconds ? at + (above / net * clock) : double.PositiveInfinity;
        }
    }

    /// <summary>A stretch of a fight in which his heals do one thing; each figure is for a second of his swings.</summary>
    /// <param name="Swings">The seconds of his swings until they do another.</param>
    /// <param name="Heal">The health they give.</param>
    /// <param name="Uses">The uses they take of the stock.</param>
    /// <param name="Clock">The seconds that go by, those of the uses with them.</param>
    private readonly record struct HealStretch(double Swings, double Heal, double Uses, double Clock)
    {
        private const double Rounding = 1e-6; // what is left of a health or a use by the division that spent it

        public static HealStretch None => new(double.PositiveInfinity, 0, 0, 1);

        /// <summary>
        /// At <paramref name="loss"/> a second, with so many uses left: he only swings until his health is down to the line. From there the uses keep it, and what they take of him while his hands are at one comes off its gift. When the stock
        /// is gone, or a use gives less than that, he only swings again.
        /// </summary>
        public static HealStretch Of(in HealStock stock, double uses, double health, double loss)
        {
            var worth = stock.Gift - (loss * stock.Seconds);
            return !(loss > 0) || !(worth > 0) || uses < Rounding ? None
                : health - stock.From > Rounding ? None with { Swings = (health - stock.From) / loss }
                : new(uses * worth / loss, loss, loss / worth, stock.Gift / worth);
        }
    }

    /// <summary>The damage of <paramref name="seconds"/> of his way out, which has no swing in it, at <paramref name="incoming"/> a second while his stamina lasts.</summary>
    public double WayOutLoss(double incoming, double seconds)
    {
        var drain = OnHim.PerSecond - BackPerSecond;
        var lasts = Now <= 0 ? 0 : drain > 0 ? Math.Min(seconds, Now / drain) : seconds;
        return (incoming * lasts) + (Math.Max(incoming, OnHim.Incoming) * (seconds - lasts));
    }

    /// <summary>His stamina after the kills about to land: <paramref name="seconds"/> with all of them on him, then <paramref name="health"/> of their health and <paramref name="count"/> of their number left, each a share.</summary>
    public RaceStamina After(double seconds, double health, double count) => this with
    {
        Now = Math.Clamp(Now - (OnHim.Kills * (1 - health)) - ((OnHim.PerSecond - BackPerSecond) * seconds), 0, Most),
        OnHim = new(OnHim.Kills * health, OnHim.PerSecond * count, OnHim.Incoming * count, OnHim.KillSeconds * health) { InPeace = OnHim.InPeace.Of(count) },
    };
}
