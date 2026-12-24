using System.Globalization;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>The salvage window as her salvage drives it, with a person's own presses. The play host gives the retail window; without one the step sends the salvage itself.</summary>
public interface ISalvageWindow
{
    /// <summary>Opens the window on the tool, as a use of it does. False when it cannot.</summary>
    bool Open(uint tool);

    /// <summary>True while the window shows the tool.</summary>
    bool IsOpen(uint tool);

    /// <summary>Lists an item, as a drag onto the window does.</summary>
    void Add(uint item);

    /// <summary>Presses Salvage. Null when the window had nothing to send.</summary>
    ActionHandle? Press();

    /// <summary>Closes the window.</summary>
    void Close();
}

/// <summary>Where a press of the salvage window stands.</summary>
public enum SalvageRunState : byte
{
    /// <summary>Under way: step it again.</summary>
    Running,

    /// <summary>The listed items are gone from her packs and the new bag is read.</summary>
    Done,

    /// <summary>The server took none, or not all, after the retry: salvage is set aside for a buff cycle.</summary>
    Failed,
}

/// <summary>
/// One press of the salvage window, check, act, check (docs/session.md, "Salvage"): the fight's lull, the known state and the town visit all run this one step. Its caller has checked that the moment is safe.
/// </summary>
public sealed class SalvageRun
{
    /// <summary>The least time between two reads of the pack for salvage (Lifestone's own: the pack changes only by loot, a trip or a press).</summary>
    public const double ReadSeconds = 10;

    /// <summary>How long the listed items stay in the window before the press, so a person sees them.</summary>
    public const double ShowSeconds = 1;

    /// <summary>The seconds the window is waited for.</summary>
    public const double OpenSeconds = 2;

    /// <summary>The seconds the items are waited out of her packs, and the new bag in (Lifestone's own: a salvage answers in one round trip).</summary>
    public const double AnswerSeconds = 5;

    /// <summary>The presses of one run: the first and one retry.</summary>
    public const int Tries = 2;

    private readonly SalvageGoals _goals;
    private readonly SalvagePress _press;
    private readonly uint _tool;
    private readonly Action<string, bool> _log;
    private readonly List<uint> _listed;
    private readonly int _unitsBefore;
    private Stage _stage;
    private double _until;
    private ActionHandle? _handle;
    private int _tries;
    private readonly HashSet<uint> _sent = [];

    private SalvageRun(SalvageGoals goals, SalvagePress press, uint tool, int unitsBefore, Action<string, bool> log)
    {
        (_goals, _press, _tool, _unitsBefore, _log) = (goals, press, tool, unitsBefore, log);
        _listed = [.. press.Listed];
    }

    private enum Stage
    {
        Press,
        Opening,
        Showing,
        Waiting,
    }

    /// <summary>Where the run stands.</summary>
    public SalvageRunState State { get; private set; }

    /// <summary>The material it salvages.</summary>
    public SalvageMaterial Material => _press.Material;

    /// <summary>
    /// The items she would salvage now: held, of a material she is short of at or over its workmanship, and on a sale row that salvage takes over (<see cref="SaleVerdict.Of"/>). In report mode: those the sale would sell.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="ground">The ground, for the sale's context.</param>
    public static IReadOnlyList<uint> Candidates(GameState state, HuntingGround ground) => Candidates(state, ground, null);

    internal static IReadOnlyList<uint> Candidates(GameState state, HuntingGround ground, Action<string>? audit, IReadOnlySet<uint>? fieldReleases = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        var goals = SalvageGoals.For(state);
        var found = new List<uint>();
        SaleContext? book = null;
        SaleContext? reviewed = null;
        foreach (var (guid, item, inSidePack) in SaleVerdict.Read(state))
        {
            if (!goals.TakesHeld(state, item))
            {
                continue;
            }

            var answer = SaleVerdict.Of(guid, item, inSidePack, book ??= SaleDesk.For(state).BookOn(ground));
            if (goals.Acting && fieldReleases?.Contains(guid) == true
                && answer.Rule is SaleVerdict.OutfitHeldRule or "gear-review" or "kept-aside-match" or "kept-aside-noted"
                && book.GearKeep(guid) is null && book.OutfitHolds(guid) is null
                && !book.Packs.Rotation.Contains(guid) && !book.LeatherKeeps(guid, item.Weenie.WeenieClassId))
            {
                // Only replace the provisional gear review. Re-run the whole verdict so a
                // live quest, pin, order, vendor guard or other protection still wins.
                reviewed ??= book with { GearKeep = static _ => new GearKeepAnswer(false, "the field outfit review released it") };
                var checkedAnswer = SaleVerdict.Of(guid, item, inSidePack, reviewed);
                if (checkedAnswer.Rule == SalvageGoals.HeldRow)
                {
                    audit?.Invoke(FormattableString.Invariant($"salvage: field outfit review released '{item.Name}' 0x{guid:X8} from {answer.Rule}"));
                    answer = checkedAnswer;
                }
            }
            if (goals.Acting && audit is not null)
            {
                goals.Ledger.Held(guid, item, answer.Rule, audit);
            }

            if (goals.Acting ? answer.Rule == SalvageGoals.HeldRow : answer.Action == PackAction.Sell)
            {
                found.Add(guid);
            }
        }

        return found;
    }

