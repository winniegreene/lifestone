using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>How her inscription of a piece before its give went (<see cref="BankInscription.Write"/>).</summary>
public enum BankInscribed
{
    /// <summary>Not tried yet, or the item is no longer read.</summary>
    None,

    /// <summary>Written and read back.</summary>
    Inscribed,

    /// <summary>It already read the same words.</summary>
    Already,

    /// <summary>Its ObjectDescriptionFlags lack Inscribable: given uninscribed.</summary>
    NotInscribable,

    /// <summary>Another character inscribed it: ACE lets only its scribe change it, so it is given as it is.</summary>
    OtherScribe,

    /// <summary>Nothing of it could be named: given uninscribed.</summary>
    NoWords,

    /// <summary>Written, and the appraisal after did not read it back: given anyway.</summary>
    NotTaken,
}

/// <summary>
/// The inscription she writes on a piece before she hands it to the real bot, and the bot's give-back by its words (the owner's rulings of 2026-11-24; docs/session.md section 216). The bot's lines that carry it are
/// here, beside <see cref="BuffBotBankWire"/>, so the server mod's sources stay as they are.
/// </summary>
public static partial class BankInscription
{
    /// <summary>
    /// The most characters an inscription holds: retail's inscription box (layout 0x2100001C, element 0x1000013E) carries TextMaxChars (property 0x1E) 300. ACE takes any length (GameActionSetInscription reads a
    /// String16L; ace_shard.biota_properties_string.value is TEXT).
    /// </summary>
    public const int MaxLength = 300;

    /// <summary>ACE's <c>ObjectDescriptionFlag.Inscribable</c>, set from PropertyBool 22.</summary>
    public const uint InscribableFlag = 0x2;

    /// <summary>The appraisal's PropertyString Inscription.</summary>
    public const uint InscriptionString = 7;

    /// <summary>The appraisal's PropertyString ScribeName.</summary>
    public const uint ScribeString = 8;

    /// <summary>The bot's help sentence for the give-back by words.</summary>
    public static string Help { get; } = $"Or tell me {BuffBotBankWire.GiveBackWord} and words of a piece's inscription.";

    /// <summary>
    /// The inscription of a piece: its material, its cantrips in its spell book's order, and its name without the material, in lower case, one space between words. A part that is not known is left out. Null when no part
    /// is known. <paramref name="cut"/> is true when the text was cut to <see cref="MaxLength"/>.
    /// </summary>
    /// <param name="material">The material's name, as ACE's give lines put it first, or null.</param>
    /// <param name="cantrips">The cantrips' names.</param>
    /// <param name="name">The item's name.</param>
    /// <param name="cut">True when the text was cut.</param>
    public static string? Text(string? material, IEnumerable<string> cantrips, string? name, out bool cut)
    {
        ArgumentNullException.ThrowIfNull(cantrips);
        cut = false;
        var baseName = name ?? string.Empty;

        // ACE GetNameWithMaterial (WorldObject_Properties.cs 1130-1143 @95ef426d): the material's name is taken out of the name when it holds it.
        if (!string.IsNullOrWhiteSpace(material) && baseName.Contains(material, StringComparison.Ordinal))
        {
            baseName = baseName.Replace(material, string.Empty, StringComparison.Ordinal);
        }

        var words = new List<string>();
        foreach (var part in cantrips.Prepend(material ?? string.Empty).Append(baseName))
        {
            words.AddRange(Words(part));
        }

        if (words.Count == 0)
        {
            return null;
        }

        var text = string.Join(' ', words).ToLowerInvariant();
        if (text.Length > MaxLength)
        {
            cut = true;
            text = text[..MaxLength].TrimEnd();
        }

        return text;
    }

    /// <summary>
    /// The inscription of the piece <paramref name="guid"/> she holds, from its description (name, material) and her appraisal (its spell book). Each part that cannot be named is logged and left out.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="guid">The item.</param>
    /// <param name="spellName">A spell's name by id (the session's SpellTable).</param>
    /// <param name="materialName">A material's name by its MaterialType (the dats' names), or null.</param>
    /// <param name="log">Where a part left out is named.</param>
    public static string? For(GameState state, uint guid, Func<uint, string?> spellName, Func<uint, string?> materialName, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(spellName);
        ArgumentNullException.ThrowIfNull(materialName);
        ArgumentNullException.ThrowIfNull(log);
        if (!state.Objects.TryGet(guid, out var o) || o is null)
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        string? material = null;
        if (o.MaterialType is { } type and > 0)
        {
            material = materialName(type);
            if (string.IsNullOrWhiteSpace(material))
            {
                log(string.Create(c, $"TODO(bank-inscription-material): '{o.Name}' 0x{guid:X8} has material {type}, which the dats' names do not name here: left out of its inscription"));
                material = null;
            }
        }

        var cantrips = new List<string>();
        if (state.Appraisals.TryGet(guid, out var a) && a is not null && !a.IsNotFound)
        {
            foreach (var id in a.SpellBook.Distinct())
            {
                var spell = spellName(id);
                if (spell is null)
                {
                    log(string.Create(c, $"TODO(bank-inscription-spell): '{o.Name}' 0x{guid:X8} holds spell {id}, which the spell table does not name: whether it is a cantrip is not known, so it is left out of its inscription"));
                }
                else if (WearScore.IsCantrip(spell))
                {
                    cantrips.Add(spell);
                }
            }
        }
        else
        {
            log(string.Create(c, $"bank: '{o.Name}' 0x{guid:X8} has no appraisal: its cantrips are not known and are left out of its inscription"));
        }

        var text = Text(material, cantrips, o.Name, out var cut);
        if (cut)
        {
            log(string.Create(c, $"TODO(bank-inscription-long): the inscription of '{o.Name}' 0x{guid:X8} was over {MaxLength} characters (retail's inscription box): cut to '{text}'"));
        }

        return text;
    }

