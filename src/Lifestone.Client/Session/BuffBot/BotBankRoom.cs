using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>A stop's deposits split by the bot's room: those she offers, in the planned order, and how many wait.</summary>
/// <param name="Offer">The deposits to offer.</param>
/// <param name="Waiting">The planned deposits not offered.</param>
public readonly record struct BankRoomPlan(IReadOnlyList<BankDeposit> Offer, int Waiting);

/// <summary>
/// What she last read of the room in the real bot's main pack, and the pieces it refused for a full pack, so that she offers no more than it holds (docs/session.md section 173).
/// The room is read from the bot's own lines: the end of its <c>held</c> list (<see cref="BuffBotBankWire.HeldEnd"/>), each banked line (<see cref="BuffBotBankWire.Banked"/>), and a refusal for a full pack
/// (<see cref="BuffBotBankWire.FullWhy"/>), which reads as no slot free. <see cref="Shared"/> is the session's one view, as <see cref="BankBook.Shared"/> is.
/// </summary>
public sealed class BotBankRoom
{
    private readonly HashSet<uint> _refusedFull = [];

    /// <summary>The session's one view.</summary>
    public static BotBankRoom Shared { get; } = new();

    /// <summary>The main pack's free slots as last read, or null when not read.</summary>
    public int? Free { get; private set; }

    /// <summary>The main pack's slots as last read, or 0 when not read.</summary>
    public int Capacity { get; private set; }

    /// <summary>When the room was last read, in the session clock's seconds.</summary>
    public double ReadAt { get; private set; }

    /// <summary>The pieces refused for a full pack since the last read with a free slot.</summary>
    public IReadOnlyCollection<uint> RefusedFull => _refusedFull;

    /// <summary>The room as the bot named it. A read with a free slot lets the pieces refused for a full pack be offered again.</summary>
    /// <param name="free">The free slots it named.</param>
    /// <param name="capacity">The slots it named.</param>
    /// <param name="at">When, in the session clock's seconds.</param>
    public void Read(int free, int capacity, double at)
    {
        (Free, Capacity, ReadAt) = (Math.Max(0, free), Math.Max(0, capacity), at);
        if (Free > 0)
        {
            _refusedFull.Clear();
        }
    }

    /// <summary>A piece refused for a full pack: the room reads as no slot free, and the piece waits for a read with one.</summary>
    /// <param name="guid">The piece.</param>
    /// <param name="capacity">The slots the refusal named.</param>
    /// <param name="at">When, in the session clock's seconds.</param>
    public void RefusedForFull(uint guid, int capacity, double at)
    {
        Read(0, capacity, at);
        _refusedFull.Add(guid);
    }

    /// <summary>
    /// A piece the bot gave back (<see cref="BuffBotBankWire.GaveBack"/>, its check that the piece left its main pack): one slot more, when the room is known.
    /// </summary>
    /// <param name="at">When, in the session clock's seconds.</param>
    public void Left(double at)
    {
        if (Free is { } f)
        {
            Read(f + 1, Capacity, at);
        }
    }

    /// <summary>
    /// The bot holds nothing of hers (<see cref="BuffBotBankWire.HeldNone"/>, which names no room): what was read is forgotten, so her next deposit reads the room anew. A full pack then costs one refusal, after which
    /// the stop offers no more.
    /// </summary>
    public void Forget()
    {
        (Free, Capacity, ReadAt) = (null, 0, 0);
        _refusedFull.Clear();
    }

    /// <summary>
    /// Which of <paramref name="planned"/> to offer: none while the room reads no slot free; else at most the free slots read, in the planned order, without the pieces refused for a full pack; all of them when the room is
    /// not read.
    /// </summary>
    /// <param name="planned">The stop's deposits, in the order she would give them.</param>
    public BankRoomPlan Plan(IReadOnlyList<BankDeposit> planned)
    {
        var open = planned.Where(d => !_refusedFull.Contains(d.Guid)).ToList();
        var take = Free is { } f ? Math.Min(f, open.Count) : open.Count;
        return new BankRoomPlan([.. open.Take(take)], planned.Count - take);
    }
}
