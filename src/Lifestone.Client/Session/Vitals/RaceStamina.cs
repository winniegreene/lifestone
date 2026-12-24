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

    /// <summary>
    /// The fight walked kill by kill: they fall one after another, each after its share of the kills' seconds. His health lasts while it holds two things. All of them hitting him to the end leave him a largest hit: that is the
    /// margin for bad luck. And as they fall he keeps, at every moment, the health the way out needs from those that still stand.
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
        var (count, kills, drinks) = (Math.Max(1, attackers), double.IsFinite(killSeconds), Drinks is { Gift: > 0 } held ? held.Count : 0);
        var (left, at, gone, live, falls) = (Now, 0.0, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var (margin, course) = (health - largest, health);
        for (var standing = count; standing > 0; standing--)
        {
            var share = (double)standing / count;
            var struck = (OnHim.PerSecond * share) - BackPerSecond;
            var drain = struck + (kills ? OnHim.Kills / killSeconds : 0) + (Math.Min(heal, incoming * share) * KitShare);
            var rest = 1.0; // the part of this kill that is still to do
            while (rest > 0)
            {
                if (left <= 0 && drinks > 0)
                {
                    drinks--;
                    Pass(Drinks.Seconds, incoming, share, 0);
                    left = Math.Min(Most, Drinks.Gift - (struck * Drinks.Seconds));
                    continue;
                }

                if (left <= 0)
                {
                    gone = Math.Min(gone, at);
                    Pass(kills ? OnHim.KillSeconds / count * rest : double.PositiveInfinity, Math.Max(incoming, OnHim.Incoming), share, 0);
                    break;
                }

                var needs = kills ? killSeconds / count * rest : double.PositiveInfinity;
                var lasts = drain > 0 ? left / drain : double.PositiveInfinity;
                if (lasts >= needs)
                {
                    Pass(needs, incoming, share, heal);
                    left = kills ? Math.Min(Most, left - (drain * needs)) : left;
                    break;
                }

                Pass(lasts, incoming, share, heal);
                (left, rest) = (0, kills ? rest - (lasts * count / killSeconds) : rest);
            }

            if (!kills)
            {
                break;
            }
        }

        return new StaminaWalk(gone, kills ? at : double.PositiveInfinity, live) { FallsAt = falls };

        // so many seconds with this share of them standing: when his health stops holding the margin, and when the line of the way out
        void Pass(double seconds, double all, double share, double healed)
        {
            live = Math.Min(live, Math.Min(Until(margin, all - healed), Until(course - (all * share * wayOut) - largest, (all * share) - healed)));
            falls = Math.Min(falls, Until(course - largest, (all * share) - healed));
            if (double.IsFinite(seconds))
            {
                (margin, course) = (Math.Min(health - largest, margin - ((all - healed) * seconds)), Math.Min(health, course - (((all * share) - healed) * seconds)));
            }

            at += seconds;

            double Until(double above, double loss) => above < 0 ? at : loss > 0 && above / loss < seconds ? at + (above / loss) : double.PositiveInfinity;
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
