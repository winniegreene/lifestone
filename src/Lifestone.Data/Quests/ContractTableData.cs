using System.Text;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;

namespace Lifestone.Data.Quests;

/// <summary>A place a contract names (a <c>Position</c>: the object cell and the frame in it).</summary>
/// <param name="ObjCellId">The object cell (0 when the contract names no place).</param>
/// <param name="Frame">The frame inside the cell.</param>
public readonly record struct ContractLocation(uint ObjCellId, AcFrame Frame);

/// <summary>
/// One contract of the ContractTable (retail's <c>CContract</c>, unpacked by <c>CContract::UnPack</c>, 11.6096 0x0059B470): the quest the Contracts tab of the quest page
/// shows (docs/retail-ui.md section 23.14.1). The strings are the dat's as they are (an empty string is retail's one-character null string).
/// </summary>
/// <param name="Version">The contract's version word.</param>
/// <param name="Id">The contract id (the trackers' <c>_contract_id</c>).</param>
/// <param name="Name">The name the list shows (<c>_contract_name</c>).</param>
/// <param name="Description">The notes (<c>_description</c>).</param>
/// <param name="DescriptionProgress">The progress text of a stage 4 and up (<c>_description_progress</c>, a printf format of the counter).</param>
/// <param name="NameNpcStart">The giver (<c>_name_npc_start</c>).</param>
/// <param name="NameNpcEnd">The one it is handed in to (<c>_name_npc_end</c>).</param>
/// <param name="QuestflagStamped">The quest flag of the stamp.</param>
/// <param name="QuestflagStarted">The quest flag of the start.</param>
/// <param name="QuestflagFinished">The quest flag of the finish.</param>
/// <param name="QuestflagProgress">The quest flag of the counter.</param>
/// <param name="QuestflagTimer">The quest flag of the timer (<c>_questflag_timer</c>; empty: the contract is not timed).</param>
/// <param name="QuestflagRepeatTime">The quest flag of the repeat time (<c>_questflag_repeat_time</c>).</param>
/// <param name="LocationNpcStart">Where the giver stands.</param>
/// <param name="LocationNpcEnd">Where the hand-in stands.</param>
/// <param name="LocationQuestArea">Where the quest is.</param>
public sealed record ContractData(
    uint Version,
    uint Id,
    string Name,
    string Description,
    string DescriptionProgress,
    string NameNpcStart,
    string NameNpcEnd,
    string QuestflagStamped,
    string QuestflagStarted,
    string QuestflagFinished,
    string QuestflagProgress,
    string QuestflagTimer,
    string QuestflagRepeatTime,
    ContractLocation LocationNpcStart,
    ContractLocation LocationNpcEnd,
    ContractLocation LocationQuestArea);

/// <summary>
/// The ContractTable (portal 0x0E00001D; retail reaches it as <c>DBObj::GetByEnum(23, 2, 0x10000010)</c> in <c>gmContractsUI::RebuildContractList</c>, 11.6096 0x0049A190): every
/// contract by id. Immutable and safe from any thread.
/// </summary>
/// <remarks>
/// <para>Layout, re-expressed from retail's unpack (<c>PackableHashTable&lt;unsigned long,CContract&gt;::UnPack</c>, 11.6096 0x0059ACD0, and <c>CContract::UnPack</c>, 0x0059B470): the file
/// id (u32); a packed hash table, one u32 whose low half is the count and whose high half the bucket count (no bucket count: valid only with no entries), then per contract a u32 key and a
/// <c>CContract</c>: u32 version, u32 id, eleven <c>AC1Legacy::PStringBase&lt;char&gt;</c> (name, description, progress description, start and end names, then the questflags stamped,
/// started, finished, progress, timer and repeat time; each a u16 length, 0xFFFF then a u32 length for a long one, the bytes with one trailing NUL dropped, padded to four bytes:
/// <c>AC1Legacy::PStringBase&lt;char&gt;::UnPack</c>, 11.6096 0x004FD460), then three <c>Position</c>s (<c>Position::UnPack</c>, 0x005AA740: u32 cell, the origin's three floats and the rotation's four, W first): the giver, the
/// hand-in and the quest area. Chorizite.DatReaderWriter 2.1.9 reads only the header, so the reader here reads the raw record; it fails loudly unless the table consumes it exactly.</para>
/// <para>A duplicate key is refused (retail's <c>add</c> fails and the unpack stops unless the table throws duplicates away).</para>
/// </remarks>
public sealed class ContractTableData
{
    /// <summary>The ContractTable's DID.</summary>
    public const uint FileId = 0x0E00001D;

    private static readonly Encoding Windows1252 = CreateWindows1252();

    private ContractTableData(uint buckets, IReadOnlyDictionary<uint, ContractData> contracts)
    {
        Buckets = buckets;
        Contracts = contracts;
    }

