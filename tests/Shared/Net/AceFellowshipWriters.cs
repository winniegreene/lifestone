using System.Text;

namespace Lifestone.Tests.Shared.Net;

/// <summary>
/// ACE's fellowship writers (retail-gap S08), written here from ACE's source (@95ef426d) independently of Lifestone.Net's codecs: <c>GameEventFellowshipFullUpdate</c> (<c>PackableHashTable.WriteHeader</c>
/// u16 count and u16 16 buckets, each fellow's guid then <c>WriteFellow</c>: two zero words, level, the three maxima, the three currents, 0x10 and the name; then the name, the leader, four flags, the
/// departed table with 32 buckets and the lock table with 32 buckets), <c>GameEventFellowshipUpdateFellow</c> (guid, the fellow with <c>shareLoot &lt;&lt; 1</c>, the update type) and the one-guid
/// Quit and Dismiss events.
/// </summary>
public static class AceFellowshipWriters
{
    public const uint Player = 0x50000001;

    public readonly record struct Fellow(uint Guid, uint Level, uint Health, uint Stamina, uint Mana, string Name);

    public static byte[] FullUpdate(uint sequence, string name, uint leader, bool shareXp, bool evenSplit, bool open, bool locked, (uint Guid, int Time)[]? departed, (string Name, uint Stamp)[]? locks, params Fellow[] fellows) =>
        Event(sequence, 0x02BE, w =>
        {
            w.Write((ushort)fellows.Length);
            w.Write((ushort)16);
            foreach (var f in fellows)
            {
                w.Write(f.Guid);
                WriteFellow(w, f, 0x10);
            }

            AceWireWriters.WriteString16L(w, name);
            w.Write(leader);
            w.Write(Convert.ToUInt32(shareXp));
            w.Write(Convert.ToUInt32(evenSplit));
            w.Write(Convert.ToUInt32(open));
            w.Write(Convert.ToUInt32(locked));
            departed ??= [];
            w.Write((ushort)departed.Length);
            w.Write((ushort)32);
            foreach (var (guid, time) in departed)
            {
                w.Write(guid);
                w.Write(time);
            }

            if (locks is not null)
            {
                w.Write((ushort)locks.Length);
                w.Write((ushort)32);
                foreach (var (lockName, stamp) in locks)
                {
                    AceWireWriters.WriteString16L(w, lockName);
                    w.Write(0u);
                    w.Write(0u);
                    w.Write(0u);
                    w.Write(stamp);
                    w.Write(1u);
                }
            }
        });

    public static byte[] UpdateFellow(uint sequence, Fellow fellow, bool shareLoot, uint type) =>
        Event(sequence, 0x02C0, w =>
        {
            w.Write(fellow.Guid);
            WriteFellow(w, fellow, Convert.ToUInt32(shareLoot) << 1);
            w.Write(type);
        });

    public static byte[] Member(uint sequence, uint type, uint guid) => Event(sequence, type, w => w.Write(guid));

    public static byte[] Empty(uint sequence, uint type) => Event(sequence, type, _ => { });

    /// <summary>GameEvent 0x0021 FriendsListUpdate as ACE writes it (<c>GameEventFriendsListUpdate.cs</c> 65-98: the count, each friend's id, online word, the literal 0, the name and two empty lists, then the type).</summary>
    public static byte[] Friends(uint sequence, uint type, params (uint Id, bool Online, string Name)[] friends) =>
        Event(sequence, 0x0021, w =>
        {
            w.Write((uint)friends.Length);
            foreach (var (id, online, name) in friends)
            {
                w.Write(id);
                w.Write(Convert.ToUInt32(online));
                w.Write(0u);
                AceWireWriters.WriteString16L(w, name);
                w.Write(0u);
                w.Write(0u);
            }

            w.Write(type);
        });

    private static void WriteFellow(BinaryWriter w, Fellow f, uint shareLoot)
    {
        w.Write(0u);
        w.Write(0u);
        w.Write(f.Level);
        w.Write(f.Health);
        w.Write(f.Stamina);
        w.Write(f.Mana);
        w.Write(f.Health - 1);
        w.Write(f.Stamina - 2);
        w.Write(f.Mana - 3);
        w.Write(shareLoot);
        AceWireWriters.WriteString16L(w, f.Name);
    }

    private static byte[] Event(uint sequence, uint type, Action<BinaryWriter> payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            payload(writer);
        }

        return AceWireWriters.GameEvent(Player, sequence, type, stream.ToArray());
    }
}
