using System.Text;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;

namespace Lifestone.Data.Ui;

/// <summary>The two lines of a chat emote (retail's <c>ChatEmoteData</c>): what the player is shown and what the others are sent.</summary>
/// <param name="MyEmote">The player's own line, after "You" (empty for none).</param>
/// <param name="OtherEmote">The soul emote sent to the others; its <c>%p</c> becomes his or her (empty for none).</param>
public sealed record ChatEmoteText(string MyEmote, string OtherEmote);

/// <summary>
/// The ChatPoseTable (retail <c>ChatPoseTable</c>, DB type 0x11; reached as <c>DBObj::GetByEnum(7, 2, 0x11)</c> in <c>ClientCommunicationSystem::Pose</c>, 11.6096 0x00581190): the pose words a
/// chat line may hold between <c>*</c> or <c>&lt;</c> and <c>&gt;</c>, each naming a command, and each command's two emote lines (docs/retail-ui.md section 21.2). Immutable and safe from any thread.
/// </summary>
/// <remarks>
/// Layout, re-expressed from <c>ChatPoseTable::UnPack</c> (11.6096 0x004FD950) and its two <c>PackableHashTable</c>s: the file id (u32); the pose hash, a u16 count and a u16 bucket size, then per
/// entry the key and the value; the emote hash in the same form, per entry the key and a <c>ChatEmoteData</c> (the player's line, then the others' line). Every string is an
/// <c>AC1Legacy::PStringBase&lt;char&gt;</c>: a u16 length, the bytes, then the record's four-byte alignment. The reader fails loudly unless the record is consumed exactly.
/// </remarks>
public sealed class ChatPoseTableData
{
    /// <summary>The enum the client resolves the table by (group 2, the DB type 0x11).</summary>
    public const uint TableEnum = 7;

    /// <summary>The enum group (<see cref="EnumGroup"/> 2).</summary>
    public const uint TableEnumGroup = 2;

    private static readonly Encoding Windows1252 = CreateWindows1252();

    private readonly Dictionary<string, string> _poses;
    private readonly Dictionary<string, ChatEmoteText> _emotes;

    private ChatPoseTableData(uint fileId, Dictionary<string, string> poses, Dictionary<string, ChatEmoteText> emotes)
    {
        FileId = fileId;
        _poses = poses;
        _emotes = emotes;
    }

    /// <summary>The record's DID.</summary>
    public uint FileId { get; }

    /// <summary>The pose words and the command each names (the words compared case-blind, as retail's <c>CaseInsensitiveStringBase</c> key).</summary>
    public IReadOnlyDictionary<string, string> Poses => _poses;

    /// <summary>Each command's emote lines (the command compared exactly, as retail's <c>PStringBase</c> key).</summary>
    public IReadOnlyDictionary<string, ChatEmoteText> Emotes => _emotes;

    /// <summary>A table from parts (tests).</summary>
    public static ChatPoseTableData FromParts(IReadOnlyDictionary<string, string> poses, IReadOnlyDictionary<string, ChatEmoteText> emotes)
    {
        ArgumentNullException.ThrowIfNull(poses);
        ArgumentNullException.ThrowIfNull(emotes);
        return new ChatPoseTableData(0, new Dictionary<string, string>(poses, StringComparer.OrdinalIgnoreCase), new Dictionary<string, ChatEmoteText>(emotes, StringComparer.Ordinal));
    }

    /// <summary>
    /// <c>ChatPoseTable::InqChatPoseCommand</c> (11.6096 0x005718A0): the command <paramref name="pose"/> names and that command's emote lines. False when the word is no pose, or its command has no
    /// emote lines (retail then leaves the word in the line).
    /// </summary>
    public bool TryGetPose(string pose, out string command, out ChatEmoteText emote)
    {
        ArgumentNullException.ThrowIfNull(pose);
        emote = new ChatEmoteText(string.Empty, string.Empty);
        if (!_poses.TryGetValue(pose, out var found))
        {
            command = string.Empty;
            return false;
        }

        command = found;
        if (!_emotes.TryGetValue(found, out var lines))
        {
            return false;
        }

        emote = lines;
        return true;
    }

    /// <summary>The table's DID from the enum map; null when the group-2 map has no entry 7.</summary>
    public static uint? Resolve(DatSet dats)
    {
        ArgumentNullException.ThrowIfNull(dats);
        return dats.EnumMaps.TryResolve(new EnumGroup(TableEnumGroup), TableEnum, out var did) ? did : null;
    }

    /// <summary>Reads the table the enum map names; null when the map has no entry or the portal lacks the record.</summary>
    /// <exception cref="InvalidDataException">The record does not match the layout.</exception>
    public static ChatPoseTableData? Load(DatSet dats)
    {
        ArgumentNullException.ThrowIfNull(dats);
        if (Resolve(dats) is not { } did || dats.TryGetPortalBytes(did) is not { } raw)
        {
            return null;
        }

        return Decode(raw, did);
    }

    /// <summary>Decodes the record (the file id first).</summary>
    /// <exception cref="InvalidDataException">The bytes do not match the layout exactly.</exception>
    public static ChatPoseTableData Decode(byte[] raw, uint fileId)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var r = new DatByteReader(raw, fileId);
        var id = r.ReadUInt32();
        if (id != fileId)
        {
            throw new InvalidDataException($"TODO(chat-pose-table-layout): the file id is 0x{id:X8}, not 0x{fileId:X8}.");
        }

        var poses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int count = r.ReadUInt16();
        r.ReadUInt16(); // the bucket size
        for (var i = 0; i < count; i++)
        {
            var key = ReadString(r);
            var value = ReadString(r);
            if (!poses.TryAdd(key, value))
            {
                throw new InvalidDataException($"TODO(chat-pose-table-layout): the pose \"{key}\" appears twice.");
            }
        }

        var emotes = new Dictionary<string, ChatEmoteText>(StringComparer.Ordinal);
        count = r.ReadUInt16();
        r.ReadUInt16();
        for (var i = 0; i < count; i++)
        {
            var key = ReadString(r);
            var mine = ReadString(r);
            var other = ReadString(r);
            if (!emotes.TryAdd(key, new ChatEmoteText(mine, other)))
            {
                throw new InvalidDataException($"TODO(chat-pose-table-layout): the emote \"{key}\" appears twice.");
            }
        }

        r.RequireEnd("ChatPoseTable");
        return new ChatPoseTableData(fileId, poses, emotes);
    }

    // AC1Legacy::PStringBase<char>::UnPack: a u16 length (0xFFFF: a u32 follows), the bytes (one stored trailing NUL is not part of the text), then the record's four-byte alignment.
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
