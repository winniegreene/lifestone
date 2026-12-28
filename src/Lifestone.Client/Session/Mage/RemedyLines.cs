using System.Globalization;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The supply lines of the kits and the drinks a role carries (<see cref="CharacterRole.Remedies"/>), which <see cref="LogisticsCounters"/> holds after its ground's own: one line a kind, in the ware <see cref="RemedyPick"/> chooses at each
/// counted check. What the pack holds of a kind counts whatever the ware, so a kit out of a corpse stands in for one from the shop. docs/hazzard.md, "What he carries".
/// </summary>
/// <param name="ground">The ground, whose home town's healers sell them.</param>
/// <param name="role">The role's figures.</param>
public sealed class RemedyLines(HuntingGround ground, RoleRemedies role)
{
    /// <summary>The sale leaves what this many trips would buy: a kit sold today and bought again at the next trip costs him the healer's two rates.</summary>
    public const int TripsKept = 2;

    /// <summary>The kinds, in the order the purse is spent on them.</summary>
    public static IReadOnlyList<RemedyKind> Kinds { get; } = [RemedyKind.Kit, RemedyKind.Stamina, RemedyKind.Health];

    private readonly long[] _amount = new long[Kinds.Count];
    private readonly RemedyChoice?[] _choices = new RemedyChoice?[Kinds.Count];
    private RemedyBuyer _him;
    private int _himKey;
    private SupplyUse? _record;

    /// <summary>His use an hour as the last count read it; zero before his visits measured any.</summary>
    public RemedyUseAnHour Measured { get; private set; }

    /// <summary>True once a visit measured what he uses. The use of the last ground sizes the stock on a new one, until a visit measures that.</summary>
    public bool IsMeasured => _record is not null;

    private bool IsMeasuredHere => _record?.Ground == ground.Key;

    /// <summary>A number that changes with a ware or a count of a line.</summary>
    public int Version { get; private set; }

    private int _said;

    /// <summary>
    /// The words of <see cref="Why"/> when a ware or a count changed since they were last asked for, else none: whoever asks logs them. The first time they begin with the open figure, which is <c>Loud</c>.
    /// </summary>
    public IReadOnlyList<(string Text, bool Loud)> News()
    {
        if (_said == Version)
        {
            return [];
        }

        var first = _said == 0;
        _said = Version;
        var why = Why().Select(w => (w, false));
        return first ? [(role.FloorTodo, true), .. why] : [.. why];
    }

    /// <summary>The choice for <paramref name="kind"/>, or null when no healer of the home town sells any.</summary>
    public RemedyChoice? Choice(RemedyKind kind) => _choices[(int)kind];

    /// <summary>The lines that keep any, as stock lines.</summary>
    public IEnumerable<StockLine> Lines => Kinds.Select(Choice).OfType<RemedyChoice>().Where(c => c.Keep > 0).Select(c => new StockLine(c.Ware.Wcid, c.Ware.Name, c.Keep, c.TripUnder, 0));

    /// <summary>What the pack holds of <paramref name="kind"/>: uses of kits, points of drinks.</summary>
    public long Amount(RemedyKind kind) => _amount[(int)kind];

    /// <summary>Begins a count of the pack.</summary>
    internal void BeginCount() => Array.Clear(_amount);

    /// <summary>Counts <paramref name="item"/> when it is a kit or a drink. Allocation-free.</summary>
    internal void Count(GameState state, WorldObject item)
    {
        if (KindOf(state, item, out var boost) is { } kind)
        {
            _amount[(int)kind] += (long)UnitsOf(state, item) * (kind == RemedyKind.Kit ? 1 : boost);
        }
    }

    /// <summary>What <paramref name="item"/> is carried for, or null. The catalog knows the common wares; for any other the server's word is read, which an appraisal brings.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="item">The item.</param>
    /// <param name="boost">What a drink of it gives back.</param>
    public static RemedyKind? KindOf(GameState state, WorldObject item, out int boost)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (HealerCatalog.Default.Ware(item.Weenie.WeenieClassId) is { } ware)
        {
            boost = ware.Boost;
            return ware.Kind;
        }

