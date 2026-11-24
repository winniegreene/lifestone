using System.Globalization;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>What the bank's clerk asks the bot's client to do.</summary>
public enum BotBankActKind
{
    /// <summary>Tell <see cref="BotBankAct.Player"/> <see cref="BotBankAct.Text"/>.</summary>
    Tell,

    /// <summary>Give <see cref="BotBankAct.Item"/> to <see cref="BotBankAct.Player"/> (ACE walks the giver to the receiver first, so the bot walks back to its post after).</summary>
    Give,

    /// <summary>Write the notebook's file.</summary>
    Save,

    /// <summary>Write <see cref="BotBankAct.Text"/> to the log.</summary>
    Log,
}

/// <summary>One act of the clerk.</summary>
/// <param name="Kind">What to do.</param>
/// <param name="Player">The character it is for.</param>
/// <param name="Text">The line told or logged.</param>
/// <param name="Item">The item to give.</param>
public readonly record struct BotBankAct(BotBankActKind Kind, uint Player = 0, string? Text = null, uint Item = 0);

/// <summary>
/// M6 item 17 R4 (m6-plan.md section 3.3, D141-D144): the bank's clerk, between the bot's day (<see cref="BuffBotDesk"/>'s <see cref="BuffBotActKind.Deposit"/> and <see cref="BuffBotActKind.Bank"/> acts) and its client, with
/// nothing from the session in it, so <c>BotBankClerkTests</c> runs it. It reads and changes the notebook (<see cref="BotBank"/>) and answers with the lines of <see cref="BuffBotBankWire"/> and the gives to send.
/// </summary>
/// <remarks>
/// <para><b>Check, act, check (the owner, 2026-10-29).</b> A give-back is told before the give (<see cref="BuffBotBankWire.Giving"/>), and the notebook loses the piece only after the client has seen it leave the bot's
/// pack (<see cref="Given"/>): a give ACE refused, or one to a pack with no room, leaves the piece banked and is told by name (<see cref="BuffBotBankWire.Kept"/>).</para>
/// <para><b>The main pack is the truth.</b> A deposit is numbered once it is in the main pack; the client reads the main pack's free slots and its capacity live (the bot's own ItemsCapacity), never a typed number.</para>
/// </remarks>
public static class BotBankClerk
{
    /// <summary>An item just given to the bot that is not the fee's ware: banked, or handed straight back with a line saying why (<see cref="BotBank.Intake"/>).</summary>
    /// <param name="bank">The notebook.</param>
    /// <param name="giver">The giver's object id.</param>
    /// <param name="giverName">The giver's name.</param>
    /// <param name="item">The item's object id.</param>
    /// <param name="wcid">Its weenie.</param>
    /// <param name="name">Its name.</param>
    /// <param name="container">True when it is a pack.</param>
    /// <param name="freeBefore">The main pack's free slots without it.</param>
    /// <param name="capacity">The main pack's slots.</param>
    /// <param name="utc">When.</param>
    /// <param name="inscription">Its inscription as the bot's appraisal read it, or null.</param>
    public static IReadOnlyList<BotBankAct> Deposit(BotBank bank, uint giver, string giverName, uint item, uint wcid, string name, bool container, int freeBefore, int capacity, DateTime utc, string? inscription = null)
    {
        ArgumentNullException.ThrowIfNull(bank);
        var c = CultureInfo.InvariantCulture;
        switch (BotBank.Intake(wcid, container, freeBefore))
        {
            case BotBankIntakeKind.Bank:
                var entry = bank.Deposit(giver, giverName, item, wcid, name, utc, inscription);
                return
                [
                    new(BotBankActKind.Log, Text: string.Create(c, $"bank: #{entry.Number} '{name}' 0x{item:X8} (wcid {wcid}) inscribed '{entry.Inscription}' for {giverName} 0x{giver:X8}; {bank.Summary()}; main pack {freeBefore - 1} of {capacity} free")),
                    new(BotBankActKind.Tell, giver, BuffBotBankWire.Banked(entry.Number, name, bank.HeldBy(giver).Count, freeBefore - 1, capacity)),
                    new(BotBankActKind.Save),
                ];
            case BotBankIntakeKind.ReturnFull:
                return Refuse(giver, giverName, item, name, BuffBotBankWire.FullWhy(capacity));
            case BotBankIntakeKind.ReturnContainer:
                return Refuse(giver, giverName, item, name, BuffBotBankWire.ContainerWhy);
            default:
                return [new(BotBankActKind.Log, Text: string.Create(c, $"TODO(m6-bank-credit-deposit): '{name}' 0x{item:X8} is the fee's ware, a credit for the day (BuffBotDesk), not a deposit: nothing is banked"))];
        }
    }

