using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// Her settings file's <c>DROP</c> words in play (docs/session.md section 220, "Items in play"): at the known state's safe point (present, no trip, death or spend in flight, at home or on the ground, no hostile in reach) every item
/// the file marks DROP that no guard keeps (<see cref="AutopilotItemDropRule"/>) is dropped where she stands, one at a time, check, act, check (<see cref="ItemDropRun"/>). A hostile in reach ends the run; what is left waits for the
/// next safe point.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The least time between two reads of the pack for drops (Lifestone's own: the known state comes every frame between moves, and the pack changes only by loot, a trip or a cast).</summary>
    internal const double ItemDropReadSeconds = 10;

    private ItemDropRun? _itemDrops;
    private double _itemDropReadAt = double.NegativeInfinity;
    private readonly HashSet<string> _itemDropSaid = new(StringComparer.Ordinal); // each guard's refusal and each kept school, logged once a run
    private readonly List<uint> _itemDropScratch = [];

    /// <summary>The drops running now, or null (the tests).</summary>
    internal ItemDropRun? ItemDropsRunning => _itemDrops;

    /// <summary>
    /// The known state's safe point: <see cref="ScenarioStatus.Running"/> while a drop runs, else null (the known state decides). A new run is planned at most once every <see cref="ItemDropReadSeconds"/>.
    /// </summary>
    private ScenarioStatus? ItemDropsAtKnownState(IGameSessionView session)
    {
        if (_options.GroundRules?.Settings is not { } settings || settings.Items.Count == 0)
        {
            return null;
        }

        if (_itemDrops is null)
        {
            if (_clock - _itemDropReadAt < ItemDropReadSeconds)
            {
                return null;
            }

            _itemDropReadAt = _clock;
            var plan = ItemDropPlan(session.State, settings);
            if (plan.Count == 0)
            {
                return null;
            }

            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"items: {plan.Count} item(s) her settings file ({_options.GroundRules!.File}) marks DROP are dropped where she stands: {string.Join(", ", plan.Select(p => $"'{p.Name}' x{p.Stack} 0x{p.Guid:X8}"))}"));
            _itemDrops = new ItemDropRun(plan);
        }

        return ItemDropStep(session);
    }

    /// <summary>The owner's hold on an item she holds, read by name: its pin, else its weenie's keep (docs/instructions.md section 4); null when neither.</summary>
    private static string? ItemDropOwnerHold(GameState state, uint guid) =>
        Wardrobe.For(state).IsPinned(guid) ? AutopilotItemDropRule.Pinned
        : state.Objects.TryGet(guid, out var o) && OrderKeeps.For(state).ReasonOf(o.Weenie.WeenieClassId) is not null ? AutopilotItemDropRule.Kept
        : null;

    /// <summary>One frame of the drops: a hostile in reach ends the run (the rest wait); else one step, check, act, check, and at its end each item is said on the screen.</summary>
    private ScenarioStatus? ItemDropStep(IGameSessionView session)
    {
        var run = _itemDrops!;
        if (_hostiles?.InReach(_clock, out _) == true)
        {
            _itemDrops = null;
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"items: a hostile came in reach after {run.Gone.Count} drop(s): the rest stay in her packs until the next safe point"));
            return null;
        }

        var inventory = session.State.Self.Inventory;
        foreach (var line in run.Step(_clock, inventory.Contains, g => session.Actions.Drop(g, ActionSource.Automation), g => ItemDropOwnerHold(session.State, g)))
        {
            _log.Info(LogCategory, line);
        }

        foreach (var thing in run.Gone.Skip(_itemDropTold))
        {
            _story.Add(_clock, AutopilotPlain.ItemDropped(thing.Name, thing.Stack));
        }

        _itemDropTold = run.Gone.Count;
        if (run.State != ItemDropState.Done)
        {
            return ScenarioStatus.Running;
        }

        foreach (var (thing, token) in run.Left.Where(l => l.Token == ItemDropRun.Refused))
        {
            _log.Warn(LogCategory, $"items: '{thing.Name}' 0x{thing.Guid:X8} stays in her packs: the drop and its recovery left it held ({token})");
            _story.Add(_clock, AutopilotPlain.ItemDropFailed(thing.Name));
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"items: check after: {run.Gone.Count} dropped, {run.Left.Count} left"));
        (_itemDrops, _itemDropTold) = (null, 0);
        return null;
    }

    private int _itemDropTold;

    /// <summary>The items to drop now, in pack order; each guard's refusal and each kept school is logged once.</summary>
    private List<PackThing> ItemDropPlan(GameState state, AutopilotSettings settings)
    {
        var facts = ItemDropFactsOf(state);
        var plan = new List<PackThing>();
        if (facts is null)
        {
            return plan; // the pack is not read yet
        }

        foreach (var thing in PackThings(state))
        {
            if (AutopilotItemDropRule.Judge(thing, settings, facts) is not { } verdict)
            {
                continue;
            }

            if (verdict.Drop)
            {
                plan.Add(thing);
                continue;
            }

            var key = verdict.Token == AutopilotItemDropRule.FocusMissing ? verdict.Token + ":" + facts.KeptFor[thing.Wcid] : verdict.Token + ":" + thing.Name;
            if (_itemDropSaid.Add(key))
            {
                var refused = AutopilotItemDropRule.Refusals.Contains(verdict.Token!);
                _log.Warn(LogCategory, $"items: '{thing.Name}' {(refused ? "is marked DROP in her settings file and the word is refused" : "is kept for now though her settings file marks it DROP")}: {verdict.Token}: {verdict.Why}");
                if (verdict.Token == AutopilotItemDropRule.FocusMissing)
                {
                    _story.Add(_clock, AutopilotPlain.ComponentsKeptForFocus(facts.KeptFor[thing.Wcid]));
                }
            }
        }

        return plan;
    }

    /// <summary>Every item she holds: worn and wielded, the main pack, the side packs and what is in them.</summary>
    private static IEnumerable<PackThing> PackThings(GameState state)
    {
        var inventory = state.Self.Inventory;
        foreach (var e in inventory.Equipped)
        {
            if (Thing(state, e.Guid, worn: true) is { } t)
            {
                yield return t;
            }
        }

        foreach (var e in inventory.Pack.Concat(inventory.SidePacks).Concat(inventory.SidePacks.SelectMany(p => inventory.ItemsIn(p.Guid))).ToArray())
        {
            if (Thing(state, e.Guid, worn: false) is { } t)
            {
                yield return t;
            }
        }
    }

    private static PackThing? Thing(GameState state, uint guid, bool worn) =>
        state.Objects.TryGet(guid, out var o) ? new PackThing(guid, o.Weenie.WeenieClassId, o.Name, o.Weenie.StackSize ?? 1, worn) : null;

    /// <summary>
    /// The guards' facts now, or null while the pack's lists are not in: the foci, the ground's stock lines, and for each school her book casts whose focus she lacks, the components the account's full formula of that school's spells
    /// burns (<see cref="AccountFormula.Counts(SpellInfo, bool, string)"/>). With the book unread, or no account name to read the formula by, every component is kept, said why.
    /// </summary>
    private ItemDropFacts? ItemDropFactsOf(GameState state)
    {
        if (AccountFormula.FociHeld(state, _itemDropScratch) is not { } held)
        {
            return null;
        }

        var stock = SupplyLines.Home(state, _ground).Select(l => l.Wcid).Concat(SupplyLines.Town(state, _ground).Select(l => l.Wcid)).ToHashSet();
        var foci = GearKit.MageFociWcids.ToHashSet();
        var keptFor = new Dictionary<uint, string>();
        string? all = null;
        var book = state.Self.Spellbook;
        if (!book.IsKnown)
        {
            all = "her spellbook is not read yet, so which school she casts without its focus is not known: every component is kept";
        }
        else
        {
            var account = FormulaAccountName;
            foreach (var id in book.Spells.Keys)
            {
                if (!_context.Spells.TryGetValue(id, out var info) || AccountFormula.Bit(info.School) == 0 || AccountFormula.MaskHolds(held, info.School))
                {
                    continue;
                }

                if (string.IsNullOrEmpty(account))
                {
                    all = $"she casts {SchoolName(info.School)} without its focus, and the account's formula cannot be read without the account's name: every component is kept";
                    break;
                }

                foreach (var component in AccountFormula.Counts(info, false, account).Keys)
                {
                    if (ComponentWeenies.TryGetByComponent(component, out var weenie))
                    {
                        keptFor.TryAdd(weenie.Wcid, SchoolName(info.School));
                    }
                }
            }
        }

        return new ItemDropFacts(foci, stock, _ground.Name, keptFor, all, g => ItemDropOwnerHold(state, g))
        {
            TempleHerbsPending = _context.QuestTimersInUse.TempleHerbsPending,
        };
    }

    /// <summary>A school in a player's words.</summary>
    internal static string SchoolName(MagicSchool school) => school switch
    {
        MagicSchool.CreatureEnchantment => "Creature Enchantment",
        MagicSchool.ItemEnchantment => "Item Enchantment",
        MagicSchool.LifeMagic => "Life Magic",
        MagicSchool.WarMagic => "War Magic",
        _ => school.ToString(),
    };
}
