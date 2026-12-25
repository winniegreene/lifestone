using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>What the hour held.</summary>
internal sealed partial class SwordsmanHour
{
    private readonly SortedDictionary<(AutopilotState State, string Doing), double> _seconds = [];
    private double _idle;
    private bool _acted;
    private bool _rests; // on his feet with a creature near, else lying down
    private AutopilotState _stateBefore;
    private bool _layBefore;

    /// <summary>The longest time in the hunt or in a pass of his own in which he did nothing at all and sent the server nothing but questions, and when it ended.</summary>
    public (double Seconds, double At) LongestIdle { get; private set; }

    public uint LeastHealth { get; private set; } = uint.MaxValue;

    /// <summary>The least share of his full health.</summary>
    public double LeastHealthShare { get; private set; } = 1;

    public uint LeastStamina { get; private set; } = uint.MaxValue;

    /// <summary>His rests: when he lay down, how long he lay, the shares of his stamina and his health at the start and at the end, and whether a creature came and got him up.</summary>
    public List<Rest> Rests { get; } = [];

    /// <summary>The states the job went through, each with when it began.</summary>
    public List<(double At, AutopilotState State)> States { get; } = [];

    /// <summary>His casts on what he wears: when and in which state, the spell and the piece.</summary>
    public List<(double At, AutopilotState State, uint Spell, uint On)> Casts { get; } = [];

    public double SecondsIn(AutopilotState state) => _seconds.Where(s => s.Key.State == state).Sum(s => s.Value);

    /// <summary>What the hour held: the counts, his rests and passes, and the seconds of each state with what he did in it.</summary>
    public string Table()
    {
        var culture = CultureInfo.InvariantCulture;
        string[] lines =
        [
            string.Create(culture, $"kills {Kills}, swings {Swings}, health lost {HealthLost}, kit uses {KitsUsed}, kits left {Kits}, level {State.Self.Qualities.Level}, least health {LeastHealth}, least stamina {LeastStamina}, longest idle {LongestIdle.Seconds:0.0} s at {LongestIdle.At:0}"),
            "rests: " + string.Join("; ", Rests.Select(r => string.Create(culture, $"at {r.At:0} for {r.Seconds:0} s, stamina {r.From.Stamina:P0} to {r.To.Stamina:P0}, health {r.From.Health:P0} to {r.To.Health:P0}{(r.Cut ? ", got up for a creature" : string.Empty)}"))),
            "casts: " + string.Join("; ", Casts.Select(c => string.Create(culture, $"{_spells[c.Spell].Name} on {(c.On == WorldActionRig.Player ? "his armour" : "his shield")} at {c.At:0}"))),
            "sent while the server held his attack: " + string.Join(", ", SentWhileHeld.Select(s => string.Create(culture, $"{s.Key} {s.Value}"))),
            "states: " + string.Join("; ", States.Select(s => string.Create(culture, $"{s.State.ToString().ToLowerInvariant()} at {s.At:0}"))),
        ];
        return string.Join(Environment.NewLine, lines.Concat(Seconds()));
    }

    private IEnumerable<string> Seconds() => _seconds.GroupBy(s => s.Key.State).Select(g => string.Create(
        CultureInfo.InvariantCulture,
        $"{g.Key.ToString().ToLowerInvariant(),-12} {g.Sum(s => s.Value),6:0} s: {string.Join(", ", g.OrderByDescending(s => s.Value).Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Key.Doing} {s.Value:0}")))}"));

    private string Doing() =>
        _charging ? "walks to it"
        : _held != 0 ? "swings"
        : Busy ? "uses"
        : _posture.Lies || _rests ? "rests"
        : _moved ? "walks"
        : _open != 0 || _reaching ? "loots"
        : _castsSent > _caster.Answered.Count ? "casts"
        : "stands";

    private void Count()
    {
        var state = _autopilot.State;
        if (state != _stateBefore)
        {
            States.Add((Now, state));
            _stateBefore = state;
        }

        var doing = Doing();
        _seconds[(state, doing)] = _seconds.GetValueOrDefault((state, doing)) + Frame;
        _idle = state is AutopilotState.Fight or AutopilotState.Upkeep && doing == "stands" && !_acted ? _idle + Frame : 0;
        _acted = false;
        LongestIdle = _idle > LongestIdle.Seconds ? (_idle, Now) : LongestIdle;
        (LeastHealth, LeastStamina) = (Math.Min(LeastHealth, _caster.Health), Math.Min(LeastStamina, _caster.Stamina));
        var bars = new Bars((double)_caster.Stamina / Most(MageTemplate.MaxStamina), (double)_caster.Health / Most(MageTemplate.MaxHealth));
        LeastHealthShare = Math.Min(LeastHealthShare, bars.Health);
        var creature = _creatures.Values.Any(c => !c.Dead);
        if (_posture.Lies && !_layBefore)
        {
            Rests.Add(new Rest(Now, 0, bars, bars, false));
            if (creature)
            {
                Wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{Now:0.0}: lies down with a creature in sight"));
            }
        }
        else if (_posture.Lies || _layBefore)
        {
            Rests[^1] = Rests[^1] with { Seconds = Now - Rests[^1].At, To = bars, Cut = creature };
        }

        _layBefore = _posture.Lies;
    }

    public readonly record struct Bars(double Stamina, double Health);

    public readonly record struct Rest(double At, double Seconds, Bars From, Bars To, bool Cut);
}
