
namespace Lifestone.Client.Session.BuffBot;

/// <summary>
/// M6 item 17 (m6-plan.md section 3.3, D141, D142): a tell to the bot read as an ask (<see cref="BuffBotHook"/>) of its day (<see cref="BuffBotDesk"/>).
/// The words are single words, never spaces (the owner, 2026-11-15), except a give-back's argument: its number, or the words of a piece's inscription (<see cref="BankInscription"/>; the owner's ruling of 2026-11-24). A give-back by words
/// first, against the teller's pieces in the notebook; then a bank word (<see cref="BuffBotBankWire.TryParse"/>), then a portal ask (<see cref="BuffBotPortalWire.TryParse"/>), then the credit word, then a profile's word
/// (<see cref="BuffBotWire.ProfileOf"/>); anything else, the help word among them, is answered with the bot's help and its bank line, and asks nothing.
/// </summary>
public static class BotTells
{
    /// <summary>What the bot answers a tell it has no hook for: its words, its fee and how to bank.</summary>
    public static string Help { get; } = BuffBotWire.Help + " " + BuffBotBankWire.Help + " " + BankInscription.Help;

    /// <summary>
    /// <see cref="TryHook(string?, out BuffBotHook, out string?)"/> with the give-back by words: words that name exactly one of the teller's pieces (<see cref="BankInscription.Match"/>) are the give-back of its number;
    /// none or several are answered with a line that says so (<see cref="BankInscription.NoneInscribed"/>, <see cref="BankInscription.SeveralInscribed"/>), and nothing is given.
    /// </summary>
    /// <param name="text">The tell's text.</param>
    /// <param name="bank">The notebook.</param>
    /// <param name="teller">The teller's object id.</param>
    /// <param name="hook">The hook.</param>
    /// <param name="answer">The line the bot tells back when there is no hook, else null.</param>
    public static bool TryHook(string? text, BotBank bank, uint teller, out BuffBotHook hook, out string? answer)
    {
        ArgumentNullException.ThrowIfNull(bank);
        if (!BankInscription.TryReadGiveBackWords(text, out var words))
        {
            return TryHook(text, out hook, out answer);
        }

        var found = BankInscription.Match(bank.HeldBy(teller), words);
        if (found.Count == 1)
        {
            hook = new BuffBotHook(BuffBotHookKind.Bank, Bank: new BuffBotBankCommand(BuffBotBankAsk.GiveBack, found[0].Number));
            answer = null;
            return true;
        }

        hook = default;
        answer = found.Count == 0 ? BankInscription.NoneInscribed(words) : BankInscription.SeveralInscribed(words, found);
        return false;
    }

    /// <summary>The hook a tell asks for, or false with the line to answer (<see cref="Help"/>).</summary>
    /// <param name="text">The tell's text.</param>
    /// <param name="hook">The hook.</param>
    /// <param name="answer">The line the bot tells back when there is no hook, else null.</param>
    public static bool TryHook(string? text, out BuffBotHook hook, out string? answer)
    {
        answer = null;
        if (BuffBotBankWire.TryParse(text, out var command, out var usage))
        {
            hook = usage is null ? new BuffBotHook(BuffBotHookKind.Bank, Bank: command) : new BuffBotHook(BuffBotHookKind.Bank, Usage: usage);
            return true;
        }

        if (BuffBotPortalWire.TryParse(text, out var portal, out _))
        {
            hook = new BuffBotHook(BuffBotHookKind.Portal, Portal: portal);
            return true;
        }

        var word = text?.Trim();
        if (string.Equals(word, BuffBotWire.CreditWord, StringComparison.OrdinalIgnoreCase))
        {
            hook = new BuffBotHook(BuffBotHookKind.Credits);
            return true;
        }

        if ((BuffBotWire.ProfileOf(word) ?? BuffBotWire.WorkshopProfiles.FirstOrDefault(p => string.Equals(p.Key, word, StringComparison.OrdinalIgnoreCase))) is { } profile)
        {
            hook = new BuffBotHook(BuffBotHookKind.Word, profile);
            return true;
        }

        hook = default;
        answer = Help;
        return false;
    }
}
