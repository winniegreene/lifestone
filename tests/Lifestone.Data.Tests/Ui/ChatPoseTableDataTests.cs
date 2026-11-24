using System.Text;
using Lifestone.Data.Animation;
using Lifestone.Data.Ui;

namespace Lifestone.Data.Tests.Ui;

/// <summary>
/// The ChatPoseTable (<see cref="ChatPoseTableData"/>; <c>ChatPoseTable::UnPack</c> 11.6096 0x004FD950, <c>InqChatPoseCommand</c> 0x005718A0): a synthetic record decodes and a short one is
/// refused; the pose word is matched case-blind and the command exactly; and the user's table decodes exactly through the enum map, every command naming a motion of the 11.6096 table
/// (counts only: no line of the table is printed or written).
/// </summary>
public sealed class ChatPoseTableDataTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static void WriteString(BinaryWriter w, string text)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        w.Write((ushort)bytes.Length);
        w.Write(bytes);
        while (w.BaseStream.Position % 4 != 0)
        {
            w.Write((byte)0);
        }
    }

    private static byte[] Record(uint id, (string Key, string Value)[] poses, (string Key, string Mine, string Other)[] emotes)
    {
        using var s = new MemoryStream();
        using var w = new BinaryWriter(s);
        w.Write(id);
        w.Write((ushort)poses.Length);
        w.Write((ushort)32);
        foreach (var (key, value) in poses)
        {
            WriteString(w, key);
            WriteString(w, value);
        }

        w.Write((ushort)emotes.Length);
        w.Write((ushort)32);
        foreach (var (key, mine, other) in emotes)
        {
            WriteString(w, key);
            WriteString(w, mine);
            WriteString(w, other);
        }

        return s.ToArray();
    }

    [Fact]
    public void A_synthetic_record_decodes_and_a_pose_is_matched_case_blind_and_its_command_exactly()
    {
        var raw = Record(0x0E000007, [("hop", "Hop"), ("odd", "odd"), ("lost", "Missing")], [("Hop", "hop about.", "hops about %p yard."), ("Odd", "x", "y")]);
        var table = ChatPoseTableData.Decode(raw, 0x0E000007);
        Assert.Equal(3, table.Poses.Count);

        Assert.True(table.TryGetPose("HOP", out var command, out var emote));
        Assert.Equal("Hop", command);
        Assert.Equal(new ChatEmoteText("hop about.", "hops about %p yard."), emote);
        Assert.False(table.TryGetPose("odd", out command, out _)); // the emote hash's key is exact: "odd" is not "Odd"
        Assert.Equal("odd", command);
        Assert.False(table.TryGetPose("lost", out _, out _)); // a pose whose command has no emote lines
        Assert.False(table.TryGetPose("nothing", out _, out _));

        Assert.Throws<InvalidDataException>(() => ChatPoseTableData.Decode(raw[..^2], 0x0E000007));
        Assert.Throws<InvalidDataException>(() => ChatPoseTableData.Decode(raw, 0x0E000008));
    }

    [RequiresDatsFact]
    public void The_users_table_resolves_through_the_enum_map_decodes_exactly_and_every_command_is_a_motion()
    {
        Assert.Equal(0x0E000007u, ChatPoseTableData.Resolve(fixture.Dats)); // ACE's ChatPoseTable FILE_ID
        var table = ChatPoseTableData.Load(fixture.Dats);
        Assert.NotNull(table);
        Assert.NotEmpty(table.Poses);
        Assert.NotEmpty(table.Emotes);
        Assert.DoesNotContain(table.Poses.Values, c => !MotionCommandTable.TryFromRetailName(c, out _)); // string2command finds every command, so Pose always moves the player
        Assert.DoesNotContain(table.Poses.Values, c => !table.Emotes.ContainsKey(c)); // and every pose has its emote lines
    }

    [Fact]
    public void String2command_matches_the_exes_names_case_blind_and_whole()
    {
        Assert.True(MotionCommandTable.TryFromRetailName("wave", out var wave));
        Assert.Equal(0x13000087u, wave);
        Assert.True(MotionCommandTable.TryFromRetailName("2HandedSwordCombat", out var sword));
        Assert.Equal(0x80000044u, sword);
        Assert.False(MotionCommandTable.TryFromRetailName("TwoHandedSwordCombat", out _)); // the exe's table spells it with a 2
        Assert.False(MotionCommandTable.TryFromRetailName("Wav", out var none));
        Assert.Equal(0u, none);
    }
}
