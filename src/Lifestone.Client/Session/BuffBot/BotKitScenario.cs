using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>
/// M6 item 17 R2 (m6-plan.md section 3.3, D143): the real buff bot's kit, in the world, after a <see cref="LoginScenario"/> that found or created Koji with <see cref="BotKit.Intent"/>. Check, act, check: it reads the bot into a
/// <see cref="BotKitSnapshot"/>, sends the one step <see cref="BotKitSteps.Next"/> names, waits for that step's outcome, and reads again; anything but a confirmed outcome fails the run by the step's name. A step that the next read still
/// asks for is sent again only for an item (the <c>item</c> verb makes one stack at a time, at most the weenie's most); any other repeat is a loud failure, never a loop. A precondition the read model has not caught up with is waited
/// for <see cref="SettleSeconds"/> on the session clock. Every step and the end's numbers go to the log (the owner's log-everything rule).
/// </summary>
public sealed class BotKitScenario : IScenario
{
    /// <summary>The scenario's token (<c>--scenario=bot-create</c>'s play).</summary>
    public const string ScenarioName = "bot-kit";

    /// <summary>The log category.</summary>
    public const string LogCategory = "bot-kit";

    /// <summary>How long a step's effect may take to reach the read model, in seconds on the session clock.</summary>
    public const double SettleSeconds = 15;

    /// <summary>The item requests one line may take (each a stack): the pyreals' 50,000 at 25,000 a stack take two, so more is a fault.</summary>
    public const int MaxSpawnsPerLine = 8;

    private readonly BotKitPlan _plan;
    private readonly XpTableData _xp;
    private readonly ILogSink _log;
    private readonly IReadOnlySet<uint>? _banked;
    private readonly ReasonTimer _wait = new(SettleSeconds);
    private readonly Dictionary<uint, int> _spawns = [];
    private BotKitStep? _sent;
    private ActionHandle? _handle;
    private BotTieRun? _tie;
    private (uint One, uint Two)? _ties;

    /// <summary>A kit scenario.</summary>
    /// <param name="plan">The kit (<see cref="BotKit.Plan"/>).</param>
    /// <param name="xp">The dat's XpTable.</param>
    /// <param name="log">Where it logs.</param>
    /// <param name="banked">The items the bank's notebook holds (they stay in the main pack), or null when the host has no notebook to read (logged loudly: every main-pack item then counts as the bot's own).</param>
    public BotKitScenario(BotKitPlan plan, XpTableData xp, ILogSink log, IReadOnlySet<uint>? banked = null)
    {
        _plan = plan ?? throw new ArgumentNullException(nameof(plan));
        _xp = xp ?? throw new ArgumentNullException(nameof(xp));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _banked = banked;
    }

    /// <inheritdoc/>
    public string Name => ScenarioName;

    /// <summary>Teach missing kit spells to an existing bot and leave all other kit steps alone.</summary>
    public bool SpellsOnly { get; init; }

    /// <inheritdoc/>
    public string Stage { get; private set; } = "start";

    /// <inheritdoc/>
    public string? Failure { get; private set; }

    /// <inheritdoc/>
    public double? WhereMaxMetres => null;

    /// <inheritdoc/>
    public long Unmatched => 0;

    /// <summary>The steps sent, in order.</summary>
    public IReadOnlyList<string> Sent => _sentLabels;

    private readonly List<string> _sentLabels = [];

    /// <inheritdoc/>
    public ScenarioStatus Step(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (Stage == "start")
        {
            _log.Info(LogCategory, _plan.Describe());
            if (!SpellsOnly && _banked is null)
            {
                _log.Warn(LogCategory, "no bank notebook was handed to the kit: every item in the main pack counts as the bot's own and goes to its side pack (the headless host hands it the notebook's items: Program.BankedItems)");
            }

            Stage = "kit";
        }

        if (_tie is { } tie)
        {
            if (tie.Step(session, now))
            {
                Stage = tie.Stage;
                return ScenarioStatus.Running;
            }

            _tie = null;
            if (tie.Failure is { } failure)
            {
                return Fail(failure);
            }

            _ties = tie.Ties;
            _wait.Reset();
        }

        if (_handle is { } handle)
        {
            if (handle.Outcome is not { } outcome)
            {
                return ScenarioStatus.Running;
            }

            _handle = null;
            if (outcome.Kind != ActionOutcomeKind.Confirmed)
            {
                return Fail($"{_sent!.Label}: {outcome.Kind}{(outcome.Detail is null ? string.Empty : " (" + outcome.Detail + ")")}");
            }

            _log.Info(LogCategory, _sent!.Label + ": confirmed" + (outcome.Detail is null ? string.Empty : " (" + outcome.Detail + ")"));
            if (_sent.Kind == BotKitStepKind.ReadTies)
            {
                if (handle is not ToolHandle<PortalResult> { Result: { } ties })
                {
                    return Fail(_sent.Label + ": confirmed with no ties");
                }

                _ties = (ties.TieOne, ties.TieTwo);
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"its portal ties: Primary {ties.TieOne}, Secondary {ties.TieTwo}"));
            }