    /// <summary>A bank word from <paramref name="teller"/> (D144: the teller's own pieces only).</summary>
    /// <param name="bank">The notebook.</param>
    /// <param name="command">The command.</param>
    /// <param name="teller">The teller's object id.</param>
    /// <param name="free">The main pack's free slots.</param>
    /// <param name="capacity">The main pack's slots.</param>
    public static IReadOnlyList<BotBankAct> Answer(BotBank bank, BuffBotBankCommand command, uint teller, int free, int capacity)
    {
        ArgumentNullException.ThrowIfNull(bank);
        switch (command.Ask)
        {
            case BuffBotBankAsk.Held:
                return [.. bank.HeldAnswer(teller, free, capacity).Select(line => new BotBankAct(BotBankActKind.Tell, teller, line))];
            case BuffBotBankAsk.GiveBack:
                return bank.Find(teller, command.Number) is { } entry
                    ? GiveBack(teller, entry)
                    : [new(BotBankActKind.Tell, teller, BuffBotBankWire.NoSuch(command.Number))];
            default:
                var held = bank.HeldBy(teller);
                return held.Count == 0 ? [new(BotBankActKind.Tell, teller, BuffBotBankWire.HeldNone)] : [.. held.SelectMany(GiveBackOf(teller))];
        }
    }

    /// <summary>
    /// After a give the clerk asked for: the check. The piece left the bot's pack: out of the notebook, and the teller hears how many are left. It did not: still banked, told by name and why. A hand-back of a refused deposit has no
    /// entry and is only logged.
    /// </summary>
    /// <param name="bank">The notebook.</param>
    /// <param name="teller">The receiver.</param>
    /// <param name="item">The item given.</param>
    /// <param name="left">True when the client saw it leave the bot's pack.</param>
    /// <param name="why">Why it did not, in a few words (<see cref="BuffBotBankWire.NoRoomWhy"/>, ACE's refusal), or null.</param>
    public static IReadOnlyList<BotBankAct> Given(BotBank bank, uint teller, uint item, bool left, string? why)
    {
        ArgumentNullException.ThrowIfNull(bank);
        var c = CultureInfo.InvariantCulture;
        var entry = bank.OfItem(item);
        if (entry is null)
        {
            return [new(BotBankActKind.Log, Text: string.Create(c, $"bank: the hand-back of 0x{item:X8} to 0x{teller:X8} {(left ? "left the pack" : "did not leave the pack: " + (why ?? "no reason read"))}"))];
        }

        if (!left)
        {
            return
            [
                new(BotBankActKind.Log, Text: string.Create(c, $"bank: #{entry.Number} '{entry.Name}' 0x{item:X8} not given back to {entry.GiverName}: {why ?? "no reason read"}; still banked")),
                new(BotBankActKind.Tell, teller, BuffBotBankWire.Kept(entry.Number, entry.Name, why ?? BuffBotBankWire.NoRoomWhy)),
            ];
        }

        bank.Remove(item, out _);
        return
        [
            new(BotBankActKind.Log, Text: string.Create(c, $"bank: #{entry.Number} '{entry.Name}' 0x{item:X8} given back to {entry.GiverName}; {bank.Summary()}")),
            new(BotBankActKind.Tell, teller, BuffBotBankWire.GaveBack(entry.Number, entry.Name, bank.HeldBy(teller).Count)),
            new(BotBankActKind.Save),
        ];
    }

    private static Func<BotBankEntry, IEnumerable<BotBankAct>> GiveBackOf(uint teller) => entry => GiveBack(teller, entry);

    private static BotBankAct[] GiveBack(uint teller, BotBankEntry entry) =>
    [
        new(BotBankActKind.Tell, teller, BuffBotBankWire.Giving(entry.Number, entry.Name)),
        new(BotBankActKind.Give, teller, Item: entry.Item),
    ];

    private static BotBankAct[] Refuse(uint giver, string giverName, uint item, string name, string why) =>
    [
        new(BotBankActKind.Log, Text: string.Create(CultureInfo.InvariantCulture, $"bank: '{name}' 0x{item:X8} from {giverName} 0x{giver:X8} handed back: {why}")),
        new(BotBankActKind.Tell, giver, BuffBotBankWire.Refused(name, why)),
        new(BotBankActKind.Give, giver, Item: item),
    ];
}
