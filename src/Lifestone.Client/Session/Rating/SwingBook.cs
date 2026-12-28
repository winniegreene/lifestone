using System.Collections.Concurrent;
using System.Globalization;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// His swing at each creature kind, worked out once for the figures he has and kept: the choice is <see cref="SwingChoice"/>'s and the kill <see cref="SwingMath"/>'s, so the rating swings as his fights do. A sheet is read anew many
/// times a minute with the same figures, so a book is kept by its figures and not by the sheet. docs/rating.md, "A swing".
/// </summary>
internal sealed class SwingBook
{
    /// <summary>How many sheets' books are kept: more than an outfit's judging holds side by side (<c>OutfitScoreDesk</c>). Not a game number.</summary>
    private const int Kept = 32;

    private static readonly List<(string Key, SwingBook Book)> Books = [];

    private readonly SwingSheet _him;
    private readonly SwingMotions _motions;
    private readonly SkillTableData? _skills;
    private readonly double _margin;
    private readonly ConcurrentDictionary<uint, SwingLine> _lines = new();
    private readonly ConcurrentDictionary<uint, double> _seconds = new();

    private readonly bool _armed;

    private SwingBook(SwingSheet him, double margin, SwingMotions motions, SkillTableData? skills, bool armed) => (_him, _margin, _motions, _skills, _armed) = (him, margin, motions, skills, armed);

    /// <summary>The same swings with each creature holding the most its build may (<see cref="SwingTarget.Armed"/>), so a kind that may hold a shield has a figure too: the least he does to it.</summary>
    public SwingBook Armed() => _armed ? this : For(_him, _margin, _motions, _skills, armed: true);

    /// <summary>The book of <paramref name="him"/> on one install's dats.</summary>
    public static SwingBook For(SwingSheet him, double margin, SwingMotions motions, SkillTableData? skills, bool armed = false)
    {
        var key = KeyOf(him, margin) + (armed ? "|armed" : string.Empty);
        lock (Books)
        {
            var at = Books.FindIndex(b => b.Key == key && ReferenceEquals(b.Book._motions, motions) && ReferenceEquals(b.Book._skills, skills));
            var book = at >= 0 ? Books[at].Book : new SwingBook(him, margin, motions, skills, armed);
            if (at >= 0)
            {
                Books.RemoveAt(at);
            }
            else if (Books.Count >= Kept)
            {
                Books.RemoveAt(0); // the one not asked for the longest
            }

            Books.Add((key, book));
            return book;
        }
    }

    /// <summary>His swing at <paramref name="kind"/>. Allocates the first time a kind is asked, and nothing after.</summary>
    public SwingLine On(CreatureCapabilities kind)
    {
        if (!_lines.TryGetValue(kind.Wcid, out var line))
        {
            line = _lines.GetOrAdd(kind.Wcid, SwingLine.Of(_him, kind.Wcid, _margin, _motions, _skills, _armed));
        }

        return line;
    }

    /// <summary>
    /// The seconds until a creature of class <paramref name="wcid"/> falls, with stamina to spare, or infinite when no swing of his fells it. For a kind that may hold what a strike also meets it is the least they may be: enough to
    /// set two weapons against each other, and no figure to rate the kind by (<see cref="SwingLine.GearTodo"/>).
    /// </summary>
    public double SecondsAKill(uint wcid) => _seconds.GetOrAdd(wcid, static (kind, me) =>
    {
        var it = SwingTarget.Of(kind, me._skills, []);
        return SwingSide.PaceOf(me._him, it, me._motions, me._margin) is { PerSecond: > 0 } pace ? it.Health / pace.PerSecond : double.PositiveInfinity;
    }, this);