    /// <summary>Every contract by its key (the key is the contract's id in the retail dats; <c>CContractTable::GetContract</c> looks a tracker's id up by it).</summary>
    public IReadOnlyDictionary<uint, ContractData> Contracts { get; }

    /// <summary>The hash table's bucket count as stored.</summary>
    public uint Buckets { get; }

    /// <summary><c>CContractTable::GetContract</c> (11.4186 0x00497C10): the contract of <paramref name="id"/>, or null when the table lacks it.</summary>
    public ContractData? Find(uint id) => Contracts.TryGetValue(id, out var contract) ? contract : null;

    /// <summary>A table of <paramref name="contracts"/> keyed by their ids (tests, and hosts that build one); a repeated id is refused.</summary>
    /// <exception cref="ArgumentException">Two contracts share an id.</exception>
    public static ContractTableData FromContracts(IEnumerable<ContractData> contracts)
    {
        ArgumentNullException.ThrowIfNull(contracts);
        var byId = new Dictionary<uint, ContractData>();
        foreach (var contract in contracts)
        {
            if (!byId.TryAdd(contract.Id, contract))
            {
                throw new ArgumentException($"contract {contract.Id} appears twice", nameof(contracts));
            }
        }

        return new ContractTableData(0, byId);
    }

    /// <summary>Reads the ContractTable from the portal dat.</summary>
    /// <exception cref="InvalidDataException">The file is absent or does not match the layout.</exception>
    public static ContractTableData Load(DatSet dats)
    {
        ArgumentNullException.ThrowIfNull(dats);
        var raw = dats.TryGetPortalBytes(FileId)
            ?? throw new InvalidDataException($"TODO(quest-contract-table): the ContractTable 0x{FileId:X8} is not in {DatSet.PortalFileName}.");
        return Decode(raw);
    }

    /// <summary>Decodes the ContractTable's record bytes (the file id first).</summary>
    /// <exception cref="InvalidDataException">The bytes do not match the layout exactly.</exception>
    public static ContractTableData Decode(byte[] raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var r = new DatByteReader(raw, FileId);
        var id = r.ReadUInt32();
        if (id != FileId)
        {
            throw new InvalidDataException($"TODO(quest-contract-table): the file id is 0x{id:X8}, not 0x{FileId:X8}.");
        }

        var header = r.ReadUInt32();
        var count = header & 0xFFFF;
        var buckets = header >> 16;
        if (buckets == 0 && count != 0)
        {
            throw new InvalidDataException($"TODO(quest-contract-table): {count} contracts in a table of no buckets (retail's unpack refuses it).");
        }

        var contracts = new Dictionary<uint, ContractData>((int)count);
        for (var i = 0; i < count; i++)
        {
            var key = r.ReadUInt32();
            var contract = ReadContract(r);
            if (!contracts.TryAdd(key, contract))
            {
                throw new InvalidDataException($"TODO(quest-contract-table): the key {key} appears twice (entry {i} of {count}).");
            }
        }

        r.RequireEnd("ContractTable");
        return new ContractTableData(buckets, contracts);
    }

    private static ContractData ReadContract(DatByteReader r)
    {
        var version = r.ReadUInt32();
        var id = r.ReadUInt32();
        var name = ReadString(r);
        var description = ReadString(r);
        var progress = ReadString(r);
        var npcStart = ReadString(r);
        var npcEnd = ReadString(r);
        var stamped = ReadString(r);
        var started = ReadString(r);
        var finished = ReadString(r);
        var counter = ReadString(r);
        var timer = ReadString(r);
        var repeat = ReadString(r);
        var startAt = ReadLocation(r);
        var endAt = ReadLocation(r);
        var area = ReadLocation(r);
        return new ContractData(version, id, name, description, progress, npcStart, npcEnd, stamped, started, finished, counter, timer, repeat, startAt, endAt, area);
    }

    /// <summary><c>Position::UnPack</c>: the cell, then the frame (origin, then the rotation W, X, Y, Z).</summary>
    private static ContractLocation ReadLocation(DatByteReader r) => new(r.ReadUInt32(), r.ReadFrame());

    /// <summary><c>AC1Legacy::PStringBase&lt;char&gt;::UnPack</c>: a u16 length (0xFFFF: a u32 follows), the bytes (one stored trailing NUL is not part of the text), then the record's four-byte alignment.</summary>
    private static string ReadString(DatByteReader r)
    {
        int length = r.ReadUInt16();
        if (length == 0xFFFF)
        {
            length = checked((int)r.ReadUInt32());
        }

        var bytes = r.ReadBytes(length);
        if (bytes.Length > 0 && bytes[^1] == 0)
        {
            bytes = bytes[..^1];
        }

        var text = Windows1252.GetString(bytes);
        r.Align4();
        return text;
    }

    private static Encoding CreateWindows1252()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252);
    }
}