            _wait.Reset();
        }

        var q = session.State.Self.Qualities;
        if (!q.IsKnown || !session.State.Self.Inventory.IsKnown)
        {
            return Waiting(session, "the player description or the inventory has not arrived");
        }

        var snapshot = Read(session.State);
        var next = SpellsOnly ? BotKitSteps.SpellsOnly(_plan, snapshot) : BotKitSteps.Next(_plan, _xp, snapshot);
        switch (next.Kind)
        {
            case BotKitStepKind.Done:
                _log.Info(LogCategory, next.Label + "; " + Numbers(session.State));
                Stage = "done";
                return ScenarioStatus.Succeeded;
            case BotKitStepKind.Fault:
                return Fail(next.Label);
        }

        if (_sent is { } before && string.Equals(before.Label, next.Label, StringComparison.Ordinal))
        {
            // The read model has not shown the last step's effect yet: wait, then fail by name.
            return Waiting(session, "the read model still asks: " + next.Label);
        }

        if (next.Kind == BotKitStepKind.Tie)
        {
            _tie = new BotTieRun(next.Portal!, _log, LogCategory);
            _sent = next;
            _sentLabels.Add(next.Label);
            _log.Info(LogCategory, next.Label);
            Stage = _tie.Stage;
            return ScenarioStatus.Running;
        }

        if (next.Kind == BotKitStepKind.Spawn)
        {
            var n = _spawns[next.Wcid] = _spawns.GetValueOrDefault(next.Wcid) + 1;
            if (n > MaxSpawnsPerLine)
            {
                return Fail(string.Create(CultureInfo.InvariantCulture, $"item {next.Wcid}: {MaxSpawnsPerLine} requests did not bring the line to its count ({next.Label})"));
            }
        }

        return Send(session, next);
    }

    private ScenarioStatus Send(IGameSessionView session, BotKitStep step)
    {
        var tools = session.Tools;
        var actions = session.Actions;
        ActionHandle handle = step.Kind switch
        {
            BotKitStepKind.Xp => tools.AddXp(step.Amount, ActionSource.Host),
            BotKitStepKind.Raise => step.Raise!.Kind switch
            {
                BotRaiseKind.Attribute => actions.RaiseAttribute(step.Raise.Id, checked((uint)step.Amount), ActionSource.Host),
                BotRaiseKind.Vital => actions.RaiseVital(step.Raise.Id, checked((uint)step.Amount), ActionSource.Host),
                _ => actions.RaiseSkill(step.Raise.Id, checked((uint)step.Amount), ActionSource.Host),
            },
            BotKitStepKind.Train => actions.TrainSkill(step.Train!.Skill, step.Train.Cost, ActionSource.Host),
            BotKitStepKind.ReadTies => tools.ReadPortalTies(ActionSource.Host),
            BotKitStepKind.Learn => tools.LearnSpells(step.Spells!, ActionSource.Host),
            BotKitStepKind.Spawn => tools.SpawnItem(step.Wcid, checked((int)Math.Min(step.Amount, int.MaxValue)), ActionSource.Host),
            BotKitStepKind.Wield => actions.Wield(step.Item, (EquipMask)step.Mask, ActionSource.Host),
            BotKitStepKind.Pack => actions.MoveToPack(step.Item, step.Container, 0, ActionSource.Host),
            BotKitStepKind.Merge => actions.MergeStack(step.Item, step.Container, checked((int)step.Amount), ActionSource.Host),
            BotKitStepKind.AllowGive => actions.SetCharacterOptions(step.Mask, session.State.Self.Qualities.CharacterOptions2, ActionSource.Host),
            _ => throw new InvalidOperationException("TODO(m6-bot-kit-step): no action for " + step.Kind),
        };
        _sent = step;
        _handle = handle;
        _sentLabels.Add(step.Label);
        _wait.Reset();
        _log.Info(LogCategory, step.Label);
        Stage = step.Kind.ToString().ToLowerInvariant();
        return ScenarioStatus.Running;
    }

    /// <summary>The bot as the read model holds it (<see cref="BotKitSnapshot"/>).</summary>
    /// <param name="state">The session's read model.</param>
    public BotKitSnapshot Read(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var q = state.Self.Qualities;
        var stats = new Dictionary<(BotRaiseKind, uint), BotStat>();
        foreach (var r in _plan.Raises)
        {
            switch (r.Kind)
            {
                case BotRaiseKind.Attribute when q.TryGetAttribute(r.Id, out var a):
                    stats[(r.Kind, r.Id)] = new BotStat((int)a.Ranks, a.Experience, false);
                    break;
                case BotRaiseKind.Vital when q.TryGetVital(r.Id, out var v):
                    stats[(r.Kind, r.Id)] = new BotStat((int)v.Ranks, v.Experience, false);
                    break;
                case BotRaiseKind.Skill when q.TryGetSkill(r.Id, out var s):
                    stats[(r.Kind, r.Id)] = new BotStat(s.Ranks, s.Experience, s.AdvancementClass < HeadlessCharacter.TrainedSkill);
                    break;
            }
        }

        return new BotKitSnapshot(state.Self.Guid, q.AvailableExperience, stats, state.Self.Spellbook.Spells.Keys.ToHashSet(), Held(state), q.CharacterOptions1, _banked, q.AvailableSkillCredits, _ties);
    }

    /// <summary>Everything the bot holds as the read model has it: the main pack (its side packs and foci too), each side pack's items, and what it wears. A side pack's item slots are its ItemsCapacity as the server described it.</summary>
    /// <param name="state">The session's read model.</param>
    public static IReadOnlyList<BotHeld> Held(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var inv = state.Self.Inventory;
        var held = new List<BotHeld>();
        void Add(uint guid, uint container, bool wielded, bool sidePack = false, bool holdsItems = false)
        {
            if (state.Objects.TryGet(guid, out var o))
            {
                var capacity = holdsItems && o.Weenie.ItemsCapacity is { } slots ? (int)slots : 0;
                held.Add(new BotHeld(guid, o.Weenie.WeenieClassId, o.Weenie.StackSize is { } st and > 0 ? st : 1, wielded, container, o.Weenie.ValidLocations ?? 0, sidePack, o.Weenie.MaxStackSize ?? 0, capacity));
            }
        }

        foreach (var e in inv.Pack)
        {
            Add(e.Guid, state.Self.Guid, false);
        }

        foreach (var pack in inv.SidePacks)
        {
            Add(pack.Guid, state.Self.Guid, false, sidePack: true, holdsItems: pack.ContainerType == ContainerTypeContainer);
            foreach (var e in inv.ItemsIn(pack.Guid))
            {
                Add(e.Guid, pack.Guid, false);
            }
        }

        foreach (var e in inv.Equipped)
        {
            Add(e.Guid, 0, true);
        }

        return held;
    }

    // ACE's ContainerType 1: a container (a side pack); 2 is a focus, which holds nothing (InventoryEntry, the server's ContentProfile).
    private const uint ContainerTypeContainer = 1;

    private static string Numbers(GameState state)
    {
        var q = state.Self.Qualities;
        string Skill(uint id) => q.TryGetSkill(id, out var s) ? string.Create(CultureInfo.InvariantCulture, $"{MageTemplate.SkillName(id)} ranks {s.Ranks} class {s.AdvancementClass}") : MageTemplate.SkillName(id) + " unread";
        var strength = q.TryGetAttribute(MageTemplate.Strength, out var a) ? string.Create(CultureInfo.InvariantCulture, $"Strength ranks {a.Ranks}") : "Strength unread";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"level {q.Level}; {strength}; {Skill(MageTemplate.CreatureEnchantment)}; {Skill(MageTemplate.LifeMagic)}; {Skill(MageTemplate.ManaConversion)}; {Skill(MageTemplate.ItemEnchantment)}; spells {state.Self.Spellbook.Count}; unspent experience {q.AvailableExperience:N0}; options1 0x{q.CharacterOptions1:X8}");
    }

    private ScenarioStatus Waiting(IGameSessionView session, string reason) =>
        _wait.Expired(session.Clock.Now, reason)
            ? Fail(string.Create(CultureInfo.InvariantCulture, $"still waiting after {SettleSeconds:0.#} s: {reason}"))
            : ScenarioStatus.Running;

    private ScenarioStatus Fail(string why)
    {
        Failure = "bot kit: " + why;
        _log.Error(LogCategory, Failure);
        Stage = "failed";
        return ScenarioStatus.Failed;
    }
}