    /// <summary>What <see cref="Write"/> found.</summary>
    public sealed class Outcome
    {
        /// <summary>How it went.</summary>
        public BankInscribed Kind { get; internal set; }

        /// <summary>The words she meant to write, or null.</summary>
        public string? Text { get; internal set; }

        /// <summary>The inscription read back after the write, or null.</summary>
        public string? ReadBack { get; internal set; }
    }

    /// <summary>
    /// Check, act, check: the piece's inscription written just before its give, then read back by an appraisal. A piece that is not inscribable, that another character inscribed, or that cannot be named is given as it is,
    /// and a write that did not take is given anyway; each is logged by name. The caller gives whatever this found.
    /// </summary>
    /// <param name="session">Her session.</param>
    /// <param name="guid">The piece.</param>
    /// <param name="text">The inscription (<see cref="For"/>), or null when nothing could be named.</param>
    /// <param name="log">Where each step is logged.</param>
    /// <param name="outcome">Filled as it goes.</param>
    public static IEnumerable<ActionHandle?> Write(IGameSessionView session, uint guid, string? text, Action<string> log, Outcome outcome)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(outcome);
        var c = CultureInfo.InvariantCulture;
        outcome.Text = text;
        var state = session.State;
        if (!state.Objects.TryGet(guid, out var o) || o is null)
        {
            outcome.Kind = BankInscribed.None;
            yield break;
        }

        if (text is null)
        {
            outcome.Kind = BankInscribed.NoWords;
            log(string.Create(c, $"bank: '{o.Name}' 0x{guid:X8}: nothing of it could be named for an inscription: given uninscribed"));
            yield break;
        }

        if ((o.DescriptionFlags & InscribableFlag) == 0)
        {
            outcome.Kind = BankInscribed.NotInscribable;
            log(string.Create(c, $"bank: '{o.Name}' 0x{guid:X8} is not inscribable (no Inscribable bit 0x2 in its description): given uninscribed, not '{text}'"));
            yield break;
        }

        var before = state.Appraisals.TryGet(guid, out var a) && a is not null && !a.IsNotFound ? a : null;
        if (before?.String(InscriptionString) is { } existing && string.Equals(existing, text, StringComparison.Ordinal))
        {
            outcome.Kind = BankInscribed.Already;
            outcome.ReadBack = existing;
            log(string.Create(c, $"bank: '{o.Name}' 0x{guid:X8} is inscribed '{text}' already"));
            yield break;
        }

        if (before?.String(ScribeString) is { Length: > 0 } scribe && !string.Equals(scribe, state.Self.Name, StringComparison.Ordinal))
        {
            outcome.Kind = BankInscribed.OtherScribe;
            log(string.Create(c, $"bank: '{o.Name}' 0x{guid:X8} is inscribed by {scribe} ('{before.String(InscriptionString)}'): only its scribe may change it (ACE HandleActionSetInscription), so it is given as it is"));
            yield break;
        }

        var set = session.Actions.SetInscription(guid, text, ActionSource.Automation);
        yield return set;
        var read = session.Actions.Identify(guid, ActionSource.Automation);
        yield return read;
        var after = state.Appraisals.TryGet(guid, out var b) && b is not null && !b.IsNotFound ? b.String(InscriptionString) : null;
        outcome.ReadBack = after;
        if (string.Equals(after, text, StringComparison.Ordinal))
        {
            outcome.Kind = BankInscribed.Inscribed;
            log(string.Create(c, $"bank: inscribed '{o.Name}' 0x{guid:X8} '{text}'; read back"));
            yield break;
        }