    /// <summary>
    /// The next press for her pack, or null: salvage watching, something to salvage, her Ust held. In report mode it says what it would press, once an item, and returns null.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="clock">The session's clock.</param>
    /// <param name="log">The line, and true for a warning.</param>
    /// <param name="now">True to read the pack now, whatever <see cref="ReadSeconds"/> says.</param>
    public static SalvageRun? Begin(GameState state, HuntingGround ground, double clock, Action<string, bool> log, bool now = false) =>
        Begin(state, ground, clock, log, null, now);

    internal static SalvageRun? Begin(GameState state, HuntingGround ground, double clock, Action<string, bool> log, IReadOnlySet<uint>? fieldReleases, bool now = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(log);
        var goals = SalvageGoals.For(state);
        if (now ? !goals.Watching || clock < goals.RetryAt : !goals.Due(clock))
        {
            return null;
        }

        goals.ReadAt = clock;
        var candidates = Candidates(state, ground, line => log(line, false), fieldReleases);
        if (candidates.Count == 0)
        {
            return null;
        }

        if (!goals.Acting)
        {
            // Nothing is salvaged, so the first material's items stay: each material is named by itself.
            foreach (var ofOne in candidates.GroupBy(g =>
            {
                if (!state.Objects.TryGet(g, out var o)) return (0u, false);
                var material = SalvageRules.MaterialOf(o);
                return (material, goals.Wants.GetValueOrDefault(material)?.LowerBags > 0 && o.Weenie.Workmanship < 8);
            }))
            {
                if (goals.NextPress(state, [.. ofOne]) is { } would && would.Items.Count(goals.Reported.Add) > 0)
                {
                    log(PressLine(state, would) + " (salvage = report: nothing is salvaged)", false);
                }
            }

            return null;
        }

        if (goals.NextPress(state, candidates) is not { } press)
        {
            return null;
        }

        var line = PressLine(state, press);

        var tool = SalvageGoals.HeldUst(state);
        if (tool == 0)
        {
            return null; // the salvage rows keep nothing without the Ust; the next vendor stop buys one
        }

        log(line, false);
        return new SalvageRun(goals, press, tool, BagUnitsHeld(state, press), log);
    }

    /// <summary>Leaves the run where it stands, the window closed (a hostile came): a press already sent still lands, and the next read sees what is left.</summary>
    public void Abort() => _goals.Window?.Close();

    /// <summary>One frame of the run.</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session's clock.</param>
    public SalvageRunState Step(IGameSessionView session, double clock)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (State != SalvageRunState.Running)
        {
            return State;
        }