        var said = Remedies.Of(state, item);
        boost = said?.Boost ?? 0;
        return said is not { } r ? null : r.Vital switch
        {
            Remedies.Health => r.IsKit ? RemedyKind.Kit : RemedyKind.Health,
            Remedies.Stamina when !r.IsKit => RemedyKind.Stamina,
            _ => null,
        };
    }

    /// <summary>The uses left of a kit, or the drinks in a stack. A kit whose uses the server has not said yet is a new one.</summary>
    public static int UnitsOf(GameState state, WorldObject item)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(item);
        var inventory = state.Self.Inventory;
        var ware = HealerCatalog.Default.Ware(item.Weenie.WeenieClassId);
        return ware is { Kind: RemedyKind.Kit } || (item.DescriptionFlags & Remedies.HealerFlag) != 0
            ? inventory.TryGetInt(item.Guid, AppraisalIds.Structure, out var uses) ? uses : item.Weenie.Structure ?? ware?.Uses ?? 1
            : inventory.TryGetStack(item.Guid, out var size, out _) ? (int)Math.Min(size, int.MaxValue) : item.Weenie.StackSize ?? 1;
    }

    /// <summary>
    /// Chooses each kind's ware and counts on what <see cref="Count"/> read, and writes the lines that changed, from <paramref name="at"/> on. Allocation-free while nothing changes.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="share">What one trip may spend.</param>
    /// <param name="purse">All there is to spend: with nothing left that heals him, what the share does not pay may take the whole of it.</param>
    /// <param name="lines">The counters' lines.</param>
    /// <param name="profile">The same before a visit cuts one.</param>
    /// <param name="held">Their counts.</param>
    /// <param name="at">The index of the first kind's line.</param>
    /// <param name="cut">Over 0 for a line whose keep the visit's burden budget has cut (<see cref="LogisticsCounters.CutKeep"/>): its keep does not rise again in this visit.</param>
    internal void Apply(GameState state, long share, long purse, StockLine[] lines, StockLine[] profile, int[] held, int at, int[]? cut)
    {
        ReadHim(state.Self.Qualities);
        if (_him.HealthMax == 0)
        {
            return; // not described yet
        }

        ReadUse(PackRoomMemory.For(state).UseRecord);
        var caller = state.Policy.Remedies.Kits == 0 ? RemedyKind.Health : RemedyKind.Kit; // with no kits to carry the drinks are what heals him
        var changed = false;
        for (var k = 0; k < Kinds.Count; k++)
        {
            var kind = Kinds[k];
            var none = kind == caller && NoneLeft;
            var choice = Choose(kind, share);
            if (none && choice is { Paid: false })
            {
                choice = Choose(kind, purse);
            }

            _choices[(int)kind] = choice;
            var (wcid, name, keep, trip) = choice is { } c ? (c.Ware.Wcid, c.Ware.Name, c.Keep, c.TripUnder) : (0u, string.Empty, 0, 0);
            if (cut is not null && cut[at + k] > 0)
            {
                keep = Math.Min(keep, lines[at + k].Keep);
            }

            var stop = none ? trip : 0;
            held[at + k] = choice?.Held ?? 0;
            var cost = choice is { } bought ? (long)bought.Price * Math.Max(0, bought.Keep - bought.Held) : 0;
            (share, purse) = (share - cost, purse - cost);
            var line = lines[at + k];
            if (line.Wcid != wcid || line.Keep != keep || line.TripUnder != trip || line.StopUnder != stop)
            {
                lines[at + k] = new StockLine(wcid, name, keep, trip, stop);
                if (cut is null || cut[at + k] == 0)
                {
                    profile[at + k] = lines[at + k];
                }

                changed = true;
            }
        }

        if (changed)
        {
            Version++;
        }

        RemedyChoice? Choose(RemedyKind kind, long budget) => RemedyPick.Choose(kind, ground, in _him, role, state.Policy.Remedies.For(kind), _amount[(int)kind], Measured, Math.Max(0, budget), callsTrips: kind == caller || kind == RemedyKind.Stamina); // at no stamina no kit heals him
    }

    /// <summary>
    /// True when nothing is left that heals him in a fight and the fights of this ground ask for it: a visit measured that he used some here, or none has measured this ground yet. The line that calls his trips then stands under its stop
    /// line, and the trip is urgent.
    /// </summary>
    private bool NoneLeft => _amount[(int)RemedyKind.Kit] == 0 && _amount[(int)RemedyKind.Health] == 0 && (!IsMeasuredHere || Measured.KitUses > 0 || Measured.HealthPoints > 0);

    private void ReadHim(PlayerQualities q)
    {
        q.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var health);
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var stamina);
        var ranks = q.TryGetSkill(FighterTemplate.Healing, out var skill) ? skill.Ranks : 0;
        var key = HashCode.Combine(health, stamina, ranks, q.Level, q.ActiveEnchantments.IsDefault ? 0 : q.ActiveEnchantments.Length);
        if (key != _himKey) // the skill's read walks the enchantments and allocates
        {
            _himKey = key;
            _ = RecoveryRules.ReadHealingSkill(q, out var healing, out var specialised);
            _him = new RemedyBuyer(healing, specialised, health, stamina);
        }
    }

    private void ReadUse(SupplyUse? record)
    {
        if (ReferenceEquals(record, _record))
        {
            return;
        }

        _record = record;
        Measured = record is null ? default : UseOf(record);
    }

    /// <summary>The lines as the session's counters of <paramref name="ground"/> hold them, else made now from the pack, as if the purse paid for the best. Null for a role that carries none.</summary>
    public static RemedyLines? Of(GameState state, HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Policy.Role.Remedies is not { } role)
        {
            return null;
        }

        if (TripDesk.For(state).Standing(ground)?.RemedyLines is { } standing)
        {
            return standing;
        }

        var lines = new RemedyLines(ground, role);
        foreach (var (_, item, _) in SaleVerdict.Read(state))
        {
            lines.Count(state, item);
        }

        lines.Apply(state, long.MaxValue, long.MaxValue, [.. Kinds.Select(_ => new StockLine(0, string.Empty, 0, 0, 0))], new StockLine[Kinds.Count], new int[Kinds.Count], 0, null);
        return lines;
    }

    /// <summary>True for a kit or a drink on a corpse that he takes for himself: his pack holds less of its kind than a sale leaves him (<see cref="Surplus"/>).</summary>
    public bool Wants(GameState state, WorldObject item) =>
        KindOf(state, item, out _) is { } kind && Choice(kind) is { } choice && Amount(kind) < (long)TripsKept * choice.Keep * UnitOf(choice.Ware);

    /// <summary>What one of <paramref name="ware"/> comes to: a kit's uses, or what a drink gives back.</summary>
    private static int UnitOf(RemedyWare ware) => ware.Kind == RemedyKind.Kit ? ware.Uses : ware.Boost;

    /// <summary>
    /// The kits and the drinks of the pack that each line does without: from the worst of its kind on, and of two alike the emptier first, every one that leaves <see cref="TripsKept"/> times the keep in uses or points.
    /// </summary>
    public HashSet<uint> Surplus(GameState state)
    {
        var over = new HashSet<uint>();
        var held = SaleVerdict.Read(state).Select(i => (i.Guid, i.Item, Kind: KindOf(state, i.Item, out var boost), Boost: boost)).Where(i => i.Kind is not null).ToList();
        foreach (var kind in Kinds)
        {
            if (Choice(kind) is not { } choice)
            {
                continue;
            }

            var kit = kind == RemedyKind.Kit;
            var items = held.Where(i => i.Kind == kind).Select(i => (i.Guid, Amount: (long)UnitsOf(state, i.Item) * (kit ? 1 : i.Boost), Worth: WorthOf(state, i.Item))).ToList();
            var spare = items.Sum(i => i.Amount) - ((long)TripsKept * choice.Keep * UnitOf(choice.Ware));
            foreach (var (guid, amount, _) in items.OrderBy(i => i.Worth).ThenBy(i => i.Amount).ThenBy(i => i.Guid))
            {
                if (amount <= spare)
                {
                    over.Add(guid);
                    spare -= amount;
                }
            }
        }

        return over;
    }

    /// <summary>What a second of using <paramref name="item"/> gives him back, as his pick of what to heal with reads it; 0 while the server has not said what it does.</summary>
    private double WorthOf(GameState state, WorldObject item) =>
        HealerCatalog.Default.Ware(item.Weenie.WeenieClassId) is { } ware ? HealPick.Sustained(RemedyPick.UseOf(ware, in _him))
            : Remedies.Of(state, item) is { } said ? HealPick.Sustained(RemedyPick.UseOf(in said, in _him)) : 0;

    /// <summary>What <paramref name="record"/> says an hour takes of each kind. A kit's count in it is of uses (<see cref="PackRoomMemory"/>).</summary>
    public static RemedyUseAnHour UseOf(SupplyUse record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Minutes <= 0)
        {
            return default;
        }

        Span<double> sums = stackalloc double[Kinds.Count];
        foreach (var ware in HealerCatalog.Default.Wares)
        {
            sums[(int)ware.Kind] += record.Use.GetValueOrDefault(ware.Wcid) * (ware.Kind == RemedyKind.Kit ? 1.0 : ware.Boost) * 60 / record.Minutes;
        }

        return new RemedyUseAnHour(sums[(int)RemedyKind.Kit], sums[(int)RemedyKind.Stamina], sums[(int)RemedyKind.Health]);
    }

    /// <summary>Each line in words, for the log: the ware, what one use gives where he heals, and what the count comes from.</summary>
    public IEnumerable<string> Why()
    {
        var c = CultureInfo.InvariantCulture;
        foreach (var kind in Kinds)
        {
            var name = kind switch { RemedyKind.Kit => "healing kits", RemedyKind.Stamina => "stamina drinks", _ => "health drinks" };
            if (Choice(kind) is not { } x)
            {
                yield return string.Create(c, $"{name}: no healer of {ground.Home.Town} sells any");
                continue;
            }

            var measured = Measured.Of(kind);
            var use = kind == RemedyKind.Kit
                ? string.Create(c, $"{x.Use.Chance:P1} of the time, {x.Use.Heal:0.0} health each, {HealPick.Sustained(x.Use):0.0} a second at {RemedyPick.At(in _him).Health} of {_him.HealthMax} health with Healing {_him.Healing}")
                : string.Create(c, $"{x.Use.Heal:0.0} each, {HealPick.Sustained(x.Use):0.0} a second");
            yield return string.Create(c, $"{name}: {x.Ware.Name} at {x.Price}, {(x.Paid ? "the best the trip's money buys" : "the cheapest for what it gives, the trip's money is short")}: {use}; holds {x.Held} of {x.Keep}, {(IsMeasured ? string.Create(c, $"measured {measured:0.0} {(kind == RemedyKind.Kit ? "uses" : "points")} an hour{(IsMeasuredHere ? string.Empty : $" on {_record!.Ground}")}") : "not measured yet")}");
        }
    }
}