        outcome.Kind = BankInscribed.NotTaken;
        log(string.Create(c, $"bank-inscription-missed: '{o.Name}' 0x{guid:X8} was to read '{text}' and its appraisal after reads {(after is null ? "no inscription" : "'" + after + "'")} (the write: {set.Outcome?.Kind} {set.Outcome?.Detail}; the read: {read.Outcome?.Kind}): given anyway, the deposit matters more than its label"));
    }

    // ------------------------------------------------------------------------------------------------ the bot's lines

    /// <summary>A <see cref="BuffBotBankWire.Held"/> line with the piece's inscription after its name, when it has one.</summary>
    /// <param name="number">Its number.</param>
    /// <param name="name">Its name.</param>
    /// <param name="inscription">Its inscription, or blank.</param>
    public static string Held(int number, string name, string? inscription) =>
        string.IsNullOrWhiteSpace(inscription) ? BuffBotBankWire.Held(number, name) : BuffBotBankWire.Held(number, name) + " (inscribed \"" + OneLine(inscription) + "\")";

    /// <summary>Reads <see cref="Held"/>, with or without an inscription.</summary>
    /// <param name="text">A line's text.</param>
    /// <param name="number">The number read.</param>
    /// <param name="name">The name read, without the inscription.</param>
    /// <param name="inscription">The inscription read, or empty.</param>
    public static bool TryReadHeld(string? text, out int number, out string name, out string inscription)
    {
        inscription = string.Empty;
        if (!BuffBotBankWire.TryReadHeld(text, out number, out name))
        {
            return false;
        }

        var m = InscribedPattern().Match(name);
        if (m.Success)
        {
            (name, inscription) = (m.Groups[1].Value, m.Groups[2].Value);
        }

        return true;
    }

    /// <summary>
    /// Reads a give-back by words: <see cref="BuffBotBankWire.GiveBackWord"/> and one or more words that are not a number or <see cref="BuffBotBankWire.AllWord"/> alone (those are <see cref="BuffBotBankWire.TryParse"/>'s).
    /// The words come back in lower case.
    /// </summary>
    /// <param name="text">The tell's text.</param>
    /// <param name="words">The words after the give-back word.</param>
    public static bool TryReadGiveBackWords(string? text, out IReadOnlyList<string> words)
    {
        words = [];
        var all = Words(text ?? string.Empty);
        if (all.Count < 2 || !string.Equals(all[0], BuffBotBankWire.GiveBackWord, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (all.Count == 2 && (string.Equals(all[1], BuffBotBankWire.AllWord, StringComparison.OrdinalIgnoreCase) || all[1].TrimStart('#').All(char.IsAsciiDigit)))
        {
            return false;
        }

        words = [.. all.Skip(1).Select(w => w.ToLowerInvariant())];
        return true;
    }

    /// <summary>
    /// The pieces whose inscription the words name, ignoring case: the pieces whose inscription is exactly the words, when any is; else those whose inscription holds every word, whole, in any order. A piece without an
    /// inscription is never named.
    /// </summary>
    /// <param name="held">The teller's pieces.</param>
    /// <param name="words">The words asked.</param>
    public static IReadOnlyList<BotBankEntry> Match(IEnumerable<BotBankEntry> held, IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(words);
        var asked = words.Select(w => w.ToLowerInvariant()).ToList();
        var inscribed = held.Where(e => !string.IsNullOrWhiteSpace(e.Inscription)).Select(e => (Entry: e, Words: Words(e.Inscription).Select(w => w.ToLowerInvariant()).ToList())).ToList();
        var exact = inscribed.Where(x => x.Words.SequenceEqual(asked, StringComparer.Ordinal)).Select(x => x.Entry).ToList();
        if (exact.Count > 0)
        {
            return exact;
        }

        return [.. inscribed.Where(x => HoldsAll(x.Words, asked)).Select(x => x.Entry)];
    }

    /// <summary>What the bot tells a teller whose words name none of their pieces.</summary>
    /// <param name="words">The words asked.</param>
    public static string NoneInscribed(IReadOnlyList<string> words) =>
        $"No piece of yours is inscribed \"{string.Join(' ', words)}\". Tell me {BuffBotBankWire.HeldWord} for your list.";

    /// <summary>What the bot tells a teller whose words name several of their pieces: their numbers, so the teller can ask one by number.</summary>
    /// <param name="words">The words asked.</param>
    /// <param name="found">The pieces named.</param>
    public static string SeveralInscribed(IReadOnlyList<string> words, IReadOnlyList<BotBankEntry> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{found.Count} pieces of yours are inscribed \"{string.Join(' ', words)}\": {string.Join(", ", found.OrderBy(e => e.Number).Select(e => "#" + e.Number.ToString(CultureInfo.InvariantCulture)))}. Tell me {BuffBotBankWire.GiveBackWord} and one number.");
    }

    private static bool HoldsAll(List<string> inscription, List<string> asked)
    {
        var left = new List<string>(inscription);
        return asked.All(w => left.Remove(w));
    }

    private static List<string> Words(string text) => [.. text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static string OneLine(string text) => string.Join(' ', Words(text.Replace('\r', ' ').Replace('\n', ' ')));

    [GeneratedRegex(@"^(.+) \(inscribed ""(.*)""\)$", RegexOptions.CultureInvariant)]
    private static partial Regex InscribedPattern();
}