        var inventory = session.State.Self.Inventory;
        _listed.RemoveAll(g => !inventory.Contains(g));
        switch (_stage)
        {
            case Stage.Press:
                if (_listed.Count == 0)
                {
                    return Finish(session.State);
                }

                _tries++;
                if (_goals.Window is { } opening && opening.Open(_tool))
                {
                    _stage = Stage.Opening;
                    _until = clock + OpenSeconds;
                }
                else
                {
                    Send(session, clock);
                }

                return State;

            case Stage.Opening:
                if (_goals.Window is { } window && window.IsOpen(_tool))
                {
                    for (var i = _listed.Count - 1; i >= 0; i--)
                    {
                        window.Add(_listed[i]); // the window sends from the last listed to the first, and the part bags must go first
                    }

                    _stage = Stage.Showing;
                    _until = clock + ShowSeconds;
                }
                else if (clock > _until)
                {
                    _log("salvage: the salvage window did not open: the salvage is sent without it", true);
                    Send(session, clock);
                }

                return State;

            case Stage.Showing:
                if (clock < _until)
                {
                    return State;
                }

                _handle = _goals.Window?.Press();
                if (_handle is not null)
                {
                    _sent.UnionWith(_listed);
                }
                if (_handle is null)
                {
                    _log("salvage: the salvage window had nothing to press: the salvage is sent without it", true);
                    _goals.Window?.Close();
                    Send(session, clock);
                }
                else
                {
                    _stage = Stage.Waiting;
                    _until = clock + AnswerSeconds;
                }

                return State;

            default:
                if (_listed.Count == 0)
                {
                    // ACE tells of the items' removal before it sends the new bag (its UI queue goes before its Smartbox queue), so the bag is waited for.
                    if (BagUnitsHeld(session.State, _press) <= _unitsBefore)
                    {
                        if (clock <= _until)
                        {
                            return State;
                        }

                        _log(string.Create(CultureInfo.InvariantCulture, $"salvage: check after: the listed items are gone but no new {_press.Material.Name} bag is read after {AnswerSeconds:0} s"), true);
                    }

                    return Finish(session.State);
                }

                if (_handle is not { Outcome.Succeeded: false } && clock <= _until)
                {
                    return State;
                }

                var answer = _handle?.Outcome is { } o ? o.Kind + " " + o.Detail : "no answer";
                if (_tries < Tries)
                {
                    _log(string.Create(CultureInfo.InvariantCulture, $"salvage: check after: {_listed.Count} listed item(s) still held ({answer}): pressed once more"), true);
                    _stage = Stage.Press;
                    return State;
                }

                _goals.Window?.Close();
                _goals.RetryAt = clock + SetAsides.CycleSeconds;
                _log(string.Create(CultureInfo.InvariantCulture, $"autopilot set-aside: salvage: {_listed.Count} listed item(s) still held after {Tries} presses ({answer}): salvage waits one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds)"), true);
                ArmourSetMemory.For(session.State).Say(AutopilotPlain.SalvageFailed(_press.Material.Name));
                return State = SalvageRunState.Failed;
        }
    }

    private static int BagUnitsHeld(GameState state, SalvagePress press) => SalvageGoals.HeldBags(state, press.Material.Id, press.Band).Sum(b => b.Units);

    private static string PressLine(GameState state, SalvagePress press)
    {
        var what = string.Join(", ", press.Listed.Select(g => Describe(state, g)));
        var full = SalvageGoals.FullBags(state, press.Material.Id, press.Band);
        return string.Create(CultureInfo.InvariantCulture, $"salvage: {press.Band.Label(press.Material.Name)}: {full} of {press.Band.Target} full bags held, banked or stored; {press.Items.Count} item(s) and {press.PartBags.Count} part bag(s) give at least {press.Units} units at her Salvaging {SalvageMaterials.SkillOf(state.Self.Qualities)}: {what}");
    }

    private static string Describe(GameState state, uint guid) =>
        state.Objects.TryGet(guid, out var o)
            ? string.Create(CultureInfo.InvariantCulture, $"'{o.Name}' 0x{guid:X8} (workmanship {o.Weenie.Workmanship ?? 0:0.##}{((o.ItemType & SalvageRules.TinkeringMaterialType) != 0 ? $", {o.Weenie.Structure ?? 0} units" : string.Empty)})")
            : string.Create(CultureInfo.InvariantCulture, $"0x{guid:X8}");

    private void Send(IGameSessionView session, double clock)
    {
        _sent.UnionWith(_listed);
        _handle = session.Actions.Salvage(_tool, [.. _listed], ActionSource.Automation);
        _stage = Stage.Waiting;
        _until = clock + AnswerSeconds;
    }

    private SalvageRunState Finish(GameState state)
    {
        _goals.Window?.Close();
        _goals.ReadAt = double.NegativeInfinity; // another material may be waiting
        var material = _press.Material;
        var gained = BagUnitsHeld(state, _press) > _unitsBefore;
        var confirmed = 0;
        foreach (var guid in _press.Items)
        {
            var ok = gained && _sent.Contains(guid);
            _goals.Ledger.Record(guid, ok ? "salvaged" : "unconfirmed", ok ? "bag-gain" : "no-proof", line => _log(line, false));
            if (ok)
            {
                confirmed++;
            }
        }

        if (confirmed == 0)
        {
            return State = SalvageRunState.Done;
        }

        var bags = SalvageGoals.HeldBags(state, material.Id, _press.Band);
        var full = SalvageGoals.FullBags(state, material.Id, _press.Band);
        var part = bags.Where(b => b.Units < SalvageMaterials.BagUnits).Sum(b => b.Units);
        var want = _press.Band.Target;
        var label = _press.Band.Label(material.Name);
        _log(string.Create(CultureInfo.InvariantCulture, $"salvage: check after: the {_press.Items.Count} item(s) are gone; {label}: {full} of {want} full bags held, banked or stored, {part} units in part bags (bags in her packs: {string.Join(", ", bags.Select(b => b.Units))})"), false);
        ArmourSetMemory.For(state).Say(AutopilotPlain.Salvaged(label, confirmed, full, want, part));
        return State = SalvageRunState.Done;
    }
}
