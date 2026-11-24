using System.Text.RegularExpressions;

namespace Lifestone.Mcp;

/// <summary>
/// Everything the server returns goes through here (docs/instructions.md section 6): paths, addresses, e-mail addresses, URLs,
/// host names and credentials become placeholders, and a line that names a secret store is dropped whole. The rules follow the
/// outside watcher's server (the owner's own harness) and add what it missed: URLs, IPv6 and dotted host names. Names from the
/// hide file (never in the repository) are replaced whole-word.
/// </summary>
public sealed partial class Redactor
{
    /// <summary>The longest line returned; longer lines are cut and marked.</summary>
    public const int MaxLine = 600;

    private readonly Regex[] _hide;

    /// <summary>Creates a redactor.</summary>
    /// <param name="hide">Names to hide, whole word.</param>
    public Redactor(IEnumerable<string>? hide = null)
    {
        _hide = [.. (hide ?? []).Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => new Regex(@"(?<![A-Za-z0-9_-])" + Regex.Escape(h.Trim()) + @"(?![A-Za-z0-9_-])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase))];
    }

    /// <summary>Loads the hide file: one name a line; blank lines and lines starting with # are skipped. A missing file hides nothing.</summary>
    /// <param name="path">The file, or null.</param>
    public static Redactor FromFile(string? path) =>
        new(path is not null && File.Exists(path) ? File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')) : null);

    /// <summary>The text with every rule applied.</summary>
    /// <param name="text">The text.</param>
    public string Clean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = Url().Replace(text, "[url]");
        text = WindowsPath().Replace(text, "[path]");
        text = UncPath().Replace(text, "[path]");
        text = UnixPath().Replace(text, "[path]");
        text = Email().Replace(text, "[email]");
        text = Ipv4().Replace(text, "[address]");
        text = Ipv6().Replace(text, "[address]");
        text = HostName().Replace(text, "[host]");
        text = Credential().Replace(text, "$1$2[hidden]");
        foreach (var rule in _hide)
        {
            text = rule.Replace(text, "[hidden]");
        }

        return text;
    }

    /// <summary>A log or event line fit to show, or null when the whole line must not be shown.</summary>
    /// <param name="text">The raw line.</param>
    public string? Line(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Drop().IsMatch(text))
        {
            return null;
        }

        var clean = Clean(text.TrimEnd('\r', '\n'));
        return clean.Length <= MaxLine ? clean : string.Concat(clean.AsSpan(0, MaxLine), " ...[cut]");
    }

    [GeneratedRegex(@"\b[a-z][a-z0-9+.-]*://[^\s""'<>)\]]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Url();

    [GeneratedRegex(@"[A-Za-z]:[\\/][^\s""',;)\]]+", RegexOptions.CultureInvariant)]
    private static partial Regex WindowsPath();

    [GeneratedRegex(@"\\\\[^\s""',;)\]]+", RegexOptions.CultureInvariant)]
    private static partial Regex UncPath();

    [GeneratedRegex(@"(?<![\w.])/(?:c|d|mnt|home|users|tmp|var|etc|opt|srv)/[^\s""',;)\]]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnixPath();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+\.[\w.-]+", RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    [GeneratedRegex(@"\b\d{1,3}(?:\.\d{1,3}){3}(?::\d+)?\b", RegexOptions.CultureInvariant)]
    private static partial Regex Ipv4();

    // An IPv6 address: all eight groups, or a compressed form with "::". A clock time (12:30:45) has neither, so it is kept.
    [GeneratedRegex(@"(?<![\w:])(?:(?:[0-9A-Fa-f]{1,4}:){7}[0-9A-Fa-f]{1,4}|(?:[0-9A-Fa-f]{1,4}:){0,6}[0-9A-Fa-f]{0,4}::(?:[0-9A-Fa-f]{1,4}(?::[0-9A-Fa-f]{1,4}){0,6})?)(?:%\w+)?(?![\w:])", RegexOptions.CultureInvariant)]
    private static partial Regex Ipv6();

    // A dotted name ending in a network suffix: the tailnet's, the local ones and a few public ones. Plain ".net" is left out on
    // purpose, because the code's own namespaces (Lifestone.Net, System.Net) appear in log lines.
    [GeneratedRegex(@"\b(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+(?:ts\.net|local|lan|internal|localdomain|com|org|io)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HostName();

    [GeneratedRegex(@"(?i)\b(account|username|user|login|password|passwd|secret|token|api[_-]?key)(""?\s*[=:]\s*""?)[^\s"",;)\]]+", RegexOptions.CultureInvariant)]
    private static partial Regex Credential();

    [GeneratedRegex(@"(?i)secrets\.json|\.lifestone-secrets|server[\\/]+runtime|pids\.json|mariadb|backend-owner|authorization:", RegexOptions.CultureInvariant)]
    private static partial Regex Drop();
}
