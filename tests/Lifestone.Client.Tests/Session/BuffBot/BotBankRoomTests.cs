using Lifestone.Client.Session.BuffBot;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// The bot's room as she reads it (<see cref="BotBankRoom"/>): she offers no deposit while its main pack reads no slot free, at most the free slots read, in the planned order, and a piece refused for a full pack only after a
/// read with a free slot. The room is read from the lines the bot's clerk writes (<see cref="BotBankClerk"/>), by the wire's own readers.
/// </summary>
public sealed class BotBankRoomTests
{
    private const uint Qwinnie = 0x50000001;
    private const int Capacity = 102; // world weenie 1, PropertyInt ItemsCapacity (6) = 102 (docs/session.md section 170)
    private static readonly DateTime At = new(2026, 12, 6, 13, 47, 0, DateTimeKind.Utc);

    private static List<BankDeposit> Planned(int count) => [.. Enumerable.Range(0, count).Select(i => new BankDeposit(0x80000100u + (uint)i, BankedKind.Armour, "test"))];

    private static string Tell(IEnumerable<BotBankAct> acts) => acts.Single(a => a.Kind == BotBankActKind.Tell).Text!;

    [Theory]
    // free: the room read after any refusals (-1: none read); refused: the first pieces of the plan refused for a full pack before that read.
    [InlineData(0, 11, 0, 0)] // the stop of 2026-12-06 13:47 (run-fresh-m6r5/one-window.log line 262029): no slot free, so none of the 11 is offered
    [InlineData(3, 11, 0, 3)] // three slots: the first three of the plan
    [InlineData(-1, 11, 0, 11)] // the room not read: all offered, and the first refusal ends the stop's offers
    [InlineData(20, 11, 0, 11)] // more room than deposits
    [InlineData(-1, 11, 2, 0)] // a refusal reads as no slot free
    [InlineData(0, 11, 2, 0)] // a later read still with no slot: the refused pieces wait
    [InlineData(1, 11, 2, 1)] // a later read with a slot: the refused pieces are offered again, the first of the plan first
    public void She_offers_no_more_than_the_room_read(int free, int planned, int refused, int offered)
    {
        var room = new BotBankRoom();
        var plan = Planned(planned);
        foreach (var d in plan.Take(refused))
        {
            room.RefusedForFull(d.Guid, Capacity, 10);
        }

        if (free >= 0)
        {
            room.Read(free, Capacity, 20);
        }

        var split = room.Plan(plan);
        Assert.Equal(plan.Take(offered), split.Offer);
        Assert.Equal(planned - offered, split.Waiting);
    }

    [Fact]
    public void The_room_is_read_from_the_bots_own_lines_and_a_refused_piece_waits_for_a_free_slot()
    {
        var bank = new BotBank();
        var room = new BotBankRoom();
        var plan = Planned(11);

        // A full pack: the clerk's refusal is told apart from other refusals, and the piece waits.
        var refusal = Tell(BotBankClerk.Deposit(bank, Qwinnie, "Qwinnie", plan[0].Guid, 2367, "Loafers", false, 0, Capacity, At));
        Assert.True(BuffBotBankWire.TryReadRefused(refusal, out _, out var full));
        Assert.Equal(Capacity, full);
        room.RefusedForFull(plan[0].Guid, full, 1);
        Assert.Empty(room.Plan(plan).Offer);

        // The held list's end line with no slot free: still none.
        Assert.True(BuffBotBankWire.TryReadHeldEnd(BuffBotBankWire.HeldEnd(Capacity, 0, Capacity), out _, out var free, out var capacity));
        room.Read(free, capacity, 2);
        Assert.Equal(((int?)0, Capacity), (room.Free, room.Capacity));
        Assert.Empty(room.Plan(plan).Offer);

        // A give-back frees a slot: the refused piece is offered again, first.
        room.Left(3);
        Assert.Equal(1, room.Free);
        Assert.Equal([plan[0]], room.Plan(plan).Offer);

        // The clerk's banked line names the room after the piece: no slot left.
        var banked = Tell(BotBankClerk.Deposit(bank, Qwinnie, "Qwinnie", plan[0].Guid, 2367, "Loafers", false, 1, Capacity, At));
        Assert.True(BuffBotBankWire.TryReadBanked(banked, out _, out _, out _, out free, out capacity));
        room.Read(free, capacity, 4);
        Assert.Equal(((int?)0, 4.0), (room.Free, room.ReadAt));
        Assert.Empty(room.Plan(plan).Offer);
    }

    [Fact]
    public void A_held_answer_of_none_forgets_the_room()
    {
        var room = new BotBankRoom();
        room.RefusedForFull(0x80000100, Capacity, 1);
        room.Forget();
        Assert.Null(room.Free);
        Assert.Empty(room.RefusedFull);
        Assert.Equal(11, room.Plan(Planned(11)).Offer.Count);

        room.Left(2); // an unread room stays unread
        Assert.Null(room.Free);
    }
}
