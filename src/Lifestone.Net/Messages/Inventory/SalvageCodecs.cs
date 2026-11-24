using System.Collections.Immutable;
using Lifestone.Net.Packets;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>One salvaged material of a <see cref="SalvageResultsMsg"/> (retail <c>SalvageResult::UnPack</c>, 11.6096 0x005CA850:
/// u32 material, f64 workmanship, u32 units; ACE <c>SalvageResultExtensions.Write</c>).</summary>
/// <param name="Material">The MaterialType the units are of.</param>
/// <param name="Workmanship">The average workmanship (ACE: the summed workmanship over the items counted, a float widened to f64).</param>
/// <param name="Units">The units of salvage obtained.</param>
public readonly record struct SalvageResultEntry(uint Material, double Workmanship, uint Units);

/// <summary>
/// GameEvent 0x02B4 SalvageOperationsResult (retail <c>SalvageOperationsResultData::UnPack</c>, 11.6096 0x005CA770; ACE
/// <c>GameEventSalvageOperationsResult.cs</c>): u32 skill, PackableList&lt;u32&gt; of the items that were not salvageable (ACE always
/// writes an empty list), a PackableList of results, i32 the augmentation's return bonus in percent (ACE: <c>AugmentationBonusSalvage
/// * 25</c> for Salvaging, else 0). ACE sends one per skill used.
/// </summary>
/// <param name="Skill">The skill the salvage was made with (Salvaging 40, or a tinkering skill).</param>
/// <param name="NotSalvageable">The ids retail lists as not suitable (ACE: always empty).</param>
/// <param name="Results">The salvaged materials in the order ACE first met each.</param>
/// <param name="AugBonus">The augmentation's return bonus, in percent.</param>
public sealed record SalvageResultsMsg(uint Skill, ImmutableArray<uint> NotSalvageable, ImmutableArray<SalvageResultEntry> Results, int AugBonus);

/// <summary>The salvage window's messages: the result event's parser. Every parser reads the whole F7B0 message,
/// reads every byte and says why it refused.</summary>
internal static class SalvageCodecs
{
    /// <summary>One result on the wire: u32 + f64 + u32.</summary>
    public const int ResultSize = 16;

    /// <summary>0x02B4 SalvageOperationsResult.</summary>
    public static bool TryParseSalvageResults(ReadOnlySpan<byte> message, out SalvageResultsMsg results, out string reason)
    {
        results = null!;
        if (message.Length < GameEventEnvelope.HeaderSize)
        {
            reason = "shorter than the GameEvent envelope";
            return false;
        }

        var reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        if (!reader.TryReadU32(out var skill))
        {
            reason = $"the skill is cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.TryReadCount(4, out var idCount))
        {
            reason = $"the not-salvageable count is cut short or larger than the bytes left at offset {reader.Position}";
            return false;
        }

        var ids = ImmutableArray.CreateBuilder<uint>(idCount);
        for (var i = 0; i < idCount; i++)
        {
            reader.TryReadU32(out var id);
            ids.Add(id);
        }

        if (!reader.TryReadCount(ResultSize, out var resultCount))
        {
            reason = $"the result count is cut short or larger than the bytes left at offset {reader.Position}";
            return false;
        }

        var entries = ImmutableArray.CreateBuilder<SalvageResultEntry>(resultCount);
        for (var i = 0; i < resultCount; i++)
        {
            if (!reader.TryReadU32(out var material) || !reader.TryReadF64(out var workmanship) || !reader.TryReadU32(out var units))
            {
                reason = $"result {i} of {resultCount} is cut short at offset {reader.Position}";
                return false;
            }

            entries.Add(new SalvageResultEntry(material, workmanship, units));
        }

        if (!reader.TryReadI32(out var aug))
        {
            reason = $"the augmentation bonus is cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the augmentation bonus (offset {reader.Position})";
            return false;
        }

        reason = string.Empty;
        results = new SalvageResultsMsg(skill, ids.MoveToImmutable(), entries.MoveToImmutable(), aug);
        return true;
    }
}

/// <summary>
/// GameAction 0x027D CreateTinkeringTool {u32 tool, u32 count, count x u32 item} (retail <c>CM_Inventory::Event_CreateTinkeringTool</c>,
/// 11.6096 0x006AC790, writes the tool and a PackableList of the ids; ACE <c>GameActionCreateTinkeringTool.cs</c> reads the same and
/// calls <c>Player.HandleSalvaging</c>).
/// </summary>
internal static class SalvageActionCodecs
{
    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x027D, tool, count, items}.</summary>
    public static void WriteCreateTinkeringTool(PacketWriter writer, uint sequence, uint tool, IReadOnlyList<uint> items)
    {
        ValidateItems(items);
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.CreateTinkeringTool);
        writer.WriteUInt32(tool);
        writer.WriteUInt32((uint)items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            writer.WriteUInt32(items[i]);
        }
    }

    /// <summary>Refuses a null or empty list: retail's <c>gmSalvageUI::Salvage</c> (11.6096 0x004CC430) sends nothing for an empty list.
    /// The session calls it before it takes a sequence.</summary>
    public static void ValidateItems(IReadOnlyList<uint> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            throw new ArgumentException("a salvage names at least one item: retail's gmSalvageUI::Salvage sends nothing for an empty list", nameof(items));
        }
    }
}