    /// <summary>Every figure of his that a swing reads. The weapon's damage types that cut a resistance are a table of their own, which a record compares by reference.</summary>
    private static string KeyOf(SwingSheet him, double margin)
    {
        var w = him.Weapon;
        var cuts = string.Join(',', w.Cuts.OrderBy(c => c.Key).Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.Key}:{c.Value:R}")));
        return string.Create(CultureInfo.InvariantCulture,
            $"{w.Name}|{w.DamageType}|{w.AttackType}|{w.Top:R}|{w.Variance:R}|{w.CriticalChance:R}|{w.CriticalMultiplier:R}|{w.ArmourLeft:R}|{cuts}|{him.Stance}|{him.Attack}|{him.AttributeFactor:R}|{him.AnimationSpeed:R}|{him.Burden}|{him.StaminaShare:R}|{him.DamageRating}|{him.CriticalDamageRating}|{margin:R}");
    }
}

/// <summary>His swing at one kind (<see cref="SwingBook"/>).</summary>
internal sealed class SwingLine
{
    /// <summary>A strike meets what a creature wears and holds, and the tables say only that it may hold something: the most his swings may do is no figure to rate a kind by.</summary>
    public const string GearTodo = "TODO(rating-swing-gear): a build of the kind may hold armour, a shield or a weapon that stops a strike: no figure of a swing at it is known";

    public const string UnknownTodo = "TODO(rating-swing-unknown): the bestiary lacks the armour, the health or the Melee Defense of the kind";

    public const string NoSwingTodo = "TODO(rating-no-swing): the dats hold no swing of what is in his hand";

    private readonly SwingTarget _it;
    private readonly SwingSheet _him;
    private readonly SwingOption? _swing;
    private readonly Func<SwingTarget, double> _spent;
    private readonly BoltRating _plain;
    private Own? _own;

    private SwingLine(SwingSheet him, SwingTarget it, SwingOption? swing, string? unrated, Func<SwingTarget, double> spent)
    {
        (_him, _it, _swing, Unrated, _spent) = (him, it, swing, unrated, spent);
        _plain = unrated is null ? Kill(it, swing!, spent(it)) : default;
    }

    /// <summary>Why no swing at the kind is rated, or null.</summary>
    public string? Unrated { get; }

    /// <summary>The stamina a second his swings at it take, known for a kind with no figure of a kill too; 0 with no swing.</summary>
    public double StaminaPerSecond => _swing is { } swing ? swing.Stamina / swing.Clock.Seconds : 0;

    public static SwingLine Of(SwingSheet him, uint wcid, double margin, SwingMotions motions, SkillTableData? skills, bool armed)
    {
        var it = SwingTarget.Of(wcid, skills, []);
        it = armed ? it.Armed() : it;
        var swing = SwingChoice.Of(him, it, motions, margin).Choice;
        var why = it.IsBare ? UnknownTodo : !it.IsWhole ? GearTodo : swing is null ? NoSwingTodo : null;
        return new SwingLine(him, it, swing, why, at => SwingSide.PaceOf(him, at, motions, margin)?.SpentPerSecond ?? 0);
    }

    /// <summary>
    /// The kill with what the kind casts on itself, its enchantments standing for their share of it (<see cref="TargetMagic.StandingInKill"/>), or from the first second with no fight given. Its heals are health he must take
    /// too. The swing is the one chosen for the creature without them, as his fight chooses it.
    /// </summary>
    public BoltRating Rating(in TargetMagic magic, FightExposure? fight)
    {
        if (!magic.Wards && magic.HealPerSecond <= 0)
        {
            return _plain;
        }

        if (_own is not { } own || !own.Magic.Equals(magic))
        {
            var healed = _it with { HealthPerSecond = _it.HealthPerSecond + magic.HealPerSecond };
            _own = own = new Own(magic, magic.HealPerSecond > 0 ? Kill(healed, _swing!, _spent(healed)) : _plain, magic.Wards ? Warded(magic, _swing!) : default);
        }

        var element = _plain.Bolt.Element;
        if (fight is not { } f || !double.IsFinite(f.Seconds))
        {
            return magic.Wards && magic.BuffsPerSecondOn(element) > 0 ? own.Warded : own.Plain;
        }

        var alone = At(own, magic.StandingInKill(own.Plain.SecondsPerKill, 0, element));
        return f.Seconds > alone.SecondsPerKill ? At(own, magic.StandingInKill(own.Plain.SecondsPerKill, f.Seconds - alone.SecondsPerKill, element)) : alone;

        static BoltRating At(Own own, double standing) => standing > 0 ? KindRating.Mixed(in own.Plain, in own.Warded, standing) : own.Plain;
    }

