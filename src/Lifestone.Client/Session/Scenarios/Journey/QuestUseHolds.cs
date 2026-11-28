using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The quest materials the sale keeps for a session: each weenie class a quest she may still run uses (<see cref="QuestMaterials"/>: a step picks it up, gives or wears it, or makes it), as the autopilot last published them. Before
/// any publish, every quest file's materials are kept, so nothing is dropped on a guess. The sale's <c>quest-item</c> row reads them (<see cref="ResupplyRun.QuestKeepReason"/>), so such an item is never offered or dropped at home
/// (docs/pack-rules.md, <c>quest-item</c>). One per session's read model.
/// </summary>
public sealed class QuestUseHolds
{
    private static readonly ConditionalWeakTable<GameState, QuestUseHolds> PerSession = new();
    private static readonly Lazy<QuestMaterials> EveryQuest = new(() => QuestMaterials.Of(QuestCatalog.All));
    private (IReadOnlySet<uint> Files, QuestMaterials Materials, QuestKeptWcids Kept)? _made;

    /// <summary>The holds of a session, made on first use.</summary>
    /// <param name="state">The session's read model.</param>
    public static QuestUseHolds For(GameState state) => PerSession.GetValue(state ?? throw new ArgumentNullException(nameof(state)), static _ => new QuestUseHolds());

    /// <summary>The materials the autopilot published, or null before its first publish.</summary>
    public QuestMaterials? Published { get; private set; }

    /// <summary>The materials in force: the published ones, else every quest file's.</summary>
    public QuestMaterials Materials => Published ?? EveryQuest.Value;

    /// <summary>Publishes the materials of the quests she may still run (the autopilot's read of her quest timers and orders).</summary>
    /// <param name="materials">The materials.</param>
    public void Publish(QuestMaterials materials) => Published = materials ?? throw new ArgumentNullException(nameof(materials));

    /// <summary>The quest files' keeps <paramref name="files"/> with the materials in force over them; the set is made once for each pair and reused.</summary>
    /// <param name="files">The quest files' keeps (<see cref="ResupplyRun.QuestItemWcids"/>).</param>
    public IReadOnlySet<uint> Over(IReadOnlySet<uint> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var materials = Materials;
        if (_made is { } made && ReferenceEquals(made.Files, files) && ReferenceEquals(made.Materials, materials))
        {
            return made.Kept;
        }

        var kept = new QuestKeptWcids(files, materials, Published is not null);
        _made = (files, materials, kept);
        return kept;
    }
}

/// <summary>The quest files' keeps with the quest materials over them, each material with the quest that uses it (<see cref="QuestUseHolds.Over"/>).</summary>
internal sealed class QuestKeptWcids : HashSet<uint>
{
    private readonly IReadOnlySet<uint> _files;
    private readonly QuestMaterials _materials;
    private readonly bool _published;

    public QuestKeptWcids(IReadOnlySet<uint> files, QuestMaterials materials, bool published)
        : base(files)
    {
        (_files, _materials, _published) = (files, materials, published);
        UnionWith(materials.Wcids);
    }

    /// <summary>Why a quest material is kept, or null for a weenie the quest files keep themselves or one nothing keeps.</summary>
    /// <param name="wcid">The weenie class.</param>
    public string? ReasonOf(uint wcid) => _files.Contains(wcid) || _materials.QuestOf(wcid) is not { } key
        ? null
        : _published
            ? $"quest material: the quest {key}, which she may still run, uses it"
            : $"quest material: the quest {key} uses it (which quests she may still run is not read yet, so every quest file's are kept)";
}
