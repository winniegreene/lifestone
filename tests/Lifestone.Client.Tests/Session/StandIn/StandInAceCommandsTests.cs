using System.Text.RegularExpressions;
using Lifestone.Client.Session.StandIn;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// <see cref="StandInAceCommands"/> is ACE's handler table: the <c>[CommandHandler]</c> words of <c>vendor-eval/ACE/Source/ACE.Server</c> in the main checkout, split at AccessLevel.Player.
/// Skipped when the checkout has no ACE source.
/// </summary>
public sealed partial class StandInAceCommandsTests
{
    private static readonly string AceServer = Path.Combine(RepositoryFiles.MainCheckout, "vendor-eval", "ACE", "Source", "ACE.Server");

    [GeneratedRegex("""^\s*\[CommandHandler\("(?<word>[^"]+)",\s*AccessLevel\.(?<level>[A-Za-z]+)""", RegexOptions.Multiline)]
    private static partial Regex HandlerAttribute();

    /// <summary>A [Fact] that needs ACE's source in the main checkout.</summary>
    private sealed class RequiresAceSourceFactAttribute : FactAttribute
    {
        public RequiresAceSourceFactAttribute()
        {
            if (!Directory.Exists(AceServer))
            {
                Skip = $"ACE's source not found at '{AceServer}'.";
            }
        }
    }

    [RequiresAceSourceFact]
    public void The_table_is_aces_handler_words_by_access_level()
    {
        var player = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var staff = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(AceServer, "*.cs", SearchOption.AllDirectories))
        {
            foreach (Match match in HandlerAttribute().Matches(File.ReadAllText(file)))
            {
                var word = match.Groups["word"].Value;
                if (word.Contains(' ', StringComparison.Ordinal))
                {
                    continue; // never the first word of a line
                }

                (match.Groups["level"].Value == "Player" ? player : staff).Add(word);
            }
        }

        Assert.Contains("pop", player);
        Assert.Contains("teleto", staff);
        Assert.Equal(player, new SortedSet<string>(StandInAceCommands.Player, StringComparer.OrdinalIgnoreCase));
        Assert.Equal(staff, new SortedSet<string>(StandInAceCommands.Staff, StringComparer.OrdinalIgnoreCase));
    }
}