    /// <summary>His kill of the kind with every enchantment on it that it casts on itself. Of several elements a weapon rolls between, its Armor is read against the first.</summary>
    private BoltRating Warded(TargetMagic magic, SwingOption swing)
    {
        var it = _it with
        {
            HealthPerSecond = (_it.HealthPerSecond * magic.RegenFactor) + magic.HealPerSecond,
            MeleeDefence = _it.MeleeDefence + (uint)Math.Round(magic.MeleeDefenceAdd),
            Resist = element => _it.Resist(element) * magic.Protection(RatingElements.IndexOf(element)),
            Body = magic.ArmourAdd > 0 ? _it.Body.Raised(swing.Blow.Element, magic.ArmourAdd) : _it.Body,
        };
        return Kill(it, swing with { Blow = SwingMath.Blow(_him, it, swing.Motion.AttackType, swing.Height, swing.Power) }, _spent(it));
    }

    /// <summary>
    /// His kill of <paramref name="it"/>: the mean from <see cref="SwingMath"/>, the spread by the sums a bolt's has (<see cref="KindRating.HitsAndSpread"/>). <paramref name="spent"/> is the health a second his swings take of it without
    /// stamina (<see cref="SwingPace.SpentPerSecond"/>).
    /// </summary>
    private BoltRating Kill(SwingTarget it, SwingOption swing, double spent)
    {
        var (blow, clock) = (swing.Blow, swing.Clock);
        var (strikes, hurts) = (clock.Strikes.Count, 1 - blow.Hits[0]);
        var (cycle, square) = (clock.Seconds / strikes, 0.0);
        for (var size = 1; size < blow.Hits.Count; size++)
        {
            square += blow.Hits[size] * size * size;
        }

        var landed = blow.Lands > 0 ? Math.Max(0, (square / blow.Lands) - (blow.Mean * blow.Mean)) : 0;
        var bolt = new BoltLine(RatingElements.IndexOf(blow.Element), 0, 0, _him.Weapon.Name, 0, blow.CriticalTop, 0, 1, 0, cycle);
        if (SwingMath.Kill(_him, it, swing, null, null) is not { } kill)
        {
            return new BoltRating(bolt, false, it.Resist(blow.Element), blow.Lands, blow.Mean, landed, double.PositiveInfinity, double.PositiveInfinity, 0, 0);
        }

        // the strikes that take health, and how long each waits for the next one, spread as a bolt's hits and casts do; what it regains between them is health to take too
        var (mean, regained) = (blow.Expected / hurts, it.HealthPerSecond * cycle);
        var toTake = it.Health * blow.Expected / (blow.Expected - regained);
        var under = 0.0;
        for (var size = 1; size < blow.Hits.Count && size < toTake; size++)
        {
            under += blow.Hits[size] / hurts;
        }

        var hits = KindRating.HitsAndSpread(toTake, mean, Math.Max(0, (square / hurts) - (mean * mean)), under, out var hitsVariance);
        var (spread, third) = KindRating.WaitsSpread(hits, hitsVariance, hurts, cycle);
        var whole = kill.Swings * clock.Seconds;
        return new BoltRating(bolt, false, it.Resist(blow.Element), blow.Lands, blow.Mean, landed, kill.Swings * strikes, whole, 0, 0)
        {
            SecondsVariance = spread,
            SecondsThird = third,
            StaminaPerKill = kill.Stamina,
            AfterSeconds = whole - kill.Seconds,
            SpentPerSecond = spent,
        };
    }

    /// <summary>The kills under what the kind casts on itself: with its heals alone, and with its enchantments standing. A kind's magic is the same at every ask.</summary>
    private sealed class Own(in TargetMagic magic, in BoltRating plain, in BoltRating warded)
    {
        public readonly TargetMagic Magic = magic;
        public readonly BoltRating Plain = plain;
        public readonly BoltRating Warded = warded;
    }
}
